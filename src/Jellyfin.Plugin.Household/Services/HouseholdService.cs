using System.Collections.Concurrent;
using System.Security.Cryptography;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.Household.Data;
using MediaBrowser.Controller.Devices;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Household.Services;

public sealed class ApiException : Exception
{
    public ApiException(int status, string code, string message, object? extra = null)
        : base(message)
    {
        Status = status;
        Code = code;
        Extra = extra;
    }

    public int Status { get; }

    public string Code { get; }

    public object? Extra { get; }
}

/// <summary>
/// Households (owner decisions Dec 1 2026):
/// - members invite each other (the invitee accepts) or server admins add accounts directly;
/// - switching needs no password: <see cref="Switch"/> signs the target in on the caller's device through Jellyfin's own
///   AuthenticateDirect (what a Quick Connect approval does), with the client's own per-profile DeviceId, so profiles on one
///   device never revoke each other; every picked profile stays signed in there;
/// - optional 4-digit PINs (PBKDF2, 5 tries then 15 min locked), also on admin profiles (owner: optional, no warning);
/// - a profile with parental limits needs the household admin's approval (their PIN, or a remote approval) to switch to one
///   with fewer limits; approvals live in memory, single use, 10 minutes;
/// - any member or a server admin can delete a household (it only unlinks the accounts).
/// Never stored or logged: passwords, clear PINs, per-person switches or wrong PINs (cantv.us hard limits).
/// </summary>
public sealed partial class HouseholdService
{
    public const int PinLength = 4;
    private static readonly TimeSpan ApprovalLife = TimeSpan.FromMinutes(10);

    private readonly HouseholdStore _store;
    private readonly IUserManager _users;
    private readonly ISessionManager _sessions;
    private readonly ILogger<HouseholdService> _log;
    private readonly IDeviceManager _devices;
    private readonly ConcurrentDictionary<string, object> _pinLocks = new(StringComparer.Ordinal);

    public HouseholdService(
        HouseholdStore store,
        IUserManager users,
        ISessionManager sessions,
        IDeviceManager devices,
        MediaBrowser.Controller.Providers.IProviderManager providers,
        MediaBrowser.Controller.IServerApplicationPaths paths,
        MediaBrowser.Model.Globalization.ILocalizationManager localization,
        AvatarLibrary avatars,
        ILogger<HouseholdService> log)
    {
        _store = store;
        _users = users;
        _sessions = sessions;
        _devices = devices;
        _providers = providers;
        _paths = paths;
        _localization = localization;
        _avatars = avatars;
        _log = log;
    }

    private static Configuration.PluginConfiguration Cfg => Plugin.Instance!.Configuration;

    public static string IdOf(Guid id) => id.ToString("N");

    private User? UserOf(string id) => Guid.TryParse(id, out var g) ? _users.GetUserById(g) : null;

    private static bool Disabled(User u) => u.HasPermission(PermissionKind.IsDisabled);

    private static bool IsAdmin(User u) => u.HasPermission(PermissionKind.IsAdministrator);

    /// <summary>Has parental limits: a max rating, allowed or blocked tags, or blocked unrated items.</summary>
    private static bool Limited(User u)
        => u.MaxParentalRatingScore is not null
            || u.GetPreference(PreferenceKind.AllowedTags).Length > 0
            || u.GetPreference(PreferenceKind.BlockedTags).Length > 0
            || u.GetPreference(PreferenceKind.BlockUnratedItems).Length > 0;

    private static HashSet<string> Pref(User u, PreferenceKind k) => u.GetPreference(k).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A profile with parental limits going to (or editing) one that would let it see more: a higher or no rating cap, a
    /// blocked tag the target doesn't block, allowed tags the kid doesn't have, unrated items the kid can't see, or library
    /// folders the kid can't open. Needs the household admin (owner decision 6). Profiles without parental limits never do.
    /// </summary>
    private static bool Loosens(User from, User to)
    {
        if (!Limited(from))
        {
            return false;
        }

        if ((to.MaxParentalRatingScore ?? int.MaxValue) > (from.MaxParentalRatingScore ?? int.MaxValue))
        {
            return true;
        }

        if (!Pref(from, PreferenceKind.BlockedTags).IsSubsetOf(Pref(to, PreferenceKind.BlockedTags)))
        {
            return true;
        }

        var fromAllowed = Pref(from, PreferenceKind.AllowedTags);
        var toAllowed = Pref(to, PreferenceKind.AllowedTags);
        if (fromAllowed.Count > 0 && (toAllowed.Count == 0 || !toAllowed.IsSubsetOf(fromAllowed)))
        {
            return true;
        }

        if (!Pref(from, PreferenceKind.BlockUnratedItems).IsSubsetOf(Pref(to, PreferenceKind.BlockUnratedItems)))
        {
            return true;
        }

        if (!from.HasPermission(PermissionKind.EnableAllFolders)
            && (to.HasPermission(PermissionKind.EnableAllFolders) || !Pref(to, PreferenceKind.EnabledFolders).IsSubsetOf(Pref(from, PreferenceKind.EnabledFolders))))
        {
            return true;
        }

        return to.HasPermission(PermissionKind.IsAdministrator) && !from.HasPermission(PermissionKind.IsAdministrator);
    }

