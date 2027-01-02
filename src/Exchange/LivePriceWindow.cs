namespace EquityFlow;

/// <summary>Latest unsaved quotes for one open book. The caller owns the polling lifetime.</summary>
public sealed class LivePriceWindow
{
    readonly Dictionary<string, Price> quotes = new(StringComparer.OrdinalIgnoreCase);
    bool cseOnly;
    public int Count => quotes.Count;

    public bool Apply(Book saved, MarketBatch batch, bool fromFile, bool cse = false)
    {
        // Validate even unknown tickers and notices before changing the previous view.
        // An empty book also exposes conflicting duplicate quotes at saved timestamps.
        var changes = AuthorizedFeed.Changes(new Book(), batch, fromFile);
        bool changed = cse != cseOnly && Clear();
        cseOnly = cse;
        var savedTimes = SavedTimes(saved);
        changed |= Prune(savedTimes);
        var status = string.IsNullOrWhiteSpace(batch.Status) ? "Status unknown" : batch.Status.Trim();
        var source = $"Unsaved session • {(fromFile ? "File" : "Feed")} • {batch.Source.Trim()} • {status}";
        foreach (var price in changes.OfType<Price>())
        {
            if (!savedTimes.TryGetValue(price.Code, out var savedAt) || price.Date <= savedAt) continue;
            if (quotes.TryGetValue(price.Code, out var prior) && price.Date <= prior.Date) continue;
            quotes[price.Code] = price with { Source = source };
            changed = true;
        }
        return changed;
    }

    public Book View(Book saved)
    {
        if (quotes.Count == 0) return saved;
        Prune(SavedTimes(saved));
        if (quotes.Count == 0) return saved;
        return new Book
        {
            Prices = [.. saved.Prices, .. quotes.Values],
            Securities = saved.Securities, Portfolios = saved.Portfolios, Accounts = saved.Accounts,
            Entries = saved.Entries, Schedules = saved.Schedules, Items = saved.Items, Settings = saved.Settings
        };
    }

    public bool Clear()
    {
        if (quotes.Count == 0) return false;
        quotes.Clear();
        return true;
    }

    Dictionary<string, DateTime> SavedTimes(Book saved)
    {
        // Full ticker equality only. Voting and non-voting lines can share the same root.
        var times = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        if (cseOnly && saved.Settings.GetValueOrDefault("Currency","LKR") != "LKR") return times;
        foreach (var security in saved.Securities)
            if (!cseOnly || string.Equals(security.Exchange, "CSE", StringComparison.OrdinalIgnoreCase))
                times[security.Code] = DateTime.MinValue;
        foreach (var price in saved.Prices)
            if (times.TryGetValue(price.Code, out var latest) && price.Date > latest)
                times[price.Code] = price.Date;
        return times;
    }

    bool Prune(Dictionary<string, DateTime> savedTimes)
    {
        int before = quotes.Count;
        foreach (var (code, price) in quotes)
            if (!savedTimes.TryGetValue(code, out var latest) || latest >= price.Date)
                quotes.Remove(code);
        return before != quotes.Count;
    }
}
