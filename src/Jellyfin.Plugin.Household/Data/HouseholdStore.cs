using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.Household.Data;

/// <summary>Every read and write of household.db. User ids are N-format Jellyfin ids.</summary>
public sealed class HouseholdStore
{
    private readonly HouseholdDb _db;

    public HouseholdStore(HouseholdDb db) => _db = db;

    private static SqliteCommand Cmd(SqliteConnection c, string sql, params (string K, object? V)[] ps)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (k, v) in ps)
        {
            cmd.Parameters.AddWithValue(k, v ?? DBNull.Value);
        }

        return cmd;
    }

    // ---------------- households and members ----------------

    public HouseholdRow? Household(long id)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "SELECT id, name, created_at, created_by FROM households WHERE id = $id", ("$id", id));
        using var r = cmd.ExecuteReader();
        return r.Read() ? new HouseholdRow(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3)) : null;
    }

    public List<HouseholdRow> Households()
    {
        var list = new List<HouseholdRow>();
        using var c = _db.Open();
        using var cmd = Cmd(c, "SELECT id, name, created_at, created_by FROM households ORDER BY name COLLATE NOCASE");
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new HouseholdRow(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3)));
        }

        return list;
    }

    /// <summary>The household this account belongs to (at most one).</summary>
    public MemberRow? MembershipOf(string userId)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "SELECT household_id, user_id, role, joined_at, nickname, created, claimed FROM members WHERE user_id = $u", ("$u", userId));
        using var r = cmd.ExecuteReader();
        return r.Read() ? new MemberRow(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4), r.GetInt64(5) != 0, r.GetInt64(6) != 0) : null;
    }

    /// <summary>Members in the household admin's order (0.7.0); unplaced ones after, household admin first, then by join date.</summary>
    public List<MemberRow> Members(long householdId)
    {
        var list = new List<MemberRow>();
        using var c = _db.Open();
        using var cmd = Cmd(c, "SELECT household_id, user_id, role, joined_at, nickname, created, claimed FROM members WHERE household_id = $h ORDER BY position IS NULL, position, role = 'owner' DESC, joined_at", ("$h", householdId));
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new MemberRow(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4), r.GetInt64(5) != 0, r.GetInt64(6) != 0));
        }

        return list;
    }

    public long CreateHousehold(string name, string createdBy, string ownerUserId)
    {
        using var c = _db.Open();
        using var tx = c.BeginTransaction();
        long id;
        using (var cmd = Cmd(c, "INSERT INTO households (name, created_at, created_by) VALUES ($n, $now, $by); SELECT last_insert_rowid();", ("$n", name), ("$now", HouseholdDb.Now()), ("$by", createdBy)))
        {
            cmd.Transaction = tx;
            id = (long)cmd.ExecuteScalar()!;
        }

        using (var cmd = Cmd(c, "INSERT INTO members (household_id, user_id, role, joined_at) VALUES ($h, $u, 'owner', $now)", ("$h", id), ("$u", ownerUserId), ("$now", HouseholdDb.Now())))
        {
            cmd.Transaction = tx;
            cmd.ExecuteNonQuery();
        }

        tx.Commit();
        return id;
    }

    public void Rename(long householdId, string name)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "UPDATE households SET name = $n WHERE id = $h", ("$n", name), ("$h", householdId));
        cmd.ExecuteNonQuery();
    }

    /// <summary>Deletes the household: members and invites go with it (cascade). Accounts themselves are untouched.</summary>
    public void DeleteHousehold(long householdId)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "DELETE FROM households WHERE id = $h", ("$h", householdId));
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Merge (0.8.0): every member of <paramref name="fromId"/> moves into <paramref name="intoId"/> as a normal member (its
    /// household admin too), after the receiving household's own order; then the emptied household is deleted with its
    /// invites and open links/codes. One transaction.
    /// </summary>
    public void Merge(long fromId, long intoId)
    {
        using var c = _db.Open();
        using var tx = c.BeginTransaction();
        void Run(string sql, params (string, object?)[] ps)
        {
            using var cmd = Cmd(c, sql, ps);
            cmd.Transaction = tx;
            cmd.ExecuteNonQuery();
        }

        // Newcomers keep their own relative order, after everyone already in the receiving household.
        Run("""
            UPDATE members SET household_id = $into, role = 'member',
              position = CASE WHEN (SELECT MAX(position) FROM members WHERE household_id = $into) IS NULL THEN NULL
                ELSE (SELECT MAX(position) FROM members WHERE household_id = $into) + 1 + COALESCE(position, 0) END
            WHERE household_id = $from
            """, ("$into", intoId), ("$from", fromId));
        Run("DELETE FROM invites WHERE household_id = $from", ("$from", fromId));
        Run("DELETE FROM invite_tokens WHERE household_id = $from", ("$from", fromId));
        Run("DELETE FROM households WHERE id = $from", ("$from", fromId));
        tx.Commit();
    }

    public void AddMember(long householdId, string userId, string role = "member", bool created = false, string? nickname = null)
    {
        using var c = _db.Open();
        // A newcomer goes last once the household admin has set an order (MAX is NULL until then).
        using var cmd = Cmd(c, "INSERT INTO members (household_id, user_id, role, joined_at, created, nickname, position) VALUES ($h, $u, $r, $now, $c, $n, (SELECT MAX(position) + 1 FROM members WHERE household_id = $h))", ("$h", householdId), ("$u", userId), ("$r", role), ("$now", HouseholdDb.Now()), ("$c", created ? 1 : 0), ("$n", nickname));
        cmd.ExecuteNonQuery();
    }

    /// <summary>The household admin's order: every member of the household, in picker order.</summary>
    public void SetOrder(long householdId, IReadOnlyList<string> userIds)
    {
        using var c = _db.Open();
        using var tx = c.BeginTransaction();
        for (var i = 0; i < userIds.Count; i++)
        {
            using var cmd = Cmd(c, "UPDATE members SET position = $p WHERE household_id = $h AND user_id = $u", ("$p", i), ("$h", householdId), ("$u", userIds[i]));
            cmd.Transaction = tx;
            cmd.ExecuteNonQuery();
        }

        tx.Commit();
    }

    /// <summary>A created profile got a username and password of its own: never deleted automatically from now on.</summary>
    public void SetClaimed(string userId)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "UPDATE members SET claimed = 1 WHERE user_id = $u AND created = 1", ("$u", userId));
        cmd.ExecuteNonQuery();
    }

    public int MemberCount(long householdId)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "SELECT COUNT(*) FROM members WHERE household_id = $h", ("$h", householdId));
        return Convert.ToInt32(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Removes a member. If the household admin leaves, <paramref name="nextOwner"/> (chosen by the service: the
    /// longest-standing member without parental limits) takes over; with none, the whole household is deleted.
    /// </summary>
    public void RemoveMember(long householdId, string userId, string? nextOwner = null)
    {
        using var c = _db.Open();
        using var tx = c.BeginTransaction();
        void Run(string sql, params (string, object?)[] ps)
        {
            using var cmd = Cmd(c, sql, ps);
            cmd.Transaction = tx;
            cmd.ExecuteNonQuery();
        }

        Run("DELETE FROM members WHERE household_id = $h AND user_id = $u", ("$h", householdId), ("$u", userId));
        Run("DELETE FROM invites WHERE household_id = $h AND (to_user = $u OR from_user = $u)", ("$h", householdId), ("$u", userId));
        Run("UPDATE members SET role = 'owner' WHERE household_id = $h AND user_id = $n AND NOT EXISTS (SELECT 1 FROM members WHERE household_id = $h AND role = 'owner')", ("$h", householdId), ("$n", nextOwner));
        // No household admin left (none eligible): the household ends; accounts are only unlinked.
        Run("DELETE FROM households WHERE id = $h AND NOT EXISTS (SELECT 1 FROM members WHERE household_id = $h AND role = 'owner')", ("$h", householdId));
        tx.Commit();
    }

    public void SetNickname(string userId, string? nickname)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "UPDATE members SET nickname = $n WHERE user_id = $u", ("$n", nickname), ("$u", userId));
        cmd.ExecuteNonQuery();
    }

    // ---------------- invite links and join codes ----------------

    public void AddToken(long householdId, string fromUser, string kind, string tokenHash, DateTime expires)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "INSERT INTO invite_tokens (household_id, from_user, kind, token_hash, created_at, expires_at) VALUES ($h, $f, $k, $t, $now, $exp)",
            ("$h", householdId), ("$f", fromUser), ("$k", kind), ("$t", tokenHash), ("$now", HouseholdDb.Now()), ("$exp", HouseholdDb.Iso(expires)));
        cmd.ExecuteNonQuery();
    }

    /// <summary>Uses up a live link or code (single use): returns its household, or null.</summary>
    public long? TakeToken(string kind, string tokenHash)
    {
        using var c = _db.Open();
        using (var prune = Cmd(c, "DELETE FROM invite_tokens WHERE expires_at < $now", ("$now", HouseholdDb.Now())))
        {
            prune.ExecuteNonQuery();
        }

        using var cmd = Cmd(c, "DELETE FROM invite_tokens WHERE kind = $k AND token_hash = $t RETURNING household_id", ("$k", kind), ("$t", tokenHash));
        var v = cmd.ExecuteScalar();
        return v is long id ? id : null;
    }

    public int TokensOf(long householdId)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "SELECT COUNT(*) FROM invite_tokens WHERE household_id = $h AND expires_at >= $now", ("$h", householdId), ("$now", HouseholdDb.Now()));
        return (int)(long)cmd.ExecuteScalar()!;
    }

    // ---------------- invites ----------------

    public long Invite(long householdId, string fromUser, string toUser, int days)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "INSERT INTO invites (household_id, from_user, to_user, created_at, expires_at) VALUES ($h, $f, $t, $now, $exp); SELECT last_insert_rowid();",
            ("$h", householdId), ("$f", fromUser), ("$t", toUser), ("$now", HouseholdDb.Now()), ("$exp", HouseholdDb.Iso(DateTime.UtcNow.AddDays(days))));
        return (long)cmd.ExecuteScalar()!;
    }

    public List<InviteRow> InvitesTo(string userId) => Invites("to_user = $u", ("$u", userId));

    public List<InviteRow> InvitesFrom(long householdId) => Invites("household_id = $h", ("$h", householdId));

    public InviteRow? InviteById(long id) => Invites("id = $id", ("$id", id)).FirstOrDefault();

    private List<InviteRow> Invites(string where, params (string, object?)[] ps)
    {
        PruneInvites();
        var list = new List<InviteRow>();
        using var c = _db.Open();
        using var cmd = Cmd(c, "SELECT id, household_id, from_user, to_user, created_at, expires_at FROM invites WHERE " + where + " ORDER BY created_at", ps);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new InviteRow(r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5)));
        }

        return list;
    }

    public void DeleteInvite(long id)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "DELETE FROM invites WHERE id = $id", ("$id", id));
        cmd.ExecuteNonQuery();
    }

    private void PruneInvites()
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "DELETE FROM invites WHERE expires_at < $now", ("$now", HouseholdDb.Now()));
        cmd.ExecuteNonQuery();
    }

    // ---------------- PINs ----------------

    public PinRow? Pin(string userId)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "SELECT user_id, hash, salt, updated_at, fails, locked_until, reset_by_admin FROM pins WHERE user_id = $u", ("$u", userId));
        using var r = cmd.ExecuteReader();
        return r.Read() ? new PinRow(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.IsDBNull(5) ? null : r.GetString(5), r.GetInt64(6) != 0) : null;
    }

    public void SetPin(string userId, string hash, string salt)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, """
            INSERT INTO pins (user_id, hash, salt, updated_at, fails, locked_until, reset_by_admin) VALUES ($u, $h, $s, $now, 0, NULL, 0)
            ON CONFLICT(user_id) DO UPDATE SET hash = $h, salt = $s, updated_at = $now, fails = 0, locked_until = NULL, reset_by_admin = 0
            """, ("$u", userId), ("$h", hash), ("$s", salt), ("$now", HouseholdDb.Now()));
        cmd.ExecuteNonQuery();
    }

    /// <summary>Clears a PIN. <paramref name="byAdmin"/> leaves a marker so the member is shown it was reset.</summary>
    public void ClearPin(string userId, bool byAdmin)
    {
        using var c = _db.Open();
        using var cmd = byAdmin
            ? Cmd(c, "UPDATE pins SET hash = '', salt = '', fails = 0, locked_until = NULL, reset_by_admin = 1, updated_at = $now WHERE user_id = $u", ("$u", userId), ("$now", HouseholdDb.Now()))
            : Cmd(c, "DELETE FROM pins WHERE user_id = $u", ("$u", userId));
        cmd.ExecuteNonQuery();
    }

    public void AckPinReset(string userId)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "DELETE FROM pins WHERE user_id = $u AND hash = '' AND reset_by_admin = 1", ("$u", userId));
        cmd.ExecuteNonQuery();
    }

    public void PinFailed(string userId, int tries, int lockMinutes)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, """
            UPDATE pins SET fails = fails + 1,
                            locked_until = CASE WHEN fails + 1 >= $max THEN $until ELSE locked_until END
            WHERE user_id = $u
            """, ("$u", userId), ("$max", tries), ("$until", HouseholdDb.Iso(DateTime.UtcNow.AddMinutes(lockMinutes))));
        cmd.ExecuteNonQuery();
    }

    /// <summary>A lock that has run out starts over with a full set of tries.</summary>
    public void ResetLapsedLock(string userId)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "UPDATE pins SET fails = 0, locked_until = NULL WHERE user_id = $u AND locked_until IS NOT NULL AND locked_until <= $now", ("$u", userId), ("$now", HouseholdDb.Now()));
        cmd.ExecuteNonQuery();
    }

    public int InvitesSentSince(string fromUser, DateTime since)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "SELECT COUNT(*) FROM invites WHERE from_user = $u AND created_at >= $s", ("$u", fromUser), ("$s", HouseholdDb.Iso(since)));
        return (int)(long)cmd.ExecuteScalar()!;
    }

    public void PinOk(string userId)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "UPDATE pins SET fails = 0, locked_until = NULL WHERE user_id = $u", ("$u", userId));
        cmd.ExecuteNonQuery();
    }

    // ---------------- "skip PIN on this device" ----------------

    public sealed record TrustRow(long Id, string UserId, string Label, string CreatedAt, string LastUsed);

    public long AddTrust(string userId, string keyHash, string label)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "INSERT INTO pin_trust (user_id, key_hash, label, created_at, last_used) VALUES ($u, $h, $l, $now, $now); SELECT last_insert_rowid();",
            ("$u", userId), ("$h", keyHash), ("$l", label), ("$now", HouseholdDb.Now()));
        return (long)cmd.ExecuteScalar()!;
    }

    /// <summary>True when <paramref name="keyHash"/> is a live device key for <paramref name="userId"/>; marks it used. Prunes keys unused for 90 days.</summary>
    public bool UseTrust(string userId, string keyHash)
    {
        using var c = _db.Open();
        using (var prune = Cmd(c, "DELETE FROM pin_trust WHERE last_used < $cut", ("$cut", HouseholdDb.Iso(DateTime.UtcNow.AddDays(-90)))))
        {
            prune.ExecuteNonQuery();
        }

        using var cmd = Cmd(c, "UPDATE pin_trust SET last_used = $now WHERE user_id = $u AND key_hash = $h", ("$u", userId), ("$h", keyHash), ("$now", HouseholdDb.Now()));
        return cmd.ExecuteNonQuery() == 1;
    }

    public List<TrustRow> Trusts(string userId)
    {
        var list = new List<TrustRow>();
        using var c = _db.Open();
        using var cmd = Cmd(c, "SELECT id, user_id, label, created_at, last_used FROM pin_trust WHERE user_id = $u ORDER BY last_used DESC", ("$u", userId));
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new TrustRow(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)));
        }

        return list;
    }

    public bool DeleteTrust(string userId, long id)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "DELETE FROM pin_trust WHERE user_id = $u AND id = $id", ("$u", userId), ("$id", id));
        return cmd.ExecuteNonQuery() == 1;
    }

    public void DeleteTrusts(string userId)
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "DELETE FROM pin_trust WHERE user_id = $u", ("$u", userId));
        cmd.ExecuteNonQuery();
    }

    // ---------------- log and counts ----------------

    /// <summary>Household-level events only (never switches or wrong PINs per person). Pruned after a year.</summary>
    public void Log(long? householdId, string actor, string action, string? target = null)
    {
        using var c = _db.Open();
        using (var cmd = Cmd(c, "INSERT INTO log (at, household_id, actor, action, target) VALUES ($now, $h, $a, $act, $t)", ("$now", HouseholdDb.Now()), ("$h", householdId), ("$a", actor), ("$act", action), ("$t", target)))
        {
            cmd.ExecuteNonQuery();
        }

        using var prune = Cmd(c, "DELETE FROM log WHERE at < $cut", ("$cut", HouseholdDb.Iso(DateTime.UtcNow.AddYears(-1))));
        prune.ExecuteNonQuery();
    }

    public List<(string At, long? HouseholdId, string Actor, string Action, string? Target)> LogEntries(int limit)
    {
        var list = new List<(string, long?, string, string, string?)>();
        using var c = _db.Open();
        using var cmd = Cmd(c, "SELECT at, household_id, actor, action, target FROM log ORDER BY id DESC LIMIT $l", ("$l", limit));
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add((r.GetString(0), r.IsDBNull(1) ? null : r.GetInt64(1), r.GetString(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4)));
        }

        return list;
    }

    public void CountSwitch()
    {
        using var c = _db.Open();
        using var cmd = Cmd(c, "INSERT INTO switch_counts (day, n) VALUES ($d, 1) ON CONFLICT(day) DO UPDATE SET n = n + 1", ("$d", DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        cmd.ExecuteNonQuery();
    }

    /// <summary>A Jellyfin account was deleted: membership (handing over the household admin role), invites, PIN and log entries about them go.</summary>
    public void DeleteUser(string userId, string? nextOwner)
    {
        if (MembershipOf(userId) is { } m)
        {
            RemoveMember(m.HouseholdId, userId, nextOwner);
        }

        using var c = _db.Open();
        foreach (var sql in new[]
        {
            "DELETE FROM invites WHERE to_user = $u OR from_user = $u",
            "DELETE FROM invite_tokens WHERE from_user = $u",
            "DELETE FROM pins WHERE user_id = $u",
            "DELETE FROM pin_trust WHERE user_id = $u",
            "DELETE FROM log WHERE actor = $u OR target = $u",
            "UPDATE households SET created_by = '' WHERE created_by = $u",
        })
        {
            using var cmd = Cmd(c, sql, ("$u", userId));
            cmd.ExecuteNonQuery();
        }
    }
}
