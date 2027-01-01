using System.Globalization;
using System.Windows.Automation;
using static EquityFlow.Scenario;

namespace EquityFlow;

public partial class Shell
{
    FrameworkElement CalculatorPage()
    {
        var choices = Enum.GetValues<Scenario>();
        string ModeLabel(Scenario mode) => mode switch
        {
            ProfitTarget => L("Profit target", "ලාභ ඉලක්කය"),
            BreakEven => L("Break-even price", "සමතුලිත මිල"),
            AverageCost => L("Average down or up", "සාමාන්‍ය මිල වෙනස් වීම"),
            Affordable => L("Maximum affordable shares", "මිලදී ගත හැකි උපරිම කොටස්"),
            PartialSale => L("Partial sale", "කොටස්වලින් කොටසක් විකිණීම"),
            RiskReward => L("Risk and reward", "අවදානම හා ප්‍රතිලාභය"),
            StopLoss => L("Stop-loss scenario", "පාඩුව සීමා කිරීම"),
            DividendYield => L("Dividend yield", "ලාභාංශ ප්‍රතිලාභය"),
            CompoundGrowth => L("Compound growth", "සංයුක්ත වර්ධනය"),
            PositionSize => L("Position size", "ආයෝජනයේ ප්‍රමාණය"),
            ReturnOnInvestment => L("Return on investment", "ආයෝජන ප්‍රතිලාභය"),
            PriceChange => L("What-if share price", "කොටස් මිල වෙනස් වුවහොත්"),
            PortfolioValue => L("Portfolio value simulator", "ආයෝජන කළඹේ අගය"),
            TransactionFees => L("Transaction fees", "ගනුදෙනු ගාස්තු"),
            RightsIssue => L("Rights issue", "හිමිකම් නිකුතුව"),
            _ => mode.ToString()
        };

        var holdings = snap.Holdings.Where(h => h.Quantity > 0).OrderBy(h => h.Code).ToArray();
        var scenarios = Pick(choices.Select(ModeLabel));
        var holding = Pick(holdings.Select(h => $"{h.Code}   ·   {vm.Port(h.PortfolioId)}   /   {vm.Broker(h.AccountId)}")
            .Prepend(L("Manual inputs", "අතින් ඇතුළත් කරන්න")));
        if (holdings.Length > 0) holding.SelectedIndex = 1;
        AutomationProperties.SetName(scenarios, L("Calculator", "ගණක යන්ත්‍රය"));
        AutomationProperties.SetName(holding, L("Holding", "කොටස් හිමිකම"));
        var inputs = Col();
        var results = Col();
        var output = Card(results);
        output.VerticalAlignment = VerticalAlignment.Top;
        var top = Card(Col(Split(Col(Txt(L("Calculator", "ගණක යන්ත්‍රය"), 12, "Soft", true).Gap(bottom: 5), scenarios),
            Col(Txt(L("Holding or manual inputs", "හිමිකම හෝ අතින් ඇතුළත් කරන්න"), 12, "Soft", true).Gap(bottom: 5), holding)),
            Txt(L("Hypothetical only. Changing these values never records a trade.",
                "මෙය උපකල්පනයක් පමණි. කිසිදු ගනුදෙනුවක් සටහන් නොවේ."), 12, "Accent").Gap(top: 10)));
        scenarios.SelectionChanged += (_, _) => Rebuild();
        holding.SelectionChanged += (_, _) => Rebuild();
        Rebuild();
        return Col(top.Gap(bottom: 14), Split(Card(inputs), output, 1.08));

        void Rebuild()
        {
            inputs.Children.Clear();
            var mode = choices[scenarios.SelectedIndex];
            bool needsHolding = mode is not (CompoundGrowth or PortfolioValue or ReturnOnInvestment);
            holding.IsEnabled = needsHolding;
            Holding? h = needsHolding && holding.SelectedIndex > 0 ? holdings[holding.SelectedIndex - 1] : null;
            var target = h == null ? null : vm.Items("Target").FirstOrDefault(t => t.Code == h.Code &&
                t.PortfolioId == h.PortfolioId && t.AccountId == h.AccountId);
            var selectedAccount = h?.AccountId ?? vm.A;
            var schedule = selectedAccount == null ? null : Engine.Fees(book, selectedAccount, vm.AsOf);
            var fields = new Dictionary<string, TextBox>();
            var labels = new Dictionary<string, string>();
            var rows = new List<FrameworkElement>();
            void Flush()
            {
                for (int j = 0; j < rows.Count; j += 2)
                    inputs.Children.Add(Split(rows[j], j + 1 < rows.Count ? rows[j + 1] : Col()).Gap(bottom: 11));
                rows.Clear();
            }
            void Field(string key, string label, decimal? value = null)
            {
                var box = new TextBox { Text = value?.ToString("0.############################", CultureInfo.InvariantCulture) ?? "" };
                fields[key] = box;
                labels[key] = label;
                AutomationProperties.SetName(box, label);
                rows.Add(Col(Txt(label, 12, "Soft", true).Gap(bottom: 5), box));
                box.TextChanged += (_, _) => Recalculate();
            }
            bool useCost = mode is ProfitTarget or BreakEven or AverageCost or PartialSale or StopLoss
                or DividendYield or PriceChange or RightsIssue;
            bool sell = mode is ProfitTarget or BreakEven or PartialSale or StopLoss;
            bool buyFees = mode is AverageCost or RightsIssue or RiskReward or Affordable or TransactionFees or PositionSize;
            bool sellFees = sell || mode is AverageCost or RightsIssue or RiskReward or TransactionFees or PositionSize;
            inputs.Children.Add(H(L("Assumptions", "උපකල්පන")));
            if (h != null)
            {
                var detail = $"{h.Code}   ·   {Number(h.Quantity)} {L("shares", "කොටස්")}   ·   {Number(h.Available)} {L("available", "ලබා ගත හැක")}";
                var valuation = $"{L("Basis", "පිරිවැය")} {M(h.Cost)}   ·   {L("Average", "සාමාන්‍යය")} {Number(h.Average)}";
                var date = h.Quote == null ? L("No price", "මිල නොමැත") : $"{h.Quote.Source}   ·   {vm.Day(h.Quote.Date)}";
                inputs.Children.Add(Card(Col(Txt(detail, 13, "Accent", true), Txt(valuation, 12, "Ink").Gap(top: 4),
                    Txt(date, 12, "Soft").Gap(top: 4)), 12, "Tint").Gap(bottom: 12));
            }
            if (useCost && h == null)
            {
                Field("qty", L("Shares held", "සතු කොටස් ගණන"));
                Field("cost", L("Full cost incl. fees", "ගාස්තු සහිත මුළු පිරිවැය"));
                Field("avg", L("Or average per share", "හෝ කොටසක සාමාන්‍ය මිල"));
                Flush();
            }
            if (sell) Field("units", L("Shares to sell", "විකුණන කොටස්"), target?.Target is > 0 ? target.Target : h?.Available);
            if (mode == ProfitTarget)
            {
                Field("pct", L("Profit target (%)", "ලාභ ඉලක්කය (%)"), target?.Value * 100);
                Field("profit", L("Cash target overrides %", "ලාභ මුදල (% වෙනුවට)"));
            }
            if (mode is AverageCost or RightsIssue or RiskReward or TransactionFees)
                Field("units", mode == RightsIssue ? L("Rights subscribed", "හිමිකම් කොටස්") :
                    L("Additional shares", "අමතර කොටස්"));
            if (mode is PartialSale or PriceChange or DividendYield or RiskReward or AverageCost or RightsIssue
                or Affordable or TransactionFees or PositionSize)
                Field("price", mode switch {
                    RightsIssue => L("Subscription price", "දායකත්ව මිල"),
                    PartialSale => L("Sale price", "විකුණුම් මිල"),
                    PriceChange => L("Hypothetical price", "උපකල්පිත මිල"),
                    DividendYield => L("Market price", "වෙළෙඳපොළ මිල"),
                    _ => L("Price per share", "කොටසක මිල")
                }, mode == RightsIssue ? null : h?.Price);
            if (mode is RiskReward or StopLoss or PositionSize) Field("stop", L("Stop price", "නැවතුම් මිල"));
            if (mode == RiskReward) Field("exit", L("Target exit price", "විකුණුම් ඉලක්කය"));
            if (mode is Affordable or PositionSize)
                Field("budget", L("Purchase budget", "මිලදී ගැනීමේ මුදල"), Math.Max(0, snap.BuyingPower));
            if (mode == PositionSize) Field("pct", L("Budget at risk (%)", "අවදානම් මුදල (%)"));
            if (mode == DividendYield) Field("div", L("Annual net per share", "කොටසක ශුද්ධ වාර්ෂික ලාභාංශ"));
            if (mode == ReturnOnInvestment)
            {
                Field("cost", L("Invested amount", "ආයෝජන මුදල"));
                Field("exit", L("Net closing value", "ශුද්ධ අවසාන අගය"));
                Field("div", L("Distributions", "ලැබුණු ආදායම"), 0);
            }
            if (mode == CompoundGrowth)
            {
                Field("budget", L("Initial capital", "ආරම්භක මුදල"));
                Field("monthly", L("Month-end deposit", "මාසය අවසානයේ තැන්පතුව"), 0);
                Field("pct", L("Nominal annual rate (%)", "වාර්ෂික අනුපාතය (%)"));
                Field("months", L("Months", "මාස ගණන"), 12);
            }
            if (mode == PortfolioValue)
            {
                Field("budget", L("Holdings value", "කොටස් වටිනාකම"), snap.MarketValue);
                Field("cash", L("Cash", "මුදල්"), snap.Cash);
                Field("pct", L("Market move (%)", "වෙළෙඳපොළ වෙනස (%)"));
            }
            if (sell || mode is AverageCost or RightsIssue)
                Field("tick", L("Price increment", "මිල පියවර"), .01m);
            Flush();
            if (buyFees || sellFees)
            {
                inputs.Children.Add(H(L("Fee assumptions", "ගාස්තු උපකල්පන")).Gap(top: 6, bottom: 5));
                var hint = schedule == null ? L("No schedule selected. Enter applicable rates or use zero to exclude charges.",
                    "ගාස්තු සටහනක් නොමැත. අදාළ අනුපාතය හෝ බිංදුව ඇතුළත් කරන්න.") :
                    $"{vm.Broker(schedule.AccountId)}   ·   {vm.Day(schedule.Date)}";
                inputs.Children.Add(Txt(hint, 12, "Soft").Gap(bottom: 11));
                if (buyFees) Field("buy", L("Buy (%)", "ගැනුම් (%)"), schedule?.BuyRate * 100);
                if (sellFees) Field("sell", L("Sell (%)", "විකුණුම් (%)"), schedule?.SellRate * 100);
                Field("minimum", L("Minimum charge", "අවම ගාස්තුව"), schedule?.Minimum ?? 0);
                Field("fixed", L("Extra fixed fee", "ස්ථාවර ගාස්තුව"), schedule?.Fixed ?? 0);
                Flush();
            }
            Recalculate();

            void Recalculate()
            {
                results.Children.Clear();
                results.Children.Add(H(L("Estimated outcome", "ඇස්තමේන්තුගත ප්‍රතිඵලය")));
                try
                {
                    decimal? Optional(string key)
                    {
                        if (!fields.TryGetValue(key, out var f) || string.IsNullOrWhiteSpace(f.Text)) return null;
                        if (decimal.TryParse(f.Text.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                            CultureInfo.InvariantCulture, out var n)) return n;
                        throw new InvalidOperationException(L("Check this value", "මෙම අගය පරීක්ෂා කරන්න") + "  ·  " + labels[key]);
                    }
                    decimal Get(string key) => !fields.ContainsKey(key) ? 0 : Optional(key) ??
                        throw new InvalidOperationException(L("Enter a value for", "අගයක් ඇතුළත් කරන්න") + "  ·  " + labels[key]);
                    decimal qty = Get("qty");
                    decimal cost = fields.ContainsKey("avg") && Optional("avg") is { } avg
                        ? Optional("cost") == null ? avg * qty : throw new InvalidOperationException(
                            L("Use either total cost or average price.", "මුළු පිරිවැය හෝ සාමාන්‍ය මිල පමණක් යොදන්න."))
                        : Get("cost");
                    var rate = new Schedule("", vm.AsOf, Get("buy") / 100, Get("sell") / 100, Get("minimum"), Get("fixed"));
                    var scenario = new ScenarioInputs(mode, rate, h, qty, cost, Get("units"), Get("price"), Optional("profit"),
                        Optional("profit") != null ? 0 : Get("pct"), Get("tick"), Get("budget"), Get("stop"), Get("div"),
                        Get("monthly"), Get("months"), Get("cash"), Get("exit"));
                    int index = 0;
                    foreach (var (metric, value) in Scenarios.Run(scenario))
                    {
                        bool pct = metric is Metric.Return or Metric.YieldCost or Metric.YieldMarket;
                        bool unit = metric is Metric.BreakEven or Metric.Target or Metric.PerShare or Metric.Remaining
                            or Metric.Average or Metric.NewAverage or Metric.NewQuantity or Metric.Shares or Metric.RewardRatio;
                        bool gain = metric is Metric.Profit or Metric.Return or Metric.Change or Metric.Reward or Metric.Growth;
                        string color = gain && value < 0 ? "Bad" : gain && value > 0 ? "Good" : index == 0 ? "Accent" : "Ink";
                        string formatted = pct ? Pct(value) : unit ? Number(value) : M(value);
                        var label = MetricLabel(metric);
                        if (index++ == 0)
                            results.Children.Add(Card(Col(Txt(label, 12, "Soft", true),
                                Txt(formatted, 24, color, true).Gap(top: 3)), 14, "Tint").Gap(bottom: 8));
                        else
                            results.Children.Add(Split(Txt(label, 13, "Soft"), new TextBlock {
                                Text = formatted, FontSize = 14, FontWeight = FontWeights.SemiBold,
                                Foreground = B(color), TextAlignment = TextAlignment.Right, TextWrapping = TextWrapping.Wrap
                            }).Gap(top: 8, bottom: 8));
                    }
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or ArithmeticException)
                {
                    results.Children.Add(Card(Txt(ex.Message, 13, "Soft"), 14, "Tint"));
                }
            }
        }
    }