    /// <summary>
    /// Signs out every household sign-in ("hh." devices) of these accounts, so removed members, a deleted household or a
    /// new PIN can't keep using tokens handed out earlier. Their own normal sign-ins are untouched.
    /// </summary>
    private void SignOutHousehold(IEnumerable<string> userIds)
    {
        foreach (var uid in userIds.Distinct())
        {
            if (!Guid.TryParse(uid, out var g))
            {
                continue;
            }

            try
            {
                foreach (var d in _devices.GetDevices(new Jellyfin.Data.Queries.DeviceQuery { UserId = g }).Items.Where(d => d.DeviceId.StartsWith("hh.", StringComparison.Ordinal)).ToList())
                {
                    _sessions.Logout(d).GetAwaiter().GetResult();
                }
            }
            catch (Exception e)
            {
                _log.LogWarning("[household] sign-out of household sessions failed ({Type})", e.GetType().Name);
            }
        }
    }

    /// <summary>The longest-standing member without parental limits, who becomes household admin when the current one leaves.</summary>
    public string? NextOwner(long householdId, string leaving)
        => _store.Members(householdId).Where(m => m.UserId != leaving && m.Role != "owner" && !m.Created)   // a created profile never sponsors the plan
            .OrderBy(m => m.JoinedAt, StringComparer.Ordinal)
            .FirstOrDefault(m => UserOf(m.UserId) is { } u && !Limited(u) && !Disabled(u))?.UserId;

    private void RemoveAndSignOut(long householdId, string userId)
    {
        var before = _store.Members(householdId);
        _store.RemoveMember(householdId, userId, NextOwner(householdId, userId));
        _store.DeleteTrusts(userId);
        SignOutHousehold(before.Select(m => m.UserId));   // everyone's household sign-ins: the one who left can't keep any
        AfterRemoval(before);   // an unclaimed created profile that left (or was left without a household) is deleted
    }

    private string NameOf(string id) => UserOf(id)?.Username ?? "(deleted)";

    /// <summary>The name the picker shows: the household nickname, else the account name.</summary>
    private string Shown(string id) => _store.MembershipOf(id)?.Nickname is { Length: > 0 } n ? n : NameOf(id);

