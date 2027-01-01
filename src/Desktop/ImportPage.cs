using System.Windows.Data;

namespace EquityFlow;

public partial class Shell
{
    FrameworkElement ImportPage()
    {
        var load = Card(Col(
            Row(Glyph("\uE8B5", "Accent", 21), Txt(L("Bring in your records","වාර්තා ආනයනය"), 16, "Ink", true).Gap(10)),
            Txt(L("Read your Stock Overview workbook, a broker statement, contract note or historical prices. Review every row before posting.",
                "Excel ගොනුව, තැරැව්කරුගේ වාර්තාව හෝ මිල ගණන් තෝරා ගනුදෙනු තහවුරු කරන්න."), 13, "Soft").Gap(0, 12, 0, 12),
            Bar(Btn(L("Choose file…","ගොනුව තෝරන්න…"), ImportFile, true),
                Btn(L("Map columns","තීරු ගළපන්න"), ChooseMap),
                Btn(L("Paste rows","පේළි අලවන්න"), () =>
                {
                    var f = new Form(this, L("Paste statement or price data","ගනුදෙනු හෝ මිල දත්ත අලවන්න"), 720, 425);
                    f.Note(L("For trades use ","ගනුදෙනු සඳහා ")+"Date,Side,Code,Quantity,Price,Fee,Net,Reference\n"+L("For quotes use ","මිල සඳහා ")+"Date,Code,Close,Source");
                    string format=L("CSV or tab-separated text","CSV හෝ ටැබ් මගින් වෙන් කළ පෙළ");
                    var input = f.Text(format, "", true);
                    input.MinHeight = 160;
                    if (f.Run(() => f.Required(format).Length > 0, L("Continue","ඉදිරියට"))) ImportText(input.Text);
                }), Btn(L("File formats","ගොනු වර්ග"), ImportHelp))));
        var export = Card(Col(
            Row(Glyph("\uE74E", "Accent", 21), Txt(L("Export a report","වාර්තා අපනයනය"), 16, "Ink", true).Gap(10)),
            Txt(L("Export a filtered Excel, CSV or PDF statement. Transfer selected bank movements through MoneyFlow files.",
                "Excel, CSV හෝ PDF වාර්තාවක් සකසන්න. තෝරාගත් බැංකු ගනුදෙනු MoneyFlow ගොනු හරහා හුවමාරු කරන්න."), 13, "Soft").Gap(0, 12, 0, 12),
            Bar(Btn(L("View reports","වාර්තා බලන්න"), () => Go(16), true),
                Btn("MoneyFlow ⇄", MoneyFlowFiles), Btn("MoneyFlow JSON", () =>
                {
                    var path = OutFile($"MoneyFlow-{vm.AsOf:yyyyMMdd}.json", "JSON file|*.json");
                    if (path == null) return;
                    vm.MoneyFlow(path);
                    Info(L("Saved a local export. No records were sent to MoneyFlow.","ගොනුව සුරකින ලදී. MoneyFlow වෙත දත්ත යවා නැත."));
                }))));
        var history = vm.Items("Import").OrderByDescending(i => i.Date).Select(i =>
            new { i.Date, Source = i.Name, Portfolio = vm.Port(i.PortfolioId), Account = vm.Broker(i.AccountId),
                Records = i.Value, _ = i });
        return Col(Split(load, export).Gap(bottom: 14),
            GridList(L("Migration history","ආනයන ඉතිහාසය"), history,
                r => ImportLog(r.Source, r._.Notes), empty: L("Confirmed batches and their reconciliation results will appear here.",
                    "තහවුරු කළ වාර්තා මෙහි දැක්වේ.")));
    }

