namespace EquityFlow;

public sealed record DayHolding(decimal? PreviousClose, decimal? Change, decimal? ChangePct, decimal? Profit);

/// <summary>Results for the snapshot date, in the same portfolio and account scope.</summary>
public sealed class DailyResults
{
    private readonly record struct Position(string Portfolio, string Account, string Code);
    private static Position Key(Holding h) => new(h.PortfolioId, h.AccountId, h.Code);
    private static readonly DayHolding Unknown = new(null, null, null, null);
    private readonly Dictionary<Position, DayHolding> rows = [];

    private DailyResults() { }
    public decimal? Profit { get; private set; }
    public DayHolding For(Holding holding) => rows.GetValueOrDefault(Key(holding), Unknown);

    public static DailyResults Calculate(Book book, Snapshot current, string? portfolioId = null,
        string? accountId = null, bool simulated = false)
    {
        var result = new DailyResults();
        var date = current.Date.Date;
        if (date == DateTime.MinValue) return result;
        var before = Engine.Calculate(book, date.AddDays(-1), portfolioId, accountId, current.Method, simulated);
        var opening = before.Holdings.ToDictionary(Key);
        var trades = new Dictionary<Position, decimal>();
        var unsupported = new HashSet<Position>();
        decimal? total = 0;
        foreach (var line in current.Ledger.Where(l => l.Entry.Date.Date == date))
        {
            var e = line.Entry;
            var key = new Position(e.PortfolioId, line.AccountId, e.Code.Trim().ToUpperInvariant());
            switch (e.Kind)
            {
                case Kind.Buy:
                case Kind.Sell:
                    // Posted execution proceeds and outlays already include all trade fees.
                    trades[key] = trades.GetValueOrDefault(key) + line.Amount;
                    break;
                case Kind.Dividend:
                    total += line.Dividend; // Also includes distributions paid directly to a bank.
                    break;
                case Kind.Fee:
                case Kind.Tax:
                case Kind.Interest:
                    total += line.Amount;
                    break;
                case Kind.OpeningShares:
                case Kind.TransferShares:
                case >= Kind.Split when e.Kind != Kind.NameChange:
                    // A change of units or ownership needs a separately adjusted reference.
                    unsupported.Add(key);
                    if (!string.IsNullOrWhiteSpace(e.NewCode))
                        unsupported.Add(key with { Code = e.NewCode.Trim().ToUpperInvariant() });
                    total = null;
                    break;
            }
        }

        foreach (var h in current.Holdings)
        {
            var key = Key(h);
            if (unsupported.Contains(key)) continue;
            var prior = opening.GetValueOrDefault(key);
            var units = prior?.Quantity ?? 0m;
            var quote = h.Quote?.Date.Date == date ? h.Quote : null;
            var previous = quote?.PreviousClose ?? StoredClose(prior?.Quote, before.Date);
            decimal? change = quote?.Close - previous;

            // Mark opening shares at the previous close, closing shares at today's price.
            // A same-day purchase needs no opening price. A full sale needs no closing price.
            decimal? start = units == 0 ? 0m : units * previous;
            decimal? end = h.Quantity == 0 ? 0m : h.Quantity * quote?.Close;
            var profit = end - start + trades.GetValueOrDefault(key);
            result.rows[key] = new(previous, change, Calc.Percent(change, previous), profit);
            total += profit;
        }
        result.Profit = total;
        return result;
    }

    // Use a dated close only on the exact prior calendar date. An arbitrary last tick
    // (including an automatic snapshot) cannot establish an official session close.
    private static decimal? StoredClose(Price? price, DateTime prior)
    {
        if (price == null || price.Date != prior ||
            price.Source.StartsWith("Unsaved session", StringComparison.OrdinalIgnoreCase) ||
            price.Source.StartsWith("CSE daily", StringComparison.OrdinalIgnoreCase) ||
            price.Source.Contains("CSE trade summary", StringComparison.OrdinalIgnoreCase)) return null;
        return price.Close;
    }
}