    string MetricLabel(Metric metric) => metric switch
    {
        Metric.BreakEven => L("Break-even price", "සමතුලිත මිල"),
        Metric.Target => L("Sale price per share", "කොටසක විකුණුම් මිල"),
        Metric.Gross => L("Gross trade value", "දළ අගය"),
        Metric.Charges => L("Estimated charges", "ඇස්තමේන්තුගත ගාස්තු"),
        Metric.Proceeds => L("Net proceeds", "ශුද්ධ ලැබීම්"),
        Metric.Profit => L("Profit or loss", "ලාභය හෝ පාඩුව"),
        Metric.Return => L("Return", "ප්‍රතිලාභය"),
        Metric.PerShare => L("Net profit per share", "කොටසක ශුද්ධ ලාභය"),
        Metric.Allocated => L("Allocated cost", "වෙන් කළ පිරිවැය"),
        Metric.Remaining => L("Remaining shares", "ඉතිරි කොටස්"),
        Metric.RemainingCost => L("Remaining cost", "ඉතිරි පිරිවැය"),
        Metric.Average => L("Existing average", "වත්මන් සාමාන්‍යය"),
        Metric.Capital => L("Capital required", "අවශ්‍ය මුදල"),
        Metric.NewQuantity => L("Total shares", "මුළු කොටස්"),
        Metric.NewAverage => L("New average cost", "නව සාමාන්‍ය පිරිවැය"),
        Metric.NewCost => L("Total cost", "මුළු පිරිවැය"),
        Metric.BudgetLeft => L("Funds left", "ඉතිරි මුදල"),
        Metric.Shares => L("Whole shares", "කොටස් ගණන"),
        Metric.Purchase => L("Purchase fees", "ගැනුම් ගාස්තු"),
        Metric.Sale => L("Selling fees", "විකුණුම් ගාස්තු"),
        Metric.Risk => L("Loss at stop", "නැවතුම් මිලේ පාඩුව"),
        Metric.Reward => L("Gain at target", "ඉලක්කයේ ලාභය"),
        Metric.RewardRatio => L("Reward per unit of risk", "අවදානම් ඒකකයක ප්‍රතිලාභය"),
        Metric.Dividend => L("Annual net income", "ශුද්ධ වාර්ෂික ආදායම"),
        Metric.YieldCost => L("Yield on cost", "පිරිවැයට සාපේක්ෂ ආදායම"),
        Metric.YieldMarket => L("Yield on market value", "වෙළෙඳපොළ අගයට සාපේක්ෂ ආදායම"),
        Metric.Contributions => L("Capital contributed", "දායක මුදල"),
        Metric.Final => L("Estimated future value", "ඇස්තමේන්තුගත අනාගත අගය"),
        Metric.Growth => L("Growth", "වර්ධනය"),
        Metric.Value => L("Market value", "වෙළෙඳපොළ අගය"),
        Metric.Equity => L("Portfolio equity", "කළඹේ ශුද්ධ වටිනාකම"),
        Metric.Change => L("Change in value", "අගය වෙනස් වීම"),
        Metric.RiskBudget => L("Risk allowance", "අවදානමට වෙන් කළ මුදල"),
        Metric.TargetGross => L("Gross before price rounding", "වට කිරීමට පෙර දළ අගය"),
        _ => metric.ToString()
    };
}
