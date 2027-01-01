using System.Windows.Documents;

namespace EquityFlow;

public partial class Shell
{
    private int reportIndex;
    private string reportCode = "";
    private string reportSide = "";
    private static readonly string[] ReportNames = ["Portfolio statement", "Holdings", "Transactions", "Deposits and withdrawals",
        "Cash ledger", "Realized profit and loss", "Unrealized profit and loss", "Dividends", "Fees", "Monthly performance",
        "Quarterly performance", "Annual performance", "Corporate actions", "Investment return", "Broker reconciliation"];

    FrameworkElement Reports()
    {
        string all = L("All companies", "සියලු සමාගම්"), types = L("All types", "සියලු වර්ග");
        var kind = Pick(ReportNames, ReportNames[reportIndex], 235);
        var company = Pick(new[] { all }.Concat(book.Securities.Select(c => c.Code).Order()), reportCode, 160);
        var side = Pick([types, "Buy", "Sell"], reportSide, 135);
        bool byCompany = reportIndex is 1 or 2 or 4 or 5 or 6 or 7 or 8 or 12;
        bool bySide = reportIndex is 2 or 4 or 8;
        var options = Bar(kind.Gap(right: 8, bottom: 8));
        if (byCompany) options.Children.Add(company.Gap(right: 8, bottom: 8));
        if (bySide) options.Children.Add(side.Gap(right: 8, bottom: 8));
        kind.SelectionChanged += (_, _) => Guard(() => { reportIndex = kind.SelectedIndex; Render(); });
        company.SelectionChanged += (_, _) => Guard(() => { reportCode = (string)company.SelectedItem; Render(); });
        side.SelectionChanged += (_, _) => Guard(() => { reportSide = (string)side.SelectedItem; Render(); });

        string code = byCompany && company.SelectedIndex > 0 ? (string)company.SelectedItem : "";
        string type = bySide && side.SelectedIndex > 0 ? (string)side.SelectedItem : "";
        string title = (vm.Paper ? "SIMULATION   /   " : "") + ReportNames[reportIndex];
        string period = reportIndex is 0 or 1 or 6 ? $"As of {vm.Day(vm.AsOf)}" : $"{vm.Day(vm.From)} – {vm.Day(vm.AsOf)}";
        string subtitle = $"{vm.Port(vm.P)}   •   {vm.Broker(vm.A)}   •   {period}   •   {vm.Currency}   •   {vm.Method}";
        if (code != "") subtitle += "   •   " + code;
        if (type != "") subtitle += "   •   " + type;
        var holdings = snap.Holdings.Where(h => h.Quantity != 0 && (code == "" || h.Code == code)).OrderBy(h => h.Code).ToList();
        bool InRange(DateTime? d) => d?.Date >= vm.From && d?.Date <= vm.AsOf;
        bool Filter(Entry e) => InRange(e.Date) && (code == "" || e.Code == code) && (type == "" || e.Kind.ToString() == type);
        var lines = snap.Ledger.Where(l => Filter(l.Entry)).ToList();
        var entries = vm.Entries.Where(Filter).ToList();
        if (reportIndex is 0 or 1 or 6 or 9 or 10 or 11 or 13)
        {
            if (holdings.Any(h => h.Quote == null)) subtitle += "   •   Incomplete prices";
            var oldest = holdings.Min(h => h.Quote?.Date);
            if (oldest != null) subtitle += $"   •   Oldest closing quote {oldest:yyyy-MM-dd HH:mm}";
        }
        if (reportIndex == 4 && (code != "" || type != "")) subtitle += "   •   Balances include all activity";
        if (reportIndex is 1 or 6) subtitle += "   •   Open holdings only";

        FrameworkElement Show<T>(IEnumerable<T> rows)
        {
            var data = rows.ToList();
            var properties = typeof(T).GetProperties();
            var headings = properties.Select(p => UI.Title(p.Name)).ToArray();
            var table = UI.Table(data, Math.Min(412, data.Count * 39 + 65));
            object?[][] Values() => table.Items.Cast<T>().Select(x => properties.Select(p => p.GetValue(x)).ToArray()).ToArray();
            void Save(string ext, string fileType)
            {
                var file = OutFile($"EquityFlow-{(vm.Paper ? "Simulation-" : "")}{ReportNames[reportIndex]}-{vm.AsOf:yyyyMMdd}.{ext}", fileType);
                if (file == null) return;
                if (!Path.GetExtension(file).Equals("." + ext, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException($"Choose a .{ext} file.");
                if (ext == "xlsx" && File.Exists(file) && book.Items.Any(i => i.Type == "Import" &&
                    string.Equals(i.Name, Path.GetFileName(file), StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Choose a new name to protect your source workbook.");
                string[] fields = headings;
                object?[][] values = Values();
                if (ext == "csv" && vm.Paper)
                {
                    fields = ["Portfolio mode", .. headings];
                    values = values.Select(r => new object?[] { "SIMULATION" }.Concat(r).ToArray()).ToArray();
                }
                ReportWriter.Write(file, title, subtitle, fields, values);
                Info(L("Saved a local report.","වාර්තාව සුරකින ලදී."));
            }
            var actions = Bar(Btn("Excel", () => Save("xlsx", "Excel workbook|*.xlsx"), true),
                Btn("CSV", () => Save("csv", "UTF-8 data|*.csv")), Btn("PDF", () => Save("pdf", "PDF report|*.pdf")),
                Btn(L("Print","මුද්‍රණය"), () => PrintReport(title, subtitle, headings, Values())));
            var view = Col(Card(Col(Pair(options, actions), Txt(subtitle, 13, "Soft"))).Gap(bottom: 14));
            var preview = Col(Pair(H(title), Txt($"{data.Count:N0} " + L("rows","පේළි"), 13, "Soft")));
            if (data.Count == 0) preview.Children.Add(Txt(L("No matching records. Check the date range and filters.",
                "ගැළපෙන වාර්තා නොමැත. දිනය හා පෙරහන් බලන්න."), 13, "Soft"));
            else preview.Children.Add(table);
            view.Children.Add(Card(preview));
            return view;
        }

        switch (reportIndex)
        {
            case 0:
                return Show(new (string Label, decimal? Value)[] {
                    ("Deposits",snap.Deposits), ("Withdrawals",snap.Withdrawals), ("Net capital",snap.NetCapital),
                    ("Opening balance",snap.Opening), ("Settled cash",snap.Settled), ("Unsettled cash",snap.Unsettled),
                    ("Reserved",snap.Reserved), ("Purchase payables",snap.Payables), ("Buying power",snap.BuyingPower),
                    ("Total cash",snap.Cash), ("Remaining cost",snap.Cost), ("Market value",snap.MarketValue),
                    ("Equity",snap.Equity), ("Realized P/L",snap.Realized), ("Unrealized P/L",snap.Unrealized),
                    ("Received dividends",snap.Dividends), ("Of which paid to bank",snap.BankDividends),
                    ("Fees",snap.Fees), ("Taxes",snap.Taxes), ("Total profit",snap.Profit), ("Overall return (%)",snap.ReturnPct)
                }.Select(v => new { Measure = v.Label, v.Value, Coverage = v.Value == null ? "N/A" : "" }));
            case 1:
                return Show(holdings.Select(h => new { h.Code, Company = vm.Name(h.Code), h.Quantity, h.Available, h.Reserved,
                    h.Average, h.Cost, h.Price, h.MarketValue, h.Unrealized, h.Realized, h.Dividends,
                    Portfolio = vm.Port(h.PortfolioId), Account = vm.Broker(h.AccountId), QuoteDate = h.Quote?.Date, Source = h.Quote?.Source ?? "Unavailable" }));
            case 2:
                var executed = lines.ToLookup(l => l.Entry.Id);
                return Show(entries.Where(e => e.Kind is Kind.Buy or Kind.Sell).Select(e => new
                {
                    e.Date, Side = e.Kind, e.Code, e.Quantity, e.Price, e.Fee, e.OtherFee, Net = executed[e.Id].FirstOrDefault()?.Amount,
                    e.Reference, e.Contract, e.State, e.Ordered, e.Settlement, Portfolio = vm.Port(e.PortfolioId),
                    Account = vm.Broker(e.AccountId), e.Notes, e.Id
                }));
            case 3:
            case 4:
                return Show(lines.Where(l => reportIndex == 4 || l.Entry.Kind is Kind.Deposit or Kind.Withdrawal).Select(l =>
                    new { l.Entry.Date, Type = l.Entry.Kind, l.Entry.Code, l.Amount, l.Balance, l.Settled, Portfolio = vm.Port(l.Entry.PortfolioId),
                        Account = vm.Broker(l.AccountId), l.Entry.Reference, l.Entry.Id }));
            case 5:
                return Show(lines.Where(l => l.Entry.Kind == Kind.Sell || l.Realized != 0).Select(l =>
                    new { l.Entry.Date, l.Entry.Code, l.Entry.Quantity, l.Amount, l.Fees, Basis = l.Allocated, l.Realized,
                        Portfolio = vm.Port(l.Entry.PortfolioId), Account = vm.Broker(l.AccountId), l.Entry.Id }));
            case 6:
                return Show(holdings.Select(h => new { h.Code, h.Quantity, h.Cost, h.Price, h.MarketValue, h.Unrealized,
                    h.ReturnPct, h.BreakEven, Date = h.Quote?.Date, Source = h.Quote?.Source ?? "Unavailable",
                    Portfolio = vm.Port(h.PortfolioId), Account = vm.Broker(h.AccountId) }));
            case 7:
                var dividends = lines.ToLookup(l => l.Entry.Id);
                return Show(entries.Where(e => e.Kind == Kind.Dividend).Select(e => new
                {
                    e.Date, e.Code, e.State, Gross = e.Amount, e.Tax, Net = e.Amount - e.Tax, Received = dividends[e.Id].Sum(l => l.Dividend),
                    Destination = e.ToBank ? "Bank" : "Broker", e.Due, e.Eligible, Portfolio = vm.Port(e.PortfolioId), Account = vm.Broker(e.AccountId), e.Id
                }));
            case 8:
                return Show(lines.Where(l => l.Fees != 0).Select(l => new { l.Entry.Date, Type = l.Entry.Kind, l.Entry.Code,
                    TotalFees = l.Fees, l.Entry.Reference, Account = vm.Broker(l.AccountId), Portfolio = vm.Port(l.Entry.PortfolioId), l.Entry.Id }));
            case 9:
            case 10:
            case 11:
            case 13:
                return Show(Periods().Select(r => new { r.Start, r.End, r.Data.Profit, r.Data.TwrPct, r.Data.XirrPct, r.Data.DrawdownPct,
                    Coverage = r.Data.Complete ? "Complete" : "Incomplete", CloseEquity = r.Data.History.Last().Equity }));
            case 12:
                return Show(entries.Where(e => e.Kind >= Kind.Split || e.Kind == Kind.TransferShares)
                    .Select(e => new { e.Date, e.Code, Type = e.Kind, e.State, e.Quantity, e.Ratio, e.Basis, e.Amount, e.Eligible, e.NewCode,
                        Portfolio = vm.Port(e.PortfolioId), Account = vm.Broker(e.AccountId), e.Notes, e.Id }));
            default:
                return Show(vm.Items("Reconcile").Where(i => InRange(i.Date)).Select(i => new { i.Date, Reported = i.Value,
                    Calculated = i.Target, Difference = i.Value - i.Target, Portfolio = vm.Port(i.PortfolioId), Account = vm.Broker(i.AccountId), i.Notes }));
        }

        IEnumerable<(DateTime Start, DateTime End, Performance Data)> Periods()
        {
            for (var start = vm.From; start <= vm.AsOf;)
            {
                var month = new DateTime(start.Year, start.Month, 1);
                var end = reportIndex switch
                {
                    9 => month.AddMonths(1).AddDays(-1),
                    10 => month.AddMonths(3 - (start.Month - 1) % 3).AddDays(-1),
                    11 => new DateTime(start.Year, 12, 31),
                    _ => vm.AsOf
                };
                if (end > vm.AsOf) end = vm.AsOf;
                yield return (start, end, vm.History(start, end));
                start = end.AddDays(1);
            }
        }
    }

    static void PrintReport(string title, string subtitle, string[] headings, object?[][] rows)
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true) return;
        var document = new FlowDocument
        {
            PagePadding = new Thickness(32), PageHeight = dialog.PrintableAreaHeight, PageWidth = dialog.PrintableAreaWidth,
            ColumnWidth = dialog.PrintableAreaWidth, FontFamily = new("Segoe UI, Nirmala UI"), FontSize = 11
        };
        document.Blocks.Add(new Paragraph(new Run("EquityFlow    /    " + title)) { FontWeight = FontWeights.Bold, FontSize = 17 });
        document.Blocks.Add(new Paragraph(new Run(subtitle)) { Foreground = Brushes.SlateGray });
        foreach (var row in rows)
        {
            var paragraph = new Paragraph { BorderBrush = Brushes.LightSlateGray, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 7, 0, 7) };
            for (int i = 0; i < row.Length; i++)
            {
                string value = row[i] switch { DateTime d => d.ToString("yyyy-MM-dd HH:mm"), null => "—", _ => row[i]?.ToString() ?? "" };
                paragraph.Inlines.Add(new Bold(new Run(headings[i] + " ")));
                paragraph.Inlines.Add(new Run(value + "      "));
            }
            document.Blocks.Add(paragraph);
        }
        dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, "EquityFlow " + title);
    }
}

