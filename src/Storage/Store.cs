using Microsoft.Data.Sqlite;
using System.Globalization;
using System.Text.Json;

namespace EquityFlow;

public record AuditEntry(DateTime Date, string Action, string Type, string Id, string Before, string After, string Batch);
public record BackupInfo(DateTime Date, string Path, string Action);

/// <summary>Single writer to a local encrypted book. No calculated balances are persisted.</summary>
public sealed partial class Store : IDisposable
{
    private const int ApplicationId = 0x4551464C; // EQFL
    private const int SchemaVersion = 3;
    private readonly Lock gate = new();
    private FileStream? lease;
    private readonly string key;
    private SqliteConnection db;
    public string DatabasePath { get; private set; }

    public Store(string? path = null) : this(path, path == null ? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EquityFlow") : null) { }

    private Store(string? path, string? profile)
    {
        profileFolder = profile;
        DatabasePath = Path.GetFullPath(path ?? ProfileDatabase());
        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
        try
        {
            lease = LockDatabase(DatabasePath);
        }
        catch (IOException ex)
        {
            throw new IOException("Cannot lock this database. Close other copies of EquityFlow and check the data folder.", ex);
        }
        try
        {
            key = ReadOrCreateKey();
            bool create = !File.Exists(DatabasePath) || new FileInfo(DatabasePath).Length == 0;
            db = Open(DatabasePath, key, create ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite);
            Migrate(db, create);
        }
        catch
        {
            db?.Dispose();
            lease.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            db.Dispose();
            lease?.Dispose();
            Cloud?.Dispose();
        }
    }

    private static SqliteConnection Open(string path, string password, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = mode, Password = password,
            Pooling = false, ForeignKeys = true, Cache = SqliteCacheMode.Private
        }.ToString());
        try
        {
            connection.Open();
            using var init = Cmd(connection, null,
                "PRAGMA trusted_schema=OFF; PRAGMA temp_store=MEMORY; PRAGMA synchronous=FULL; SELECT sqlite3mc_version();");
            _ = init.ExecuteScalar() ?? throw new InvalidOperationException("SQLite encryption is required.");
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static SqliteCommand Cmd(SqliteConnection connection, SqliteTransaction? tx, string sql, params object[] values)
    {
        var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = sql;
        for (int i = 0; i < values.Length; i++)
            command.Parameters.AddWithValue($"@v{i}", values[i]);
        return command;
    }

    private static int Version(SqliteConnection connection, bool create)
    {
        using var marker = Cmd(connection, null, "PRAGMA application_id");
        using var version = Cmd(connection, null, "PRAGMA user_version");
        var id = (long)marker.ExecuteScalar()!;
        var number = (long)version.ExecuteScalar()!;
        if (create && id == 0 && number == 0) return 0;
        if (id != ApplicationId || number < 1) throw new InvalidDataException("This is not an EquityFlow database.");
        if (number > SchemaVersion) throw new InvalidDataException("This database needs a newer version of EquityFlow.");
        return (int)number;
    }

    private static void Migrate(SqliteConnection connection, bool create, int target = SchemaVersion)
    {
        int old = Version(connection, create);
        if (old == target) return;
        using var tx = connection.BeginTransaction();
        for (int next = old + 1; next <= target; next++)
        {
            using var stream = typeof(Store).Assembly.GetManifestResourceStream($"EquityFlow.Migrations.{next:000}.sql")
                ?? throw new InvalidOperationException($"Missing schema migration {next}.");
            using var script = new StreamReader(stream);
            using var step = Cmd(connection, tx,
                $"{script.ReadToEnd()}\nPRAGMA application_id={ApplicationId}; PRAGMA user_version={next};");
            step.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public Book Load()
    {
        lock (gate) return ReadBook(db);
    }

    private static Book ReadBook(SqliteConnection connection, SqliteTransaction? tx = null)
    {
        var book = new Book
        {
            Portfolios = Read<Portfolio>(connection, tx),
            Accounts = Read<Account>(connection, tx),
            Securities = Read<Security>(connection, tx),
            Schedules = Read<Schedule>(connection, tx),
            Prices = Read<Price>(connection, tx),
            Entries = Read<Entry>(connection, tx),
            Items = Read<Item>(connection, tx)
        };
        using var cmd = Cmd(connection, tx, "SELECT Key,Value FROM Settings");
        using var rows = cmd.ExecuteReader();
        while (rows.Read()) book.Settings.Add(rows.GetString(0), rows.GetString(1));
        return book;
    }

    private static void Validate(Book book)
    {
        var method = book.Settings.GetValueOrDefault("Method", nameof(Method.WeightedAverage));
        if (!Enum.TryParse<Method>(method, out var selected) || !Enum.IsDefined(selected))
            throw new InvalidDataException("Unknown cost basis method.");
        Engine.Validate(book, selected);
    }

    public void Save(params Entity[] records)
    {
        lock (gate)
        {
            RequireWritable();
            using var tx = db.BeginTransaction();
            using var defer = Cmd(db, tx, "PRAGMA defer_foreign_keys=ON");
            defer.ExecuteNonQuery();
            string batch = Guid.NewGuid().ToString("N");
            var changed = new HashSet<(Type, string)>();
            foreach (var entity in records)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(entity.Id);
                if (!changed.Add((entity.GetType(), entity.Id)))
                    throw new InvalidOperationException("Duplicate record ID in a single operation.");
                SaveRow(entity, false, tx, batch);
            }
            if (records.Any(x => x is Entry or Account or Portfolio or Schedule or Price))
                Validate(ReadBook(db, tx));
            tx.Commit();
            PublishChanges();
        }
    }

    private void SaveRow(Entity entity, bool delete, SqliteTransaction tx, string batch)
    {
        var type = entity.GetType();
        var map = Tables[type];
        var prior = Find(db, tx, map, entity.Id);
        if (delete)
        {
            if (prior is null) throw new InvalidOperationException("This record has already been removed.");
            // Callers may still have the original entry, before SQLite assigned its sequence.
            if (entity is Entry { Sequence: 0 } input && prior is Entry stored)
                entity = input with { Sequence = stored.Sequence };
            if (prior != entity) throw new InvalidOperationException("This record has changed. Reopen it before deleting.");
            using var remove = Cmd(db, tx, $"DELETE FROM {map.Name} WHERE Id=@v0", entity.Id);
            remove.ExecuteNonQuery();
        }
        else
        {
            if (prior is Portfolio p && entity is Portfolio update && update.Virtual != p.Virtual)
                throw new InvalidOperationException("A portfolio cannot be switched between real and paper trading.");
            if (prior is Entry old && entity is Entry entry)
            {
                // A correction cannot detach the import reference, or jump ahead of same-day trades.
                entity = entry with
                {
                    Sequence = old.Sequence,
                    ImportKey = old.ImportKey.Length == 0 ? entry.ImportKey : old.ImportKey
                };
            }
            if (prior == entity) return;
            foreach (var code in map.Symbols(entity))
            {
                using var register = Cmd(db, tx, "INSERT INTO Symbols(Code) VALUES(@v0) ON CONFLICT DO NOTHING", code);
                register.ExecuteNonQuery();
            }
            using var write = Cmd(db, tx, prior is null ? map.InsertSql : map.UpdateSql, map.Values(entity));
            write.ExecuteNonQuery();
            if (entity is Entry added && prior is null)
            {
                using var seq = Cmd(db, tx, "SELECT last_insert_rowid()");
                entity = added with { Sequence = (long)seq.ExecuteScalar()! };
            }
        }
        Log(tx, batch, delete ? "Delete" : prior is null ? "Create" : "Edit", type.Name, entity.Id,
            prior is null ? "" : JsonSerializer.Serialize(prior, type),
            delete ? "" : JsonSerializer.Serialize(entity, type));
    }

    private void Log(SqliteTransaction tx, string batch, string action, string type, string id, string before, string after)
    {
        using var audit = Cmd(db, tx, """
            INSERT INTO AuditLog(Batch,Date,Action,Type,Id,Before,After)
            VALUES(@v0,@v1,@v2,@v3,@v4,@v5,@v6)
            """, batch, Stamp(), action, type, id, before, after);
        audit.ExecuteNonQuery();
    }

    public void Set(string key, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        lock (gate)
        {
            RequireWritable();
            using var tx = db.BeginTransaction();
            using var old = Cmd(db, tx, "SELECT Value FROM Settings WHERE Key=@v0", key);
            var before = old.ExecuteScalar() as string;
            if (before == value) return;
            using var put = Cmd(db, tx, """
                INSERT INTO Settings(Key,Value) VALUES(@v0,@v1)
                ON CONFLICT(Key) DO UPDATE SET Value=excluded.Value
                """, key, value);
            put.ExecuteNonQuery();
            if (key == "Method")
            {
                Validate(ReadBook(db, tx));
                Log(tx, Guid.NewGuid().ToString("N"), "Edit", "Setting", key, before ?? nameof(Method.WeightedAverage), value);
            }
            tx.Commit();
            PublishChanges();
        }
    }

    public IReadOnlyList<AuditEntry> Audit()
    {
        lock (gate)
        {
            var result = new List<AuditEntry>();
            using var command = Cmd(db, null, "SELECT Date,Action,Type,Id,Before,After,Batch FROM AuditLog ORDER BY Revision DESC");
            using var rows = command.ExecuteReader();
            while (rows.Read()) result.Add(new AuditEntry(ParseDate(rows.GetString(0)), rows.GetString(1),
                rows.GetString(2), rows.GetString(3), rows.GetString(4), rows.GetString(5), rows.GetString(6)));
            return result;
        }
    }

    private static string Stamp() => DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
    private static DateTime ParseDate(string date) =>
        DateTime.ParseExact(date, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
