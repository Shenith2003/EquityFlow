namespace EquityFlow;

public static class Engine
{
    public static Schedule? Fees(Book book, string accountId, DateTime date) =>
        book.Schedules.Where(s => s.AccountId == accountId && s.Date.Date <= date.Date)
                      .OrderBy(s => s.Date).LastOrDefault();

    public static decimal Eligible(Book book, Entry e, Method method = Method.WeightedAverage)
    {
        var portfolio = book.Portfolios.Single(p => p.Id == e.PortfolioId);
        var at = e.ExDate?.Date.AddDays(-1) ?? e.RecordDate?.Date ?? e.Date.Date.AddDays(-1);
        var snapshot = Calculate(book, at, e.PortfolioId, e.AccountId, method, portfolio.Virtual);
        return snapshot.Holdings.Where(h => string.Equals(h.Code, e.Code, StringComparison.OrdinalIgnoreCase))
                                .Sum(h => h.Quantity);
    }

    public static Snapshot Calculate(Book book, DateTime asOf, string? portfolioId = null, string? accountId = null,
        Method method = Method.WeightedAverage, bool simulated = false)
    {
        var replay = new Replay(book, asOf, portfolioId, accountId, method, simulated);
        replay.Advance(asOf);
        return replay.Finish();
    }

    public static void Validate(Book book, Method method = Method.WeightedAverage)
    {
        var accounts = book.Accounts.Select(a => a.Id).ToHashSet();
        var portfolios = book.Portfolios.Select(p => p.Id).ToHashSet();
        if (!Enum.IsDefined(method)) throw new InvalidOperationException("Unknown cost method.");
        foreach (var fee in book.Schedules)
        {
            Calc.Validate(fee);
            if (!accounts.Contains(fee.AccountId) || fee.Date == default)
                throw new InvalidOperationException("Fee schedules require a broker account and effective date.");
        }
        if (book.Schedules.GroupBy(s => (s.AccountId, s.Date.Date)).Any(group => group.Count() > 1))
            throw new InvalidOperationException("Only one fee schedule can start per broker account per date.");
        if (book.Prices.Any(p => !Valid(p)))
            throw new InvalidOperationException("Check the quote's code, date, source, positive price and trading range.");

        var ids = new HashSet<string>();
        var imports = new HashSet<(string, string, string)>();
        foreach (var e in book.Entries)
        {
            if (!portfolios.Contains(e.PortfolioId) || !accounts.Contains(e.AccountId))
                throw Error(e, "Select a valid portfolio and broker account.");
            if (string.IsNullOrWhiteSpace(e.Id) || !ids.Add(e.Id)) throw Error(e, "Duplicate or missing record ID.");
            if (!string.IsNullOrEmpty(e.ImportKey) && !imports.Add((e.PortfolioId, e.AccountId, e.ImportKey)))
                throw Error(e, "Duplicate imported record.");
            if (e.Kind is Kind.TransferCash or Kind.TransferShares && !accounts.Contains(e.ToAccountId))
                throw Error(e, "Select a valid destination.");
        }
        Calculate(book, DateTime.MaxValue, method: method);
        Calculate(book, DateTime.MaxValue, method: method, simulated: true);
    }

    internal static bool Valid(Price p) =>
        !string.IsNullOrWhiteSpace(p.Code) && p.Date != default && !string.IsNullOrWhiteSpace(p.Source) &&
        p.Close > 0 && p.PreviousClose is not <= 0 && p.Volume is not < 0 && p.MarketCap is not < 0 && p.Open is not <= 0 &&
        p.High is not <= 0 && p.Low is not <= 0 && !(p.High < p.Close || p.High < p.Open ||
        p.Low > p.Close || p.Low > p.Open);

    internal static InvalidOperationException Error(Entry e, string message) =>
        new($"{e.Date:yyyy-MM-dd} {e.Kind} {e.Code} — {message}");
}

// A fresh replay owns all mutable state. No balances or lots are written back to Book.
internal sealed partial class Replay
{
    private readonly Book book;
    private readonly string? account;
    private readonly DateTime cutoff;
    private readonly Snapshot totals;
    private readonly Entry[] entries;
    private readonly Price[] prices;
    private readonly Dictionary<(string, string, string), Holding> positions = [];
    private readonly Dictionary<string, Price> latest = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Entry> seen = [];
    private readonly Dictionary<string, decimal> remaining = [];
    private int cursor, priceCursor;
    private decimal cash;

    internal Replay(Book book, DateTime end, string? portfolioId, string? accountId, Method method, bool simulated)
    {
        this.book = book;
        cutoff = end.Date;
        account = string.IsNullOrEmpty(accountId) ? null : accountId;
        totals = new() { Date = cutoff, Method = method };
        var selected = book.Portfolios.Where(p => p.Virtual == simulated &&
            (string.IsNullOrEmpty(portfolioId) || p.Id == portfolioId)).Select(p => p.Id).ToHashSet();
        // Replay across all brokers to preserve cost and acquisition history on transfers.
        entries = book.Entries.Where(e => selected.Contains(e.PortfolioId) && e.Date.Date <= cutoff)
            .OrderBy(e => e.Date).ThenBy(e => e.Sequence > 0 ? e.Sequence : long.MaxValue).ToArray();
        prices = book.Prices.Where(p => p.Date.Date <= cutoff && Engine.Valid(p)).OrderBy(p => p.Date).ToArray();
    }

