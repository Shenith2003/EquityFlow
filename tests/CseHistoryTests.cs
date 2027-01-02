namespace EquityFlow.Tests;

public sealed class CseHistoryTests
{
    const string Code = "SAMPLE.N0000";
    const string Other = "SAMPLE.X0000";
    static readonly DateTime At = new(2025, 5, 16, 14, 25, 30, DateTimeKind.Local);

    static Entry Buy(string code, string account = "a", string portfolio = "real") =>
        new() { PortfolioId = portfolio, AccountId = account, Kind = Kind.Buy,
            Date = At.AddDays(-5), Code = code, Quantity = 8m, Price = 10.5m };

    static Book NewBook() => new()
    {
        Accounts = [new("First") { Id = "a" }, new("Second") { Id = "b" }],
        Portfolios = [new("Main") { Id = "real" }, new("Second portfolio") { Id = "extra" },
            new("Practice", true) { Id = "demo" }],
        Securities = [new(Code, "Synthetic"), new(Other, "Other share class")],
        Entries = [Buy(Code)]
    };

    static MarketBatch Batch(params Quote[] prices) => new("Synthetic source", "Test data", [.. prices]);

    [Fact]
    public void OneRowPerOwnedFullTickerAcrossRealPortfoliosAndAccounts()
    {
        var book = NewBook();
        book.Securities.Add(new("FOREIGN", "Another exchange", Exchange: "OTHER"));
        book.Securities.Add(new("SOLD", "Closed"));
        book.Securities.Add(new("PAPER", "Virtual"));
        book.Securities.Add(new("WATCH", "Unowned"));
        book.Entries.AddRange([Buy(Code, "b"), Buy(Other, "b", "extra"), Buy("FOREIGN"),
            Buy("SOLD"), Buy("SOLD") with { Kind = Kind.Sell, Date = At.AddDays(-2) },
            Buy("PAPER", portfolio: "demo")]);
        var prices = Batch(new Quote(" sample.n0000 ", At, 11), new Quote(Other, At, 12),
            new Quote("SAMPLE", At, 15), new Quote("FOREIGN", At, 14), new Quote("SOLD", At, 17),
            new Quote("PAPER", At, 19), new Quote("WATCH", At, 18));
        var changes = CseHistory.Changes(book, prices);
        Assert.Equal(new[] { Code, Other }, changes.Select(p => p.Code));
        Assert.All(changes, p => Assert.Equal(CseHistory.Source, p.Source));
        Assert.Empty(book.Prices);
        book.Settings["Currency"] = "USD";
        Assert.Empty(CseHistory.Changes(book, prices));
    }

    [Fact]
    public async Task DriveHistoryPreservesTradesAfterReopenAndSkipsAnIdenticalRefresh()
    {
        var remote=new CloudSessionTests.Drive();
        const string testPassword="Synthetic cloud daily prices";
        using var client=new CloudSession(remote,testPassword);
        Assert.Null(await client.OpenAsync(default));
        using var store=Store.NewDrive(client);
        var book=store.Load();
        store.Save(new Security(Code,"Sample"),Buy(Code,book.Accounts.Single().Id,book.Portfolios.Single().Id));
        var first=new Quote(Code,At,12m,PreviousClose:11m);
        var inputs=Batch(first);
        store.Save(CseHistory.Changes(store.Load(),inputs));
        int count=remote.Creates;
        Assert.Empty(CseHistory.Changes(store.Load(),inputs));
        Assert.Equal(count,remote.Creates);
        var last=Batch(first with {Date=At.AddMinutes(1),Close=12.25m});
        store.Save(CseHistory.Changes(store.Load(),last));
        using var other=new CloudSession(remote,testPassword);
        using var restored=Store.FromDrive(other,(await other.OpenAsync(default))!);
        var read=restored.Load();
        Assert.Single(read.Entries);
        var price=Assert.Single(read.Prices);
        Assert.Equal(12.25m,price.Close);
        Assert.Equal(11m,price.PreviousClose);
        Assert.Equal(10m,DailyResults.Calculate(read,Engine.Calculate(read,At)).Profit);
    }

