namespace EquityFlow;

public static partial class Importer
{
    private sealed partial class Parser
    {
        void AddEntry(string address, Entry entry)
        {
            entry = entry with { ImportKey = Identity(entry) };
            var group = (entry.Date.Date, entry.Kind, entry.Code);
            var matches = events.GetValueOrDefault(group) ?? [];
            Entry? same = matches.FirstOrDefault(e => e.ImportKey == entry.ImportKey || Identity(e) == entry.ImportKey);
            // Multiple executions can share a contract. A distinct execution reference disambiguates fills.
            bool CompatibleReference(Entry e) => entry.Reference == "" || e.Reference == "" ||
                entry.Reference.Equals(e.Reference, StringComparison.OrdinalIgnoreCase);
            if (same == null && entry.Contract.Length != 0 && contracts.TryGetValue(entry.Contract, out var linked))
                same = linked.FirstOrDefault(CompatibleReference);
            same ??= matches.FirstOrDefault(e =>
                CompatibleReference(e)
                && (entry.Contract.Length == 0 || e.Contract.Length == 0 || e.Contract.Equals(entry.Contract, StringComparison.OrdinalIgnoreCase))
                && ((entry.Quantity == e.Quantity && entry.Price == e.Price && entry.Amount == e.Amount) ||
                    (entry.Reference != "" && entry.Reference.Equals(e.Reference, StringComparison.OrdinalIgnoreCase))));
            if (same != null || keys.Contains(entry.ImportKey))
            {
                string status = "Matched • duplicate";
                if (same != null)
                {
                    matchedIds.Add(same.Id);
                    List<string> differences = [];
                    if (same.Code != entry.Code || same.Date.Date != entry.Date.Date || same.Kind != entry.Kind)
                        differences.Add("reference reused");
                    if (same.Quantity != entry.Quantity) differences.Add($"quantity {same.Quantity} → {entry.Quantity}");
                    if (same.Price != entry.Price) differences.Add($"price {same.Price} → {entry.Price}");
                    if (same.Fee + same.OtherFee != entry.Fee + entry.OtherFee)
                        differences.Add($"fees {same.Fee + same.OtherFee} → {entry.Fee + entry.OtherFee}");
                    if (same.Amount != entry.Amount || same.Tax != entry.Tax) differences.Add("amount or tax");
                    if (same.ToBank != entry.ToBank) differences.Add("payment destination");
                    if (differences.Count != 0) status = "Possible conflict • " + string.Join(", ", differences);
                }
                plan.Rows.Add(new(address, entry, status, false) { ExistingEntry = same });
                return;
            }
            bool ambiguous = entry.Kind is Kind.Buy or Kind.Sell && matches.Any(e => CompatibleReference(e) &&
                (entry.Contract == "" || e.Contract == "") && (entry.Price == e.Price || entry.Quantity == e.Quantity));
            Remember(entry);
            var row = new ImportRow(address, entry, ambiguous ? "Similar trade • verify quantity and price before selecting" :
                entry.Kind is Kind.Buy or Kind.Sell ? "New • missing from ledger" : "Ready");
            if (ambiguous) row.Include = false;
            plan.Rows.Add(row);
        }

        public ImportPlan Finish()
        {
            if (statementDates.Count != 0)
            {
                var first = statementDates.Min();
                var last = statementDates.Max();
                foreach (var e in history.Where(e => e.Kind is Kind.Buy or Kind.Sell &&
                    e.Date.Date >= first && e.Date.Date <= last && !matchedIds.Contains(e.Id)))
                    plan.Rows.Add(new("Ledger", e, "Unexpected • absent from statement range", false));
            }
            if (plan.Rows.Count == 0)
                plan.Warnings.Add("No recognizable records. Use a CSV with Date,Side,Code,Quantity,Price,Fee,Net,Reference.");
            return plan;
        }

