using System.Security.Cryptography;
using System.Text;

namespace EquityFlow;

public sealed class ExchangeTests
{
    private static Book NewBook() => new()
    {
        Portfolios = [new("Test") { Id = "p" }],
        Accounts = [new("Broker") { Id = "a" }]
    };

    private static void Apply(Book b, ImportPlan plan)
    {
        var changes = plan.Changes();
        b.Entries.AddRange(changes.OfType<Entry>());
        b.Prices.AddRange(changes.OfType<Price>());
        b.Securities.AddRange(changes.OfType<Security>());
        b.Schedules.AddRange(changes.OfType<Schedule>());
        b.Items.AddRange(changes.OfType<Item>());
        Engine.Validate(b);
    }

    // Opt-in integration with a real local file. Identity and account figures stay out of the source tree.
    [Fact]
    public void SelectedWorkbookIsReadOnlyAndReconciles()
    {
        var path = Environment.GetEnvironmentVariable("EQUITYFLOW_MIGRATION_TEST");
        if (string.IsNullOrWhiteSpace(path)) return;
        var original = SHA256.HashData(File.ReadAllBytes(path));
        var book = NewBook();
        var plan = Importer.Preview(path, book, "p", "a");
        Assert.Contains("SHARES", plan.Sheets);
        Assert.Contains("PROFIT CALCULATOR", plan.Sheets);
        Assert.NotEmpty(plan.Rows);
        Assert.All(plan.Rows, r => Assert.True(r.CanImport, r.Source + " " + r.Status));
        Apply(book, plan);
        Assert.Contains(book.Entries, e => e.Kind == Kind.Deposit);
        Assert.Contains(book.Entries, e => e.Kind == Kind.Buy);
        Assert.Contains(book.Entries, e => e.Kind == Kind.Dividend);
        var results = plan.Reconcile(Engine.Calculate(book, DateTime.MaxValue));
        Assert.Contains("Matched", results);
        Assert.DoesNotContain("Difference", results);
        Assert.Empty(Importer.Preview(path, book, "p", "a").Changes());
        // Use an isolated, encrypted test file. No archive or application data folder is reused.
        var folder = Directory.CreateTempSubdirectory("EquityFlow-verify-");
        string db = Path.Combine(folder.FullName, "verification.db");
        try
        {
            using (var store = new Store(db))
            {
                store.Save(book.Portfolios.Single(), book.Accounts.Single());
                var batch = Importer.Preview(path, store.Load(), "p", "a");
                store.Save(batch.Changes());
                store.CheckIntegrity();
            }
            using (var reopened = new Store(db))
            {
                var saved = reopened.Load();
                var snapshot = Engine.Calculate(saved, DateTime.MaxValue, "p", "a");
                Assert.Equal(results, plan.Reconcile(snapshot));
                Assert.Equal(book.Entries.Count, saved.Entries.Count);
                Assert.Empty(Importer.Preview(path, saved, "p", "a").Changes());
            }
        }
        finally
        {
            folder.Delete(true);
        }
        Assert.Equal(original, SHA256.HashData(File.ReadAllBytes(path)));
    }

    [Fact]
    public void StatementReconciliationRejectsDoubleCountingAndShowsDiscrepancies()
    {
        const string header = "Date,Side,Code,Quantity,Price,Fee,Net,Reference\n";
        const string row = "2025-08-23,BUY,TEST.N0000,10,8.25,0.075,82.575,T1";
        var book = NewBook();
        var preview = Importer.FromText(header + row + "\n" + row, book, "p", "a");
        Assert.Single(preview.Rows, r => r.Include);
        Assert.Empty(book.Entries);
        Apply(book, preview);
        Assert.Equal(0.075m, Assert.Single(book.Entries).Fee);
        Assert.Empty(Importer.FromText(header + row, book, "p", "a").Changes());
        var changed = Importer.FromText(header + row.Replace("0.075,82.575", "0.080,82.580"), book, "p", "a");
        Assert.Contains("fees", Assert.Single(changed.Rows).Status);
        Assert.Empty(changed.Changes());
        var quantity = Importer.FromText(header + row.Replace(",10,", ",20,").Replace("82.575", "165.075"), book, "p", "a");
        Assert.Contains("quantity", Assert.Single(quantity.Rows).Status);
        Assert.Empty(quantity.Changes());
        var missing = Importer.FromText(header + row.Replace("TEST", "OTHER").Replace("T1", "T2"), book, "p", "a");
        Assert.Contains(missing.Rows, r => r.Status.Contains("Unexpected"));
        Assert.Single(missing.Rows, r => r.Include);
    }

    [Theory]
    [InlineData("2025-01-01,BUY,DEMO,3,5,,", "commission")]
    [InlineData("2025-01-01,BUY,DEMO,3,5,1,20", "Net")]
    [InlineData(",BUY,DEMO,3,5,0,", "date")]
    [InlineData("2025-01-01,BUY,DEMO,3,,0,", "price")]
    [InlineData("2025-01-01,BUY,DEMO,0,5,0,", "Quantity")]
    public void InvalidFieldsAreVisibleAndCannotBeSelected(string value, string message)
    {
        var plan = Importer.FromText("Date,Side,Code,Quantity,Price,Fee,Net\n" + value, NewBook(), "p", "a");
        var row = Assert.Single(plan.Rows);
        Assert.Contains(message, row.Status);
        row.Include = true;
        Assert.Empty(plan.Changes());
    }

    [Fact]
    public void BulkPriceReviewRejectsBadRangesAndKeepsExistingQuotes()
    {
        const string text = "Date,Code,Open,High,Low,Close,Volume,Source\n2025-01-01,DEMO,10,12,8,11,500,Test\n2025-01-02,DEMO,10,12,8,13,100,Test";
        var book = NewBook();
        var plan = Importer.FromText(text, book, "p", "a");
        Apply(book, plan);
        Assert.Equal(11m, Assert.Single(book.Prices).Close);
        Assert.Empty(Importer.FromText(text, book, "p", "a").Changes());
    }

    [Fact]
    public void ReviewSupportsDividendDestinationAndSelection()
    {
        const string text = "Date,Code,Dividend,Tax\n2025-01-01,DEMO,100,2\n2025-02-01,DEMO,5,0";
        var book = NewBook();
        var plan = Importer.FromText(text, book, "p", "a", dividendsToBank: false);
        plan.Rows[1].Include = false;
        Apply(book, plan);
        var snapshot = Engine.Calculate(book, DateTime.MaxValue);
        Assert.Equal(98, snapshot.Dividends);
        Assert.Equal(98, snapshot.Cash);
    }
}

