using System.Text;
using System.Text.Json;

namespace EquityFlow.Tests;

public sealed class CseTradeSummaryTests
{
    const long Stamp = 1704103200123;
    static readonly DateTime At = DateTimeOffset.FromUnixTimeMilliseconds(Stamp).LocalDateTime;
    static readonly string[] Codes = ["DEMO.N0000", "DEMO.X0000", "MOCK.N0000", "SYN.N0000", "TEST.N0000"];

    static MarketBatch Snapshot(int count = 5, long stamp = Stamp, decimal first = 10.125m)
    {
        decimal[] prices = [first, 11m, 9m, 8m, 13m];
        return CseTradeSummary.Parse(JsonSerializer.SerializeToUtf8Bytes(new
        {
            reqTradeSummery = Codes.Take(count).Select((symbol, i) =>
                new { symbol, price = prices[i], lastTradedTime = stamp })
        }));
    }

    static Book Portfolio()
    {
        var book = new Book
        {
            Portfolios = [new("Synthetic") { Id = "p" }],
            Accounts = [new("Test account") { Id = "a" }],
            Securities = Codes.Select(c => new Security(c, c)).ToList()
        };
        var deposit = new Entry { PortfolioId = "p", AccountId = "a", Date = At.AddDays(-3), Kind = Kind.Deposit, Amount = 200 };
        book.Entries.Add(deposit);
        foreach (string code in Codes)
            book.Entries.Add(deposit with { Id = code, Kind = Kind.Buy, Date = At.AddDays(-2), Amount = 0,
                Code = code, Quantity = 3, Price = 10, Fee = 0.125m, OtherFee = 0.025m });
        book.Entries.Add(deposit with { Id = "distribution", Kind = Kind.Dividend, State = State.Received,
            ToBank = true, Amount = 1.25m, Code = Codes[0], Date = At.AddDays(-1) });
        return book;
    }

    [Fact]
    public void FiveHoldingsRepriceInMemoryWithoutChangingCashOrDoubleCountingFeesAndBankDividend()
    {
        var saved = Portfolio();
        var before = saved.Entries.ToArray();
        var window = new LivePriceWindow();
        Snapshot Current() => Engine.Calculate(window.View(saved), At, "p", "a");
        var batch = Snapshot();
        Assert.Equal("Delay unknown", batch.Status);
        Assert.True(window.Apply(saved, batch, false));
        var valued = Current();
        Assert.Equal(5, valued.Holdings.Count);
        var voting = valued.Holdings.Single(h => h.Code == Codes[0]);
        Assert.Equal(At, voting.Quote!.Date);
        Assert.Equal(10.125m, voting.Price);
        Assert.Equal(0.225m, voting.Unrealized);
        Assert.Equal(11m, valued.Holdings.Single(h => h.Code == Codes[1]).Price);
        Assert.Equal(150.75m, valued.Cost);
        Assert.Equal(153.375m, valued.MarketValue);
        Assert.Equal(2.625m, valued.Unrealized);
        Assert.Equal(1.25m, valued.BankDividends);
        Assert.Equal(3.875m, valued.Profit);
        Assert.Equal(49.25m, valued.Cash);
        Assert.Equal(202.625m, valued.Equity);
        Assert.True(window.Apply(saved, Snapshot(1, Stamp + 1000, 7.125m), false));
        var changed = Current();
        Assert.Equal(-6.375m, changed.Unrealized);
        Assert.Equal(-5.125m, changed.Profit);
        Assert.Equal(valued.BuyingPower, changed.BuyingPower);
        Assert.False(window.Apply(saved, batch, false));
        Assert.Equal(changed.Profit, Current().Profit);
        Assert.Empty(saved.Prices);
        Assert.Equal(before, saved.Entries);
        Assert.Null(Engine.Calculate(saved, At).Profit);
    }

    [Fact]
    public void MissingFifthPriceLeavesTotalsUnknownAndHistoricalViewsExcludeNewerTrades()
    {
        var saved = Portfolio();
        var window = new LivePriceWindow();
        Assert.True(window.Apply(saved, Snapshot(4), false));
        var view = window.View(saved);
        var partial = Engine.Calculate(view, At);
        Assert.Equal(4, partial.Holdings.Count(h => h.Unrealized != null));
        Assert.Null(partial.MarketValue);
        Assert.Null(partial.Profit);
        Assert.True(window.Apply(saved, Snapshot(), false));
        view = window.View(saved);
        Assert.Null(Engine.Calculate(view, At.AddDays(-1)).MarketValue);
        var stale = Engine.Calculate(view, At.AddDays(1));
        Assert.All(stale.Holdings, h => Assert.Equal(At, h.Quote!.Date));
        Assert.Equal(5, stale.Warnings.Count);
    }

    [Fact]
    public void OnlyDatedLastTradesWithExactShareClassCanRevalueAHolding()
    {
        var batch = CseTradeSummary.Parse("""
            {"reqTradeSummery":[
              {"symbol":"DEMO","price":500,"lastTradedTime":1704103200123},
              {"symbol":"DEMO.X0000","price":9.123456789,"lastTradedTime":1704103200123},
              {"symbol":"DEMO.N0000","price":null,"previousClose":6,"lastTradedTime":1704103200123},
              {"symbol":"SYN.N0000","price":4.56},
              {"symbol":"MOCK.N0000","price":1.23,"lastTradedTime":0},
              {"symbol":"TEST.N0000","price":0,"lastTradedTime":1704103200123}
            ]}
            """u8);
        var saved = Portfolio();
        var window = new LivePriceWindow();
        Assert.True(window.Apply(saved, batch, false));
        var price = Assert.Single(window.View(saved).Prices);
        Assert.Equal("DEMO.X0000", price.Code);
        Assert.Equal(9.123456789m, price.Close);
        Assert.Equal(At, price.Date);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("<html>Unavailable</html>")]
    [InlineData("""{"reqTradeSummery":[]}""")]
    [InlineData("""{"reqTradeSummery":[null]}""")]
    [InlineData("""{"reqTradeSummery":[{"symbol":"S.N0000","price":1,"lastTradedTime":null}]}""")]
    [InlineData("""{"reqTradeSummery":[{"symbol":"S.N0000","price":1,"lastTradedTime":1704103200}]}""")]
    [InlineData("""{"reqTradeSummery":[{"symbol":"S.N0000","price":1,"lastTradedTime":9999999999999}]}""")]
    [InlineData("""{"reqTradeSummery":[{"symbol":"S.N0000","price":-1,"lastTradedTime":1704103200123}]}""")]
    [InlineData("""{"reqTradeSummery":[{"symbol":"S.N0000","price":1,"price":2,"lastTradedTime":1704103200123}]}""")]
    [InlineData("""{"reqTradeSummery":[{"symbol":"A","price":1,"lastTradedTime":1704103200123},{"symbol":"a","price":2,"lastTradedTime":1704103200123}]}""")]
    public void RejectsAmbiguousEmptyOrInvalidData(string json) =>
        Assert.Throws<InvalidDataException>(() => CseTradeSummary.Parse(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public async Task CancellationBeforeReadNeverNeedsNetwork()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new CseTradeSummary().ReadAsync(cancel.Token));
    }
}