    void ImportHelp()
    {
        var f = new Form(this, L("Supported files","භාවිත කළ හැකි ගොනු"), 655, 590);
        f.Add(H(L("Excel migration","Excel දත්ත ආනයනය")));
        f.Note(L("Select the original .xlsx file. The wizard reads DEPOSIT, DIVIDENDS and year-based RECORDS sheets. SHARES and PROFIT CALCULATOR supply checks and preferences. Save a recalculated copy in Excel first if cached values are missing.",
            "මුල් .xlsx ගොනුව තෝරන්න. DEPOSIT, DIVIDENDS හා එක් එක් වසරේ RECORDS පත්‍රවලින් ගනුදෙනු කියවයි. SHARES හා PROFIT CALCULATOR යොදාගන්නේ සැසඳීම් හා සැකසුම් සඳහායි. සූත්‍රවල අගයන් නොමැති නම් Excel මගින් නැවත ගණනය කළ පිටපතක් සුරකින්න."));
        f.Add(H(L("Statements and prices","ගනුදෙනු වාර්තා සහ මිල ගණන්")));
        f.Note(L("Use a header row and yyyy-MM-dd dates. Include fees even when zero. For custom headers choose Map columns for a UTF-8 CSV, TSV or .xlsx table.",
            "ශීර්ෂ පේළියක් හා yyyy-MM-dd ආකෘතියේ දින යොදන්න. ගාස්තුව ශුන්‍ය වුවත් එය සඳහන් කරන්න. UTF-8 CSV, TSV හෝ .xlsx වගුවක වෙනත් ශීර්ෂ ඇත්නම් තීරු ගළපන්න තෝරන්න."));
        f.Add(Txt("Date,Side,Code,Quantity,Price,Fee,OtherFee,Net,Reference,Contract\nDate,Code,Open,High,Low,Close,Volume,MarketCap,Source\nDate,Code,Dividend,Tax,Destination", 13, "Accent").Gap(bottom: 14));
        f.Add(H(L("PDF and images","PDF සහ රූප")));
        f.Note(L("Use labelled contract fields or one trade per line in the order Date Side Code Quantity Price Fee Net Reference. Check the original against every extracted field. Unknown layouts may require a CSV conversion.",
            "නම් කළ ක්ෂේත්‍ර හෝ Date Side Code Quantity Price Fee Net Reference පිළිවෙළට පේළියකට එක් ගනුදෙනුවක් යොදන්න. සෑම අගයක්ම මුල් වාර්තාව සමඟ සසඳන්න. සමහර ගොනු CSV ආකෘතියට හැරවිය යුතුය."));
        f.Note(L("For image OCR, choose a trusted Tesseract installation in Settings. Scanned PDFs also require pdftoppm.exe beside it. No upload is needed.",
            "රූපවල පෙළ කියවීමට සැකසුම් තුළ විශ්වාසදායක Tesseract ස්ථාපනයක් තෝරන්න. ස්කෑන් කළ PDF සඳහා එම ෆෝල්ඩරයට pdftoppm.exe ද අවශ්‍යයි. ගොනු අන්තර්ජාලයට යැවීම අවශ්‍ය නැහැ."));
        f.Run();
    }

    void ImportLog(string name, string report)
    {
        var f = new Form(this, L("Migration report","ආනයන වාර්තාව"), 810, 655);
        f.Note(name);
        f.Add(Txt(report));
        f.Footer.Children.Add(Btn("Save report…", () =>
        {
            var path = OutFile("EquityFlow-migration.txt", "Text file|*.txt");
            if (path != null) File.WriteAllText(path, "EquityFlow    /    " + name + Environment.NewLine + report);
        }));
        f.Run();
    }

    void ImportFile()
    {
        var path = OpenFile("Portfolio files|*.xlsx;*.csv;*.tsv;*.txt;*.pdf;*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff|Excel workbook|*.xlsx|Statements|*.csv;*.tsv;*.txt;*.pdf|Images|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff");
        if (path != null) ReviewSource(path, null);
    }

    public void ImportText(string text) => ReviewSource(null, text);

