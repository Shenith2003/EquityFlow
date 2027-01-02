namespace EquityFlow;

/// <summary>Propose the latest observed trade per date for currently owned CSE securities.</summary>
public static class CseHistory
{
    public const string Source = "CSE daily • Trade summary";

    public static Price[] Changes(Book saved, MarketBatch batch)
    {
        if (saved.Settings.GetValueOrDefault("Currency", "LKR") != "LKR") return [];

        // Validate the whole response, including repeated or conflicting timestamps, before
        // comparing it with the saved book. The normal feed parser converts UTC to local time.
        var incoming = AuthorizedFeed.Changes(new Book(), batch).OfType<Price>();
        var owned = Engine.Calculate(saved, DateTime.Today).Holdings
            .Where(h => h.Quantity > 0).Select(h => h.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        owned.IntersectWith(saved.Securities
            .Where(s => string.Equals(s.Exchange, "CSE", StringComparison.OrdinalIgnoreCase))
            .Select(s => s.Code));
        if (owned.Count == 0) return [];

        var history = saved.Prices.Where(p => owned.Contains(p.Code))
            .ToLookup(p => p.Code, StringComparer.OrdinalIgnoreCase);
        var changes = new List<Price>();
        foreach (var group in incoming.Where(p => owned.Contains(p.Code)).GroupBy(p => p.Code))
        {
            var price = group.MaxBy(p => p.Date)!;
            var existing = history[price.Code];
            var latest = existing.MaxBy(p => Local(p.Date));
            if (latest != null && Local(latest.Date) >= price.Date)
            {
                // A second response can supply the missing baseline without a newer trade.
                // Never revise a manual observation, even when it has exactly the same price.
                if (Local(latest.Date) == price.Date && latest.Source == Source && latest.Close == price.Close &&
                    latest.PreviousClose == null && price.PreviousClose.HasValue)
                    changes.Add(latest with { PreviousClose = price.PreviousClose });
                continue;
            }

            var daily = existing.SingleOrDefault(p => p.Source == Source && Local(p.Date).Date == price.Date.Date);
            changes.Add(price with
            {
                Id = daily?.Id ?? price.Id,
                Source = Source,
                PreviousClose = price.PreviousClose ?? daily?.PreviousClose
            });
        }
        return changes.ToArray();
    }

    static DateTime Local(DateTime date) => date.Kind == DateTimeKind.Utc ? date.ToLocalTime() : date;
}
