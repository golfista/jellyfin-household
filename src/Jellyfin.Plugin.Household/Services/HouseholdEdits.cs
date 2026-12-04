using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Model.Users;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Household.Services;

/// <summary>
/// The picker's Edit section (0.7.0, owner Dec 1 2026):
/// - the order of the profiles: one order for the household, set by the household admin only;
/// - a profile's picture: the same rules as its household nickname (its PIN if it has one; a kid needs approval to edit a
///   less-limited profile). It is the account's real Jellyfin picture, saved the way Jellyfin's own image route saves it;
/// - a profile's age rating limit: any adult (a profile without parental limits, or a server admin) can raise or lower
///   MaxParentalRating on a profile created in the household or one that already has parental limits (owner, after cantv.us
///   flagged it: never another adult's own account); never their own, never a server admin's (unless a server admin does
///   it), never by a profile with limits, no PIN needed. Only the rating changes; the rest of the policy is left as it is.
///   Removing the limit from a non-created profile makes it an adult one, which only a server admin can limit again.
/// Nothing here is logged per person (cantv.us hard limits).
/// </summary>
public sealed partial class HouseholdService
{
    private const int MaxImageBytes = 2 * 1024 * 1024;

    private readonly MediaBrowser.Controller.Providers.IProviderManager _providers;
    private readonly MediaBrowser.Controller.IServerApplicationPaths _paths;
    private readonly MediaBrowser.Model.Globalization.ILocalizationManager _localization;
    private readonly AvatarLibrary _avatars;