    void ReviewSource(string? path, string? text)
    {
        if (vm.Paper || vm.P == null || vm.A == null)
            throw new InvalidOperationException(L("Choose one real portfolio and one broker account in the header before importing.",
                "ආනයනයට පෙර එක් සැබෑ කළඹක් සහ තැරැව් ගිණුමක් තෝරන්න."));
        string p = vm.P, a = vm.A;
        string file = path == null ? "Reviewed text" : Path.GetFileName(path);
        string account = $"{vm.Port(p)}    /    {vm.Broker(a)}    /    {vm.Currency}";
        var setup = new Form(this, L("1    Import destination","1    ආනයනය කරන ගිණුම"), 590, 405);
        setup.Add(H(file));
        setup.Note(account);
        setup.Choice(L("When dividend destination is absent","ලාභාංශ ගිණුම සඳහන් වී නැති විට"), ["Bank", "Broker"], "Bank");
        setup.Note(L("Bank receipts count as dividend income outside broker cash. The original file is read only. Use a separate account for data that belongs to another broker.",
            "බැංකු ගිණුමට ලැබුණු ලාභාංශ තැරැව්කරුගේ මුදලට එකතු නොවේ. මුල් ගොනුව වෙනස් නොවේ. වෙනත් තැරැව්කරුවකුගේ වාර්තා සඳහා වෙනම ගිණුමක් තෝරන්න."));
        if (!setup.Run(() => true, L("Read and validate","කියවා පරීක්ෂා කරන්න"))) return;
        bool bank = setup.S(L("When dividend destination is absent","ලාභාංශ ගිණුම සඳහන් වී නැති විට")) == "Bank";
        var original = book;
        string? ocr = vm.Store.IsCloud && string.Equals(Path.GetExtension(path),".pdf",StringComparison.OrdinalIgnoreCase)
            ? null : vm.Store.GetSecret("OCR");
        var plan = ReadDocument(this, file, () => path != null
            ? Importer.Preview(path, original, p, a, bank, ocr)
            : Importer.FromText(text ?? "", original, p, a, bank));
        if (plan != null) ReviewPlan(plan,original,p,a,account,file);
    }

    // File parsing is read-only. Closing the dialog discards the result even if parsing finishes later.
    T? ReadDocument<T>(Window owner, string file, Func<T> read) where T : class
    {
        var loading = new Form(owner, L("Checking records…","වාර්තා පරීක්ෂා කරමින්…"), 475, 215);
        loading.Note(file);
        loading.Add(new ProgressBar { IsIndeterminate = true, Height = 4 });
        T? parsed = null;
        loading.Loaded += async (_, _) =>
        {
            try
            {
                var result = await Task.Run(read);
                if (loading.IsVisible) parsed = result;
            }
            catch (Exception e) { if (loading.IsVisible) Error(e.Message); }
            finally { if (loading.IsVisible) loading.Close(); }
        };
        loading.Run();
        return parsed;
    }

