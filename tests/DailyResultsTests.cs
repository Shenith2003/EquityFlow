namespace EquityFlow.Tests;

public class DailyResultsTests
{
    private static readonly DateTime Day = new(2025, 1, 6);
    private const string Code = "SAMPLE.N0000";
    private readonly Book book = new()
    {
        Portfolios = [new("First") { Id = "p" }, new("Other") { Id = "q" }, new("Test", true) { Id = "v" }],
        Accounts = [new("One") { Id = "a" }, new("Two") { Id = "b" }]
    };

    private Entry Add(Kind kind, int day = 0, decimal qty = 0, decimal price = 0, decimal amount = 0,
        decimal fee = 0, decimal extra = 0, string code = Code, string account = "a", string portfolio = "p",
        State state = State.Filled, bool bank = false, decimal tax = 0, decimal ratio = 0)
    {
        var entry = new Entry
        {
            Kind = kind, Date = Day.AddDays(day), Quantity = qty, Price = price, Amount = amount,
            Fee = fee, OtherFee = extra, Code = code, AccountId = account, PortfolioId = portfolio,
            State = state, ToBank = bank, Tax = tax, Ratio = ratio, ToAccountId = "b"
        };
        book.Entries.Add(entry);
        return entry;
    }

    private (Snapshot Snapshot, DailyResults Daily) Read(string? p = null, string? a = null,
        bool paper = false, Method method = Method.WeightedAverage, int offset = 0)
    {
        var snapshot = Engine.Calculate(book, Day.AddDays(offset), p, a, method, paper);
        return (snapshot, DailyResults.Calculate(book, snapshot, p, a, paper));
    }

    [Fact]
    public void OfficialPreviousCloseTakesPrecedenceAndEarlierTicksAreNeverUsedAsOpening()
    {
        Add(Kind.Buy, -9, qty: 7, price: 10, fee: 0.25m);
        book.Prices.Add(new(Code, Day.AddDays(-1), 21, "Manual"));
        book.Prices.Add(new(Code, Day.AddHours(9), 19, "Tick"));
        book.Prices.Add(new(Code, Day.AddHours(10), 19.375m, "CSE daily", PreviousClose: 20));
        var (snapshot, day) = Read();
        var h = Assert.Single(snapshot.Holdings);
        Assert.Equal(new DayHolding(20, -0.625m, -3.125m, -4.375m), day.For(h));
        Assert.Equal(-4.375m, day.Profit);
        Assert.Equal(65.375m, h.Unrealized);
        var stale = Read(offset: 1);
        Assert.Null(stale.Daily.Profit);
        Assert.Null(stale.Daily.For(h).Change);
        Assert.Equal(-4.375m, day.For(stale.Snapshot.Holdings.Single()).Profit);
    }

    [Theory]
    [InlineData(Method.FIFO)]
    [InlineData(Method.WeightedAverage)]
    public void DailyNetIncludesTradesFeesAndIncomeOnceAndExcludesCapital(Method method)
    {
        Add(Kind.Buy, -8, qty: 10, price: 12, fee: 1);
        Add(Kind.Deposit, amount: 1000);
        Add(Kind.Withdrawal, amount: 200);
        Add(Kind.Buy, qty: 4, price: 22, fee: .4m, extra: .3m);
        Add(Kind.Sell, qty: 6, price: 24, fee: .5m, extra: .2m);
        Add(Kind.Buy, qty: 30, price: 8, state: State.Pending);
        Add(Kind.Dividend, amount: 5, state: State.Received, bank: true, tax: 1);
        Add(Kind.Dividend, amount: 3, state: State.Received);
        Add(Kind.Dividend, amount: 10, state: State.Expected);
        Add(Kind.Dividend, -3, amount: 6, state: State.Received);
        Add(Kind.Interest, amount: 1.10m);
        Add(Kind.Fee, amount: .25m);
        Add(Kind.Tax, amount: .05m);
        book.Prices.Add(new(Code, Day, 23, "Test", PreviousClose: 20));
        var (snapshot, day) = Read(method: method);
        // 8 × 23 + 143.30 − 88.70 − 10 × 20 = 38.60 trading profit.
        Assert.Equal(38.60m, day.For(snapshot.Holdings.Single()).Profit);
        Assert.Equal(46.40m, day.Profit);
    }

