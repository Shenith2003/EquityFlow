namespace EquityFlow.Tests;

public class EngineTests
{
    private static readonly DateTime Start = new(2025, 1, 1);
    private readonly Book book = new()
    {
        Portfolios = [new("P") { Id = "p" }, new("Other") { Id = "q" }, new("Paper", true) { Id = "v" }],
        Accounts = [new("A") { Id = "a" }, new("B") { Id = "b" }],
        Securities = [new("ABC", "ABC Ltd")]
    };

    private Entry Add(Kind kind, decimal amount = 0, decimal qty = 0, decimal price = 0,
        decimal fee = 0, int day = 0, string account = "a", string portfolio = "p",
        State state = State.Filled, string parent = "", string destination = "", decimal ratio = 0,
        int? settlement = null, bool bank = false, decimal tax = 0, decimal? received = null,
        decimal basis = 0, string newCode = "", decimal otherFee = 0)
    {
        var e = new Entry
        {
            PortfolioId = portfolio, AccountId = account, Kind = kind, State = state, Date = Start.AddDays(day),
            Amount = amount, Quantity = qty, Price = price, Fee = fee, OtherFee = otherFee,
            ParentId = parent, ToAccountId = destination, Ratio = ratio, Code = "ABC", NewCode = newCode,
            Settlement = settlement.HasValue ? Start.AddDays(settlement.Value) : null, Basis = basis,
            Tax = tax, Received = received, ToBank = bank, Sequence = book.Entries.Count + 1
        };
        book.Entries.Add(e);
        return e;
    }

    private Snapshot Read(int day = 0, string? p = null, string? a = null, Method m = Method.WeightedAverage,
        bool simulated = false) => Engine.Calculate(book, Start.AddDays(day), p, a, m, simulated);

    [Fact]
    public void ExactRegressionMatchesTheRequestedPartialSale()
    {
        Add(Kind.Deposit, 3000);
        var rate = new Schedule("a", Start, .01m, .01m);
        book.Schedules.Add(rate);
        Add(Kind.Buy, qty: 100, price: 25, fee: Calc.Fee(2500, rate));
        Assert.Equal(2525, Read().Cost);
        Assert.Equal(25.25m, Read().Holdings.Single().Average);
        Add(Kind.Sell, qty: 40, price: 30, fee: Calc.Fee(1200, rate, sell: true));
        book.Prices.Add(new("ABC", Start, 30, "Test"));
        var s = Read();
        var sale = s.Ledger.Last();
        Assert.Equal(1188, sale.Amount);
        Assert.Equal(1010, sale.Allocated);
        Assert.Equal(178, sale.Realized);
        Assert.Equal(60, s.Holdings.Single().Quantity);
        Assert.Equal(1515, s.Cost);
        Assert.Equal(285, s.Unrealized);
        Assert.Equal(463, s.Profit);
        Assert.Equal(3463, s.Equity);
        Assert.Equal(37, s.Fees);
        Assert.Equal(s.Equity - s.NetCapital, s.Profit);
        Assert.Equal(s.Cash, s.Ledger.Sum(x => x.Amount));
        Assert.Equal(100, s.Holdings.Single().AllocationPct);
    }

    [Fact]
    public void ReplayUsesChronologicalSequenceEvenAfterCorrection()
    {
        Add(Kind.Sell, qty: 5, price: 18, day: 2);
        Add(Kind.Buy, qty: 10, price: 10);
        Add(Kind.Buy, qty: 10, price: 20, day: 1);
        var weighted = Read(2);
        Assert.Equal(15, weighted.Holdings.Single().Average);
        Assert.Equal(15, weighted.Realized);
        Assert.Equal(225, weighted.Cost);
        var fifo = Read(2, m: Method.FIFO);
        Assert.Equal(40, fifo.Realized);
        Assert.Equal(250, fifo.Cost);
        Assert.Equal(70, Calc.Allocated(fifo.Holdings.Single(), 6));
        book.Entries[1] = book.Entries[1] with { Price = 8 };
        Assert.Equal(20, Read(2).Realized);
        Assert.Equal(210, Read(2).Cost);
        Assert.Equal(50, Read(2, m: Method.FIFO).Realized);
        Assert.Equal(80, Read().Cost);
    }

