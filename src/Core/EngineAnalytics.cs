namespace EquityFlow;

public sealed record Valuation(DateTime Date, decimal? Equity, decimal? Profit, decimal Dividends,
    decimal NetCapital, bool Complete);

public sealed record Performance(decimal? Profit, decimal? XirrPct, decimal? TwrPct, decimal? DrawdownPct,
    bool Complete, IReadOnlyList<Valuation> History);

public static class Analytics
{
    // Inclusive dates. Cash distributions and withdrawals are end-of-day outflows.
    public static Performance Measure(Book book, DateTime start, DateTime end, string? portfolioId = null,
        string? accountId = null, Method method = Method.WeightedAverage, bool simulated = false)
    {
        start = start.Date;
        end = end.Date;
        if (start > end) throw new InvalidOperationException("Start date must not be after end date.");
        var projection = new Replay(book, end, portfolioId, accountId, method, simulated);
        DateTime prior = start == DateTime.MinValue ? start : start.AddDays(-1);
        projection.Advance(prior);
        var opening = projection.Value(prior);
        var history = new List<Valuation>();
        var dates = projection.Dates.Where(d => d >= start).Append(start).Append(end).Distinct().Order();
        int i = projection.Lines.Count;
        decimal? last = opening.Equity;
        decimal chain = 1, high = 1, worst = 0;
        decimal capital = 0;
        bool complete = opening.Complete;
        bool validChain = true, invested = false, knownFlows = true;
        var flows = new List<(DateTime Date, decimal Amount)>();
        if (last is not null and not 0) flows.Add((prior, -last.Value));
        foreach (var date in dates)
        {
            projection.Advance(date);
            var current = projection.Value(date);
            history.Add(current);
            complete &= current.Complete;
            decimal incoming = 0, outgoing = 0;
            while (i < projection.Lines.Count)
            {
                var value = projection.Flow(projection.Lines[i++]);
                if (value == null)
                {
                    knownFlows = false;
                    complete = false;
                    continue;
                }
                decimal amount = value.Value;
                if (amount >= 0) incoming += amount;
                else outgoing -= amount;
            }
            capital += incoming - outgoing;
            if (incoming != outgoing) flows.Add((date, outgoing - incoming));
            var basis = last + incoming;
            var closing = current.Equity + outgoing;
            if (basis is > 0 && closing is >= 0)
            {
                invested = true;
                chain *= closing.Value / basis.Value;
                high = Math.Max(high, chain);
                worst = Math.Min(worst, chain / high - 1);
            }
            else if (basis != 0 || closing != 0) validChain = false;
            last = current.Equity;
        }

        if (last is not null and not 0) flows.Add((end, last.Value));
        bool boundaries = knownFlows && opening.Complete && history[^1].Complete;
        bool linked = invested && validChain && complete;
        return new(boundaries ? last - opening.Equity - capital : null, boundaries ? Xirr(flows) : null,
            linked ? (chain - 1) * 100 : null, linked ? worst * 100 : null, complete, history);
    }

    private static decimal Power(decimal x, int n)
    {
        decimal y = 1;
        while (n > 0)
        {
            if ((n & 1) != 0) y *= x;
            n >>= 1;
            if (n != 0) x *= x;
        }
        return y;
    }

    // ACT/365. Solve for the daily growth factor, avoiding non-integral powers and binary money.
    // Scale toward the nearest endpoint so discount factors remain between zero and one.
    public static decimal? Xirr(IEnumerable<(DateTime Date, decimal Amount)> flows)
    {
        var payments = flows.GroupBy(f => f.Date.Date)
            .Select(g => (Date: g.Key, Amount: g.Sum(v => v.Amount))).Where(x => x.Amount != 0)
            .OrderBy(x => x.Date).ToArray();
        if (payments.Length < 2 || payments[0].Amount >= 0 || payments[^1].Amount <= 0)
            return null;
        decimal Residual(decimal growth)
        {
            decimal sum = 0;
            foreach (var p in payments)
            {
                decimal weight = growth >= 1 ? Power(1 / growth, (p.Date - payments[0].Date).Days) :
                    Power(growth, (payments[^1].Date - p.Date).Days);
                sum += p.Amount * weight;
            }
            return sum;
        }

        // Reject multiple observed roots instead of choosing an arbitrary IRR.
        decimal[] probes = [0.9m, 0.98m, 0.995m, 0.999m, 0.9999m, 1, 1.0001m, 1.001m, 1.005m, 1.02m, 1.1m];
        decimal lower = probes[0], upper = probes[^1];
        bool crossed = false;
        for (int i = 0; i < probes.Length; ++i)
        {
            decimal residual = Residual(probes[i]);
            if (residual > 0 && crossed) return null;
            if (residual <= 0 && !crossed)
            {
                if (i == 0) return null;
                lower = probes[i - 1];
                upper = probes[i];
                crossed = true;
            }
        }
        if (!crossed) return null;
        for (int i = 0; i < 90; i++)
        {
            var mid = (lower + upper) / 2;
            if (mid == lower || mid == upper) break;
            decimal residual = Residual(mid);
            if (residual == 0) { lower = upper = mid; break; }
            if (residual > 0) lower = mid;
            else upper = mid;
        }
        return decimal.Round((Power((lower + upper) / 2, 365) - 1) * 100, 10, MidpointRounding.ToEven);
    }
}
