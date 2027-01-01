namespace EquityFlow;

public static class Calc
{
    public static decimal? Percent(decimal? num, decimal? den) =>
        den is null or 0 ? null : num / den * 100m;

    internal static void Validate(Schedule schedule)
    {
        if (schedule.Minimum < 0 || schedule.Fixed < 0 ||
            schedule.BuyRate is < 0 or >= 1 || schedule.SellRate is < 0 or >= 1 ||
            schedule.DayRate is < 0 or >= 1)
            throw new InvalidOperationException("Rates must be from 0 to under 100% and charges cannot be negative.");
    }

    public static decimal Fee(decimal gross, Schedule schedule, bool sell = false, bool day = false)
    {
        Validate(schedule);
        ArgumentOutOfRangeException.ThrowIfNegative(gross);
        var rate = day ? schedule.DayRate ?? throw new InvalidOperationException("Set a day-trade rate first.")
                       : sell ? schedule.SellRate : schedule.BuyRate;
        return gross == 0 ? 0 : schedule.Fixed + Math.Max(schedule.Minimum, gross * rate);
    }

    // Invert both branches of net sale proceeds and take the binding lower bound.
    public static decimal Target(decimal cost, decimal qty, decimal profit, Schedule schedule)
    {
        Validate(schedule);
        ArgumentOutOfRangeException.ThrowIfNegative(cost);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(qty);
        decimal required = cost + profit + schedule.Fixed;
        return Math.Max(0, Math.Max(required + schedule.Minimum, required / (1 - schedule.SellRate))) / qty;
    }

    public static decimal Affordable(decimal budget, decimal price, Schedule schedule)
    {
        Validate(schedule);
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(price);
        decimal spend = budget - schedule.Fixed;
        decimal gross = Math.Min(spend - schedule.Minimum, spend / (1 + schedule.BuyRate));
        decimal shares = Math.Max(0, Math.Floor(gross / price));
        return shares * price + Fee(shares * price, schedule) > budget ? shares - 1 : shares;
    }

    // Use the active accounting method even for sale previews.
    internal static decimal Prorate(decimal amount, decimal units, decimal total) =>
        Math.Min(amount, decimal.Round(amount * units / total, 12, MidpointRounding.ToEven));

    public static decimal Allocated(Holding holding, decimal qty)
    {
        if (qty < 0 || qty > holding.Quantity)
            throw new InvalidOperationException("The selling quantity must be within the holding.");
        if (qty == 0) return 0;
        if (qty == holding.Quantity) return holding.Cost;
        if (holding.Method == Method.WeightedAverage)
            return Prorate(holding.Cost, qty, holding.Quantity);
        decimal result = 0;
        foreach (var lot in holding.Lots)
        {
            if (qty <= 0) break;
            result += qty >= lot.Quantity ? lot.Cost : Prorate(lot.Cost, qty, lot.Quantity);
            qty -= lot.Quantity;
        }
        return result;
    }

    public static decimal Compound(decimal start, decimal monthly, decimal annualRate, int months)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(annualRate, -1m);
        if (months is < 0 or > 1200) throw new ArgumentOutOfRangeException(nameof(months));
        for (int i = 0; i < months; i++) start += start * annualRate / 12m + monthly;
        return start;
    }
}