    [Theory]
    [InlineData(Method.FIFO)]
    [InlineData(Method.WeightedAverage)]
    public void FullLiquidationConsumesRoundingResidualAndAllFees(Method m)
    {
        Add(Kind.Buy, qty: 3, price: 7, fee: 1, otherFee: .25m);
        Add(Kind.Sell, qty: 1, price: 9, fee: .25m);
        Add(Kind.Sell, qty: 2, price: 9, fee: .4m, otherFee: .10m);
        var s = Read(m: m);
        Assert.Equal(0, s.Cost);
        Assert.Null(s.Holdings.Single().Average);
        Assert.Equal(0, s.Holdings.Single().Quantity);
        Assert.Equal(4, s.Realized);
        Assert.Equal(4, s.Cash);
        Assert.Equal(0, s.MarketValue);
        Assert.Equal(2, s.Fees);
        Assert.Null(s.ReturnPct);
        Assert.Null(s.YieldPct);
    }

    [Fact]
    public void SchedulesAreEffectiveDatedAndNeverRewriteFees()
    {
        var early = new Schedule("a", Start, .01m, .02m, 5, 2, .003m);
        var later = early with { Date = Start.AddDays(1), BuyRate = .03m };
        book.Schedules.AddRange([later, early]);
        Assert.Null(Engine.Fees(book, "a", Start.AddDays(-1)));
        Assert.Null(Engine.Fees(book, "b", Start));
        Assert.Equal(early, Engine.Fees(book, "a", Start));
        Assert.Equal(later, Engine.Fees(book, "a", Start.AddDays(1)));
        Assert.Equal(7, Calc.Fee(100, early));
        Assert.Equal(12, Calc.Fee(1000, early));
        Assert.Equal(22, Calc.Fee(1000, early, sell: true));
        Assert.Equal(32, Calc.Fee(10000, early, day: true));
        Add(Kind.Buy, qty: 20, price: 50, fee: 3.14159m);
        Assert.Equal(1003.14159m, Read(2).Cost);
    }

