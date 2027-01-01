using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace EquityFlow.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "EquityFlow-test-" + Guid.NewGuid().ToString("N"));
    private string PathTo(string name = "test.db") => Path.Combine(dir, name);
    private readonly Portfolio portfolio = new("Test portfolio");
    private readonly Account account = new("Test account", "Demo broker", "N00001");
    private static readonly DateTime Day = new(2025, 3, 17, 9, 35, 11, DateTimeKind.Unspecified);
    private Entry Deposit => new()
    {
        Date = Day, PortfolioId = portfolio.Id, AccountId = account.Id, Amount = 5000m,
        Kind = Kind.Deposit, ImportKey = "test-row-1"
    };
    private const string Password = "demo test passphrase!; 'unicode' ප";

    [Fact]
    public void FullPrecisionAndLocalizedTextSurviveReopenInAnotherCulture()
    {
        var before = CultureInfo.CurrentCulture;
        var deposit = Deposit with { Amount = 1234567890.1234567890123456789m };
        var item = new Item("Journal", "ආයෝජන", portfolio.Id, account.Id, "TEST.N", Day.AddTicks(1), Day.AddDays(4),
            0.0000000000000000000000000001m, -12.34567m, "Test", "';DELETE FROM Entries;--", "one", "ref", "file", 4, true);
        var security = new Security("TEST.N", "Test PLC", "Sector", "N", "CSE", "note", "tag");
        var price = new Price("TEST.N", Day, 22.125m, "Test", 22, 23, 21, 400, 4000);
        var schedule = new Schedule(account.Id, Day, 0.0112m, 0.0112m, 1, 2, 0.003m);
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
            using (var store = new Store(PathTo()))
            {
                store.Save(deposit, item, schedule, account, price, portfolio, security);
                store.Set("Language", "සිංහල");
                store.Set("Method", "FIFO");
            }
            CultureInfo.CurrentCulture = new CultureInfo("en-US");
            using var reopened = new Store(PathTo());
            var data = reopened.Load();
            Assert.Equal(deposit with { Sequence = 1 }, Assert.Single(data.Entries));
            Assert.Equal(item, Assert.Single(data.Items));
            Assert.Equal(portfolio, Assert.Single(data.Portfolios));
            Assert.Equal(account, Assert.Single(data.Accounts));
            Assert.Equal(price, Assert.Single(data.Prices));
            Assert.Equal(schedule, Assert.Single(data.Schedules));
            Assert.Equal(security, Assert.Single(data.Securities));
            Assert.Equal("සිංහල", data.Settings["Language"]);
            Assert.Equal("FIFO", data.Settings["Method"]);
            reopened.CheckIntegrity();
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void DuplicateImportRollsBackEntireBatchAndAudit()
    {
        using var store = new Store(PathTo());
        store.Save(portfolio, account, Deposit);
        var original = Assert.Single(store.Load().Entries);
        Assert.Throws<SqliteException>(() => store.Save(new Account("other"), Deposit));
        Assert.Single(store.Load().Accounts);
        Assert.Equal(original, Assert.Single(store.Load().Entries));
        Assert.Equal(3, store.Audit().Count);
        Assert.Single(store.Audit().Select(x => x.Batch).Distinct());
    }

    [Fact]
    public void HistoricalCorrectionsKeepStableOrderAndRebuildRealizedGain()
    {
        using var store = new Store(PathTo());
        var buy = Deposit with { Kind = Kind.Buy, Code = "TEST.N", Quantity = 100, Price = 25, Fee = 25, Amount = 0, ImportKey = "buy-1" };
        var sell = buy with { Id = Guid.NewGuid().ToString("N"), Kind = Kind.Sell, Quantity = 40, Price = 30, Fee = 12, ImportKey = "sell-1" };
        store.Save(account, portfolio, Deposit, buy, sell);
        Assert.Equal(178m, Engine.Calculate(store.Load(), Day).Realized);
        store.Save(buy with { Price = 26, Sequence = 100, ImportKey = "" });
        var revised = store.Load();
        Assert.Equal(138m, Engine.Calculate(revised, Day).Realized);
        var change = store.Audit()[0];
        Assert.Equal("Edit", change.Action);
        Assert.Equal(buy with { Sequence = 2 }, JsonSerializer.Deserialize<Entry>(change.Before));
        Assert.Equal(buy with { Price = 26, Sequence = 2 }, JsonSerializer.Deserialize<Entry>(change.After));
        Assert.Throws<InvalidOperationException>(() => store.Delete(revised.Entries[1]));
        Assert.Equal(3, store.Load().Entries.Count);
        store.Delete(sell);
        Assert.Equal("Delete", store.Audit()[0].Action);
        Assert.Equal(2, store.Load().Entries.Count);
    }

    [Fact]
    public void ForeignKeysPreventDanglingReferencesAndPaperCannotTurnReal()
    {
        using var store = new Store(PathTo());
        store.Save(account, portfolio, new Item("Watch", "Test", portfolio.Id, account.Id));
        Assert.Throws<SqliteException>(() => store.Delete(account));
        Assert.Throws<InvalidOperationException>(() => store.Save(portfolio with { Virtual = true }));
        Assert.False(Assert.Single(store.Load().Portfolios).Virtual);
        Assert.Single(store.Load().Accounts);
        store.CheckIntegrity();
    }

    [Fact]
    public void LockPersistsAndSecretsAreSeparateFromBusinessData()
    {
        using (var store = new Store(PathTo()))
        {
            Assert.Throws<IOException>(() => new Store(PathTo()));
            Assert.False(store.HasPin);
            store.SetPin("", "1042");
            store.SetSecret("api", Password);
            Assert.DoesNotContain(Password, JsonSerializer.Serialize(store.Load()));
            Assert.DoesNotContain(Password, JsonSerializer.Serialize(store.Audit()));
        }
        using var reopened = new Store(PathTo());
        Assert.True(reopened.HasPin);
        Assert.False(reopened.CheckPin("1234"));
        Assert.Equal(Password, reopened.GetSecret("api"));
        Assert.Throws<UnauthorizedAccessException>(() => reopened.SetPin("1234", ""));
        reopened.SetPin("1042", "");
        reopened.SetSecret("api", "");
        Assert.False(reopened.HasPin);
        Assert.Empty(reopened.GetSecret("api"));
    }

    [Fact]
    public void EncryptedBackupIsPortableAndRestoreKeepsLocalRecoveryCopyAndCredentials()
    {
        string path = PathTo("portable.efbackup");
        using (var original = new Store(PathTo()))
        {
            original.Save(account, portfolio, Deposit);
            original.SetSecret("api", Password);
            original.Backup(path, Password);
            Assert.Equal("Backup", Assert.Single(original.Backups()).Action);
            Assert.Throws<IOException>(() => original.Backup(path, Password));
        }
        foreach (var file in new[] { PathTo(), path })
        {
            Assert.False(File.ReadAllBytes(file).AsSpan().StartsWith("SQLite format 3"u8));
            Assert.DoesNotContain(account.Name, Encoding.UTF8.GetString(File.ReadAllBytes(file)));
        }
        using (var restored = new Store(PathTo("other.db")))
        {
            restored.Save(new Account("Existing"));
            restored.SetSecret("api", "local");
            Assert.Throws<InvalidDataException>(() => restored.Restore(path, "wrong password"));
            Assert.Contains("1 ledger", restored.Preview(path, Password));
            Assert.Equal("Existing", Assert.Single(restored.Load().Accounts).Name);
            restored.Restore(path, Password);
            Assert.Equal("local", restored.GetSecret("api"));
            Assert.Contains(restored.Backups(), b => b.Action == "Recovery copy" && File.Exists(b.Path));
            Assert.Equal(account, Assert.Single(restored.Load().Accounts));
            restored.CheckIntegrity();
        }
        using var reopened = new Store(PathTo("other.db"));
        Assert.Single(reopened.Load().Entries);
    }

    [Fact]
    public void DamagedOrSubstitutedBackupCannotReplaceLiveBook()
    {
        using var store = new Store(PathTo());
        var path = PathTo("tampered.efbackup");
        store.Save(portfolio, account);
        store.Backup(path, Password);
        store.Save(Deposit);
        store.Preview(path, Password);
        File.WriteAllBytes(path, new byte[2048]);
        Assert.Throws<IOException>(() => store.Restore(path, Password));
        Assert.Single(store.Load().Entries);
        Assert.Throws<InvalidDataException>(() => store.Preview(path, Password));
        store.CheckIntegrity();
    }

    [Fact]
    public void ProfileRelocationKeepsOriginalAndReopensAtVerifiedCopy()
    {
        string target = Directory.CreateDirectory(PathTo("local")).FullName;
        using (var source = Store.OpenProfile(dir))
        {
            source.Save(account, portfolio);
            source.SetSecret("api", Password);
            source.Relocate(target);
            source.Save(Deposit);
            Assert.Throws<IOException>(() => source.Relocate(dir));
        }
        using var current = Store.OpenProfile(dir);
        Assert.Equal(target, Path.GetDirectoryName(current.DatabasePath));
        Assert.Single(current.Load().Entries);
        Assert.Equal(Password, current.GetSecret("api"));
        using var previous = new Store(PathTo("equityflow.db"));
        Assert.Empty(previous.Load().Entries);
    }

    public void Dispose()
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }
}