    private string? ImageTagOf(User u)
    {
        try
        {
            return _users.GetUserDto(u, null).PrimaryImageTag;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ the picker

    /// <summary>GET household/me.</summary>
    public object Me(User me)
    {
        var myId = IdOf(me.Id);
        var m = _store.MembershipOf(myId);
        var invites = _store.InvitesTo(myId).Select(i => new { id = i.Id, from = NameOf(i.FromUser), household = _store.Household(i.HouseholdId)?.Name }).ToList();
        var myPin = _store.Pin(myId);
        if (m is null)
        {
            return new { household = (object?)null, profiles = Array.Empty<object>(), pinLength = PinLength, invites, approvalsPending = 0, pinResetByAdmin = myPin?.ResetByAdmin == true };
        }

        var h = _store.Household(m.HouseholdId)!;
        var profiles = new List<object>();
        foreach (var mem in _store.Members(h.Id))
        {
            var u = UserOf(mem.UserId);
            if (u is null || Disabled(u))
            {
                continue;
            }

            var pin = _store.Pin(mem.UserId);
            var policy = PolicyOf(u);
            profiles.Add(new
            {
                userId = mem.UserId,
                name = string.IsNullOrEmpty(mem.Nickname) ? u.Username : mem.Nickname,
                userName = u.Username,
                imageTag = ImageTagOf(u),
                rating = policy?.MaxParentalRating is int sc ? new { score = sc, subScore = policy.MaxParentalSubRating } : null,
                canRate = CanRate(me, u, mem.Created),
                role = mem.Role,
                isAdmin = IsAdmin(u),
                isMe = mem.UserId == myId,
                hasPin = pin is { Hash.Length: > 0 },
                limited = Limited(u),
                needsApproval = false,   // 0.9.0 (owner: "the Netflix way"): only a profile's own PIN guards it; kept for older apps
                created = mem.Created,
                ownSignIn = !mem.Unclaimed,
            });
        }

        return new
        {
            household = new { id = h.Id, name = h.Name },
            profiles,
            pinLength = PinLength,
            invites,
            approvalsPending = 0,
            pinResetByAdmin = myPin?.ResetByAdmin == true,
            maxProfiles = MaxProfiles,
            canAddProfile = HasRoom(h.Id),
            isHouseholdAdmin = m.Role == "owner",
            canMerge = m.Role == "owner" && Cfg.MergeEnabled,
            canReorder = m.Role == "owner",
            canRemoveMembers = m.Role == "owner",
            canDeleteHousehold = m.Role == "owner" || !_store.Members(h.Id).Any(x => x.Unclaimed),
        };
    }

    // ------------------------------------------------------------------ switching

    public sealed class HouseholdSwitchRequest
    {
        public string? UserId { get; set; }

        public string? DeviceId { get; set; }

        public string? DeviceName { get; set; }

        public string? Pin { get; set; }

        /// <summary>A "skip PIN on this device" key for the target, instead of its PIN.</summary>
        public string? DeviceKey { get; set; }

        /// <summary>With a correct PIN: also return a new device key, so this device skips the PIN from now on.</summary>
        public bool RememberDevice { get; set; }

        public string? ApprovalPin { get; set; }

        public string? ApprovalId { get; set; }
    }

    /// <summary>
    /// The Jellyfin device id a household sign-in uses: "hh." + the client's per-profile id. The prefix keeps it apart from
    /// the target's own devices, so nobody can pass another person's real device id and sign that device out.
    /// </summary>
    public static string SessionDeviceId(string clientId)
        => "hh." + new string(clientId.Trim().Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.').Take(96).ToArray());

    /// <summary>POST household/switch: a session for the target on the client's own per-profile device id.</summary>
    public async Task<object> Switch(User caller, HouseholdSwitchRequest req, string? app, string? appVersion, string? ip, string? callerDevice = null)
    {
        var callerId = IdOf(caller.Id);
        var targetId = Guid.TryParse(req.UserId, out var tg) ? IdOf(tg) : throw new ApiException(400, "validation", "userId is required");
        if (string.IsNullOrWhiteSpace(req.DeviceId) || req.DeviceId.Length > 200 || SessionDeviceId(req.DeviceId).Length < 8)
        {
            throw new ApiException(400, "validation", "deviceId (this profile's own device id) is required");
        }

        var deviceId = SessionDeviceId(req.DeviceId);

        var mine = _store.MembershipOf(callerId);
        var theirs = _store.MembershipOf(targetId);
        if (mine is null || theirs is null || mine.HouseholdId != theirs.HouseholdId)
        {
            throw new ApiException(404, "not_in_household", "that profile isn't in your household");
        }

        var target = UserOf(targetId);
        if (target is null || Disabled(target))
        {
            throw new ApiException(409, "user_disabled", "that account is disabled");
        }

        // 0.9.0 (owner, Dec 2 2026: "the Netflix way"): any profile may switch to any other in its household, kids too.
        // The target's own PIN (or this device's key) is the only lock; age limits still limit what a profile can watch.
        // The PIN guards the profile, not just switches between accounts (Selfish, Dec 1 2026): on a TV the "caller" is
        // the last-used profile, so picking that same profile still needs its PIN or device key. The one exception is a
        // fresh sign-in with the profile's own password or Quick Connect (a non-"hh." session made in the last few minutes).
        string? newKey = null;
        if (targetId != callerId || !FreshOwnSignIn(caller, callerDevice))
        {
            newKey = Unlock(targetId, req.Pin, req.DeviceKey, req.RememberDevice, req.DeviceName ?? app);
        }

        var result = await _sessions.AuthenticateDirect(new MediaBrowser.Controller.Session.AuthenticationRequest
        {
            UserId = target.Id,
            Username = target.Username,
            DeviceId = deviceId,
            DeviceName = Clean(string.IsNullOrWhiteSpace(req.DeviceName) ? app : req.DeviceName, 60, "Household"),
            App = app ?? "Household",
            AppVersion = appVersion ?? "1",
            RemoteEndPoint = ip,
        }).ConfigureAwait(false);

        _store.CountSwitch();   // a daily count only, never who
        return new { accessToken = result.AccessToken, userId = targetId, userName = target.Username, serverId = result.ServerId, deviceId, deviceKey = newKey };
    }

    private static readonly TimeSpan FreshSignIn = TimeSpan.FromMinutes(5);

    /// <summary>The caller's session is their own password / Quick Connect sign-in, made within <see cref="FreshSignIn"/>.</summary>
    private bool FreshOwnSignIn(User caller, string? callerDevice)
    {
        if (!OwnSession(callerDevice))
        {
            return false;
        }

        var dev = _devices.GetDevices(new Jellyfin.Data.Queries.DeviceQuery { UserId = caller.Id }).Items
            .FirstOrDefault(d => string.Equals(d.DeviceId, callerDevice, StringComparison.Ordinal));
        if (dev is null)
        {
            return false;
        }

        var created = dev.DateCreated.Kind == DateTimeKind.Local ? dev.DateCreated.ToUniversalTime() : dev.DateCreated;
        var age = DateTime.UtcNow - created;
        return age >= TimeSpan.FromSeconds(-30) && age <= FreshSignIn;
    }

    private static string Clean(string? s, int max, string fallback)
    {
        var t = new string((s ?? string.Empty).Where(c => !char.IsControl(c)).Take(max).ToArray()).Trim();
        return t.Length > 0 ? t : fallback;
    }

    /// <summary>Checks <paramref name="userId"/>'s PIN when they have one. Wrong ones count toward the lock (never logged per person).</summary>
    private void CheckPin(string userId, string? pin, string missingCode)
    {
        // One attempt at a time per profile: parallel guesses can't all slip past the lock before a failure is written.
        lock (_pinLocks.GetOrAdd(userId, _ => new object()))
        {
            CheckPinLocked(userId, pin, missingCode);
        }
    }

    private void CheckPinLocked(string userId, string? pin, string missingCode)
    {
        _store.ResetLapsedLock(userId);
        var row = _store.Pin(userId);
        if (row is null || row.Hash.Length == 0)
        {
            return;
        }

        if (row.LockedUntil is { } lu && HouseholdDb.Parse(lu) > DateTime.UtcNow)
        {
            throw new ApiException(403, "locked", "locked for a while after too many wrong PINs", new { lockedUntil = lu });
        }

        if (string.IsNullOrEmpty(pin))
        {
            throw new ApiException(403, missingCode, "a PIN is required");
        }

        if (!ValidPin(pin) || !Matches(pin, row))
        {
            _store.PinFailed(userId, Cfg.PinTries, Cfg.PinLockMinutes);
            var now = _store.Pin(userId)!;
            if (now.LockedUntil is { } l2 && HouseholdDb.Parse(l2) > DateTime.UtcNow)
            {
                throw new ApiException(403, "locked", "locked for a while after too many wrong PINs", new { lockedUntil = l2 });
            }

            throw new ApiException(403, "wrong_pin", "wrong PIN", new { triesLeft = Math.Max(0, Cfg.PinTries - now.Fails) });
        }

        _store.PinOk(userId);
    }

    /// <summary>
    /// Opens a PIN-protected profile: a live device key skips the PIN; otherwise the PIN is checked. With a correct PIN and
    /// <paramref name="remember"/>, returns a new device key (256 random bits; only its SHA-256 is kept). Null otherwise.
    /// </summary>
    private string? Unlock(string userId, string? pin, string? deviceKey, bool remember, string? label)
    {
        var row = _store.Pin(userId);
        if (row is null || row.Hash.Length == 0)
        {
            return null;
        }

        if (!string.IsNullOrEmpty(deviceKey) && deviceKey.Length <= 100 && _store.UseTrust(userId, KeyHash(deviceKey)))
        {
            return null;
        }

        CheckPin(userId, pin, "needs_pin");
        return remember ? NewDeviceKey(userId, label) : null;
    }

    private string NewDeviceKey(string userId, string? label)
    {
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var clean = new string((label ?? "Device").Where(c => !char.IsControl(c)).Take(60).ToArray()).Trim();
        _store.AddTrust(userId, KeyHash(key), clean.Length > 0 ? clean : "Device");
        return key;
    }

    private static string KeyHash(string key) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)));