    void ReviewPlan(ImportPlan plan,Book original,string p,string a,string account,string file)
    {
        var review = new Form(this, L("2    Review records","2    වාර්තා සමාලෝචනය"), 1180, 760);
        review.Note(account + "    /    " + file);
        review.Add(Txt(string.Join("   •   ", plan.Sheets), 12, "Accent", true).Gap(bottom: 10));
        foreach (var warning in plan.Warnings) review.Add(Txt(warning, 13, "Warning").Gap(bottom: 8));
        var summary = Txt(plan.Report(), 13, "Ink", true);
        var grid = Table(plan.Rows, 347);
        grid.Columns.Clear();
        grid.Columns.Add(new DataGridTemplateColumn
        {
            Header = L("Import","එක්කරන්න"),
            Width = vm.IsSi ? 100 : 68,
            CellTemplate = ImportToggle(() => summary.Text = plan.Report())
        });
        foreach (string field in new[] { "Type", "Date", "Code", "Quantity", "Price", "Fee", "Amount", "Status", "Reference", "Source" })
        {
            var binding = new Binding(field) { TargetNullValue = "—" };
            if(vm.IsSi && field is "Status" or "Type"){binding.Converter=SinhalaCell.Instance;binding.ConverterParameter=field;}
            if (field == "Date") binding.StringFormat = "{0:yyyy-MM-dd}";
            if (field is "Price" or "Fee" or "Amount" or "Quantity") binding.StringFormat = "{0:#,##0.00##########}";
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = field == "Amount" ? L("Net / amount","ශුද්ධ අගය") : UI.Heading(field), Binding = binding, MinWidth = 74, MaxWidth = 440,
                Width = DataGridLength.Auto, SortMemberPath = field
            });
        }
        grid.FrozenColumnCount = 2;
        void SelectAll(bool selected)
        {
            foreach (var row in plan.Rows) row.Include = selected;
            grid.Items.Refresh();
            summary.Text = plan.Report();
        }
        review.Add(Pair(summary, Bar(Btn("Select valid", () => SelectAll(true)), Btn("Clear", () => SelectAll(false)))));
        review.Add(grid);
        var detail = Txt(L("Select a row to see its source and status.","මූලාශ්‍රය හා තත්ත්වය බැලීමට පේළියක් තෝරන්න."), 13, "Soft");
        grid.SelectionChanged += (_, _) =>
        {
            if (grid.SelectedItem is ImportRow r)
                detail.Text = $"{r.Source}    •    {r.Status}    {r.Reference}" +
                    (r.Record is Entry e ? $"\n{e.Date:yyyy-MM-dd HH:mm}   {e.Code}   {e.Kind}   Commission {Number(e.Fee)}   Other fees {Number(e.OtherFee)}   Tax {Number(e.Tax)}" : "");
        };
        review.Add(detail.Gap(top: 8, bottom: 10));
        review.Add(new Expander { Header = L("Column mappings","තීරු ගැළපීම්"), Foreground = B("Ink"),
            Content = Txt(string.Join("\n\n", plan.Mappings), 13, "Soft").Gap(top: 8) });
        Entry? correction = null;
        review.Footer.Children.Add(Btn("Review existing entry", () =>
        {
            var item = grid.SelectedItem as ImportRow;
            var row = item?.ExistingEntry ?? item?.Record as Entry;
            if (row == null || !book.Entries.Any(e => e.Id == row.Id))
                throw new ArgumentException("Choose an existing ledger row or a matched record. Close this wizard to edit other transactions.");
            correction = book.Entries.First(e => e.Id == row.Id);
            review.Close();
        }));
        string? report = null;
        bool confirmed = review.Run(() =>
        {
            var changes = plan.Changes();
            if (changes.Length == 0) throw new ArgumentException("Select at least one valid row.");
            var projected = vm.Project(changes);
            var after = Engine.Calculate(projected, DateTime.Today, p, a, vm.Method);
            var before = Engine.Calculate(original, DateTime.Today, p, a, vm.Method);
            string checks = plan.Reconcile(after);
            var post = new Form(review, L("3    Reconcile and confirm","3    සසඳා තහවුරු කරන්න"), 830, 710);
            post.Note($"{account}    /    {DateTime.Today:yyyy-MM-dd}\n{plan.Report()}");
            post.Add(Card(Txt(Impact(before, after, "")), 14, "Tint").Gap(bottom: 13));
            post.Add(Txt(checks, 13, checks.Contains("Difference") ? "Warning" : "Ink"));
            post.Note("\n"+L("Only checked rows will be committed. Review any differences or cancel to adjust your selection.",
                "තෝරාගත් පේළි පමණක් සුරකිනු ඇත. වෙනස්කම් පරීක්ෂා කරන්න. තේරීම වෙනස් කිරීමට අවලංගු කරන්න."));
            if (!post.Run(() => true, L("Confirm import","තහවුරු කරන්න"))) return false;
            var batch = changes.OfType<Item>().Single(i => i.Type == "Import");
            report = batch.Notes.Replace(" selected (", " imported (") + "\n\n" + checks;
            changes[Array.IndexOf(changes, batch)] = batch with { Notes = report };
            vm.Save(changes);
            return true;
        }, L("Check balances","ශේෂ පරීක්ෂා කරන්න"));
        if (correction != null) Edit(correction);
        else if (confirmed)
        {
            Render();
            ImportLog(file, report!);
        }
    }

    static DataTemplate ImportToggle(Action changed)
    {
        var box = new FrameworkElementFactory(typeof(CheckBox));
        box.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        box.SetBinding(UIElement.IsEnabledProperty, new Binding("CanImport"));
        box.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
            new Binding("Include") { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        box.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => changed()));
        return new DataTemplate { VisualTree = box };
    }
}

