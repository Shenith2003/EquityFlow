namespace EquityFlow;

public enum Scenario
{
    ProfitTarget, BreakEven, AverageCost, Affordable, PartialSale, RiskReward, StopLoss,
    DividendYield, CompoundGrowth, PositionSize, ReturnOnInvestment, PriceChange, PortfolioValue,
    TransactionFees, RightsIssue
}

// All monetary inputs are decimal. UI percentages (e.g. 5 means 5%) use the Pct suffix.
public sealed record ScenarioInputs(
    Scenario Mode, Schedule Fees, Holding? Holding = null, decimal Quantity = 0, decimal Cost = 0,
    decimal Units = 0, decimal Price = 0, decimal? ProfitTarget = null, decimal Pct = 0, decimal Tick = .01m,
    decimal Budget = 0, decimal Stop = 0, decimal Dividend = 0, decimal Monthly = 0, decimal Months = 0,
    decimal Cash = 0, decimal Exit = 0);

public enum Metric
{
    BreakEven, Target, Gross, Charges, Proceeds, Profit, Return, PerShare, Allocated, Remaining,
    RemainingCost, Average, Capital, NewQuantity, NewAverage, BudgetLeft, Shares, Purchase, Sale, Risk,
    Reward, RewardRatio, Dividend, YieldCost, YieldMarket, Contributions, Final, Growth, Value, Equity, Change,
    RiskBudget, TargetGross, NewCost
}