    [Fact]
    public void RollingObservationSurvivesStoreReloadWithOneRowPerTradeDate()
    {
        var folder = Directory.CreateTempSubdirectory("EquityFlow-Synthetic-History-");
        try
        {
            string path = Path.Combine(folder.FullName, "test.db");
            var data = NewBook();
            using (var store = new Store(path))
            {
                store.Save([.. data.Portfolios, .. data.Accounts, .. data.Securities, .. data.Entries]);
                var first = new Quote(Code, At.ToUniversalTime(), 11.0123456789m, PreviousClose: 10.125m);
                var start = Assert.Single(CseHistory.Changes(store.Load(), Batch(first, first)));
                Assert.Equal(At, start.Date);
                store.Save(start);
                var next = first with { Date = At.AddMinutes(1), Close = 11.25m, PreviousClose = null };
                var changed = Assert.Single(CseHistory.Changes(store.Load(), Batch(next, first)));
                Assert.Equal(start.Id, changed.Id);
                Assert.Equal(10.125m, changed.PreviousClose);
                store.Save(changed);
                var saved = store.Load();
                Assert.Equal(changed, Assert.Single(saved.Prices));
                Assert.Empty(CseHistory.Changes(saved, Batch(first)));
                Assert.Empty(CseHistory.Changes(saved, Batch(next)));
                var later = next with { Date = At.AddDays(3), Close = 12m, PreviousClose = 11.25m };
                var monday = Assert.Single(CseHistory.Changes(saved, Batch(later)));
                Assert.NotEqual(start.Id, monday.Id);
                store.Save(monday);
            }
            using var reopened = new Store(path);
            var book = reopened.Load();
            Assert.Equal(new[] { At.AddMinutes(1), At.AddDays(3) }, book.Prices.Select(p => p.Date));
            Assert.Equal(11.25m, book.Prices.Last().PreviousClose);
            Assert.Equal(90m, Engine.Calculate(book, At).MarketValue);
            Assert.Equal(96m, Engine.Calculate(book, At.AddDays(3)).MarketValue);
            Assert.Single(book.Entries);
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("Manual")]
    [InlineData("Imported • Synthetic")]
    [InlineData("Manual • CSE daily • Trade summary")]
    public void AutomaticUpdateKeepsUserObservationsAndNeverAddsAnOlderTick(string source)
    {
        var book = NewBook();
        var prior = new Price(Code, At.AddHours(-1), 12, CseHistory.Source);
        var user = new Price(Code, At, 11, source);
        book.Prices.AddRange([prior, user]);
        var quote = new Quote(Code, At, 11, PreviousClose: 10);
        Assert.Empty(CseHistory.Changes(book, Batch(quote)));
        Assert.Empty(CseHistory.Changes(book, Batch(quote with { Close = 12 })));
        Assert.Empty(CseHistory.Changes(book, Batch(quote with { Date = At.AddMinutes(-5) })));
        var later = quote with { Date = At.AddSeconds(1) };
        var change = Assert.Single(CseHistory.Changes(book, Batch(later)));
        Assert.Equal(prior.Id, change.Id);
        Assert.Equal(new[] { prior, user }, book.Prices);
    }

    [Fact]
    public void SameTickMayFillAnAbsentAutomaticBaselineButCannotRewriteOtherValues()
    {
        var book = NewBook();
        var prior = new Price(Code, At, 11, CseHistory.Source);
        book.Prices.Add(prior);
        var quote = new Quote(Code, At, 11, PreviousClose: 10);
        Assert.Empty(CseHistory.Changes(book, Batch(quote with { Close = 15 })));
        var change = Assert.Single(CseHistory.Changes(book, Batch(quote)));
        Assert.Equal(prior with { PreviousClose = 10m }, change);
        book.Prices[0] = change;
        Assert.Empty(CseHistory.Changes(book, Batch(quote with { PreviousClose = 13 })));
    }

    [Fact]
    public void PartialAndInvalidBatchesDoNotPostOrAlterTheBook()
    {
        var book = NewBook();
        var q = new Quote(Code, At, 11m);
        Assert.Empty(CseHistory.Changes(book, Batch(q with { Code = Other })));
        Assert.Throws<InvalidDataException>(() => CseHistory.Changes(book, Batch(q, q with { Close = 10m })));
        Assert.Throws<InvalidDataException>(() => CseHistory.Changes(book, Batch(q, q with { Code = Other, Close = -1m })));
        Assert.Throws<InvalidDataException>(() => CseHistory.Changes(book, Batch(q with { Date = DateTime.Now.AddDays(1) })));
        Assert.Empty(book.Prices);
    }
}
