using System.Globalization;
using System.Text;

namespace EquityFlow;

/// <summary>Rows remain previews until the host validates and commits Changes() as one unit.</summary>
public sealed class ImportRow
{
    private bool include;
    public bool Include { get => include; set => include = CanImport && value; }
    public bool CanImport { get; }
    public string Source { get; }
    public string Type { get; }
    public DateTime? Date { get; }
    public string Code { get; } = "";
    public decimal? Quantity { get; }
    public decimal? Price { get; }
    public decimal? Fee { get; }
    public decimal? Amount { get; }
    public string Reference { get; } = "";
    public string Status { get; }
    public Entity? Record { get; }
    public Entry? ExistingEntry { get; internal set; }
    public bool Failed { get; }

    internal ImportRow(string source, Entity? record, string status = "Ready", bool enabled = true, bool failed = false)
    {
        Source = source;
        Record = record;
        CanImport = record != null && enabled && !failed;
        Include = CanImport;
        Failed = failed;
        Status = status;
        switch (record)
        {
            case Entry e:
                Type = e.Kind.ToString();
                Code = e.Code;
                Date = e.Date;
                if (e.Kind is Kind.Buy or Kind.Sell)
                {
                    Quantity = e.Quantity;
                    Price = e.Price;
                    Fee = e.Fee + e.OtherFee;
                    Amount = e.Quantity * e.Price + (e.Kind == Kind.Buy ? Fee : -Fee);
                }
                else
                {
                    Amount = e.Received ?? e.Amount;
                    if (e.Kind == Kind.Dividend) Type += e.ToBank ? " • Bank" : " • Broker";
                }
                Reference = string.Join(" / ", new[] { e.Reference, e.Contract }.Where(x => x.Length > 0));
                break;
            case Price p:
                Code = p.Code;
                Type = "Quote";
                Price = p.Close;
                Date = p.Date;
                Reference = p.Source;
                break;
            case Schedule s:
                Type = "Fee schedule";
                Date = s.Date;
                Reference = $"Standard {s.BuyRate:P4}" + (s.DayRate.HasValue ? $" • Day {s.DayRate:P4}" : "");
                break;
            case Item i:
                Type = i.Type;
                Code = i.Code;
                Reference = $"{i.Value:P4}";
                Quantity = i.Target;
                break;
            default: Type = "Review"; break;
        }
    }
}

public sealed class ImportPlan
{
    private readonly Book original;
    private readonly string portfolio, account, filename;
    internal readonly Dictionary<string, Security> Directory = new(StringComparer.OrdinalIgnoreCase);
    internal readonly Dictionary<(string Code, string Metric), decimal> Holdings = [];
    internal readonly Dictionary<string, decimal> Totals = [];
    public List<string> Sheets { get; } = [];
    public List<string> Mappings { get; } = [];
    public List<string> Warnings { get; } = [];
    public List<ImportRow> Rows { get; } = [];

    internal ImportPlan(Book book, string portfolio, string account, string file)
    {
        original = book;
        this.portfolio = portfolio;
        this.account = account;
        filename = Path.GetFileName(file);
    }

    public Entity[] Changes()
    {
        var selected = Rows.Where(r => r.Include).ToArray();
        if (selected.Length == 0) return [];
        var changes = new List<Entity>();
        var known = original.Securities.Select(s => s.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string code in selected.Select(r => r.Code).Where(c => c.Length != 0))
            if (known.Add(code)) changes.Add(Directory.GetValueOrDefault(code) ?? new Security(code, code));
        changes.AddRange(selected.Select(r => r.Record!));
        var notes = new StringBuilder(Report());
        foreach (var r in Rows)
            notes.AppendLine().Append(r.Source).Append(" • ").Append(r.Type).Append(" • ")
                .Append(r.Include ? $"Imported {r.Record!.Id}" : r.CanImport ? "Excluded" : r.Status);
        changes.Add(new Item("Import", filename, portfolio, account, Date: DateTime.Now, Value: selected.Length,
            Notes: notes.ToString()));
        return changes.ToArray();
    }

    public string Report()
    {
        int imported = Rows.Count(r => r.Include), failed = Rows.Count(r => r.Failed);
        return $"{imported} selected ({Rows.Count(r => r.Include && r.Record is Entry)} ledger records) • " +
               $"{Rows.Count - imported - failed} skipped • {failed} invalid";
    }

    public string Reconcile(Snapshot result)
    {
        var lines = new List<string>();
        void Check(string label, decimal source, decimal actual, decimal tolerance)
        {
            decimal difference = actual - source;
            string Format(decimal d) => d.ToString("#,##0.##########", CultureInfo.InvariantCulture);
            string outcome = Math.Abs(difference) <= tolerance ? "Matched" : $"Difference {Format(difference)}";
            lines.Add($"{label}   {Format(source)} → {Format(actual)}   {outcome}");
        }
        foreach (var (label, expected) in Totals)
        {
            decimal actual = label switch
            {
                "Deposits" => result.Deposits,
                "Withdrawals" => result.Withdrawals,
                "Buying power" => result.BuyingPower,
                "Cash" => result.Cash,
                "Cost" => result.Cost,
                "Dividends" => result.Dividends,
                "Deposit count" => result.Ledger.Count(x => x.Entry.Kind == Kind.Deposit),
                "Dividend count" => result.Ledger.Count(x => x.Entry.Kind == Kind.Dividend),
                _ => throw new InvalidOperationException("Unexpected reconciliation metric.")
            };
            Check(label, expected, actual, .000001m);
        }
        foreach (var ((code, metric), expected) in Holdings)
        {
            var positions = result.Holdings.Where(h => h.Code == code);
            var actual = metric switch
            {
                "Bought" => positions.Sum(p => p.Bought),
                "Sold" => positions.Sum(p => p.Sold),
                "Cost" => positions.Sum(p => p.Cost),
                _ => positions.Sum(p => p.Quantity)
            };
            Check($"{code} • {metric}", expected, actual, metric == "Cost" ? .000001m : 0m);
        }
        if (lines.Count == 0)
            return $"Projected cash {result.Cash:N2}   •   cost {result.Cost:N2}   •   dividends {result.Dividends:N2}";
        lines.Insert(0, "Source → projected account totals");
        return string.Join(Environment.NewLine, lines);
    }
}

