namespace Neapnote.Data.Schema;

/// <summary>
/// All schema steps in order. Released steps are never edited; changes get a new step.
/// </summary>
internal static class SchemaMigrations
{
    public static IReadOnlyList<SchemaMigration> All { get; } =
    [
        new(1, """
            CREATE TABLE settings (
                key        TEXT PRIMARY KEY NOT NULL,
                nonce      BLOB NOT NULL,
                ciphertext BLOB NOT NULL,
                tag        BLOB NOT NULL
            );

            CREATE TABLE entries (
                id              TEXT PRIMARY KEY NOT NULL,
                day             TEXT NOT NULL,
                module          TEXT NOT NULL,
                created_utc     TEXT NOT NULL,
                updated_utc     TEXT NOT NULL,
                payload_version INTEGER NOT NULL,
                nonce           BLOB NOT NULL,
                ciphertext      BLOB NOT NULL,
                tag             BLOB NOT NULL
            );
            CREATE INDEX ix_entries_day ON entries (day);
            CREATE INDEX ix_entries_module_day ON entries (module, day);

            CREATE TABLE health_samples (
                id         TEXT PRIMARY KEY NOT NULL,
                day        TEXT NOT NULL,
                kind       TEXT NOT NULL,
                origin     TEXT NOT NULL,
                start_utc  TEXT NOT NULL,
                end_utc    TEXT NOT NULL,
                nonce      BLOB NOT NULL,
                ciphertext BLOB NOT NULL,
                tag        BLOB NOT NULL,
                UNIQUE (kind, origin, start_utc)
            );
            CREATE INDEX ix_health_samples_day ON health_samples (day);
            """),

        // Settings an explicit recovery moved aside because they could not be decrypted. The row stays encrypted as
        // it was; the key belongs to its associated data, so it is kept in its own column.
        new(2, """
            CREATE TABLE settings_unreadable (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                key        TEXT NOT NULL,
                saved_utc  TEXT NOT NULL,
                nonce      BLOB NOT NULL,
                ciphertext BLOB NOT NULL,
                tag        BLOB NOT NULL
            );
            """),

        // Day values computed from health_samples: one encrypted row per day with values, so
        // the history reads 90 rows instead of tens of thousands of samples. Derived data, filled by HealthDayStore.
        new(3, """
            CREATE TABLE health_days (
                day        TEXT PRIMARY KEY NOT NULL,
                nonce      BLOB NOT NULL,
                ciphertext BLOB NOT NULL,
                tag        BLOB NOT NULL
            );
            """),

        // Health Connect lets one app write several records of a kind with the same start (one per food item at a
        // meal), so the slot is no longer unique. SQLite cannot drop a constraint declared in the table, so the table
        // is built again. from_backup marks rows written from a backup: only those may be replaced by the same record
        // arriving under a new ID. Rows already stored count as read from Health Connect.
        new(4, """
            CREATE TABLE health_samples_v4 (
                id          TEXT PRIMARY KEY NOT NULL,
                day         TEXT NOT NULL,
                kind        TEXT NOT NULL,
                origin      TEXT NOT NULL,
                start_utc   TEXT NOT NULL,
                end_utc     TEXT NOT NULL,
                from_backup INTEGER NOT NULL DEFAULT 0,
                nonce       BLOB NOT NULL,
                ciphertext  BLOB NOT NULL,
                tag         BLOB NOT NULL
            );
            INSERT INTO health_samples_v4 (id, day, kind, origin, start_utc, end_utc, from_backup, nonce, ciphertext, tag)
                SELECT id, day, kind, origin, start_utc, end_utc, 0, nonce, ciphertext, tag FROM health_samples;
            DROP TABLE health_samples;
            ALTER TABLE health_samples_v4 RENAME TO health_samples;
            CREATE INDEX ix_health_samples_day ON health_samples (day);
            CREATE INDEX ix_health_samples_slot ON health_samples (kind, origin, start_utc);
            """),
    ];

    public static int CurrentVersion => All[^1].Version;
}