    // ------------------------------------------------------------------ editing profiles (owner, Dec 1 2026)

    public sealed class HouseholdProfileEdit
    {
        public string? Name { get; set; }

        /// <summary>The profile's current PIN (when it has one), or a device key, to prove access.</summary>
        public string? Pin { get; set; }

        public string? DeviceKey { get; set; }

        /// <summary>The household admin's PIN, when a profile with parental limits edits a less-limited one.</summary>
        public string? ApprovalPin { get; set; }

        /// <summary>For PIN changes: the new 4-digit PIN.</summary>
        public string? NewPin { get; set; }

        /// <summary>For "skip PIN on this device": a label for the device ("Alex's iPhone").</summary>
        public string? DeviceName { get; set; }
    }

    /// <summary>
    /// Any member may edit any profile in their household, unless it has a PIN: then its PIN (or this device's key) is needed.
    /// A profile with parental limits editing a less-limited one also needs the household admin's PIN.
    /// </summary>
    /// <summary>The caller's session came from their own sign-in (password, Quick Connect…), not a household switch.</summary>
    public static bool OwnSession(string? deviceId) => !string.IsNullOrEmpty(deviceId) && !deviceId.StartsWith("hh.", StringComparison.Ordinal);

    private User Editable(User caller, string? userId, HouseholdProfileEdit e, bool pinAlwaysChecked = false, string? callerDevice = null)
    {
        var callerId = IdOf(caller.Id);
        var targetId = Guid.TryParse(userId, out var g) ? IdOf(g) : string.Empty;
        var mine = _store.MembershipOf(callerId);
        var target = UserOf(targetId);
        if (mine is null || target is null || _store.MembershipOf(targetId)?.HouseholdId != mine.HouseholdId)
        {
            throw new ApiException(404, "not_in_household", "that profile isn't in your household");
        }

        // Signed in to your own account with its own password: your PIN never blocks you (owner, Dec 1 2026).
        var ownAccount = targetId == callerId && OwnSession(callerDevice);
        if (!ownAccount && (targetId != callerId || pinAlwaysChecked))
        {
            Unlock(targetId, e.Pin, pinAlwaysChecked ? null : e.DeviceKey, false, null);
        }

        return target;
    }