public static class Scenarios
{
    public static Dictionary<Metric, decimal?> Run(ScenarioInputs s)
    {
        var r = new Dictionary<Metric, decimal?>();
        var fees = s.Fees;
        var qty = s.Holding?.Quantity ?? s.Quantity;
        var units = s.Units;
        var cost = s.Holding?.Cost ?? s.Cost;
        var price = s.Price;
        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
        Require(qty >= 0 && cost >= 0 && units >= 0 && price >= 0 && s.Budget >= 0 && s.Dividend >= 0,
            "Use nonnegative quantities, prices and amounts.");
        decimal Purchase(decimal q) => price * q + Calc.Fee(price * q, fees);
        decimal Net(decimal q, decimal exit) => q * exit - Calc.Fee(q * exit, fees, true);
        decimal RoundedUp(decimal exact) => Math.Ceiling(exact / s.Tick) * s.Tick;
        switch (s.Mode)
        {
            case Scenario.ProfitTarget:
            case Scenario.BreakEven:
            case Scenario.StopLoss:
            case Scenario.PartialSale:
                Require(units > 0 && units <= (s.Holding?.Available ?? qty), "Choose a positive sale quantity within available shares.");
                Require(s.Tick > 0, "Enter a positive price increment.");
                decimal allocated = s.Holding != null ? Calc.Allocated(s.Holding, units) :
                    units == qty ? cost : Calc.Prorate(cost, units, qty);
                decimal desired = s.Mode == Scenario.ProfitTarget ? s.ProfitTarget ?? (allocated * s.Pct / 100) : 0;
                Require(desired >= 0, "The target profit must be nonnegative.");
                var threshold = Calc.Target(allocated, units, desired, fees);
                var exit = s.Mode switch
                {
                    Scenario.StopLoss => s.Stop,
                    Scenario.PartialSale => price,
                    _ => RoundedUp(threshold)
                };
                Require(exit > 0, "Enter a positive exit price.");
                var gain = Net(units, exit) - allocated;
                r[Metric.Profit] = gain;
                r[Metric.Return] = Calc.Percent(gain, allocated);
                r[Metric.Target] = exit;
                r[Metric.BreakEven] = RoundedUp(Calc.Target(allocated, units, 0, fees));
                if (s.Mode == Scenario.ProfitTarget) r[Metric.TargetGross] = threshold * units;
                r[Metric.Gross] = units * exit;
                r[Metric.Charges] = Calc.Fee(units * exit, fees, true);
                r[Metric.Proceeds] = Net(units, exit);
                r[Metric.PerShare] = gain / units;
                r[Metric.Allocated] = allocated;
                r[Metric.Remaining] = qty - units;
                r[Metric.RemainingCost] = cost - allocated;
                break;
            case Scenario.AverageCost:
            case Scenario.RightsIssue:
                Require(units > 0 && price > 0, "Specify the additional shares and purchase price.");
                Require(s.Tick > 0, "Enter a positive price increment.");
                decimal newCost = cost + Purchase(units);
                r[Metric.NewAverage] = newCost / (qty + units);
                r[Metric.Average] = qty > 0 ? cost / qty : null;
                r[Metric.NewQuantity] = qty + units;
                r[Metric.NewCost] = newCost;
                r[Metric.Charges] = Calc.Fee(units * price, fees);
                r[Metric.Capital] = Purchase(units);
                r[Metric.BreakEven] = RoundedUp(Calc.Target(newCost, qty + units, 0, fees));
                break;
            case Scenario.Affordable:
            case Scenario.PositionSize:
                Require(price > 0, "Enter a positive purchase price.");
                decimal count = Calc.Affordable(s.Budget, price, fees);
                if (s.Mode == Scenario.PositionSize)
                {
                    Require(s.Stop > 0 && s.Stop < price && s.Pct is > 0 and <= 100, "Choose a stop below entry and risk between 0 and 100%.");
                    decimal limit = s.Budget * s.Pct / 100;
                    decimal lo = 0, hi = count;
                    while (lo < hi)
                    {
                        var mid = lo + Math.Ceiling((hi - lo) / 2);
                        if (Purchase(mid) - Net(mid, s.Stop) <= limit) lo = mid;
                        else hi = mid - 1;
                    }
                    count = lo;
                    r[Metric.RiskBudget] = limit;
                    r[Metric.Risk] = Purchase(count) - Net(count, s.Stop);
                }
                r[Metric.Shares] = count;
                r[Metric.Charges] = Calc.Fee(count * price, fees);
                r[Metric.Capital] = Purchase(count);
                r[Metric.BudgetLeft] = s.Budget - Purchase(count);
                break;
            case Scenario.RiskReward:
                Require(units > 0 && s.Stop > 0 && s.Stop < price && s.Exit > price,
                    "Choose a positive quantity with stop below entry and target above entry.");
                decimal loss = Purchase(units) - Net(units, s.Stop);
                decimal reward = Net(units, s.Exit) - Purchase(units);
                r[Metric.RewardRatio] = loss > 0 ? reward / loss : null;
                r[Metric.Risk] = loss;
                r[Metric.Reward] = reward;
                r[Metric.Capital] = Purchase(units);
                break;
            case Scenario.DividendYield:
                Require(qty > 0, "Enter the number of eligible shares.");
                r[Metric.Dividend] = qty * s.Dividend;
                r[Metric.YieldMarket] = Calc.Percent(s.Dividend, price);
                r[Metric.YieldCost] = Calc.Percent(qty * s.Dividend, cost);
                break;
            case Scenario.CompoundGrowth:
                Require(s.Months is >= 0 and <= 1200 && decimal.IsInteger(s.Months) && s.Monthly >= 0 && s.Pct >= -100,
                    "Use whole months from 0 to 1200, a nonnegative contribution and a rate of at least −100%.");
                var end = Calc.Compound(s.Budget, s.Monthly, s.Pct / 100, (int)s.Months);
                decimal contributions = s.Budget + s.Monthly * s.Months;
                r[Metric.Final] = end;
                r[Metric.Contributions] = contributions;
                r[Metric.Growth] = end - contributions;
                break;
            case Scenario.ReturnOnInvestment:
                Require(s.Exit >= 0, "Final net value cannot be negative.");
                var profit = s.Exit + s.Dividend - cost;
                r[Metric.Return] = Calc.Percent(profit, cost);
                r[Metric.Profit] = profit;
                break;
            case Scenario.PriceChange:
                Require(qty > 0, "Enter the number of shares.");
                r[Metric.Value] = qty * price;
                r[Metric.Profit] = qty * price - cost;
                r[Metric.Return] = Calc.Percent(qty * price - cost, cost);
                break;
            case Scenario.PortfolioValue:
                Require(s.Pct >= -100, "The equity market value cannot drop below zero.");
                var difference = s.Budget * s.Pct / 100;
                r[Metric.Equity] = s.Budget + s.Cash + difference;
                r[Metric.Value] = s.Budget + difference;
                r[Metric.Change] = difference;
                break;
            case Scenario.TransactionFees:
                Require(units > 0 && price > 0, "Specify quantity and execution price.");
                var gross = units * price;
                r[Metric.Gross] = gross;
                r[Metric.Purchase] = Calc.Fee(gross, fees);
                r[Metric.Sale] = Calc.Fee(gross, fees, true);
                r[Metric.Capital] = Purchase(units);
                r[Metric.Proceeds] = Net(units, price);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(s.Mode));
        }
        return r;
    }
}
