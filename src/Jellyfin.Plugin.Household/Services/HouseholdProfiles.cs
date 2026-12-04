using System.Collections.Concurrent;
using System.Security.Cryptography;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.Household.Data;
using MediaBrowser.Model.Users;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Household.Services;

/// <summary>
/// Profiles made inside a household (owner, Dec 1 2026; plan "Created profiles"):
/// - any member creates one: a real Jellyfin account with no sign-in of its own (hidden, a random password nobody ever sees,
///   no lockout), reached only through the picker; it gets the creator's libraries and parental limits (a kid can only make
///   a profile as limited as itself) and the household admin's plan (playback, downloads, bitrate; screens counted together);
/// - later anyone allowed to edit it can give it a username and password ("claim"), turning it into a normal account;
/// - an unclaimed one is deleted with its history when it leaves the household (removed, household deleted, admin gone);
/// - at most <c>MaxProfiles</c> profiles per household (linked accounts + created ones; admin setting).
/// </summary>
public sealed partial class HouseholdService
{
    private readonly ConcurrentDictionary<long, object> _householdLocks = new();
    private readonly ConcurrentDictionary<string, List<DateTime>> _claimTries = new(StringComparer.Ordinal);

    private static int MaxProfiles => Math.Clamp(Cfg.MaxProfiles, 1, 50);

    private object HouseholdLock(long id) => _householdLocks.GetOrAdd(id, _ => new object());

    /// <summary>Throws when the household already has <see cref="MaxProfiles"/> profiles.</summary>
    private void AssertRoom(long householdId)
    {
        if (_store.MemberCount(householdId) >= MaxProfiles)
        {
            throw new ApiException(409, "household_full", "this household already has " + MaxProfiles + " profiles", new { maxProfiles = MaxProfiles });
        }
    }

    private bool HasRoom(long householdId) => _store.MemberCount(householdId) < MaxProfiles;

    // ------------------------------------------------------------------ create

    /// <summary>POST household/profiles {name}: a new profile with no sign-in of its own, in the caller's household.</summary>
    public object CreateProfile(User caller, string? name)
    {
        var callerId = IdOf(caller.Id);
        var m = _store.MembershipOf(callerId) ?? throw new ApiException(404, "not_in_household", "create a household first");
        var shown = Clean(name, 40, string.Empty);
        if (shown.Length == 0)
        {
            throw new ApiException(400, "validation", "a name is required");
        }

        var owner = _store.Members(m.HouseholdId).FirstOrDefault(x => x.Role == "owner") is { } o ? UserOf(o.UserId) : null;
        if (owner is null)
        {
            throw new ApiException(409, "no_household_admin", "this household has no household admin");
        }