    [Fact]
    public void TargetAndAffordableInvertMinimumAndPercentageFees()
    {
        var rate = new Schedule("a", Start, .01m, .02m, 5, 2);
        Assert.Equal(10.7m, Calc.Target(100, 10, 0, rate));
        Assert.Equal(12.7m, Calc.Target(100, 10, 20, rate));
        Assert.Equal(100, Calc.Target(900, 10, 78, rate));
        Assert.Equal(0, Calc.Affordable(9, 3, rate));
        Assert.Equal(1, Calc.Affordable(10, 3, rate));
        Assert.Equal(100, Calc.Affordable(1012, 10, rate));
        Assert.Equal(99, Calc.Affordable(1011.99m, 10, rate));
        Assert.Null(Calc.Percent(100, 0));
        Assert.Null(Calc.Percent(null, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => Calc.Target(0, 0, 1, rate));
        Assert.Throws<InvalidOperationException>(() => Calc.Fee(100, rate with { SellRate = 1 }));
        Assert.Equal(122.11m, Calc.Compound(100, 10, .12m, 2));
    }

    [Fact]
    public void CashFlowsTransfersAndReconciliationNeverDuplicate()
    {
        Add(Kind.OpeningCash, 20);
        Add(Kind.Deposit, 1000);
        Add(Kind.Withdrawal, 100);
        Add(Kind.TransferCash, 150, destination: "b");
        Add(Kind.Fee, 3);
        Add(Kind.Tax, 2);
        Add(Kind.Correction, -10);
        Add(Kind.Interest, 9);
        var s = Read();
        Assert.Equal(914, s.Cash);
        Assert.Equal(900, s.NetCapital);
        Assert.Equal(4, s.Profit);
        Assert.Equal(764, Read(a: "a").Cash);
        Assert.Equal(150, Read(a: "b").Cash);
        Assert.Equal(0, s.Ledger.Where(x => x.Entry.Kind == Kind.TransferCash).Sum(x => x.External));
        Assert.Equal(s.Profit, s.Equity - s.Ledger.Sum(x => x.External));
        Assert.Equal(0, Read(a: "b").Deposits);
        Assert.Equal(0, Read(a: "b").Profit);
    }

    [Theory]
    [InlineData(Method.WeightedAverage, 150)]
    [InlineData(Method.FIFO, 100)]
    public void ShareTransferPreservesBasisAcquisitionOrderAndNoRealization(Method m, int basis)
    {
        Add(Kind.Buy, qty: 10, price: 10);
        Add(Kind.Buy, qty: 10, price: 20, day: 2);
        Add(Kind.Buy, qty: 10, price: 50, day: 1, account: "b");
        Add(Kind.TransferShares, qty: 10, destination: "b", day: 3);
        var s = Read(3, m: m);
        Assert.Equal(800, s.Cost);
        Assert.Equal(0, s.Realized);
        Assert.Equal(-800, s.Cash);
        var destination = Read(3, a: "b", m: m).Holdings.Single();
        Assert.Equal(500 + basis, destination.Cost);
        Assert.Equal(Start, destination.FirstPurchase);
        Assert.Equal(0, s.Ledger.Sum(x => x.External));
        Add(Kind.Sell, qty: 4, price: 25, day: 4, account: "b");
        Assert.Equal(m == Method.FIFO ? 60 : -30, Read(4, m: m).Realized);
    }

    [Fact]
    public void InterBrokerTransferMovesMarketValueAcrossSingleAccountPerformanceBoundary()
    {
        Add(Kind.Deposit, 100);
        Add(Kind.Buy, qty: 10, price: 10);
        Add(Kind.TransferShares, qty: 10, destination: "b", day: 1);
        book.Prices.Add(new("ABC", Start, 15, "Test"));
        var date = Start.AddDays(1);
        Assert.Null(Analytics.Measure(book, date, date, "p", "a").Profit);
        book.Prices.Add(new("ABC", date, 15, "Test"));
        Assert.Equal(0, Analytics.Measure(book, date, date, "p", "a").Profit);
        Assert.Equal(0, Analytics.Measure(book, date, date, "p", "b").Profit);
        Assert.Equal(0, Analytics.Measure(book, date, date).Profit);
        Assert.Equal(100, Read(1, a: "b").Cost);
    }

    [Fact]
    public void BankDividendBrokerDividendPartialAndExpectedAreDistinct()
    {
        Add(Kind.Dividend, 100, state: State.Received, tax: 10);
        Add(Kind.Dividend, 75, state: State.Received, bank: true, tax: 5);
        Add(Kind.Dividend, 30, state: State.PartiallyReceived, received: 12);
        Add(Kind.Dividend, 1000, state: State.Expected);
        var s = Read();
        Assert.Equal(102, s.Cash);
        Assert.Equal(172, s.Dividends);
        Assert.Equal(70, s.BankDividends);
        Assert.Equal(172, s.Profit);
        Assert.Equal(15, s.Taxes);
        Assert.Equal(3, s.Ledger.Count);
        Assert.Equal(s.Profit, s.Equity - s.Ledger.Sum(x => x.External));
        Add(Kind.Dividend, 100, state: State.PartiallyReceived, received: 100);
        Assert.Throws<InvalidOperationException>(() => Read());
    }

    [Fact]
    public void EligibilityUsesHistoryAndExDatePrecedence()
    {
        Add(Kind.OpeningShares, qty: 100, basis: 1000);
        Add(Kind.Sell, qty: 30, price: 10, day: 2);
        Add(Kind.Sell, qty: 30, price: 10, day: 4);
        var e = Add(Kind.Dividend, 100, state: State.Expected, day: 5) with { RecordDate = Start.AddDays(2) };
        Assert.Equal(70, Engine.Eligible(book, e));
        Assert.Equal(100, Engine.Eligible(book, e with { ExDate = Start.AddDays(2) }));
        Assert.Equal(40, Read(5).Holdings.Single().Quantity);
    }

    [Fact]
    public void PartialExecutionsRetainRemainderAndCancellationPreservesCompletedFills()
    {
        Add(Kind.Deposit, 2000);
        var order = Add(Kind.Buy, qty: 100, price: 10, fee: 10, state: State.PartiallyFilled);
        Assert.Equal(990, Read().BuyingPower);
        Assert.Empty(Read().Holdings);
        Add(Kind.Buy, qty: 40, price: 9, fee: 4, parent: order.Id);
        Add(Kind.Buy, qty: 20, price: 9, fee: 2, parent: order.Id);
        var s = Read();
        Assert.Equal(404, s.Reserved);
        Assert.Equal(546, s.Cost);
        Assert.Equal(1050, s.BuyingPower);
        book.Entries[1] = order with { State = State.Cancelled };
        Assert.Equal(1454, Read().BuyingPower);
        Assert.Equal(60, Read().Holdings.Single().Quantity);
        Add(Kind.Buy, qty: 41, price: 9, parent: order.Id);
        Assert.Throws<InvalidOperationException>(() => Read());
    }

    [Fact]
    public void PendingSaleLocksUnitsAndDisallowsOverselling()
    {
        Add(Kind.Buy, qty: 100, price: 10);
        var parent = Add(Kind.Sell, qty: 50, price: 20, state: State.Pending);
        Add(Kind.Sell, qty: 10, price: 21, parent: parent.Id);
        var h = Read().Holdings.Single();
        Assert.Equal(50, h.Available);
        Assert.Equal(40, h.Reserved);
        Assert.Equal(90, h.Quantity);
        Add(Kind.Sell, qty: 60, price: 20);
        Assert.Throws<InvalidOperationException>(() => Read());
        book.Entries[1] = parent with { State = State.Cancelled };
        Assert.Equal(30, Read().Holdings.Single().Available);
    }

    [Fact]
    public void PendingReceivablesCannotFundPurchasesUntilSettled()
    {
        Add(Kind.Deposit, 1000);
        Add(Kind.Buy, qty: 10, price: 20, settlement: 2);
        Add(Kind.Sell, qty: 5, price: 60, settlement: 3);
        var now = Read();
        Assert.Equal(100, now.Unsettled);
        Assert.Equal(1000, now.Settled);
        Assert.Equal(800, now.BuyingPower);
        Assert.Equal(300, Read(2).Unsettled);
        Assert.Equal(800, Read(2).BuyingPower);
        Assert.Equal(1100, Read(3).BuyingPower);
        Assert.Equal(0, Read(3).Unsettled);
    }

    [Theory]
    [InlineData(Method.FIFO)]
    [InlineData(Method.WeightedAverage)]
    public void ConfirmedShareActionsPreserveCostAndInvalidatePreActionQuote(Method m)
    {
        Add(Kind.Buy, qty: 10, price: 20);
        book.Prices.Add(new("ABC", Start, 20, "Test"));
        Add(Kind.Split, ratio: 3, state: State.Announced);
        Assert.Equal(10, Read(m: m).Holdings.Single().Quantity);
        Add(Kind.Split, ratio: 3, state: State.Confirmed, day: 1);
        Assert.Equal(30, Read(1, m: m).Holdings.Single().Quantity);
        Assert.Null(Read(1, m: m).Equity);
        Add(Kind.ReverseSplit, ratio: .5m, state: State.Confirmed, day: 2);
        Assert.Equal(15, Read(2, m: m).Holdings.Single().Quantity);
        Add(Kind.Bonus, qty: 5, state: State.Confirmed, day: 3);
        Assert.Equal(10, Read(3, m: m).Holdings.Single().Average);
        Add(Kind.Rights, qty: 3, price: 8, fee: 1, state: State.Confirmed, day: 4);
        Assert.Equal(225, Read(4, m: m).Cost);
        Assert.Equal(-225, Read(4, m: m).Cash);
        Add(Kind.Merger, ratio: .5m, newCode: "DEF", state: State.Confirmed, day: 5);
        var h = Read(5, m: m).Holdings.Single(x => x.Code == "DEF");
        Assert.Equal(11.5m, h.Quantity);
        Assert.Equal(225, h.Cost);
        Assert.Equal(0, h.Realized);
    }

    [Fact]
    public void ZeroQuantityRejectedAndNoImplicitCorporateConfirmation()
    {
        Add(Kind.Buy, qty: 0, price: 25);
        Assert.Throws<InvalidOperationException>(() => Engine.Validate(book));
        book.Entries.Clear();
        Add(Kind.Buy, qty: 10, price: 25);
        Add(Kind.Split, ratio: 2);
        Assert.Throws<InvalidOperationException>(() => Engine.Validate(book));
    }

    [Fact]
    public void MissingNegativeOrFutureQuotesNeverFillAnEarlierValuation()
    {
        Add(Kind.Buy, qty: 10, price: 10);
        book.Prices.Add(new("ABC", Start.AddDays(1), 15, "Test"));
        book.Prices.Add(new("ABC", Start, -1, "Test"));
        Assert.Throws<InvalidOperationException>(() => Engine.Validate(book));
        Assert.Null(Read().MarketValue);
        Assert.Null(Read().Profit);
        Assert.Null(Read().Equity);
        Assert.Equal(50, Read(1).Unrealized);
        Assert.Equal(50, Read(1).Holdings.Single().ReturnPct);
        Assert.NotEmpty(Read(2).Warnings);
    }

    [Fact]
    public void RealPortfolioBrokerAndSimulationAreIsolated()
    {
        Add(Kind.Deposit, 1);
        Add(Kind.Deposit, 2, account: "b");
        Add(Kind.Deposit, 4, portfolio: "q");
        Add(Kind.Deposit, 8, portfolio: "v");
        Assert.Equal(7, Read().Cash);
        Assert.Equal(8, Read(simulated: true).Cash);
        Assert.Equal(3, Read(p: "p").Cash);
        Assert.Equal(5, Read(a: "a").Cash);
        Assert.Equal(1, Read(p: "p", a: "a").Cash);
        Assert.Equal(0, Read(p: "v").Cash);
        Add(Kind.Sell, qty: 1, price: 25, portfolio: "v");
        Assert.Equal(7, Read().Cash);
        Assert.Throws<InvalidOperationException>(() => Engine.Validate(book));
    }

    [Fact]
    public void TimeWeightedChainDrawdownAndPeriodProfitRemoveExternalCapital()
    {
        Add(Kind.Deposit, 100);
        Add(Kind.Buy, qty: 10, price: 10);
        Add(Kind.Deposit, 20, day: 1);
        Add(Kind.Withdrawal, 20, day: 2);
        Add(Kind.Dividend, 10, bank: true, state: State.Received, day: 2);
        book.Prices.AddRange([new("ABC", Start, 10, "Test"), new("ABC", Start.AddDays(1), 7, "Test"),
            new("ABC", Start.AddDays(2), 11, "Test")]);
        var performance = Analytics.Measure(book, Start, Start.AddDays(2));
        Assert.True(performance.Complete);
        Assert.Equal(20, performance.Profit);
        Assert.Equal(-25, performance.DrawdownPct);
        Assert.Equal(16.667m, decimal.Round(performance.TwrPct!.Value, 3));
        Assert.Equal(3, performance.History.Count);
        var stale = Analytics.Measure(book, Start, Start.AddDays(3));
        Assert.False(stale.Complete);
        Assert.Null(stale.TwrPct);
        Assert.Null(stale.Profit);
        Assert.Null(stale.XirrPct);
    }

    [Fact]
    public void XirrUsesActualDaysAndNullableUndefinedValues()
    {
        Assert.Equal(10, Analytics.Xirr([(Start, -100), (Start.AddDays(365), 110)]));
        Assert.Equal(-20, Analytics.Xirr([(Start, -100), (Start.AddDays(365), 80)]));
        Assert.Equal(0, Analytics.Xirr([(Start, -100), (Start.AddDays(180), 20), (Start.AddDays(365), 80)]));
        Assert.Null(Analytics.Xirr([(Start, -100), (Start, 120)]));
        Assert.Null(Analytics.Xirr([(Start, 100)]));
    }
}
