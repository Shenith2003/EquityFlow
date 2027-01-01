using Microsoft.Data.Sqlite;

namespace EquityFlow;

public sealed partial class Store
{
    public const string ClearConfirmation = "CLEAR EQUITYFLOW";

    // Only presentation and protection settings belong in a fresh book. Filters,
    // account IDs, favorites and provider refresh state can contain portfolio data.
    private static readonly string[] CarryOverSettings =
    [
        "Language", "Theme", "Format", "Decimals", "Currency", "Method", "Notifications",
        "LockMinutes", "Startup", "Compact", "UpdateCheck", "Widget.History", "Widget.Returns",
        "Widget.Allocation", "Widget.Activity", "Widget.Planning"
    ];

    /// <summary>Archive the full book, then atomically publish a verified, empty book.</summary>
    public void ClearAllData(string confirmation, string backupPath, string password, string pin = "")
    {
        if(IsCloud)throw new InvalidOperationException("Use the cloud reset workflow.");
        if (!string.Equals(confirmation, ClearConfirmation, StringComparison.Ordinal))
            throw new ArgumentException("Type CLEAR EQUITYFLOW exactly to start a new book.");
        CheckPassword(password);
        backupPath = Path.GetFullPath(backupPath);
        if (!Path.GetExtension(backupPath).Equals(".efbackup", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Select a new .efbackup file.");

        lock (gate)
        {
            if (HasPin && !CheckPin(pin)) throw new UnauthorizedAccessException("Incorrect PIN or password.");
            // Backup refuses to overwrite, verifies the staged file and records its
            // location. Keep that published file read-locked until the switch finishes.
            Backup(backupPath, password);
            using var hold = new FileStream(backupPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var archived = Open(backupPath, password, SqliteOpenMode.ReadOnly);
            VerifySchema(archived);
            var previous = Inspect(archived);

            // The source and destination use the same local database cipher and key.
            // The normal append-only audit triggers stay enabled in both books.
            var stage = DatabasePath + ".fresh-" + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var clean = Open(stage, key, SqliteOpenMode.ReadWriteCreate))
                {
                    Migrate(clean, true);
                    SeedFreshBook(clean, previous, backupPath);
                }
                using var verified = Open(stage, key, SqliteOpenMode.ReadOnly);
                VerifySchema(verified);
                var fresh = Inspect(verified);
                if (fresh.Entries.Count != 0 || fresh.Portfolios.Count != 1 || fresh.Accounts.Count != 1 ||
                    fresh.Securities.Count != 0 || fresh.Schedules.Count != 0 || fresh.Items.Count != 0 || fresh.Prices.Count != 0)
                    throw new InvalidDataException("The replacement database is not empty.");
                // SQLite performs the copy as a destination transaction. A failed
                // copy rolls back, leaving the working connection and prior data usable.
                verified.BackupDatabase(db);
                lastPreview = null;
            }
            finally
            {
                // This file contains only empty profiles and preferences. A cleanup
                // failure after publication must never be mistaken for a failed reset.
                try { File.Delete(stage); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static void SeedFreshBook(SqliteConnection clean, Book previous, string? backupPath)
    {
        using var tx = clean.BeginTransaction();
        foreach (var name in CarryOverSettings)
        {
            if (!previous.Settings.TryGetValue(name, out var value)) continue;
            using var insert = Cmd(clean, tx, "INSERT INTO Settings(Key,Value) VALUES(@v0,@v1)", name, value);
            insert.ExecuteNonQuery();
        }
        foreach (var entity in new Entity[] { new Portfolio("Personal"), new Account("Primary account") })
        {
            var table = Tables[entity.GetType()];
            using var insert = Cmd(clean, tx, table.InsertSql, table.Values(entity));
            insert.ExecuteNonQuery();
        }
        using var audit = Cmd(clean, tx, """
            INSERT INTO AuditLog(Batch,Date,Action,Type,Id,Before,After)
            VALUES(@v0,@v1,'Reset','Book',@v0,'','')
            """, Guid.NewGuid().ToString("N"), Stamp());
        audit.ExecuteNonQuery();
        tx.Commit();
        if(backupPath!=null)AddHistory(clean, backupPath, "Backup");
    }
}
