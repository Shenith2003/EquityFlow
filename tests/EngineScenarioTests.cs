namespace EquityFlow.Tests;

public class EngineScenarioTests
{
    static readonly Schedule Fees = new("account", new(2025, 1, 1), .01m, .01m);
    static ScenarioInputs Inputs(Scenario mode) => new(mode, Fees, Quantity: 100, Cost: 2525,
        Units: 40, Price: 30, Pct: 10, Budget: 3000, Stop: 20, Dividend: 2, Monthly: 100,
        Months: 36, Cash: 500, Exit: 40);

    [Fact]
    public void ProfitTargetRoundsUpAndRespectsCashOverride()
    {
        var input = Inputs(Scenario.ProfitTarget);
        var answer = Scenarios.Run(input);
        Assert.Equal(28.06m, answer[Metric.Target]);
        Assert.Equal(25.51m, answer[Metric.BreakEven]);
        Assert.True(answer[Metric.Profit] >= 101);
        var cash = Scenarios.Run(input with { ProfitTarget = 178 });
        Assert.Equal(30, cash[Metric.Target]);
        Assert.Equal(178, cash[Metric.Profit]);
        Assert.Equal(4.45m, cash[Metric.PerShare]);
        Assert.Equal(30, Scenarios.Run(input with { ProfitTarget = 177.99m, Tick = 1 })[Metric.Target]);
        Assert.Equal(25.51m, Scenarios.Run(Inputs(Scenario.BreakEven))[Metric.Target]);
    }

    [Fact]
    public void PartialSaleStopAndFeeOutputsMatchLedger()
    {
        var answer = Scenarios.Run(Inputs(Scenario.PartialSale));
        Assert.Equal(178, answer[Metric.Profit]);
        Assert.Equal(1188, answer[Metric.Proceeds]);
        Assert.Equal(60, answer[Metric.Remaining]);
        Assert.Equal(1515, answer[Metric.RemainingCost]);
        Assert.Equal(-218, Scenarios.Run(Inputs(Scenario.StopLoss))[Metric.Profit]);
        var fees = Scenarios.Run(Inputs(Scenario.TransactionFees));
        Assert.Equal(12, fees[Metric.Sale]);
        Assert.Equal(1212, fees[Metric.Capital]);
        Assert.Throws<InvalidOperationException>(() => Scenarios.Run(Inputs(Scenario.PartialSale) with { Units = 101 }));
    }

    [Theory]
    [InlineData(Scenario.AverageCost)]
    [InlineData(Scenario.RightsIssue)]
    public void AverageCostAndRightsIncludeAdditionalCharges(Scenario mode)
    {
        var answer = Scenarios.Run(Inputs(mode));
        Assert.Equal(3737, answer[Metric.NewCost]);
        Assert.Equal(140, answer[Metric.NewQuantity]);
        Assert.Equal(25.25m, answer[Metric.Average]);
        Assert.Equal(3737m / 140m, answer[Metric.NewAverage]);
    }

    [Fact]
    public void RiskSizingIncludesBothFeesAndBudgetConstraints()
    {
        var answer = Scenarios.Run(Inputs(Scenario.PositionSize));
        Assert.Equal(28, answer[Metric.Shares]);
        Assert.Equal(294, answer[Metric.Risk]);
        Assert.Equal(300, answer[Metric.RiskBudget]);
        var risk = Scenarios.Run(Inputs(Scenario.RiskReward));
        Assert.Equal(420, risk[Metric.Risk]);
        Assert.Equal(372, risk[Metric.Reward]);
        var affordable = Scenarios.Run(Inputs(Scenario.Affordable));
        Assert.Equal(99, affordable[Metric.Shares]);
        Assert.Equal(.3m, affordable[Metric.BudgetLeft]);
    }

    [Fact]
    public void IncomeGrowthPriceAndReturnScenariosAreSeparated()
    {
        Assert.Equal(200, Scenarios.Run(Inputs(Scenario.DividendYield))[Metric.Dividend]);
        var compound = Scenarios.Run(Inputs(Scenario.CompoundGrowth) with { Pct = 0 });
        Assert.Equal(6600, compound[Metric.Final]);
        var roi = Scenarios.Run(Inputs(Scenario.ReturnOnInvestment) with { Exit = 3000 });
        Assert.Equal(477, roi[Metric.Profit]);
        var market = Scenarios.Run(Inputs(Scenario.PriceChange));
        Assert.Equal(475, market[Metric.Profit]);
        var portfolio = Scenarios.Run(Inputs(Scenario.PortfolioValue));
        Assert.Equal(3800, portfolio[Metric.Equity]);
        Assert.Equal(300, portfolio[Metric.Change]);
    }
}
