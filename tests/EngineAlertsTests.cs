namespace EquityFlow.Tests;

public class EngineAlertsTests
{
    static readonly DateTime Today = new(2025, 1, 2, 12, 0, 0);
    readonly Book book = new()
    {
        Portfolios = [new("Portfolio") { Id = "p" }, new("Paper", true) { Id = "v" }],
        Accounts = [new("Broker") { Id = "a" }, new("Other") { Id = "b" }],
        Prices = [new("ABC", Today.AddDays(-1), 10, "Test"), new("ABC", Today, 11, "Test"),
            new("ABC", Today.AddDays(1), 50, "Test")]
    };

    Item Rule(string kind, decimal target, string code = "ABC", string portfolioId = "p", string accountId = "a") =>
        new("Alert", "Rule", portfolioId, accountId, code, Category: kind, Target: target);

    Item[] Evaluate(bool failed = false, DateTime? last = null) =>
        Alerts.Evaluate(book, Today, Method.WeightedAverage, failed, last).ToArray();

    [Fact]
    public void RulesRespectTimeSnoozesAndNotificationHistory()
    {
        var rule = Rule("Price at or above", 11);
        book.Items.AddRange([rule, rule with { Disabled = true, Id = "disabled" },
            rule with { Due = Today.AddDays(1), Id = "snoozed" }, Rule("Price at or above", 30)]);
        var alert = Assert.Single(Evaluate());
        Assert.Equal(rule.Id, alert.Link);
        Assert.Equal(11, alert.Value);
        book.Items.Add(alert);
        Assert.Empty(Evaluate());
        book.Items[^1] = alert with { Date = Today.AddDays(-1) };
        Assert.Single(Evaluate());
    }

    [Theory]
    [InlineData("Increase %", 10)]
    [InlineData("Stop loss", 11)]
    [InlineData("Price at or below", 12)]
    [InlineData("Profit %", 10)]
    [InlineData("Concentration %", 99)]
    public void PriceRulesUseTheDatedClose(string condition, int limit)
    {
        book.Entries.Add(new() { Date = Today.AddDays(-1), PortfolioId = "p", AccountId = "a", Kind = Kind.Buy, Code = "ABC", Quantity = 25, Price = 10 });
        var rule = Rule(condition, limit);
        book.Items.Add(rule);
        Assert.Equal(rule.Id, Assert.Single(Evaluate()).Link);
    }

    [Fact]
    public void MissingAndStaleQuotesNeverProduceTargetSignals()
    {
        book.Items.AddRange([Rule("Price at or below", 12, "UNKNOWN"), Rule("Stale price (days)", 1, "UNKNOWN"),
            Rule("Failed refresh", 0), Rule("Backup due (days)", 14)]);
        Assert.Equal(3, Evaluate(true).Length);
        Assert.Equal("Stale price (days)", Assert.Single(Evaluate(false, Today.AddDays(-1))).Category);
    }

    [Fact]
    public void CorporateAndDividendRulesExcludeSimulationsCancelledActionsAndOtherBrokers()
    {
        var e = new Entry { PortfolioId = "v", AccountId = "a", Date = Today, Due = Today,
            Kind = Kind.Dividend, Code = "ABC", State = State.Expected, Announcement = Today, Amount = 250 };
        book.Items.AddRange([Rule("Dividend payment", 0, portfolioId: ""), Rule("Dividend announcement", 0),
            Rule("Rights deadline", 0), Rule("Corporate action", 0)]);
        book.Entries.AddRange([e, e with { PortfolioId = "p", AccountId = "b", Id = "other" },
            e with { PortfolioId = "p", State = State.Cancelled, Id = "cancelled" }]);
        Assert.Empty(Evaluate());
        book.Entries.AddRange([e with { PortfolioId = "p", Id = "real" },
            e with { PortfolioId = "p", Id = "rights", Kind = Kind.Rights, State = State.Announced }]);
        Assert.Equal(4, Evaluate().Length);
    }

    [Fact]
    public void LatestBalanceComparisonAndGoalsUseRuleScope()
    {
        book.Items.AddRange([Rule("Unreconciled balance", 0), Rule("Goal progress %", 50),
            new("Reconcile", "Comparison", "p", "a", Date: Today.AddDays(-1), Value: 10, Target: 11),
            new("Goal", "Milestone", "p", "a", Category: "Manual", Value: 50, Target: 100)]);
        Assert.Equal(2, Evaluate().Length);
        book.Items.Add(new("Reconcile", "Current", "p", "a", Date: Today, Value: 11, Target: 11));
        Assert.Equal("Goal progress %", Assert.Single(Evaluate()).Category);
    }

    [Fact]
    public void FeedNormalizesAndDeduplicatesPricesAndNoticesWithoutMutatingTheBook()
    {
        var quote = new Quote(" new ", Today, 5, 4, 6, 3, 900, 100000, "Example", "Sample", "Voting");
        var notice = new Notice("New", "Test", Today, "Disclosure", "https://example.invalid/test", "Test only");
        var batch = new MarketBatch("Test", "Delayed", [quote, quote, new("ABC", Today, 99)], [notice, notice]);
        var changes = AuthorizedFeed.Changes(book, batch);
        var sec = Assert.Single(changes.OfType<Security>());
        var price = Assert.Single(changes.OfType<Price>());
        var news = Assert.Single(changes.OfType<Item>());
        Assert.Equal("NEW", sec.Code);
        Assert.Equal("Example", sec.Name);
        Assert.Equal(900, price.Volume);
        Assert.Contains("Test", price.Source);
        Assert.Equal("Notice", news.Type);
        Assert.Equal("NEW", news.Code);
        Assert.Empty(book.Securities);
        Assert.Empty(book.Items);
        Assert.Equal(3, book.Prices.Count);
        book.Securities.Add(sec);
        book.Prices.Add(price);
        book.Items.Add(news);
        Assert.Empty(AuthorizedFeed.Changes(book, batch));
        Assert.Empty(book.Entries);
    }

    [Fact]
    public void InvalidFeedDoesNotPartiallyPostChanges()
    {
        var original = book.Prices.ToArray();
        var batch = new MarketBatch("Test", "Delayed", [new("NEW", Today, 1)]);
        Assert.Throws<InvalidDataException>(() => AuthorizedFeed.Changes(book, batch with { Source = "" }));
        Assert.Throws<InvalidDataException>(() => AuthorizedFeed.Changes(book, batch with { Prices = [] }));
        Assert.Throws<InvalidDataException>(() => AuthorizedFeed.Changes(book, batch with {
            Announcements = [new("ABC", "Test", Today, "Notice", "http://example.invalid/notice")] }));
        batch.Prices.Add(new("BAD", Today, -2));
        Assert.Throws<InvalidDataException>(() => AuthorizedFeed.Changes(book, batch));
        batch.Prices[^1] = new("FUTURE", DateTime.Now.AddDays(1), 2);
        Assert.Throws<InvalidDataException>(() => AuthorizedFeed.Changes(book, batch));
        Assert.Equal(original, book.Prices);
    }
}
