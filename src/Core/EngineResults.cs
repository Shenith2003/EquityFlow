namespace EquityFlow;

public sealed class Snapshot
{
    public DateTime Date { get; internal set; }
    public Method Method { get; internal set; }
    public List<Holding> Holdings { get; } = [];
    public List<LedgerLine> Ledger { get; } = [];
    public List<string> Warnings { get; } = [];
    public decimal Deposits { get; internal set; }
    public decimal Withdrawals { get; internal set; }
    public decimal Opening { get; internal set; }
    public decimal NetCapital => Deposits - Withdrawals;
    public decimal Cost { get; internal set; }
    public decimal Settled { get; internal set; }
    public decimal Unsettled { get; internal set; }
    public decimal Payables { get; internal set; }
    public decimal Reserved { get; internal set; }
    public decimal Cash => Settled + Unsettled;
    public decimal BuyingPower => Settled - Reserved - Payables;
    public decimal Realized { get; internal set; }
    public decimal Dividends { get; internal set; }
    public decimal BankDividends { get; internal set; }
    public decimal Fees { get; internal set; }
    public decimal Interest { get; internal set; }
    public decimal Taxes { get; internal set; }
    public decimal Expenses { get; internal set; }
    public decimal? MarketValue { get; internal set; }
    public decimal? Equity => MarketValue + Cash;
    public decimal? Unrealized => MarketValue - Cost;
    public decimal? Profit => Realized + Unrealized + Dividends + Interest - Expenses;
    public decimal? ReturnPct => Calc.Percent(Profit, Opening + Deposits);
    public decimal? YieldPct => Calc.Percent(Dividends, Cost);
}

public sealed class Holding
{
    public required string Code { get; init; }
    public required string PortfolioId { get; init; }
    public required string AccountId { get; init; }
    public decimal Quantity { get; internal set; }
    public decimal Available => Quantity - Reserved;
    public decimal Reserved { get; internal set; }
    public decimal Bought { get; internal set; }
    public decimal Sold { get; internal set; }
    public int Purchases { get; internal set; }
    public int Sales { get; internal set; }
    public decimal? Average => Quantity == 0 ? null : Cost / Quantity;
    public decimal Cost { get; internal set; }
    public Price? Quote { get; internal set; }
    public decimal? Price => Quote?.Close;
    public decimal? MarketValue => Quantity == 0 ? 0 : Quantity * Price;
    public decimal? BreakEven { get; internal set; }
    public decimal? Unrealized => MarketValue - Cost;
    public decimal? ReturnPct => Calc.Percent(Unrealized, Cost);
    public decimal Realized { get; internal set; }
    public decimal Dividends { get; internal set; }
    public decimal? Profit => Realized + Unrealized + Dividends;
    public decimal? AllocationPct { get; internal set; }
    public DateTime? FirstPurchase { get; internal set; }
    internal List<Lot> Lots { get; } = [];
    internal Method Method { get; init; }
    internal DateTime? QuoteCutoff { get; set; }
}

internal record Lot(DateTime Date, long Order, decimal Quantity, decimal Cost);

// Amount affects broker cash. External is signed capital crossing the scope of this view.
public sealed record LedgerLine(Entry Entry, string AccountId, decimal Amount, decimal Balance,
    decimal Allocated, decimal Realized, decimal Gross, decimal Fees, bool Settled, decimal External,
    decimal Dividend = 0);