    /// <summary>
    /// PUT household/profiles/{userId} {name}: the profile's household nickname, shown only in the picker (owner and cantv.us,
    /// Dec 1 2026). The Jellyfin account name, the sign-in name and the name on comments never change. Empty = the account name.
    /// </summary>
    public Task RenameProfile(User caller, string userId, HouseholdProfileEdit e)
    {
        var target = Editable(caller, userId, e);
        var name = Clean(e.Name, 40, string.Empty);
        _store.SetNickname(IdOf(target.Id), name.Length == 0 || name == target.Username ? null : name);
        _store.Log(_store.MembershipOf(IdOf(target.Id))?.HouseholdId, IdOf(caller.Id), "nickname_changed", IdOf(target.Id));
        return Task.CompletedTask;
    }

    /// <summary>PUT household/profiles/{userId}/pin {newPin, pin?}: set or change a profile's PIN (its current PIN is always needed to change one).</summary>
    public void SetProfilePin(User caller, string userId, HouseholdProfileEdit e, string? callerDevice = null)
    {
        var target = Editable(caller, userId, e, pinAlwaysChecked: true, callerDevice: callerDevice);
        if (!ValidPin(e.NewPin))
        {
            throw new ApiException(400, "validation", "the PIN must be exactly " + PinLength + " digits");
        }

        var id = IdOf(target.Id);
        var (hash, salt) = HashPin(e.NewPin!);
        _store.SetPin(id, hash, salt);
        _store.DeleteTrusts(id);   // a new PIN ends every "skip PIN on this device"
        SignOutHousehold([id]);   // and every household sign-in made without it
        _store.Log(_store.MembershipOf(id)?.HouseholdId, IdOf(caller.Id), "pin_set", id);
    }

    /// <summary>DELETE household/profiles/{userId}/pin {pin}.</summary>
    public void ClearProfilePin(User caller, string userId, HouseholdProfileEdit e, string? callerDevice = null)
    {
        var target = Editable(caller, userId, e, pinAlwaysChecked: true, callerDevice: callerDevice);
        var id = IdOf(target.Id);
        _store.ClearPin(id, byAdmin: false);
        _store.DeleteTrusts(id);
        _store.Log(_store.MembershipOf(id)?.HouseholdId, IdOf(caller.Id), "pin_cleared", id);
    }

    /// <summary>POST household/profiles/{userId}/devices {pin, deviceName}: "skip PIN on this device". Always needs the PIN itself.</summary>
    public object RememberDevice(User caller, string userId, HouseholdProfileEdit e)
    {
        var target = Editable(caller, userId, e, pinAlwaysChecked: true);
        var id = IdOf(target.Id);
        if (_store.Pin(id) is not { Hash.Length: > 0 })
        {
            throw new ApiException(409, "no_pin", "this profile has no PIN");
        }

        return new { deviceKey = NewDeviceKey(id, e.DeviceName) };
    }

    /// <summary>GET household/profiles/{userId}/devices: devices that skip this profile's PIN.</summary>
    public object Devices(User caller, string userId, HouseholdProfileEdit e)
    {
        var target = Editable(caller, userId, e);
        return _store.Trusts(IdOf(target.Id)).Select(t => new { id = t.Id, name = t.Label, createdAt = t.CreatedAt, lastUsed = t.LastUsed }).ToList();
    }

    /// <summary>DELETE household/profiles/{userId}/devices/{id}: stop a device skipping the PIN.</summary>
    public void ForgetDevice(User caller, string userId, long id, HouseholdProfileEdit e)
    {
        var target = Editable(caller, userId, e);
        if (!_store.DeleteTrust(IdOf(target.Id), id))
        {
            throw new ApiException(404, "not_found", "no such device");
        }
    }

    // ------------------------------------------------------------------ PINs

    private static bool ValidPin(string? pin) => pin is { Length: PinLength } && pin.All(char.IsAsciiDigit);