    private UserPolicy? PolicyOf(User u)
    {
        try
        {
            return _users.GetUserDto(u, null).Policy;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Whether <paramref name="me"/> may change <paramref name="target"/>'s age rating (owner: "adults can change other's ratings").</summary>
    private static bool CanRate(User me, User target, bool targetCreated)
        => me.Id != target.Id
            && (IsAdmin(me) || !Limited(me))
            && (!IsAdmin(target) || IsAdmin(me))
            && (targetCreated || Limited(target));

    // ------------------------------------------------------------------ order

    public sealed class HouseholdOrderBody
    {
        public string[]? UserIds { get; set; }
    }

    /// <summary>PUT household/order {userIds}: every member of the household, in the order the picker shows them.</summary>
    public void SetOrder(User caller, string[]? userIds)
    {
        var m = _store.MembershipOf(IdOf(caller.Id)) ?? throw new ApiException(404, "not_in_household", "you aren't in a household");
        if (m.Role != "owner")
        {
            throw new ApiException(403, "owner_only", "only the household admin can change the order");
        }

        // Validated against the profiles household/me lists (disabled or missing accounts are left out there); those
        // hidden ones keep their relative order after the listed ones (Selfish found the 422 with a disabled member, 0.7.3).
        var wanted = (userIds ?? []).Select(x => Guid.TryParse(x, out var g) ? IdOf(g) : string.Empty).ToList();
        var all = _store.Members(m.HouseholdId).Select(x => x.UserId).ToList();
        var shown = all.Where(id => UserOf(id) is { } u && !Disabled(u)).ToHashSet(StringComparer.Ordinal);
        if (wanted.Count != shown.Count || wanted.Distinct(StringComparer.Ordinal).Count() != wanted.Count || !wanted.All(shown.Contains))
        {
            throw new ApiException(422, "bad_order", "send every profile household/me lists exactly once");
        }

        _store.SetOrder(m.HouseholdId, wanted.Concat(all.Where(id => !shown.Contains(id))).ToList());
    }

    // ------------------------------------------------------------------ pictures

    public sealed class HouseholdImageBody
    {
        /// <summary>The picture as base64 (JPEG, PNG or WebP, at most 2 MB). The website sends a 512 px JPEG.</summary>
        public string? Data { get; set; }

        /// <summary>Instead of Data: a preset picture, "collection/file" from GET household/avatars (0.7.9).</summary>
        public string? Preset { get; set; }

        public string? Pin { get; set; }

        public string? DeviceKey { get; set; }

        public string? ApprovalPin { get; set; }
    }

    private static (string Mime, string Ext)? Sniff(byte[] b)
    {
        if (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
        {
            return ("image/jpeg", ".jpg");
        }

        if (b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A)
        {
            return ("image/png", ".png");
        }

        if (b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P')
        {
            return ("image/webp", ".webp");
        }

        return null;
    }

    private static HouseholdProfileEdit EditOf(HouseholdImageBody b) => new() { Pin = b.Pin, DeviceKey = b.DeviceKey, ApprovalPin = b.ApprovalPin };

    /// <summary>PUT household/profiles/{userId}/image {data, pin?, deviceKey?, approvalPin?}.</summary>
    public async Task SetImage(User caller, string userId, HouseholdImageBody body, string? callerDevice)
    {
        var target = Editable(caller, userId, EditOf(body), false, callerDevice);
        byte[] bytes;
        if (!string.IsNullOrEmpty(body.Preset))
        {
            bytes = _avatars.Bytes(body.Preset) ?? throw new ApiException(404, "not_found", "no such preset picture");
        }
        else
        {
            try
            {
                bytes = Convert.FromBase64String(body.Data ?? string.Empty);
            }
            catch (FormatException)
            {
                throw new ApiException(422, "bad_image", "the picture isn't valid base64");
            }
        }

        if (bytes.Length == 0 || bytes.Length > MaxImageBytes)
        {
            throw new ApiException(422, "bad_image", "the picture must be under 2 MB");
        }

        await SaveProfileImage(target, bytes).ConfigureAwait(false);
        _log.LogInformation("[household] profile picture changed");
    }

    /// <summary>
    /// A new created profile's picture (owner, Dec 2 2026): a random one from the collections used for new profiles
    /// (AvatarLibrary), preferring pictures its household doesn't show yet. Never fails the caller: an empty pool or an
    /// error only leaves the coloured letter.
    /// </summary>
    private async Task SetDefaultImage(User target, long householdId)
    {
        try
        {
            var taken = new HashSet<string>(StringComparer.Ordinal);
            foreach (var mem in _store.Members(householdId))
            {
                if (UserOf(mem.UserId)?.ProfileImage?.Path is { } pth && File.Exists(pth))
                {
                    taken.Add(AvatarLibrary.Sha(await File.ReadAllBytesAsync(pth).ConfigureAwait(false)));
                }
            }

            var bytes = _avatars.RandomDefault(taken);
            if (bytes is not null)
            {
                await SaveProfileImage(target, bytes).ConfigureAwait(false);
            }
        }
        catch (Exception e)
        {
            _log.LogWarning("[household] couldn't set a default picture ({Type})", e.GetType().Name);
        }
    }

    /// <summary>Saves the picture the way Jellyfin's own image route does; the old file only when it is in the users folder.</summary>
    private async Task SaveProfileImage(User target, byte[] bytes)
    {
        var kind = Sniff(bytes) ?? throw new ApiException(422, "bad_image", "only JPEG, PNG or WebP");
        var dir = Path.Combine(_paths.UserConfigurationDirectoryPath, target.Username);
        var path = Path.Combine(dir, "profile" + kind.Ext);
        var old = target.ProfileImage?.Path;
        if (target.ProfileImage is not null)
        {
            await _users.ClearProfileImageAsync(target).ConfigureAwait(false);
        }

        // The old file only when it is that user's own picture under the users folder and isn't about to be overwritten.
        if (!string.IsNullOrEmpty(old) && !string.Equals(old, path, StringComparison.Ordinal) && InUsersDir(old))
        {
            TryDelete(old);
        }

        target.ProfileImage = new ImageInfo(path);
        using (var ms = new MemoryStream(bytes, false))
        {
            await _providers.SaveImage(ms, kind.Mime, path).ConfigureAwait(false);
        }

        await _users.UpdateUserAsync(target).ConfigureAwait(false);
    }

    /// <summary>DELETE household/profiles/{userId}/image {pin?, deviceKey?, approvalPin?}.</summary>
    public async Task ClearImage(User caller, string userId, HouseholdImageBody body, string? callerDevice)
    {
        var target = Editable(caller, userId, EditOf(body), false, callerDevice);
        if (target.ProfileImage is null)
        {
            return;
        }

        var old = target.ProfileImage.Path;
        if (InUsersDir(old))
        {
            TryDelete(old);
        }

        await _users.ClearProfileImageAsync(target).ConfigureAwait(false);
    }

    private bool InUsersDir(string path)
    {
        var root = Path.GetFullPath(_paths.UserConfigurationDirectoryPath) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(root, StringComparison.Ordinal);
    }

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning("[household] old profile picture not deleted ({Type})", e.GetType().Name);
        }
    }

    // ------------------------------------------------------------------ age rating

    public sealed class HouseholdRatingBody
    {
        /// <summary>The rating's score from <c>GET household/ratings</c>; null = no limit.</summary>
        public int? Score { get; set; }

        public int? SubScore { get; set; }
    }

    /// <summary>GET household/ratings: the server's age ratings, one per score, lowest first.</summary>
    public object Ratings()
    {
        var list = new List<(string Name, int Score, int? SubScore)>();
        var seen = new HashSet<(int, int?)>();
        foreach (var r in _localization.GetParentalRatings())
        {
            if (r.RatingScore is not { } s || !seen.Add((s.Score, s.SubScore)))
            {
                continue;
            }

            list.Add((r.Name, s.Score, s.SubScore));
        }

        return list.OrderBy(x => x.Score).ThenBy(x => x.SubScore ?? -1).Select(x => new { name = x.Name, score = x.Score, subScore = x.SubScore }).ToList();
    }

    /// <summary>PUT household/profiles/{userId}/rating {score, subScore}: another member's age rating limit.</summary>
    public async Task SetRating(User caller, string userId, HouseholdRatingBody body)
    {
        var callerId = IdOf(caller.Id);
        var targetId = Guid.TryParse(userId, out var g) ? IdOf(g) : string.Empty;
        var mine = _store.MembershipOf(callerId);
        var target = UserOf(targetId);
        if (mine is null || target is null || _store.MembershipOf(targetId)?.HouseholdId != mine.HouseholdId)
        {
            throw new ApiException(404, "not_in_household", "that profile isn't in your household");
        }

        if (!CanRate(caller, target, _store.MembershipOf(targetId)?.Created == true))
        {
            throw new ApiException(403, "not_allowed", "adults can change the age rating of created profiles and profiles with limits");
        }

        // A missing sub-score counts as 0 (Jellyfin stores "PG" as 10/null on accounts but lists it as 10/0).
        int? sub = null;
        if (body.Score is int score)
        {
            var match = _localization.GetParentalRatings().Select(r => r.RatingScore).FirstOrDefault(s => s is not null && s.Score == score && (s.SubScore ?? 0) == (body.SubScore ?? 0))
                ?? throw new ApiException(422, "bad_rating", "not one of the server's ratings");
            sub = match.SubScore;
        }

        var policy = PolicyOf(target) ?? throw new ApiException(500, "policy", "couldn't read that profile's settings");
        policy.MaxParentalRating = body.Score;
        policy.MaxParentalSubRating = sub;
        await _users.UpdatePolicyAsync(target.Id, policy).ConfigureAwait(false);
    }
}