    internal void Advance(DateTime date)
    {
        while (cursor < entries.Length && entries[cursor].Date.Date <= date.Date)
        {
            var e = entries[cursor++];
            if (seen.ContainsKey(e.Id)) throw Engine.Error(e, "Duplicate entry.");
            Apply(e);
            seen.Add(e.Id, e);
        }
        while (priceCursor < prices.Length && prices[priceCursor].Date.Date <= date.Date)
        {
            var price = prices[priceCursor++];
            latest[price.Code] = price;
        }
    }

    private bool Included(string accountId) => account == null || account == accountId;

    private Holding Position(Entry e, string? to = null, string? symbol = null)
    {
        string code = (symbol ?? e.Code).Trim().ToUpperInvariant();
        if (code.Length == 0) throw Engine.Error(e, "A security code is required.");
        var key = (e.PortfolioId, to ?? e.AccountId, code);
        if (!positions.TryGetValue(key, out var h))
        {
            h = new() { PortfolioId = e.PortfolioId, AccountId = key.Item2, Code = code, Method = totals.Method };
            positions.Add(key, h);
        }
        return h;
    }

    private void Post(Entry e, decimal amount, decimal gross, decimal external = 0,
        decimal allocated = 0, decimal realized = 0, decimal fees = 0, string? to = null, decimal dividend = 0)
    {
        string accountId = to ?? e.AccountId;
        if (!Included(accountId)) return;
        bool settled = e.Settlement is null || e.Settlement.Value.Date <= cutoff;
        cash += amount;
        if (settled) totals.Settled += amount;
        else
        {
            totals.Unsettled += amount;
            if (amount < 0) totals.Payables -= amount;
        }
        totals.Fees += fees;
        totals.Realized += realized;
        totals.Dividends += dividend;
        totals.Ledger.Add(new(e, accountId, amount, cash, allocated, realized, gross, fees, settled, external, dividend));
    }

    private Price? Quote(Holding h)
    {
        latest.TryGetValue(h.Code, out var quote);
        return quote?.Date.Date < h.QuoteCutoff ? null : quote;
    }

    internal IReadOnlyList<LedgerLine> Lines => totals.Ledger;
    internal IEnumerable<DateTime> Dates => entries.Select(e => e.Date.Date).Concat(prices.Select(p => p.Date.Date));

    // A transfer crossing a single-account reporting boundary is valued at the day's closing price.
    // The financial ledger continues to carry the original acquisition basis for both legs.
    internal decimal? Flow(LedgerLine line)
    {
        var e = line.Entry;
        if (account == null || e.Kind != Kind.TransferShares) return line.External;
        if (!latest.TryGetValue(e.Code, out var quote) || quote.Date.Date != e.Date.Date) return null;
        return (line.AccountId == e.AccountId ? -1 : 1) * e.Quantity * quote.Close;
    }

    internal Valuation Value(DateTime date)
    {
        decimal cost = 0;
        decimal? market = 0;
        bool complete = true;
        foreach (var h in positions.Values)
        {
            if (!Included(h.AccountId) || h.Quantity <= 0) continue;
            var quote = Quote(h);
            market += h.Quantity * quote?.Close;
            cost += h.Cost;
            if (quote?.Date.Date != date.Date) complete = false;
        }
        decimal? profit = market - cost + totals.Realized + totals.Dividends + totals.Interest - totals.Expenses;
        return new(date.Date, market + cash, profit, totals.Dividends, totals.NetCapital, complete);
    }

    internal Snapshot Finish()
    {
        totals.MarketValue = 0;
        foreach (var h in positions.Values.Where(x => Included(x.AccountId)))
        {
            totals.Holdings.Add(h);
            h.Quote = Quote(h);
            totals.Cost += h.Cost;
            totals.MarketValue += h.MarketValue;
            if (h.Quantity <= 0) continue;
            if (h.Price is null) totals.Warnings.Add($"{h.Code} has no usable price. Valuation is incomplete.");
            else if (h.Quote!.Date.Date < cutoff)
                totals.Warnings.Add($"{h.Code} uses a cached price from {h.Quote.Date:yyyy-MM-dd}.");
            if (Engine.Fees(book, h.AccountId, cutoff) is { } schedule)
                h.BreakEven = Calc.Target(h.Cost, h.Quantity, 0, schedule);
        }
        foreach (var h in totals.Holdings)
            h.AllocationPct = Calc.Percent(h.MarketValue, totals.MarketValue);
        foreach (var (id, qty) in remaining)
        {
            var e = seen[id];
            if (qty > 0 && e.Kind == Kind.Buy && e.State is State.Pending or State.PartiallyFilled && Included(e.AccountId))
                totals.Reserved += qty * e.Price + (e.Fee + e.OtherFee) * qty / e.Quantity;
        }
        if (totals.BuyingPower < 0) totals.Warnings.Add("Buying power is negative. Check settlements, funding and pending orders.");
        return totals;
    }
}
