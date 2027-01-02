namespace EquityFlow.Tests;

public sealed class LivePriceWindowTests
{
    const string Code = "SAMPLE.N0000";
    const string Other = "SAMPLE.X0000";
    static readonly DateTime At = new(2025, 2, 12, 10, 15, 30);
    readonly LivePriceWindow window = new();
    readonly Book saved = new()
    {
        Securities = [new(Code, "Synthetic voting"), new(Other, "Synthetic non-voting")],
        Prices = [new(Code, At.AddDays(-1), 10.125m, "Manual")],
        Portfolios = [new("Synthetic") { Id = "p" }],
        Accounts = [new("Test broker") { Id = "a" }],
        Entries = [new() { PortfolioId = "p", AccountId = "a", Date = At.AddDays(-2),
            Kind = Kind.Buy, Code = Code, Quantity = 3m, Price = 10m }]
    };

    static MarketBatch Batch(params Quote[] prices) => new("Test provider", "Delayed", [.. prices]);

    [Fact]
    public void CseSessionDoesNotRepriceOtherExchangesOrCurrencies()
    {
        saved.Securities[1] = saved.Securities[1] with { Exchange="Elsewhere" };
        var batch = Batch(new Quote(Code, At, 12m), new Quote(Other, At, 19m));
        Assert.True(window.Apply(saved, batch, false, cse:true));
        Assert.Equal(Code, Assert.Single(window.View(saved).Prices.Skip(1)).Code);
        saved.Settings["Currency"]="USD";
        Assert.Same(saved, window.View(saved));
        Assert.False(window.Apply(saved, batch, false, cse:true));
        Assert.Equal(0,window.Count);
    }

    [Fact]
    public void ExactShareClassesOnlyAndNoChangesToSavedRows()
    {
        Assert.Same(saved, window.View(saved));
        Assert.False(window.Apply(saved, Batch(new Quote("SAMPLE", At, 2), new Quote("SAMPLE.N0001", At, 3)), false));
        var batch = Batch(new Quote(" sample.n0000 ", At, 10.123456789m, 10m, 11m, 9m, 321m, 123456.78m,
            Name: "Replacement name"), new Quote("UNKNOWN", At, 20m)) with
        {
            Announcements = [new(Code, "Example", At, "Event", "https://example.invalid")]
        };
        Assert.True(window.Apply(saved, batch, false));
        var view = window.View(saved);
        Assert.NotSame(saved.Prices, view.Prices);
        Assert.Same(saved.Prices[0], view.Prices[0]);
        Assert.Same(saved.Entries, view.Entries);
        Assert.Same(saved.Securities, view.Securities);
        Assert.Same(saved.Items, view.Items);
        Assert.Empty(saved.Items);
        Assert.Equal(2, saved.Securities.Count);
        Assert.Equal("Synthetic voting", saved.Securities[0].Name);
        Assert.Equal(1, window.Count);
        var current = Assert.Single(view.Prices.Skip(1));
        Assert.Equal(Code, current.Code);
        Assert.Equal(At, current.Date);
        Assert.Equal(10.123456789m, current.Close);
        Assert.Equal(321m, current.Volume);
        Assert.Equal(123456.78m, current.MarketCap);
        Assert.Equal("Unsaved session • Feed • Test provider • Delayed", current.Source);
        Assert.Single(saved.Prices);
    }

    [Fact]
    public void DuplicatesLateTicksAndPartialSnapshotsNeverReplaceANewerQuote()
    {
        var newer = new Quote(Code, At.AddMinutes(1), 13m);
        var early = new Quote(Code, At, 11m);
        Assert.True(window.Apply(saved, Batch(newer, early, newer), true));
        Assert.False(window.Apply(saved, Batch(early), true));
        Assert.False(window.Apply(saved, Batch(newer with { Close = 99m }), true));
        Assert.True(window.Apply(saved, Batch(new Quote(Other, At, 22m)), true));
        Assert.Equal(2, window.Count);
        var quotes = window.View(saved).Prices.Skip(1).ToDictionary(p => p.Code);
        Assert.Equal(13m, quotes[Code].Close);
        Assert.Equal(22m, quotes[Other].Close);
        Assert.Contains("File", quotes[Other].Source);
        Assert.True(window.Apply(saved, Batch(new Quote(Code, At.AddMinutes(2), 14m)), false));
        Assert.Equal(2, window.Count);
        Assert.Equal(14m, window.View(saved).Prices.Single(p => p.Date > At).Close);
        Assert.True(window.Clear());
        Assert.False(window.Clear());
        Assert.Same(saved, window.View(saved));
    }

    [Fact]
    public void FailureAnywhereInTheBatchPreservesThePriorWindow()
    {
        window.Apply(saved, Batch(new Quote(Code, At, 12m)), false);
        var current = window.View(saved).Prices.Last();
        var next = new Quote(Code, At.AddSeconds(1), 13m);
        var duplicate = new Quote(Code, saved.Prices[0].Date, 11m);
        foreach (var broken in new[]
        {
            Batch(next, new Quote("UNKNOWN", At, -1m)),
            Batch(next, duplicate, duplicate with { Close = 14m }),
            Batch(next) with { Announcements = [new(Code, "Title", At, "Notice", "http://example.invalid")] }
        })
        {
            Assert.Throws<InvalidDataException>(() => window.Apply(saved, broken, false));
            Assert.Same(current, window.View(saved).Prices.Last());
            Assert.Equal(1, window.Count);
        }
    }

    [Fact]
    public void PersistedOrRemovedSymbolsLeaveNoHiddenQuotes()
    {
        Assert.False(window.Apply(saved, Batch(new Quote(Code, saved.Prices[0].Date, 99m)), false));
        window.Apply(saved, Batch(new Quote(Code, At, 12m), new Quote(Other, At, 18m)), false);
        saved.Prices.Add(new(Code, At, 15m, "Manual correction"));
        saved.Securities.RemoveAll(s => s.Code == Other);
        Assert.Same(saved, window.View(saved));
        Assert.Equal(0, window.Count);
        saved.Securities.Add(new(Other, "Recreated"));
        Assert.False(window.Apply(saved, Batch(new Quote(Code, At.AddMinutes(-1), 11m)), false));
        Assert.Same(saved, window.View(saved));
        window.Apply(saved, Batch(new Quote(Code, At.AddMinutes(1), 16m)), false);
        saved.Prices.Add(new(Code, At.AddMinutes(2), 17m, "Later"));
        Assert.True(window.Apply(saved, Batch(new Quote(Code, At, 12m)), false));
        Assert.Same(saved, window.View(saved));
    }

    [Fact]
    public void ValuationUsesTheOriginalQuoteTimeAndHonorsHistoricalCutoffs()
    {
        window.Apply(saved, Batch(new Quote(Code, At, 10.123456789m)), true);
        var view = window.View(saved);
        Assert.Equal(30.375m, Engine.Calculate(view, At.AddDays(-1)).MarketValue);
        Assert.Equal(30.370370367m, Engine.Calculate(view, At).MarketValue);
        Assert.Equal(30.375m, Engine.Calculate(saved, At).MarketValue);
    }
}
