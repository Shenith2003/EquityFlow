using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;

namespace EquityFlow;

public static partial class Importer
{
    public static ImportPlan Preview(string path, Book book, string portfolioId, string accountId,
        bool dividendsToBank = true, string? tesseractPath = null)
    {
        CheckSize(path);
        var parser = new Parser(book, portfolioId, accountId, dividendsToBank, path);
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension == ".xlsx")
        {
            foreach (var sheet in Workbook(path)) parser.Parse(sheet);
        }
        else
        {
            var text = ReadText(path, tesseractPath);
            if (extension is ".csv" or ".tsv") parser.Parse(Delimited(text, "Statement"));
            else parser.ParseText(text);
        }
        return parser.Finish();
    }

    public static ImportPlan FromText(string text, Book book, string portfolioId, string accountId, bool dividendsToBank = true)
    {
        var parser = new Parser(book, portfolioId, accountId, dividendsToBank, "Reviewed text");
        parser.ParseText(text);
        return parser.Finish();
    }

    private static string Alias(string label)
    {
        string key = Regex.Replace(label.ToUpperInvariant(), "[^A-Z0-9]", "").Replace("LKR", "");
        return key switch
        {
            "TYPE" or "SIDE" or "TRANSACTION" or "TRANSACTIONTYPE" or "ACTION" or "BUYSELL" or "BS" => "Side",
            "SECURITY" or "SECURITYCODE" or "CODE" or "SYMBOL" or "TICKER" or "STOCK" => "Code",
            "NAME" or "COMPANY" or "COMPANYNAME" or "SECURITYNAME" => "Name",
            "ORDERED" or "ORDERDATE" or "ORDEREDDATE" => "Ordered",
            "EXECUTION" or "FILLED" or "FILLEDDATE" or "TRADEDATE" or "EXECUTIONDATE" or "TRADEDATETIME" => "Filled",
            "SETTLED" or "SETTLEMENT" or "SETTLEMENTDATE" => "Settlement",
            "DATE" or "TRANSACTIONDATE" or "DATETIME" or "TIMESTAMP" or "PAYMENTDATE" => "Date",
            "BUYQTY" or "BUYQUANTITY" => "Buy quantity",
            "SELLQTY" or "SELLQUANTITY" => "Sell quantity",
            "BUYPRICE" or "BUYINGPRICE" => "Buy price",
            "SELLPRICE" or "SELLINGPRICE" => "Sell price",
            "QUANTITY" or "QTY" or "SHARES" or "UNITS" => "Quantity",
            "PRICE" or "EXECUTIONPRICE" or "UNITPRICE" or "RATE" => "Price",
            "COMMISSION" or "FEE" or "FEES" or "TRANSACTIONFEES" or "BROKERAGE" or "TOTALFEES" => "Fee",
            "OTHERFEE" or "OTHERFEES" or "LEVY" or "ADDITIONALFEES" => "Other",
            "REFERENCE" or "REF" or "ORDERREFERENCE" or "ORDERREF" or "TRADENO" => "Reference",
            "CONTRACTNOTE" or "CONTRACT" or "CONTRACTNOTEREFERENCE" or "CONTRACTNO" or "CONTRACTNOTENO" => "Contract",
            "NET" or "NETAMOUNT" or "SETTLEMENTAMOUNT" or "NETPROCEEDS" or "NETVALUE" => "Net",
            "AMOUNT" or "VALUE" or "GROSS" or "GROSSAMOUNT" => "Amount",
            "DIPOSITAMOUNT" or "DEPOSITAMOUNT" or "DEPOSIT" => "Deposit",
            "WITHDRAWAL" or "WITHDRAWALAMOUNT" => "Withdrawal",
            "DIVIDENDS" or "DIVIDEND" or "DIVIDENDAMOUNT" or "GROSSDIVIDEND" => "Dividend",
            "TAX" or "WITHHOLDINGTAX" or "WHT" => "Tax",
            "DESTINATION" or "PAYMENTDESTINATION" => "Destination",
            "CLOSE" or "LAST" or "CLOSINGPRICE" or "CLOSEPRICE" or "MARKETPRICE" or "LASTPRICE" => "Close",
            "OPEN" or "OPENINGPRICE" => "Open",
            "HIGH" => "High", "LOW" => "Low", "VOLUME" => "Volume",
            "MARKETCAPITALIZATION" or "MARKETCAP" => "Market cap",
            "SOURCE" or "PROVIDER" => "Source",
            "BALANCE" or "CASHBALANCE" or "CLOSINGBALANCE" => "Balance",
            "STATUS" or "STATE" => "State",
            "NOTES" => "Notes",
            _ => ""
        };
    }

    private static decimal Number(string value, string label)
    {
        if (value == "") throw new FormatException($"Missing {label}.");
        if (value.Length > 60 || !Regex.IsMatch(value, @"^[+-]?(?:(?:\d{1,3}(?:,\d{3})+|\d+)(?:\.\d*)?|\.\d+)(?:[Ee][+-]?\d+)?$")
            || !decimal.TryParse(value, NumberStyles.Float | NumberStyles.AllowThousands, Invariant, out var number))
            throw new FormatException($"Invalid {label}. Use decimal point notation.");
        return number;
    }

    private static DateTime Date(string value, string label, Table table)
    {
        if (value.Length == 0) throw new FormatException($"Missing {label}.");
        if (table.Excel && decimal.TryParse(value, NumberStyles.Float, Invariant, out var serial)
            && serial >= 0 && serial < 2_950_000)
        {
            var origin = table.Epoch1904 ? new DateTime(1904, 1, 1) : new DateTime(1899, 12, 30);
            if (!table.Epoch1904 && serial < 61) throw new FormatException($"Invalid {label}.");
            return origin.AddTicks((long)decimal.Round(serial * TimeSpan.TicksPerDay, 0));
        }
        string[] patterns = ["yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd H:mm", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
            "d/M/yyyy", "d-M-yyyy", "d-MMM-yyyy", "d MMM yyyy", "d/M/yyyy H:mm", "d/M/yyyy H:mm:ss", "yyyy/MM/dd"];
        return DateTime.TryParseExact(value, patterns, Invariant, DateTimeStyles.AllowWhiteSpaces, out var date)
            ? date : throw new FormatException($"Invalid {label}. Use yyyy-MM-dd or dd/MM/yyyy.");
    }

    private static string Symbol(string input)
    {
        string code = input.ToUpperInvariant();
        if (!Regex.IsMatch(code, @"^[A-Z0-9][A-Z0-9._& /-]{0,49}$"))
            throw new FormatException("Missing or invalid security code.");
        return code;
    }

    private static string Identity(Entry e)
    {
        // Scope by portfolio and broker in the store. Exclude filenames, sheet names and row numbers.
        string canonical = FormattableString.Invariant(
            $"{e.Kind}|{e.Date:O}|{e.Code.ToUpperInvariant()}|{e.Quantity:G29}|{e.Price:G29}|{e.Fee + e.OtherFee:G29}|{e.Amount:G29}|{e.Tax:G29}|{e.Reference.Trim().ToUpperInvariant()}|{e.Contract.Trim().ToUpperInvariant()}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private sealed partial class Parser
    {
        readonly ImportPlan plan;
        readonly string portfolio, account;
        readonly bool toBank;
        readonly HashSet<string> keys = [];
        readonly HashSet<string> matchedIds = [];
        readonly HashSet<(string, DateTime)> quotes;
        readonly HashSet<string> targets;
        readonly HashSet<DateTime> schedules;
        readonly List<Entry> history;
        readonly Dictionary<(DateTime, Kind, string), List<Entry>> events = [];
        readonly Dictionary<string, List<Entry>> contracts = new(StringComparer.OrdinalIgnoreCase);
        readonly List<DateTime> statementDates = [];

        public Parser(Book source, string portfolio, string account, bool toBank, string file)
        {
            if (string.IsNullOrWhiteSpace(portfolio) || string.IsNullOrWhiteSpace(account))
                throw new ArgumentException("Choose a portfolio and broker before importing.");
            this.portfolio = portfolio;
            this.account = account;
            this.toBank = toBank;
            plan = new(source, portfolio, account, file);
            quotes = source.Prices.Select(p => (p.Code.ToUpperInvariant(), p.Date)).ToHashSet();
            targets = source.Items.Where(i => i.Type == "Target" && i.PortfolioId == portfolio && i.AccountId == account)
                .Select(i => i.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
            schedules = source.Schedules.Where(s => s.AccountId == account).Select(s => s.Date.Date).ToHashSet();
            history = source.Entries.Where(e => e.PortfolioId == portfolio && e.AccountId == account &&
                e.State is State.Filled or State.Received or State.PartiallyReceived or State.Confirmed).ToList();
            foreach (var e in history) Remember(e);
        }

        private void Remember(Entry e)
        {
            if (e.ImportKey.Length > 0) keys.Add(e.ImportKey);
            keys.Add(Identity(e));
            var group = (e.Date.Date, e.Kind, e.Code.ToUpperInvariant());
            if (!events.TryGetValue(group, out var entries)) events[group] = entries = [];
            entries.Add(e);
            if (e.Contract.Length > 0)
            {
                if (!contracts.TryGetValue(e.Contract, out var groupEntries)) contracts[e.Contract] = groupEntries = [];
                groupEntries.Add(e);
            }
        }

        public void ParseText(string text)
        {
            plan.Warnings.Add("Check extracted fields against the original document before posting any row.");
            Table? candidate = null;
            try { candidate = Delimited(text, "Extract"); }
            catch (MalformedLineException) { /* Parse a labelled document or printed rows instead. */ }
            Parse(candidate is not null && Header(candidate) != null ? candidate : ContractRows(text, "Extract"));
        }

        private static SourceRow? Header(Table table) => table.Rows.Take(30).FirstOrDefault(row =>
        {
            var fields = row.Cells.Values.Select(Alias).ToHashSet();
            return (fields.Contains("Date") || fields.Contains("Filled"))
                && fields.Overlaps(["Code", "Deposit", "Withdrawal", "Side", "Amount"]);
        });

        public void Parse(Table table)
        {
            plan.Sheets.Add(table.Name);
            string sheet = table.Name.Trim().ToUpperInvariant();
            if (sheet is "SHARES" or "PROFIT CALCULATOR")
            {
                Summary(table, sheet == "SHARES");
                return;
            }
            var year = Regex.Match(sheet, @"^(\d{4})\s+RECORDS$");
            if (sheet == "DEPOSIT") ReadTotals(table, true);
            if (sheet == "DIVIDENDS") ReadTotals(table, false);
            bool trades = year.Success;
            var header = Header(table);
            if (header == null)
            {
                plan.Warnings.Add($"{table.Name} • No recognized headers. Check dates and column names.");
                return;
            }
            Dictionary<string, int> map = [];
            foreach (var (column, label) in header.Cells)
            {
                var field = Alias(label);
                if (field == "") continue;
                if (!map.TryAdd(field, column))
                {
                    plan.Warnings.Add($"{table.Name} • Ambiguous {field} columns. Rename before importing.");
                    return;
                }
            }
            plan.Mappings.Add($"{table.Name} • " + string.Join(", ", map.Select(p => $"{header[p.Value]} → {p.Key}")));
            if (trades) ReadRates(table, int.Parse(year.Groups[1].Value, Invariant));
            bool prices = map.ContainsKey("Close") || (!map.ContainsKey("Side") && map.ContainsKey("Price") && !map.ContainsKey("Quantity"));
            if(prices && (!IsPriceList(map.Keys.ToHashSet()) || map.ContainsKey("Date") && map.ContainsKey("Filled")))
            {
                plan.Warnings.Add($"{table.Name} • Ambiguous price or transaction columns. Use Map columns to select one price and one date, or import trades separately.");
                return;
            }
            bool dividendSheet = sheet == "DIVIDENDS" || map.ContainsKey("Dividend");
            if (dividendSheet && !map.ContainsKey("Destination"))
                plan.Warnings.Add($"No dividend destination column. Selected {(toBank ? "bank" : "broker")} for received dividends.");
            foreach (var row in table.Rows.Where(r => r.Number > header.Number))
            {
                string address = $"{table.Name} • {row.Number}";
                string Get(string key) => row[map.GetValueOrDefault(key)];
                string First(params string[] names) => names.Select(Get).FirstOrDefault(v => v.Length > 0) ?? "";
                if (trades && First("Side", "Ordered", "Filled", "Code", "Name", "Buy quantity", "Sell quantity",
                        "Buy price", "Sell price", "Quantity", "Price") == "") continue;
                if (map.Keys.All(k => Get(k) == "")) continue;
                try
                {
                    if (Get("Balance") != "") plan.Totals["Cash"] = Number(Get("Balance"), "closing balance");
                    var date = Date(First("Filled", "Date"), "execution or payment date", table);
                    if (date.Year < 1900 || date.Date > DateTime.Today)
                        throw new FormatException("Use a valid historical date for completed records.");
                    string code = Get("Code") == "" && !prices && !dividendSheet ? "" : Symbol(Get("Code"));
                    if (code != "")
                    {
                        string name = Get("Name");
                        if (name.StartsWith('#')) name = "";
                        if (name.Length != 0 || !plan.Directory.ContainsKey(code))
                            plan.Directory[code] = new(code, name.Length == 0 ? code : name);
                    }
                    if (prices)
                    {
                        decimal? Optional(string key) => Get(key) == "" ? null : Number(Get(key), key);
                        var p = new Price(code, date, Number(First("Close", "Price"), "closing price"),
                            Get("Source") == "" ? "File import" : "File • " + Get("Source"), Optional("Open"), Optional("High"),
                            Optional("Low"), Optional("Volume"), Optional("Market cap"));
                        if (date.Date > DateTime.Today || p.Close <= 0 || p.Open <= 0 || p.Low <= 0 || p.High <= 0 ||
                            p.Low > p.Open || p.High < p.Open || p.Low > p.Close || p.High < p.Close || p.Volume < 0 || p.MarketCap < 0)
                            throw new FormatException("Invalid quote date, range, price, volume or market cap.");
                        bool fresh = quotes.Add((code, date));
                        plan.Rows.Add(new(address, p, fresh ? "Ready" : "Duplicate timestamp • existing quote retained", fresh));
                        continue;
                    }
                    string side = Get("Side").ToUpperInvariant();
                    Kind kind = side switch
                    {
                        "BUY" or "B" => Kind.Buy, "SELL" or "S" => Kind.Sell,
                        "DEPOSIT" => Kind.Deposit, "WITHDRAWAL" => Kind.Withdrawal, "DIVIDEND" => Kind.Dividend,
                        "" when !map.ContainsKey("Side") && dividendSheet => Kind.Dividend,
                        "" when !map.ContainsKey("Side") && Get("Withdrawal") != "" && Get("Deposit") == "" => Kind.Withdrawal,
                        "" when !map.ContainsKey("Side") && Get("Withdrawal") == "" && (sheet == "DEPOSIT" || Get("Deposit") != "") => Kind.Deposit,
                        _ => throw new FormatException("Missing or invalid transaction side.")
                    };
                    if (Get("State").ToUpperInvariant() is not ("" or "FILLED" or "COMPLETED" or "RECEIVED" or "SETTLED"))
                        throw new FormatException("Confirm completed transactions only.");
                    var entry = new Entry
                    {
                        Kind = kind, Date = date, Code = code, PortfolioId = portfolio, AccountId = account,
                        Reference = Get("Reference"), Contract = Get("Contract"), Notes = Get("Notes")
                    };
                    if (kind is Kind.Buy or Kind.Sell)
                    {
                        if (code == "") throw new FormatException("Missing security code.");
                        if (trades && Get("Ordered") == "") throw new FormatException("Missing order date.");
                        var buy = kind == Kind.Buy;
                        string dir = buy ? "Buy" : "Sell";
                        string opposite = buy ? "Sell" : "Buy";
                        if (new[] { Get(opposite + " quantity"), Get(opposite + " price") }
                            .Any(x => x != "" && Number(x, "opposite-side values") != 0))
                            throw new FormatException("Both buy and sell fields have values.");
                        entry = entry with
                        {
                            Ordered = Get("Ordered") == "" ? null : Date(Get("Ordered"), "order date", table),
                            Settlement = Get("Settlement") == "" ? null : Date(Get("Settlement"), "settlement date", table),
                            Quantity = Number(First(dir + " quantity", "Quantity"), "quantity"),
                            Price = Number(First(dir + " price", "Price"), "price"),
                            Fee = Number(Get("Fee"), "commission or fee"),
                            OtherFee = Get("Other") == "" ? 0 : Number(Get("Other"), "additional fee")
                        };
                        if (entry.Quantity <= 0 || entry.Price <= 0 || entry.Fee < 0 || entry.OtherFee < 0)
                            throw new FormatException("Quantity and price must be positive. Fees cannot be negative.");
                        if (entry.Ordered > date || entry.Settlement?.Date < date.Date)
                            throw new FormatException("Check order, execution and settlement dates.");
                        var gross = entry.Quantity * entry.Price;
                        var net = gross + (buy ? 1 : -1) * (entry.Fee + entry.OtherFee);
                        if (Get("Amount") != "" && Math.Abs(gross - Number(Get("Amount"), "gross amount")) > .005m)
                            throw new FormatException("Gross amount differs from quantity × price.");
                        if (Get("Net") != "" && Math.Abs(net - Math.Abs(Number(Get("Net"), "net amount"))) > .005m)
                            throw new FormatException("Net amount differs. Check fees and levies.");
                        if (!trades) statementDates.Add(date.Date);
                    }
                    else
                    {
                        var amount = Number(First(kind.ToString(), "Amount"), "amount");
                        if (amount <= 0) throw new FormatException("Amount must be positive.");
                        entry = entry with { Amount = amount };
                        if (kind == Kind.Dividend)
                        {
                            if (code == "") throw new FormatException("Missing dividend security code.");
                            decimal tax = Get("Tax") == "" ? 0 : Number(Get("Tax"), "withholding");
                            if (tax < 0 || tax > amount) throw new FormatException("Invalid withholding.");
                            bool bank = Get("Destination").ToUpperInvariant() switch
                            {
                                "BANK" => true, "BROKER" => false, "" => toBank,
                                _ => throw new FormatException("Payment destination must be Bank or Broker.")
                            };
                            entry = entry with { State = State.Received, ToBank = bank, Tax = tax, Received = amount - tax };
                        }
                    }
                    AddEntry(address, entry);
                }
                catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentOutOfRangeException)
                {
                    plan.Rows.Add(new(address, null, ex.Message, failed: true));
                }
            }
        }
    }
}

