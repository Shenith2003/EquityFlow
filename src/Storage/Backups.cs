using Microsoft.Data.Sqlite;
using System.Security.Cryptography;

namespace EquityFlow;

public sealed partial class Store
{
    private (string Path, byte[] Digest)? lastPreview;

    public void CheckIntegrity()
    {
        lock (gate) Inspect(db);
    }

    private static Book Inspect(SqliteConnection connection)
    {
        _ = Version(connection, false);
        using var integrity = Cmd(connection, null, "PRAGMA integrity_check");
        if (!Equals("ok", integrity.ExecuteScalar())) throw new InvalidDataException("Database integrity check failed.");
        using var foreignKeys = Cmd(connection, null, "PRAGMA foreign_key_check");
        if (foreignKeys.ExecuteScalar() != null) throw new InvalidDataException("Broken database links.");
        var book = ReadBook(connection);
        Validate(book);
        return book;
    }

    public IReadOnlyList<BackupInfo> Backups()
    {
        lock (gate)
        {
            var result = new List<BackupInfo>();
            using var command = Cmd(db, null, "SELECT Date,Path,Action FROM BackupHistory ORDER BY Sequence DESC");
            using var rows = command.ExecuteReader();
            while (rows.Read()) result.Add(new BackupInfo(ParseDate(rows.GetString(0)), rows.GetString(1), rows.GetString(2)));
            return result;
        }
    }

    private static void AddHistory(SqliteConnection connection, string path, string action)
    {
        using var log = Cmd(connection, null, "INSERT INTO BackupHistory(Date,Path,Action) VALUES(@v0,@v1,@v2)",
            Stamp(), path, action);
        log.ExecuteNonQuery();
    }

    private static void CheckPassword(string password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8 || password.Contains('\0'))
            throw new ArgumentException("Use a backup password of at least eight characters.");
    }

    /// <summary>Write an independently keyed encrypted SQLite snapshot. Publish only after reopening and verifying.</summary>
    public void Backup(string path, string password)
    {
        if(IsCloud)throw new InvalidOperationException("Use encrypted Drive backups.");
        CheckPassword(password);
        lock (gate)
        {
            path = Path.GetFullPath(path);
            if (File.Exists(path)) throw new IOException("Choose a new backup file name. Existing files are preserved.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string stage = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var destination = Open(stage, password, SqliteOpenMode.ReadWriteCreate))
                {
                    db.BackupDatabase(destination);
                    AddHistory(destination, path, "Backup");
                }
                using (var check = Open(stage, password, SqliteOpenMode.ReadOnly))
                    Inspect(check);
                File.Move(stage, path);
                AddHistory(db, path, "Backup");
            }
            finally { File.Delete(stage); }
        }
    }

    private static void VerifySchema(SqliteConnection source)
    {
        int version = Version(source, false);
        using var clean = new SqliteConnection("Data Source=:memory:;Pooling=False");
        clean.Open();
        Migrate(clean, true, version);
        static List<string> Definitions(SqliteConnection connection)
        {
            using var cmd = Cmd(connection, null, """
                SELECT sql FROM sqlite_schema WHERE sql IS NOT NULL
                ORDER BY type,name
                """);
            using var rows = cmd.ExecuteReader();
            var sql = new List<string>();
            while (rows.Read()) sql.Add(rows.GetString(0));
            return sql;
        }
        if (!Definitions(clean).SequenceEqual(Definitions(source)))
            throw new InvalidDataException("Unexpected database structure. Select an original EquityFlow backup.");
    }

    public string Preview(string path, string password)
    {
        lock (gate)
        {
            lastPreview = null;
            var result = ReadBackup(path, password, false);
            return $"{result.Portfolios.Count} portfolios ({result.Portfolios.Count(p => p.Virtual)} simulated) · " +
                $"{result.Accounts.Count} accounts · {result.Entries.Count} ledger entries · " +
                $"{result.Prices.Count} prices · {result.Items.Count} related records\n" +
                "The current encrypted database will be retained as a local recovery copy.";
        }
    }

    public void Restore(string path, string password)
    {
        lock (gate) ReadBackup(path, password, true);
    }

    private Book ReadBackup(string path, string password, bool restore)
    {
        if(IsCloud)throw new InvalidOperationException("Use encrypted Drive backups.");
        CheckPassword(password);
        path = Path.GetFullPath(path);
        var stage = DatabasePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var digest = SHA256.HashData(file);
            if (restore && lastPreview is { } preview &&
                (preview.Path != path || !preview.Digest.SequenceEqual(digest)))
                throw new IOException("The selected backup changed. Preview it again before restoring.");
            using var source = Open(path, password, SqliteOpenMode.ReadOnly);
            VerifySchema(source);
            Book result;
            string recovery = DatabasePath + ".before-restore-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff");
            using (var destination = Open(stage, key, SqliteOpenMode.ReadWriteCreate))
            {
                source.BackupDatabase(destination);
                Migrate(destination, false);
                result = Inspect(destination);
                if (restore)
                {
                    AddHistory(destination, recovery, "Recovery copy");
                    AddHistory(destination, path, "Restore");
                }
            }
            if (restore)
            {
                // Keep the exclusive lease during replacement. Both databases use the same local key.
                using (var check = Open(stage, key, SqliteOpenMode.ReadOnly)) Inspect(check);
                db.Dispose();
                try { File.Replace(stage, DatabasePath, recovery); }
                finally { db = Open(DatabasePath, key, SqliteOpenMode.ReadWrite); }
                lastPreview = null;
            }
            else lastPreview = (path, digest);
            return result;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode is 26 or 11)
        {
            throw new InvalidDataException("Incorrect password or damaged EquityFlow backup. The source was left unchanged.", ex);
        }
        finally { File.Delete(stage); }
    }
}
