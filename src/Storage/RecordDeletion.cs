using Microsoft.Data.Sqlite;

namespace EquityFlow;

/// <summary>A deletion projection. Only the original record can be submitted for confirmation.</summary>
public sealed class DeletePreview
{
    public Entity Record { get; }
    public Book Before { get; }
    public Book After { get; }
    internal SqliteConnection Connection { get; }
    internal long Revision { get; }

    internal DeletePreview(Entity record, Book before, Book after, SqliteConnection connection, long revision)
        => (Record, Before, After, Connection, Revision) = (record, before, after, connection, revision);
}

public sealed partial class Store
{
    // Preview uses the same SQL, link checks and full ledger replay as the actual deletion.
    // No transaction or write lock is held while the user reviews the projected balances.
    public DeletePreview PreviewDelete(Entity record)
    {
        lock (gate)
        {
            using var tx = db.BeginTransaction();
            var before = ReadBook(db, tx);
            var revision = LastRevision(tx);
            try
            {
                var after = RemoveRecord(record, tx);
                tx.Rollback();
                return new DeletePreview(record, before, after, db, revision);
            }
            catch (SqliteException error) when (error.SqliteExtendedErrorCode == 787)
            {
                throw new InvalidOperationException(record switch
                {
                    Entry => "Remove linked executions or reinvestments first.",
                    Account => "Reassign or remove this account’s entries, transfers, schedules and related records first.",
                    _ => "Reassign or remove this portfolio’s entries and related records first."
                }, error);
            }
        }
    }

    public void ConfirmDelete(DeletePreview preview) => Delete(preview.Record, preview);
    public void Delete(Entity record) => Delete(record, null);

    private long LastRevision(SqliteTransaction tx)
    {
        using var cmd = Cmd(db, tx, "SELECT IFNULL(MAX(Revision),0) FROM AuditLog");
        return (long)cmd.ExecuteScalar()!;
    }

    private void Delete(Entity record, DeletePreview? preview)
    {
        lock (gate)
        {
            RequireWritable();
            using var tx = db.BeginTransaction();
            if (preview != null && (preview.Connection != db || LastRevision(tx) != preview.Revision))
                throw new InvalidOperationException("The book changed. Review the deletion again.");
            RemoveRecord(record, tx);
            tx.Commit();
            PublishChanges();
        }
    }

    private Book RemoveRecord(Entity record, SqliteTransaction tx)
    {
        string batch = Guid.NewGuid().ToString("N");
        // Immediate foreign keys block parent orders, dividends and profiles still in use.
        SaveRow(record, true, tx, batch);
        var after = ReadBook(db, tx);
        switch (record)
        {
            case Portfolio p:
                if (!p.Virtual && !after.Portfolios.Any(x => !x.Virtual))
                    throw new InvalidOperationException("Create another real portfolio before removing the last one.");
                ClearPreference("Portfolio", p.Id);
                break;
            case Account a:
                if (after.Accounts.Count == 0)
                    throw new InvalidOperationException("Create another broker account before removing the last one.");
                ClearPreference("Account", a.Id);
                break;
            case Security s:
                bool Match(string code) => code.Equals(s.Code, StringComparison.OrdinalIgnoreCase);
                if (after.Entries.Any(e => Match(e.Code) || Match(e.NewCode)) ||
                    after.Prices.Any(p => Match(p.Code)) || after.Items.Any(i => Match(i.Code)))
                    throw new InvalidOperationException("This security is in use. Check entries, successor codes, prices and related records.");
                ClearPreference("Favorite." + s.Code);
                using (var symbol = Cmd(db, tx, "DELETE FROM Symbols WHERE Code=@v0", s.Code))
                    symbol.ExecuteNonQuery();
                break;
            case Entry e when after.Items.Any(i => i.Type == "Journal" && i.Link.Trim().Equals(e.Id, StringComparison.OrdinalIgnoreCase)):
                throw new InvalidOperationException("Clear the transaction ID in linked journal entries first.");
            case Item { Type: "Alert" } rule when after.Items.Any(i => i.Type == "Notification" && i.Link == rule.Id):
                throw new InvalidOperationException("Disable this alert to retain its history, or remove its notifications first.");
        }
        Validate(after);
        return after;

        void ClearPreference(string key, string? expected = null)
        {
            if (!after.Settings.TryGetValue(key, out var old) || expected != null && old != expected) return;
            using var cmd = Cmd(db, tx, "DELETE FROM Settings WHERE Key=@v0", key);
            cmd.ExecuteNonQuery();
            after.Settings.Remove(key);
            Log(tx, batch, "Delete", "Setting", key, old, "");
        }
    }
}
