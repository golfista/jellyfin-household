using System.Collections.Concurrent;
using System.Security.Cryptography;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.Household.Data;

namespace Jellyfin.Plugin.Household.Services;

/// <summary>
/// Merging households (0.8.0, owner Dec 2 2026):
/// - a server admin merges any two (dashboard), or two household admins agree: household A's admin shows a one-time merge
///   code (24 h, single use, in memory only), household B's admin enters it, sees A's name and profile count, and accepts;
/// - the receiving household (B) survives with its name and household admin; A's members (A's admin included, as a normal
///   member) move in, PINs, device keys and own sign-ins unchanged; created profiles follow B's admin's plan from the next
///   plan pass (HouseholdPlans, every 5 min);
/// - refused when A + B would be over MaxProfiles; A is deleted with its invites and open links/codes;
/// - B's log gets one household-level entry ("households_merged"), nothing per person.
/// </summary>
public sealed partial class HouseholdService
{
    private readonly ConcurrentDictionary<string, (long HouseholdId, string By, DateTime Expires)> _mergeCodes = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, List<DateTime>> _mergeTries = new(StringComparer.Ordinal);

    public sealed class HouseholdMergeBody
    {
        public string? Code { get; set; }

        public long? IntoId { get; set; }
    }

    private static void AssertMergeOn()
    {
        if (!Cfg.MergeEnabled)
        {
            throw new ApiException(403, "merge_off", "merging households isn't turned on");
        }
    }

    private MemberRow OwnerMembership(User me)
    {
        AssertMergeOn();
        var m = _store.MembershipOf(IdOf(me.Id)) ?? throw new ApiException(404, "not_in_household", "you aren't in a household");
        if (m.Role != "owner")
        {
            throw new ApiException(403, "owner_only", "only the household admin can merge households");
        }

        return m;
    }

    /// <summary>POST household/merge/code: household A's admin gets a one-time code that moves A into another household.</summary>
    public object MergeCode(User me)
    {
        var m = OwnerMembership(me);
        foreach (var k in _mergeCodes.Where(x => x.Value.Expires < DateTime.UtcNow || x.Value.HouseholdId == m.HouseholdId).Select(x => x.Key).ToList())
        {
            _mergeCodes.TryRemove(k, out _);   // one live code per household
        }

        var code = new string(RandomNumberGenerator.GetItems<char>(CodeAlphabet, 6));
        var expires = DateTime.UtcNow.AddHours(24);
        _mergeCodes[KeyHash(code)] = (m.HouseholdId, IdOf(me.Id), expires);
        return new { code, expiresAt = HouseholdDb.Iso(expires) };
    }

    /// <summary>The household behind a live merge code (not used up). 10 tries an hour per account.</summary>
    private long MergeSource(User me, string? code, long intoId)
    {
        var tries = _mergeTries.GetOrAdd(IdOf(me.Id), _ => []);
        lock (tries)
        {
            tries.RemoveAll(t => DateTime.UtcNow - t > TimeSpan.FromHours(1));
            if (tries.Count >= 10)
            {
                throw new ApiException(429, "rate_limited", "too many tries, wait a while");
            }

            tries.Add(DateTime.UtcNow);
        }

        var n = (code ?? string.Empty).Trim().ToUpperInvariant().Replace("-", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal);
        // The code dies with its household, after 24 h, and when whoever made it is no longer that household's admin.
        if (n.Length != 6 || !_mergeCodes.TryGetValue(KeyHash(n), out var v) || v.Expires < DateTime.UtcNow || _store.Household(v.HouseholdId) is null
            || _store.MembershipOf(v.By) is not { Role: "owner" } bm || bm.HouseholdId != v.HouseholdId)
        {
            throw new ApiException(404, "invalid_code", "that merge code isn't valid any more");
        }

        if (v.HouseholdId == intoId)
        {
            throw new ApiException(409, "same_household", "that code is for this household");
        }

        return v.HouseholdId;
    }

    /// <summary>POST household/merge/preview {code}: what accepting would bring in (receiving household admin only).</summary>
    public object MergePreview(User me, string? code)
    {
        var m = OwnerMembership(me);
        var from = MergeSource(me, code, m.HouseholdId);
        var h = _store.Household(from)!;
        var count = _store.MemberCount(from);
        var total = count + _store.MemberCount(m.HouseholdId);
        return new { household = new { id = h.Id, name = h.Name }, profiles = count, total, maxProfiles = MaxProfiles, fits = total <= MaxProfiles };
    }

    /// <summary>POST household/merge {code}: brings the code's household into the caller's (the caller's survives).</summary>
    public object MergeAccept(User me, string? code)
    {
        var m = OwnerMembership(me);
        var from = MergeSource(me, code, m.HouseholdId);
        DoMerge(from, m.HouseholdId, IdOf(me.Id));
        foreach (var k in _mergeCodes.Where(x => x.Value.HouseholdId == from).Select(x => x.Key).ToList())
        {
            _mergeCodes.TryRemove(k, out _);
        }

        lock (_mergeTries.GetOrAdd(IdOf(me.Id), _ => []))
        {
            _mergeTries[IdOf(me.Id)].Clear();
        }

        var h = _store.Household(m.HouseholdId)!;
        return new { household = new { id = h.Id, name = h.Name } };
    }

    /// <summary>POST household/admin/households/{id}/merge {intoId}: a server admin moves household id into intoId.</summary>
    public void AdminMerge(User admin, long id, long? intoId)
    {
        AssertMergeOn();
        if (intoId is not long into || into == id || _store.Household(id) is null || _store.Household(into) is null)
        {
            throw new ApiException(400, "validation", "pick two different households");
        }

        DoMerge(id, into, IdOf(admin.Id));
    }

    private void DoMerge(long from, long into, string actor)
    {
        // Both households locked, always in the same order (no deadlock with a merge the other way).
        var (first, second) = from < into ? (from, into) : (into, from);
        lock (HouseholdLock(first))
        {
            lock (HouseholdLock(second))
            {
                if (_store.Household(from) is null || _store.Household(into) is null)
                {
                    throw new ApiException(404, "not_found", "that household is gone");
                }

                var total = _store.MemberCount(from) + _store.MemberCount(into);
                if (total > MaxProfiles)
                {
                    throw new ApiException(409, "household_full", "together they'd have " + total + " profiles; the limit is " + MaxProfiles, new { total, maxProfiles = MaxProfiles, over = total - MaxProfiles });
                }

                _store.Merge(from, into);
            }
        }

        _store.Log(into, actor, "households_merged");
    }
}