    private static (string Hash, string Salt) HashPin(string pin, byte[]? salt = null)
    {
        salt ??= RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(pin, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return (Convert.ToBase64String(hash), Convert.ToBase64String(salt));
    }

    private static bool Matches(string pin, PinRow row)
    {
        var (hash, _) = HashPin(pin, Convert.FromBase64String(row.Salt));
        return CryptographicOperations.FixedTimeEquals(Convert.FromBase64String(hash), Convert.FromBase64String(row.Hash));
    }

    /// <summary>PUT household/me/pin {pin, currentPin?}: set or change your own PIN.</summary>
    public void SetPin(User me, string? pin, string? currentPin, string? callerDevice = null)
    {
        var id = IdOf(me.Id);
        if (!ValidPin(pin))
        {
            throw new ApiException(400, "validation", "the PIN must be exactly " + PinLength + " digits");
        }

        if (!OwnSession(callerDevice))
        {
            CheckPin(id, currentPin, "needs_pin");
        }
        var (hash, salt) = HashPin(pin!);
        _store.SetPin(id, hash, salt);
        _store.DeleteTrusts(id);
        SignOutHousehold([id]);
        _store.Log(_store.MembershipOf(id)?.HouseholdId, id, "pin_set", id);
    }

    /// <summary>DELETE household/me/pin {currentPin}.</summary>
    public void ClearPin(User me, string? currentPin, string? callerDevice = null)
    {
        var id = IdOf(me.Id);
        if (!OwnSession(callerDevice))
        {
            CheckPin(id, currentPin, "needs_pin");
        }
        _store.ClearPin(id, byAdmin: false);
        _store.DeleteTrusts(id);
        _store.Log(_store.MembershipOf(id)?.HouseholdId, id, "pin_cleared", id);
    }

    /// <summary>POST household/me/pin/seen: the member saw that an admin reset their PIN.</summary>
    public void PinResetSeen(User me) => _store.AckPinReset(IdOf(me.Id));

    // ------------------------------------------------------------------ invites, leaving, deleting

    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private readonly ConcurrentDictionary<string, List<DateTime>> _joinTries = new(StringComparer.Ordinal);

    private static void AssertOpen(User me)
    {
        if (!(Plugin.Instance?.Configuration.OpenToEveryone ?? false) && !IsAdmin(me))
        {
            throw new ApiException(403, "not_open", "households aren't open yet");
        }
    }

    /// <summary>POST household {name}: start a household with yourself as household admin (the picker's "+").</summary>
    public object Create(User me, string? name)
    {
        AssertOpen(me);
        var myId = IdOf(me.Id);
        if (_store.MembershipOf(myId) is not null)
        {
            throw new ApiException(409, "already_in_household", "you're already in a household");
        }

        if (Limited(me))
        {
            throw new ApiException(403, "not_allowed", "a profile with parental limits can't start a household");
        }

        var id = _store.CreateHousehold(Clean(name, 60, me.Username + "'s household"), myId, myId);
        _store.Log(id, myId, "created");
        return new { id };
    }

    private long HouseholdForInvites(User me)
    {
        var m = _store.MembershipOf(IdOf(me.Id)) ?? throw new ApiException(404, "not_in_household", "create a household first");
        if (_store.TokensOf(m.HouseholdId) >= 20)
        {
            throw new ApiException(429, "rate_limited", "too many open invites");
        }

        return m.HouseholdId;
    }

    /// <summary>POST household/invites/link: a one-time invite link token (7 days). The client builds the link; the token goes in the URL fragment.</summary>
    public object InviteLink(User me)
    {
        var hid = HouseholdForInvites(me);
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var expires = DateTime.UtcNow.AddDays(Math.Clamp(Cfg.InviteDays, 1, 30));
        _store.AddToken(hid, IdOf(me.Id), "link", KeyHash(token), expires);
        _store.Log(hid, IdOf(me.Id), "invite_link_created");
        return new { token, expiresAt = HouseholdDb.Iso(expires) };
    }

    /// <summary>POST household/invites/code: a one-time 6-character join code (24 h), for TVs and typing.</summary>
    public object InviteCode(User me)
    {
        var hid = HouseholdForInvites(me);
        var code = new string(RandomNumberGenerator.GetItems<char>(CodeAlphabet, 6));
        var expires = DateTime.UtcNow.AddHours(24);
        _store.AddToken(hid, IdOf(me.Id), "code", KeyHash(code), expires);
        _store.Log(hid, IdOf(me.Id), "invite_code_created");
        return new { code, expiresAt = HouseholdDb.Iso(expires) };
    }

    /// <summary>POST household/join {token | code}: join with an invite link or code (signed in to your own account). 10 tries an hour.</summary>
    public object Join(User me, string? token, string? code)
    {
        AssertOpen(me);
        var myId = IdOf(me.Id);
        var tries = _joinTries.GetOrAdd(myId, _ => []);
        lock (tries)
        {
            tries.RemoveAll(t => DateTime.UtcNow - t > TimeSpan.FromHours(1));
            if (tries.Count >= 10)
            {
                throw new ApiException(429, "rate_limited", "too many tries, wait a while");
            }

            tries.Add(DateTime.UtcNow);
        }

        if (_store.MembershipOf(myId) is not null)
        {
            throw new ApiException(409, "already_in_household", "leave your household first");
        }

        var normalized = (code ?? string.Empty).Trim().ToUpperInvariant().Replace("-", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
        long? hid = !string.IsNullOrEmpty(token) && token.Length <= 100 ? _store.TakeToken("link", KeyHash(token.Trim()))
            : normalized.Length == 6 ? _store.TakeToken("code", KeyHash(normalized))
            : null;
        if (hid is null || _store.Household(hid.Value) is not { } h)
        {
            throw new ApiException(404, "invalid_invite", "that invite isn't valid any more");
        }

        lock (HouseholdLock(h.Id))
        {
            AssertRoom(h.Id);
            _store.AddMember(h.Id, myId);
        }

        _store.Log(h.Id, myId, "joined_by_invite", myId);
        lock (tries)
        {
            tries.Clear();
        }

        return new { household = new { id = h.Id, name = h.Name } };
    }

    /// <summary>POST household/invites {userName}: invite an account (creates the household on the first invite).</summary>
    public object InviteUser(User me, string? userName, string? householdName)
    {
        var myId = IdOf(me.Id);
        if (_store.InvitesSentSince(myId, DateTime.UtcNow.AddDays(-1)) >= 20)
        {
            throw new ApiException(429, "rate_limited", "too many invites today");
        }

        // The same answer whether or not the account exists, is disabled or is in another household: invites never tell
        // anyone which accounts exist or who belongs to a household.
        object Sent() => new { sent = true };
        var to = string.IsNullOrWhiteSpace(userName) || userName.Length > 100 ? null : _users.GetUserByName(userName.Trim());
        if (to is not null && IdOf(to.Id) == myId)
        {
            throw new ApiException(400, "validation", "you can't invite yourself");
        }

        if (to is null || Disabled(to) || _store.MembershipOf(IdOf(to.Id)) is not null)
        {
            return Sent();
        }

        var toId = IdOf(to.Id);
        var m = _store.MembershipOf(myId);
        long hid;
        if (m is null)
        {
            AssertOpen(me);
            if (Limited(me))
            {
                throw new ApiException(403, "not_allowed", "a profile with parental limits can't start a household");
            }

            hid = _store.CreateHousehold(Clean(householdName, 60, me.Username + "'s household"), myId, myId);
            _store.Log(hid, myId, "created");
        }
        else
        {
            hid = m.HouseholdId;
        }

        if (_store.InvitesFrom(hid).Any(i => i.ToUser == toId) || _store.InvitesFrom(hid).Count >= 10 || _store.InvitesTo(toId).Count >= 5 || !HasRoom(hid))
        {
            return Sent();
        }

        _store.Invite(hid, myId, toId, Math.Clamp(Cfg.InviteDays, 1, 30));
        _store.Log(hid, myId, "invite_sent", toId);
        return Sent();
    }

    /// <summary>PUT household/invites/{id} {accept}.</summary>
    public void AnswerInvite(User me, long id, bool accept)
    {
        if (accept)
        {
            AssertOpen(me);
        }

        var myId = IdOf(me.Id);
        var inv = _store.InviteById(id);
        if (inv is null || inv.ToUser != myId)
        {
            throw new ApiException(404, "not_found", "no such invite");
        }

        _store.DeleteInvite(id);   // gone once answered
        if (!accept)
        {
            _store.Log(inv.HouseholdId, myId, "invite_declined", myId);
            return;
        }

        if (_store.MembershipOf(myId) is not null)
        {
            throw new ApiException(409, "already_in_household", "leave your household first");
        }

        if (_store.Household(inv.HouseholdId) is null)
        {
            throw new ApiException(404, "not_found", "that household no longer exists");
        }

        lock (HouseholdLock(inv.HouseholdId))
        {
            AssertRoom(inv.HouseholdId);
            _store.AddMember(inv.HouseholdId, myId);
        }

        _store.Log(inv.HouseholdId, myId, "invite_accepted", myId);
    }

    /// <summary>DELETE household/me/membership: leave.</summary>
    public void Leave(User me)
    {
        var myId = IdOf(me.Id);
        var m = _store.MembershipOf(myId) ?? throw new ApiException(404, "not_in_household", "you aren't in a household");
        RemoveAndSignOut(m.HouseholdId, myId);
        _store.Log(m.HouseholdId, myId, "left", myId);
    }

    /// <summary>DELETE household/{id}: any member (or an admin) deletes the household; accounts are only unlinked.</summary>
    public void Delete(User me, long id)
    {
        var myId = IdOf(me.Id);
        if (!IsAdmin(me) && _store.MembershipOf(myId)?.HouseholdId != id)
        {
            throw new ApiException(404, "not_found", "no such household");
        }

        var before = _store.Members(id);
        if (!IsAdmin(me) && before.Any(m => m.Unclaimed) && !before.Any(m => m.UserId == myId && m.Role == "owner"))
        {
            // Deleting it also deletes those profiles and their history (owner, Dec 1 2026): only the household admin may.
            throw new ApiException(403, "owner_only", "only the household admin can delete a household with created profiles");
        }

        _store.DeleteHousehold(id);
        SignOutHousehold(before.Select(m => m.UserId));
        AfterRemoval(before);
        _store.Log(id, myId, "deleted");
    }

    /// <summary>The household admin removes a member.</summary>
    public void RemoveByOwner(User me, string? userId)
    {
        var myId = IdOf(me.Id);
        var m = _store.MembershipOf(myId);
        var targetId = Guid.TryParse(userId, out var g) ? IdOf(g) : string.Empty;
        if (m is null || m.Role != "owner" || _store.MembershipOf(targetId)?.HouseholdId != m.HouseholdId || targetId == myId)
        {
            throw new ApiException(404, "not_found", "no such member");
        }

        RemoveAndSignOut(m.HouseholdId, targetId);
        _store.Log(m.HouseholdId, myId, "member_removed", targetId);
    }

    // ------------------------------------------------------------------ server admins (dashboard page)

    public object AdminList()
        => _store.Households().Select(h => new
        {
            id = h.Id,
            name = h.Name,
            createdAt = h.CreatedAt,
            members = _store.Members(h.Id).Select(mm => new { userId = mm.UserId, name = NameOf(mm.UserId), role = mm.Role, hasPin = _store.Pin(mm.UserId) is { Hash.Length: > 0 }, created = mm.Created, ownSignIn = !mm.Unclaimed }),
            invites = _store.InvitesFrom(h.Id).Select(i => new { id = i.Id, to = NameOf(i.ToUser), expiresAt = i.ExpiresAt }),
        }).ToList();

    public object AdminCreate(User admin, string? name, string? ownerUserId)
    {
        var owner = Guid.TryParse(ownerUserId, out var g) ? _users.GetUserById(g) : null;
        if (owner is null || string.IsNullOrWhiteSpace(name))
        {
            throw new ApiException(400, "validation", "a name and an owner account are required");
        }

        if (_store.MembershipOf(IdOf(owner.Id)) is not null)
        {
            throw new ApiException(409, "already_in_household", "that account is already in a household");
        }

        var id = _store.CreateHousehold(Clean(name, 60, "Household"), IdOf(admin.Id), IdOf(owner.Id));
        _store.Log(id, IdOf(admin.Id), "created_by_admin", IdOf(owner.Id));
        return new { id };
    }

    public void AdminRename(User admin, long id, string? name)
    {
        if (_store.Household(id) is null || string.IsNullOrWhiteSpace(name))
        {
            throw new ApiException(404, "not_found", "no such household");
        }

        _store.Rename(id, Clean(name, 60, "Household"));
        _store.Log(id, IdOf(admin.Id), "renamed");
    }

    /// <summary>Owner decision: admins add accounts directly, without an invite.</summary>
    public void AdminAdd(User admin, long id, string? userId)
    {
        var u = Guid.TryParse(userId, out var g) ? _users.GetUserById(g) : null;
        if (_store.Household(id) is null || u is null)
        {
            throw new ApiException(404, "not_found", "no such household or account");
        }

        if (_store.MembershipOf(IdOf(u.Id)) is not null)
        {
            throw new ApiException(409, "already_in_household", "that account is already in a household");
        }

        _store.AddMember(id, IdOf(u.Id));
        _store.Log(id, IdOf(admin.Id), "member_added_by_admin", IdOf(u.Id));
    }

    public void AdminRemove(User admin, long id, string? userId)
    {
        var uid = Guid.TryParse(userId, out var g) ? IdOf(g) : string.Empty;
        if (_store.MembershipOf(uid)?.HouseholdId != id)
        {
            throw new ApiException(404, "not_found", "no such member");
        }

        RemoveAndSignOut(id, uid);
        _store.Log(id, IdOf(admin.Id), "member_removed_by_admin", uid);
    }

    /// <summary>Clears someone's PIN; they're shown it was reset (pinResetByAdmin in their household/me).</summary>
    public void AdminResetPin(User admin, string? userId)
    {
        var uid = Guid.TryParse(userId, out var g) ? IdOf(g) : string.Empty;
        if (_store.Pin(uid) is null)
        {
            throw new ApiException(404, "not_found", "that account has no PIN");
        }

        _store.ClearPin(uid, byAdmin: true);
        _store.DeleteTrusts(uid);
        SignOutHousehold([uid]);
        _store.Log(_store.MembershipOf(uid)?.HouseholdId, IdOf(admin.Id), "pin_reset_by_admin", uid);
    }

    public object AdminLog(int limit)
        => _store.LogEntries(Math.Clamp(limit, 1, 500)).Select(e => new
        {
            at = e.At,
            householdId = e.HouseholdId,
            actor = NameOf(e.Actor),
            action = e.Action,
            target = e.Target is null ? null : NameOf(e.Target),
        }).ToList();
}
