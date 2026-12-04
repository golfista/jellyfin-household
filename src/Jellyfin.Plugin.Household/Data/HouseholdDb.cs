using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Household.Data;

public sealed record HouseholdRow(long Id, string Name, string CreatedAt, string CreatedBy);

public sealed record MemberRow(long HouseholdId, string UserId, string Role, string JoinedAt, string? Nickname = null, bool Created = false, bool Claimed = false)
{
    /// <summary>Made by Household and still without a username/password of its own: deleted (with its history) when removed.</summary>
    public bool Unclaimed => Created && !Claimed;
}

public sealed record InviteRow(long Id, long HouseholdId, string FromUser, string ToUser, string CreatedAt, string ExpiresAt);

public sealed record PinRow(string UserId, string Hash, string Salt, string UpdatedAt, int Fails, string? LockedUntil, bool ResetByAdmin);

/// <summary>
/// household.db. Privacy (cantv.us, Dec 1 2026): households, members, invites (gone on accept/decline or after 7 days), PIN
/// hashes with a wrong-try counter, a household-level event log pruned after a year (never switches or wrong PINs per
/// person) and daily switch counts. No passwords, no clear PINs. UserCleanup removes a deleted account everywhere.
/// </summary>
public sealed class HouseholdDb
{
    private static readonly string[] Migrations =
    [
        """
        CREATE TABLE households (
          id         INTEGER PRIMARY KEY AUTOINCREMENT,
          name       TEXT NOT NULL,
          created_at TEXT NOT NULL,
          created_by TEXT NOT NULL
        );
        CREATE TABLE members (
          household_id INTEGER NOT NULL REFERENCES households(id) ON DELETE CASCADE,
          user_id      TEXT NOT NULL UNIQUE,
          role         TEXT NOT NULL,
          joined_at    TEXT NOT NULL,
          PRIMARY KEY (household_id, user_id)
        );
        CREATE TABLE invites (
          id           INTEGER PRIMARY KEY AUTOINCREMENT,
          household_id INTEGER NOT NULL REFERENCES households(id) ON DELETE CASCADE,
          from_user    TEXT NOT NULL,
          to_user      TEXT NOT NULL,
          created_at   TEXT NOT NULL,
          expires_at   TEXT NOT NULL
        );
        CREATE INDEX ix_invites_to ON invites(to_user);
        CREATE TABLE pins (
          user_id        TEXT PRIMARY KEY,
          hash           TEXT NOT NULL,
          salt           TEXT NOT NULL,
          updated_at     TEXT NOT NULL,
          fails          INTEGER NOT NULL DEFAULT 0,
          locked_until   TEXT,
          reset_by_admin INTEGER NOT NULL DEFAULT 0
        );
        CREATE TABLE log (
          id           INTEGER PRIMARY KEY AUTOINCREMENT,
          at           TEXT NOT NULL,
          household_id INTEGER,
          actor        TEXT NOT NULL,
          action       TEXT NOT NULL,
          target       TEXT
        );
        CREATE INDEX ix_log_at ON log(at);
        CREATE TABLE switch_counts (
          day TEXT PRIMARY KEY,
          n   INTEGER NOT NULL
        );
        """,

        // v2 (0.2.0): "skip PIN on this device". Only a SHA-256 of a random 256-bit device key is stored; the key itself
        // lives only on that device. Gone when the PIN changes or is cleared, when the profile revokes it, after 90 days
        // unused, and with the account.
        """
        CREATE TABLE pin_trust (
          id         INTEGER PRIMARY KEY AUTOINCREMENT,
          user_id    TEXT NOT NULL,
          key_hash   TEXT NOT NULL UNIQUE,
          label      TEXT NOT NULL,
          created_at TEXT NOT NULL,
          last_used  TEXT NOT NULL
        );
        CREATE INDEX ix_trust_user ON pin_trust(user_id);
        """,

        // v3 (0.4.0, owner Dec 1 2026): a household-only nickname per member (never the Jellyfin account name), and invite
        // links / join codes. Only a SHA-256 of a link token or code is stored; single use; links 7 days, codes 24 h.
        """
        ALTER TABLE members ADD COLUMN nickname TEXT;
        CREATE TABLE invite_tokens (
          id           INTEGER PRIMARY KEY AUTOINCREMENT,
          household_id INTEGER NOT NULL REFERENCES households(id) ON DELETE CASCADE,
          from_user    TEXT NOT NULL,
          kind         TEXT NOT NULL,
          token_hash   TEXT NOT NULL UNIQUE,
          created_at   TEXT NOT NULL,
          expires_at   TEXT NOT NULL
        );
        """,

        // v4 (0.6.0, owner Dec 1 2026): profiles made inside a household (no sign-in of their own). created = Household made
        // the Jellyfin account; claimed = someone later gave it a username and password. Unclaimed ones are deleted with their
        // history when removed; created ones share the household admin's plan while they're in the household.
        """
        ALTER TABLE members ADD COLUMN created INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE members ADD COLUMN claimed INTEGER NOT NULL DEFAULT 0;
        """,

        // v5 (0.7.0, owner Dec 1 2026): the household admin's order of the profiles in the picker (NULL = not placed yet:
        // after the placed ones, household admin first, then by join date).
        """
        ALTER TABLE members ADD COLUMN position INTEGER;
        """,
    ];

    private readonly string _connectionString;
    private readonly ILogger<HouseholdDb> _logger;
    private readonly object _initLock = new();
    private bool _initialized;

    public HouseholdDb(ILogger<HouseholdDb> logger)
    {
        _logger = logger;
        var folder = Plugin.Instance?.DataFolder ?? throw new InvalidOperationException("plugin not initialised");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(folder, "household.db"),
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 15,
            Pooling = true,
        }.ToString();
    }

    public static string Now() => DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

    public static string Iso(DateTime t) => t.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

    public static DateTime Parse(string s) => DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    public SqliteConnection Open()
    {
        EnsureInitialized();
        var c = new SqliteConnection(_connectionString);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 15000;";
        cmd.ExecuteNonQuery();
        return c;
    }

    private void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        lock (_initLock)
        {
            if (_initialized)
            {
                return;
            }

            using var c = new SqliteConnection(_connectionString);
            c.Open();
            Exec(c, "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;");
            Exec(c, "CREATE TABLE IF NOT EXISTS schema_version (version INTEGER NOT NULL);");
            long current;
            using (var cmd = c.CreateCommand())
            {
                cmd.CommandText = "SELECT COALESCE(MAX(version), 0) FROM schema_version";
                current = (long)cmd.ExecuteScalar()!;
            }

            for (var v = (int)current; v < Migrations.Length; v++)
            {
                using var tx = c.BeginTransaction();
                using (var cmd = c.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = Migrations[v];
                    cmd.ExecuteNonQuery();
                }

                using (var cmd = c.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = "INSERT INTO schema_version (version) VALUES ($v)";
                    cmd.Parameters.AddWithValue("$v", v + 1);
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();
                _logger.LogInformation("[household] database migrated to v{Version}", v + 1);
            }

            _initialized = true;
        }
    }

    private static void Exec(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