    [Fact]
    public void FirstDayPositionDoesNotNeedPreviousCloseForTradingProfit()
    {
        Add(Kind.Buy, qty: 2, price: 12, fee: .10m);
        book.Prices.Add(new(Code, Day, 14, "Manual"));
        var (snapshot, day) = Read();
        Assert.Equal(new DayHolding(null, null, null, 3.90m), day.For(snapshot.Holdings.Single()));
        Assert.Equal(3.90m, day.Profit);
    }

    [Fact]
    public void FullySoldAndRoundTripProfitsAreIncludedEvenWhenNoSharesRemain()
    {
        Add(Kind.Buy, -7, qty: 10, price: 12);
        Add(Kind.Sell, qty: 10, price: 17, fee: .15m);
        book.Prices.Add(new(Code, Day.AddDays(-1), 15, "Manual"));
        Add(Kind.Buy, qty: 1, price: 9, fee: .10m, code: "OTHER");
        Add(Kind.Sell, qty: 1, price: 11, fee: .20m, code: "OTHER");
        var (snapshot, day) = Read();
        Assert.All(snapshot.Holdings, h => Assert.Equal(0, h.Quantity));
        Assert.Equal(19.85m, day.For(snapshot.Holdings.Single(h => h.Code == Code)).Profit);
        Assert.Equal(21.55m, day.Profit);
    }

    [Fact]
    public void PartialCoverageKeepsKnownPositionsAndWithholdsAggregate()
    {
        Add(Kind.Buy, -5, qty: 3, price: 8);
        Add(Kind.Buy, -5, qty: 4, price: 9, code: "SAMPLE.X0000");
        book.Prices.Add(new(Code, Day.AddDays(-1), 10, "Manual"));
        book.Prices.Add(new(Code, Day, 12, "Manual"));
        book.Prices.Add(new("SAMPLE.X0000", Day.AddDays(1), 10, "Manual", PreviousClose: 8));
        var (snapshot, day) = Read();
        Assert.Equal(new DayHolding(10, 2, 20, 6), day.For(snapshot.Holdings.Single(h => h.Code == Code)));
        Assert.Null(day.For(snapshot.Holdings.Single(h => h.Code != Code)).Profit);
        Assert.Null(day.Profit);
    }

    [Theory]
    [InlineData(-3, 0, "Manual")]
    [InlineData(-1, 9, "Manual")]
    [InlineData(-1, 0, "Unsaved session • Feed")]
    [InlineData(-1, 0, "CSE daily")]
    [InlineData(0, 8, "Manual")]
    public void StalePricesAndIntradayObservationsAreNotSubstitutedForPreviousClose(int date, int hour, string source)
    {
        Add(Kind.Buy, -5, qty: 5, price: 8);
        book.Prices.Add(new(Code, Day.AddDays(date).AddHours(hour), 11, source));
        book.Prices.Add(new(Code, Day.AddHours(10), 12, "Test"));
        var (snapshot, day) = Read();
        Assert.Null(day.For(snapshot.Holdings.Single()).PreviousClose);
        Assert.Null(day.Profit);
    }

    [Fact]
    public void SameSymbolAcrossAccountsPortfoliosAndSimulationIsScoped()
    {
        Add(Kind.Buy, -7, qty: 1, price: 9);
        Add(Kind.Buy, -7, qty: 2, price: 9, account: "b");
        Add(Kind.Buy, -7, qty: 4, price: 9, portfolio: "q");
        Add(Kind.Buy, -7, qty: 8, price: 9, portfolio: "v");
        book.Prices.Add(new(Code, Day, 11, "Test", PreviousClose: 10));
        var (all, day) = Read();
        Assert.Equal(7m, day.Profit);
        Assert.All(all.Holdings, h => Assert.Equal(h.Quantity, day.For(h).Profit));
        Assert.Equal(3m, Read("p").Daily.Profit);
        Assert.Equal(5m, Read(a: "a").Daily.Profit);
        Assert.Equal(8m, Read("v", paper: true).Daily.Profit);
    }

    [Theory]
    [InlineData(Kind.Split)]
    [InlineData(Kind.TransferShares)]
    public void ChangedUnitsOrOwnershipRequireAnAdjustedReference(Kind kind)
    {
        Add(Kind.Buy, -4, qty: 5, price: 12);
        Add(kind, qty: 2, ratio: 2, state: State.Confirmed);
        book.Prices.Add(new(Code, Day, 9, "Test", PreviousClose: 18));
        var (snapshot, day) = Read();
        Assert.Null(day.Profit);
        Assert.All(snapshot.Holdings, h => Assert.Null(day.For(h).Profit));
    }
}