        void ReadTotals(Table table, bool deposits)
        {
            // Cached workbook checks are intentionally never posted as ledger rows.
            foreach (var row in table.Rows)
            {
                void Read(string metric, string value)
                {
                    if (value.Length == 0) return;
                    try { plan.Totals[metric] = Number(value, metric); }
                    catch (FormatException) { plan.Warnings.Add($"Could not verify {metric} from cached cells."); }
                }
                if (!deposits)
                {
                    if (row.Number == 2)
                    {
                        Read("Dividend count", row[7]);
                        Read("Dividends", row[8]);
                    }
                    continue;
                }
                string metric = row[4].ToUpperInvariant() switch
                {
                    "NO. OF DEPOSITS" => "Deposit count",
                    "TOTAL AMOUNT OF DEPOSIT" => "Deposits",
                    "TOTAL COST OF PORTFOLIO" => "Cost",
                    "BUYING POWER" => "Buying power",
                    "TOTAL OF DIVIDENDS" => "Dividends",
                    "TOTAL WITHDRAWALS" => "Withdrawals",
                    _ => ""
                };
                if (metric != "") Read(metric, row[5]);
            }
        }

        void Summary(Table table, bool isShares)
        {
            plan.Mappings.Add($"{table.Name} • " + (isShares
                ? "A security • C quantity • D bought • E sold • checks only"
                : "A security • F cost check • G target return • K sale quantity"));
            foreach (var r in table.Rows.Skip(1))
            {
                if (string.IsNullOrWhiteSpace(r[1])) continue;
                string address = $"{table.Name} • {r.Number}";
                try
                {
                    string code = Symbol(r[1]);
                    plan.Directory.TryAdd(code, new(code, r[2] == "" ? code : r[2]));
                    void Check(int column, string metric)
                    {
                        if (r[column].Length == 0) return;
                        try { plan.Holdings[(code,metric)] = Number(r[column], metric); }
                        catch (FormatException) { plan.Warnings.Add($"{address} • unavailable {metric} check."); }
                    }
                    if (isShares)
                    {
                        Check(3, "Quantity");
                        Check(4, "Bought");
                        Check(5, "Sold");
                    }
                    else
                    {
                        Check(6, "Cost");
                        if (r[7] == "") continue;
                        decimal rate = Number(r[7], "target return");
                        decimal? sell = r[11] == "" ? null : Number(r[11], "intended sale quantity");
                        if (rate < 0 || sell < 0) throw new FormatException("Negative target return or selling quantity.");
                        var item = new Item("Target", code, portfolio, account, code, Value: rate, Target: sell);
                        bool fresh = targets.Add(code);
                        plan.Rows.Add(new(address, item, fresh ? "Calculator preference" : "Existing target retained", fresh));
                    }
                }
                catch (FormatException ex) { plan.Rows.Add(new(address, null, ex.Message, failed: true)); }
            }
        }

        void ReadRates(Table table, int year)
        {
            var top = table.Rows.FirstOrDefault(x => x.Number == 1);
            var next = table.Rows.FirstOrDefault(x => x.Number == 2);
            if (top == null || top[25].ToUpperInvariant() != "COMMISSION RATE") return;
            var address = $"{table.Name} • Z1–2";
            try
            {
                decimal rate = Number(top[26], "commission rate");
                decimal? day = next != null && next[25].ToUpperInvariant() == "DAY TRADE RATE" ?
                    Number(next[26], "day trade rate") : null;
                if (rate is < 0 or >= 1 || day is < 0 or >= 1 || year == 0)
                    throw new FormatException("Invalid rates or year.");
                var schedule = new Schedule(account, new DateTime(year, 1, 1), rate, rate, DayRate: day);
                bool fresh = schedules.Add(schedule.Date);
                plan.Rows.Add(new(address, schedule, fresh ? $"Proposed from 1 Jan {year}" : "Existing schedule retained", fresh));
            }
            catch (FormatException e) { plan.Rows.Add(new(address, null, e.Message, failed: true)); }
        }
    }
}