        User user;
        lock (HouseholdLock(m.HouseholdId))
        {
            AssertRoom(m.HouseholdId);
            user = _users.CreateUserAsync(FreeUsername(shown)).GetAwaiter().GetResult();
            try
            {
                // Never leave a usable blank password: a random one nobody sees, set before anything else.
                _users.ChangePassword(user.Id, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))).GetAwaiter().GetResult();
                _users.UpdatePolicyAsync(user.Id, NewProfilePolicy(user, caller, owner)).GetAwaiter().GetResult();
                _store.AddMember(m.HouseholdId, IdOf(user.Id), created: true, nickname: shown);
            }
            catch
            {
                try
                {
                    _users.DeleteUserAsync(user.Id).GetAwaiter().GetResult();   // undo the half-made account
                }
                catch (Exception e)
                {
                    _log.LogError("[household] couldn't undo a half-made profile ({Type})", e.GetType().Name);
                }

                throw;
            }
        }

        _store.Log(m.HouseholdId, callerId, "profile_created", IdOf(user.Id));
        // A default picture: random from the collections used for new profiles, not one the household already shows (owner, Dec 2 2026).
        SetDefaultImage(user, m.HouseholdId).GetAwaiter().GetResult();
        return new { userId = IdOf(user.Id), name = shown };
    }

    /// <summary>A Jellyfin username from the profile's name: allowed characters only, "_NN" added when taken.</summary>
    private string FreeUsername(string shown)
    {
        var b = new string(shown.Where(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-').Take(30).ToArray());
        if (b.Length < 2)
        {
            b = "profile";
        }

        if (_users.GetUserByName(b) is null)
        {
            return b;
        }

        for (var i = 0; i < 40; i++)
        {
            var n = b + "_" + RandomNumberGenerator.GetInt32(i < 20 ? 10 : 1000, i < 20 ? 100 : 10000).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (_users.GetUserByName(n) is null)
            {
                return n;
            }
        }

        throw new ApiException(409, "name_unavailable", "pick another name");
    }

    /// <summary>
    /// The new profile's policy, built from its own defaults with an allow-list: never a copy of anyone's whole policy (that
    /// would carry admin rights, content deletion, remote control…). Libraries and parental limits from the creator, the plan
    /// from the household admin.
    /// </summary>
    private UserPolicy NewProfilePolicy(User user, User creator, User owner)
    {
        var p = _users.GetUserDto(user, null).Policy;
        var acc = _users.GetUserDto(creator, null).Policy;
        p.IsAdministrator = false;
        p.IsHidden = true;
        p.IsDisabled = false;
        p.EnableContentDeletion = false;
        p.EnableContentDeletionFromFolders = [];
        p.EnableRemoteControlOfOtherUsers = false;
        p.EnableSharedDeviceControl = false;
        p.EnableCollectionManagement = false;
        p.EnableSubtitleManagement = false;
        p.EnableLyricManagement = false;
        p.EnableLiveTvManagement = false;
        p.EnableAllFolders = acc.EnableAllFolders;
        p.EnabledFolders = acc.EnabledFolders;
        p.MaxParentalRating = acc.MaxParentalRating;
        p.MaxParentalSubRating = acc.MaxParentalSubRating;
        p.BlockedTags = acc.BlockedTags;
        p.AllowedTags = acc.AllowedTags;
        p.BlockUnratedItems = acc.BlockUnratedItems;
        p.AccessSchedules = acc.AccessSchedules;
        p.LoginAttemptsBeforeLockout = -1;  // 12.4: -1 = never lock (0 = the default 3). Nobody can sign in by password, so guesses must not disable it
        p.MaxActiveSessions = 0;            // screens are counted for the whole plan group (HouseholdPlans)
        CopyPlan(_users.GetUserDto(owner, null).Policy, p, Disabled(owner));
        return p;
    }

    /// <summary>The plan fields of the household admin's account (what the cantv bridge sets), onto a created profile.</summary>
    private static bool CopyPlan(UserPolicy from, UserPolicy to, bool fromDisabled)
    {
        var playback = from.EnableMediaPlayback && !fromDisabled;
        var changed = to.EnableMediaPlayback != playback
            || to.EnableAudioPlaybackTranscoding != from.EnableAudioPlaybackTranscoding
            || to.EnableVideoPlaybackTranscoding != from.EnableVideoPlaybackTranscoding
            || to.EnablePlaybackRemuxing != from.EnablePlaybackRemuxing
            || to.ForceRemoteSourceTranscoding != from.ForceRemoteSourceTranscoding
            || to.EnableContentDownloading != (from.EnableContentDownloading && playback)
            || to.EnableRemoteAccess != from.EnableRemoteAccess
            || to.RemoteClientBitrateLimit != from.RemoteClientBitrateLimit;
        to.EnableMediaPlayback = playback;
        to.EnableAudioPlaybackTranscoding = from.EnableAudioPlaybackTranscoding;
        to.EnableVideoPlaybackTranscoding = from.EnableVideoPlaybackTranscoding;
        to.EnablePlaybackRemuxing = from.EnablePlaybackRemuxing;
        to.ForceRemoteSourceTranscoding = from.ForceRemoteSourceTranscoding;
        to.EnableContentDownloading = from.EnableContentDownloading && playback;
        to.EnableRemoteAccess = from.EnableRemoteAccess;
        to.RemoteClientBitrateLimit = from.RemoteClientBitrateLimit;
        return changed;
    }

    /// <summary>Re-applies the household admin's plan to every created profile of the household (cheap; run every few minutes).</summary>
    public void MirrorPlan(long householdId)
    {
        var members = _store.Members(householdId);
        var owner = members.FirstOrDefault(x => x.Role == "owner") is { } o ? UserOf(o.UserId) : null;
        if (owner is null)
        {
            return;
        }

        var plan = _users.GetUserDto(owner, null).Policy;
        foreach (var mem in members.Where(x => x.Created && x.Role != "owner"))
        {
            var u = UserOf(mem.UserId);
            if (u is null)
            {
                continue;
            }

            var p = _users.GetUserDto(u, null).Policy;
            if (CopyPlan(plan, p, Disabled(owner)))
            {
                _users.UpdatePolicyAsync(u.Id, p).GetAwaiter().GetResult();
            }
        }
    }

    public void MirrorAll()
    {
        foreach (var h in _store.Households())
        {
            try
            {
                MirrorPlan(h.Id);
            }
            catch (Exception e)
            {
                _log.LogWarning("[household] plan mirror failed for a household ({Type})", e.GetType().Name);
            }
        }
    }

    /// <summary>
    /// The accounts that share a plan with <paramref name="userId"/> (the household admin + the household's created
    /// profiles), and that plan's screen limit (0 = none). Null when the account isn't in such a group.
    /// </summary>
    public (HashSet<Guid> Group, int Limit)? PlanGroupOf(Guid userId)
    {
        var m = _store.MembershipOf(IdOf(userId));
        if (m is null)
        {
            return null;
        }

        var members = _store.Members(m.HouseholdId);
        var me = members.FirstOrDefault(x => x.UserId == m.UserId);
        if (me is null || (me.Role != "owner" && !me.Created))
        {
            return null;   // a linked account with its own plan
        }

        var owner = members.FirstOrDefault(x => x.Role == "owner") is { } o ? UserOf(o.UserId) : null;
        if (owner is null)
        {
            return null;
        }

        var group = members.Where(x => x.Role == "owner" || x.Created).Select(x => Guid.TryParse(x.UserId, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToHashSet();
        return group.Count < 2 ? null : (group, _users.GetUserDto(owner, null).Policy.MaxActiveSessions);
    }

    // ------------------------------------------------------------------ claim

    public sealed class HouseholdClaimBody
    {
        public string? Username { get; set; }

        public string? Password { get; set; }

        public string? Pin { get; set; }

        public string? DeviceKey { get; set; }

        public string? ApprovalPin { get; set; }
    }

    /// <summary>
    /// POST household/profiles/{userId}/claim {username, password}: a created profile gets a sign-in of its own. Same rules as
    /// editing it (its PIN, the household admin for a kid). 10 tries an hour per caller, since a taken name says it exists.
    /// </summary>
    public async Task ClaimProfile(User caller, string userId, HouseholdClaimBody b, string? callerDevice)
    {
        var tries = _claimTries.GetOrAdd(IdOf(caller.Id), _ => []);
        lock (tries)
        {
            tries.RemoveAll(t => DateTime.UtcNow - t > TimeSpan.FromHours(1));
            if (tries.Count >= 10)
            {
                throw new ApiException(429, "rate_limited", "too many tries, wait a while");
            }

            tries.Add(DateTime.UtcNow);
        }

        var target = Editable(caller, userId, new HouseholdProfileEdit { Pin = b.Pin, DeviceKey = b.DeviceKey, ApprovalPin = b.ApprovalPin }, callerDevice: callerDevice);
        var id = IdOf(target.Id);
        if (_store.MembershipOf(id) is not { Unclaimed: true })
        {
            throw new ApiException(409, "has_sign_in", "this profile already has its own sign-in");
        }

        var username = (b.Username ?? string.Empty).Trim();
        if (username.Length is < 2 or > 64 || !username.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '@' or '\'' or '-'))
        {
            throw new ApiException(422, "bad_username", "2-64 letters, digits or _ . @ ' -");
        }

        if (b.Password is not { Length: >= 8 and <= 128 })
        {
            throw new ApiException(422, "weak_password", "the password needs at least 8 characters");
        }

        if (!string.Equals(username, target.Username, StringComparison.OrdinalIgnoreCase) && _users.GetUserByName(username) is not null)
        {
            throw new ApiException(409, "username_taken", "that username is taken");
        }

        if (!string.Equals(username, target.Username, StringComparison.Ordinal))
        {
            await _users.RenameUser(target.Id, target.Username, username).ConfigureAwait(false);
        }

        await _users.ChangePassword(target.Id, b.Password).ConfigureAwait(false);   // lockout stays -1, like the server's other accounts
        _store.SetClaimed(id);
        _store.SetNickname(id, null);   // the picker shows the account name from now on
        _store.Log(_store.MembershipOf(id)?.HouseholdId, IdOf(caller.Id), "profile_claimed", id);
    }

    // ------------------------------------------------------------------ delete

    /// <summary>DELETE household/profiles/{userId}: deletes an unclaimed created profile and its history (after a confirm in the UI).</summary>
    public void DeleteProfile(User caller, string userId, HouseholdProfileEdit e, string? callerDevice)
    {
        var target = Editable(caller, userId, e, callerDevice: callerDevice);
        var id = IdOf(target.Id);
        if (id == IdOf(caller.Id))
        {
            throw new ApiException(409, "is_you", "switch to another profile first");
        }

        var m = _store.MembershipOf(id);
        if (m is not { Unclaimed: true })
        {
            throw new ApiException(409, "has_sign_in", "only profiles without their own sign-in can be deleted here");
        }

        // 0.9.0: no approvals any more. A profile with parental limits can't delete profiles (a deleted profile's history is gone).
        if (Limited(caller) && !(_store.MembershipOf(IdOf(caller.Id))?.Role == "owner"))
        {
            throw new ApiException(403, "limited_profile", "a profile with age limits can't delete profiles");
        }

        RemoveAndSignOut(m.HouseholdId, id);
        _store.Log(m.HouseholdId, IdOf(caller.Id), "profile_deleted");
    }

    /// <summary>
    /// Deletes the Jellyfin accounts of unclaimed created profiles that are no longer in a household. Checked again just before
    /// each delete: not in any household now, hidden, not an admin, and never signed in outside Household (no non-"hh." device,
    /// which would mean someone gave it a password from the dashboard). Anything else is only unlinked.
    /// </summary>
    private void DeleteOrphans(IEnumerable<MemberRow> before)
    {
        foreach (var row in before.Where(r => r.Unclaimed))
        {
            if (_store.MembershipOf(row.UserId) is not null || UserOf(row.UserId) is not { } u)
            {
                continue;
            }

            var devices = _devices.GetDevices(new Jellyfin.Data.Queries.DeviceQuery { UserId = u.Id }).Items;
            if (IsAdmin(u) || !u.HasPermission(PermissionKind.IsHidden) || devices.Any(d => !d.DeviceId.StartsWith("hh.", StringComparison.Ordinal)))
            {
                _log.LogWarning("[household] a created profile was kept, not deleted: it has been used outside Household");
                continue;
            }

            try
            {
                foreach (var d in devices.ToList())
                {
                    _sessions.Logout(d).GetAwaiter().GetResult();
                }

                _users.DeleteUserAsync(u.Id).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _log.LogError("[household] deleting a created profile failed ({Type})", ex.GetType().Name);
            }
        }
    }

    /// <summary>A created profile that already has its own sign-in leaves the household: it loses the shared plan (browse only, like the cantv base).</summary>
    private void EndSharedPlan(IEnumerable<MemberRow> before)
    {
        foreach (var row in before.Where(r => r.Created && r.Claimed))
        {
            if (_store.MembershipOf(row.UserId) is not null || UserOf(row.UserId) is not { } u)
            {
                continue;
            }

            var p = _users.GetUserDto(u, null).Policy;
            p.EnableMediaPlayback = false;
            p.EnableContentDownloading = false;
            _users.UpdatePolicyAsync(u.Id, p).GetAwaiter().GetResult();
        }
    }

    /// <summary>After any removal: delete orphaned unclaimed profiles, end the shared plan for claimed ones that left.</summary>
    private void AfterRemoval(List<MemberRow> before)
    {
        DeleteOrphans(before);
        EndSharedPlan(before);
    }

    /// <summary>The Jellyfin account <paramref name="userId"/> was deleted (dashboard): tidy up, including profiles it leaves orphaned.</summary>
    public void OnUserDeleted(string userId)
    {
        var m = _store.MembershipOf(userId);
        var before = m is null ? [] : _store.Members(m.HouseholdId);
        _store.DeleteUser(userId, m is null ? null : NextOwner(m.HouseholdId, userId));
        if (m is not null)
        {
            AfterRemoval(before.Where(r => r.UserId != userId).ToList());
        }
    }
}
