namespace EquityFlow;

public static class CsePolling
{
    // This is a request budget, not a trading calendar or an assertion that the exchange is open.
    // The initial check always runs. Slow down outside a generous weekday window in Colombo.
    public static int NextSeconds(DateTimeOffset now)
    {
        var local = now.ToOffset(TimeSpan.FromMinutes(330));
        if (local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return 3600;
        if (local.Hour is >= 9 and < 16) return 60;
        if (local.Hour == 8)
            return Math.Max(60, (int)(local.Date.AddHours(9) - local.DateTime).TotalSeconds);
        return 3600;
    }
}
