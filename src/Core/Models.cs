namespace EquityFlow;

public enum Kind { Deposit, Withdrawal, OpeningCash, TransferCash, Fee, Tax, Interest, Correction, Buy, Sell, OpeningShares, TransferShares, Dividend, Split, ReverseSplit, Bonus, Rights, StockDividend, Consolidation, SymbolChange, NameChange, Merger, Acquisition, Delisting, Adjustment }
public enum State { Draft, Pending, PartiallyFilled, Filled, Cancelled, Rejected, Announced, Expected, PartiallyReceived, Received, Confirmed }
public enum Method { WeightedAverage, FIFO }

public abstract record Entity
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
}
public record Portfolio(string Name, bool Virtual = false, string Strategy = "") : Entity;
public record Account(string Name, string Broker = "", string Reference = "", bool Active = true) : Entity;
public record Security(string Code, string Name, string Sector = "", string Class = "", string Exchange = "CSE", string Notes = "", string Tags = "") : Entity;
public record Price(string Code, DateTime Date, decimal Close, string Source, decimal? Open = null, decimal? High = null, decimal? Low = null, decimal? Volume = null, decimal? MarketCap = null, decimal? PreviousClose = null) : Entity;
public record Schedule(string AccountId, DateTime Date, decimal BuyRate, decimal SellRate, decimal Minimum = 0, decimal Fixed = 0, decimal? DayRate = null) : Entity;

// One execution per event. ParentId links fills to their order or a reinvestment to a dividend.
public record Entry : Entity
{
    public long Sequence { get; init; }
    public string PortfolioId { get; init; } = "";
    public string AccountId { get; init; } = "";
    public string ToAccountId { get; init; } = "";
    public Kind Kind { get; init; }
    public State State { get; init; } = State.Filled;
    public DateTime Date { get; init; }
    public DateTime? Ordered { get; init; }
    public DateTime? Settlement { get; init; }
    public string Code { get; init; } = "";
    public string NewCode { get; init; } = "";
    public decimal Quantity { get; init; }
    public decimal Price { get; init; }
    public decimal Fee { get; init; }
    public decimal OtherFee { get; init; }
    public decimal Amount { get; init; }
    public decimal Tax { get; init; }
    public decimal? Received { get; init; }
    public bool ToBank { get; init; }
    public decimal Ratio { get; init; }
    public decimal Basis { get; init; }
    public decimal? Eligible { get; init; }
    public DateTime? Announcement { get; init; }
    public DateTime? ExDate { get; init; }
    public DateTime? RecordDate { get; init; }
    public DateTime? Due { get; init; }
    public string Category { get; init; } = "";
    public string Reference { get; init; } = "";
    public string Contract { get; init; } = "";
    public string ParentId { get; init; } = "";
    public string Notes { get; init; } = "";
    public string Attachment { get; init; } = "";
    public string ImportKey { get; init; } = "";
}

// Auxiliary records (journal, research, watch, targets, alerts, goals, reconciliation, notifications).
public record Item(string Type, string Name, string PortfolioId = "", string AccountId = "", string Code = "", DateTime? Date = null, DateTime? Due = null, decimal? Value = null, decimal? Target = null, string Category = "", string Notes = "", string Tags = "", string Link = "", string Attachment = "", int Priority = 0, bool Disabled = false) : Entity;

public class Book
{
    public List<Portfolio> Portfolios { get; init; } = [];
    public List<Account> Accounts { get; init; } = [];
    public List<Security> Securities { get; init; } = [];
    public List<Price> Prices { get; init; } = [];
    public List<Schedule> Schedules { get; init; } = [];
    public List<Entry> Entries { get; init; } = [];
    public List<Item> Items { get; init; } = [];
    public Dictionary<string,string> Settings { get; init; } = [];
}
