using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace EquityFlow;

/// <summary>Exchange through user-selected files only. No access to a MoneyFlow database.</summary>
public sealed record MoneyFlowStatement(string[] Accounts, IReadOnlyList<MoneyFlowLeg> Legs, bool Sinhala);
public sealed record MoneyFlowLeg(int Row,string Stamp,string Account,string Journal,string Change);
public sealed record BankLine(DateTime Date,string Description,decimal Amount,string Reference);
public sealed record BankExport(IReadOnlyList<BankLine> Rows,int Inbound,int BeyondPrecision);

public static partial class Importer
{
    public static MoneyFlowStatement ReadMoneyFlow(string path)
    {
        CheckSize(path);
        var source=Path.GetExtension(path).ToLowerInvariant() switch{
            ".xlsx"=>Workbook(path).Single(),
            ".csv"=>Delimited(File.ReadAllText(path,new UTF8Encoding(false,true)),"MoneyFlow"),
            _=>throw new InvalidDataException("Select a MoneyFlow CSV or Excel report.")
        };
        if(source.Rows.Count<2)throw new InvalidDataException("The MoneyFlow report has no activity.");
        var headings=Enumerable.Range(1,5).Select(i=>source.Rows[0][i]).ToArray();
        bool si=headings.SequenceEqual(["දිනය හා වේලාව","ගිණුම","ගනුදෙනුව","වෙනස","ශේෂය"]);
        if(!si&&!headings.SequenceEqual(["When","Account","Journal","Change","Balance"]))
            throw new InvalidDataException("Export Internal transfers in MoneyFlow. Choose both accounts and show amounts.");
        var lines=source.Rows.Skip(1).Select(r=>new MoneyFlowLeg(r.Number,r[1],r[2],r[3],r[4])).ToArray();
        var accounts=lines.Select(x=>x.Account).Where(x=>x!="").Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray();
        return new(accounts,lines,si);
    }
}

public static partial class MoneyFlowBridge
{
    public const string Prefix="moneyflow/v1/";
    public static readonly string[] DateFormats=["dd MMM yyyy","yyyy-MM-dd","dd/MM/yyyy","MM/dd/yyyy"];
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;

    public static ImportPlan Prepare(MoneyFlowStatement report, Book data, string portfolio, string account,
        string source, string bank, string broker, string dateFormat, string currency, string file)
    {
        RequireScope(data,portfolio,account);
        if(!Regex.IsMatch(source,"^[A-Za-z0-9_-]{1,50}$"))
            throw new ArgumentException("Use a permanent source label of 1–50 letters, digits, underscores or hyphens.");
        if(bank.Equals(broker,StringComparison.OrdinalIgnoreCase)||!report.Accounts.Contains(bank)||!report.Accounts.Contains(broker))
            throw new ArgumentException("Choose two different accounts from the report.");
        if(!DateFormats.Contains(dateFormat))throw new ArgumentException("Choose the date format used in MoneyFlow.");
        var result=new ImportPlan(data,portfolio,account,file);
        result.Sheets.Add("MoneyFlow • "+bank+" ⇄ "+broker+" • "+currency);
        result.Mappings.Add($"When → {dateFormat} + time\nJournal → {source} + transaction ID\nPositive change in {broker} → Deposit\nNegative change in {broker} → Withdrawal");
        var seen=data.Entries.Where(e=>e.ImportKey.StartsWith(Prefix,StringComparison.Ordinal)).ToLookup(e=>e.ImportKey);
        var posted=data.Entries.Where(e=>e.Kind is Kind.Deposit or Kind.Withdrawal && e.State is State.Confirmed or State.Filled)
            .ToLookup(x=>(x.Date.Date,x.Kind,x.Amount));
        var legs=report.Legs.Select(x=>(row:x,match:Regex.Match(x.Journal,@"^#(?<id>[1-9]\d*)\s+(?<type>.+)$"))).ToArray();
        bool Relevant(MoneyFlowLeg r)=>r.Account==broker||r.Account==bank;
        foreach(var (row,_) in legs.Where(x=>!x.match.Success&&Relevant(x.row)))
            result.Rows.Add(new("Row "+row.Row,null,"Missing journal ID",false,true));
        bool reversals=legs.Any(p=>Relevant(p.row)&&p.match.Groups["type"].Value is "Reversal" or "ආපසු හැරවීම");
        if(reversals)result.Warnings.Add("A reversal affects the chosen accounts. Verify the source journal and use a report without reversed pairs. Posting is disabled.");
        foreach(var group in legs.Where(x=>x.match.Success).GroupBy(x=>x.match.Groups["id"].Value))
        {
            var entries=group.ToArray();
            if(!entries.Any(p=>p.row.Account==broker))continue;
            var label=source+" #"+group.Key;
            if(entries.Any(x=>x.match.Groups["type"].Value is not ("Transfer" or "මුදල් මාරුව"))){
                result.Rows.Add(new(label,null,"Skipped • not a plain transfer",false));continue;
            }
            var investment=entries.Where(x=>x.row.Account==broker).Select(x=>x.row).ToArray();
            var bankLeg=entries.Where(x=>x.row.Account==bank).Select(x=>x.row).ToArray();
            if(investment.Length!=1||bankLeg.Length!=1||entries.Length!=2){
                result.Rows.Add(new(label,null,"Expected one leg in each selected account",false,true));continue;
            }
            try
            {
                var row=investment[0];
                var culture=report.Sinhala?CultureInfo.GetCultureInfo("si-LK"):Inv;
                if(row.Stamp!=bankLeg[0].Stamp||!DateTime.TryParseExact(row.Stamp,[dateFormat+" HH:mm",dateFormat+" hh:mm tt"],culture,DateTimeStyles.AllowWhiteSpaces,out var time)||time>DateTime.Now)
                    throw new FormatException("Check the dates, times and date pattern.");
                decimal amount=ParseChange(row.Change,currency);
                if(amount==0||amount+ParseChange(bankLeg[0].Change,currency)!=0)throw new FormatException("Unbalanced transfer or attached fee. Check both amounts.");
                string key=Prefix+source.ToUpperInvariant()+"/"+group.Key;
                var e=new Entry{ImportKey=key,Reference="MF/"+source+"/"+group.Key,PortfolioId=portfolio,AccountId=account,
                    Kind=amount>0?Kind.Deposit:Kind.Withdrawal,Date=time,Amount=Math.Abs(amount),Notes=$"MoneyFlow • {bank} ⇄ {broker}"};
                var existing=seen[key].FirstOrDefault();
                if(existing!=null)
                {
                    bool identical=existing.Date==time&&existing.Amount==e.Amount&&existing.Kind==e.Kind&&existing.PortfolioId==portfolio&&existing.AccountId==account;
                    result.Rows.Add(new(label,existing,identical?"Matched • already imported":"Journal ID already linked • check source and scope",false));
                    continue;
                }
                // MoneyFlow's report omits statement references. Avoid cycling a previously exported
                // movement back into this or another real portfolio, even if its timestamp lost seconds.
                var same=posted[(time.Date,e.Kind,e.Amount)].FirstOrDefault(x=>data.Portfolios.Any(p=>!p.Virtual&&p.Id==x.PortfolioId));
                if(same!=null)
                {
                    result.Rows.Add(new(label,same,"Same day and amount • review possible match",false));
                    continue;
                }
                result.Rows.Add(new(label,e,reversals?"Held • check reversals":"Review both legs",!reversals){Include=false});
            }
            catch(FormatException ex){result.Rows.Add(new(label,null,ex.Message,false,true));}
        }
        if(result.Rows.Count==0)result.Warnings.Add("No transfers found for the chosen broker account.");
        return result;
    }

    static void RequireScope(Book data,string p,string a)
    {
        if(!data.Portfolios.Any(x=>x.Id==p&&!x.Virtual)||!data.Accounts.Any(x=>x.Id==a))
            throw new InvalidOperationException("Choose one real portfolio and one broker account.");
    }

    static decimal ParseChange(string raw,string currency)
    {
        var m=Regex.Match(raw,@"^(?<currency>[A-Z]{3}|Rs\.|රු\.)\s+(?<amount>-?(?:\d+|\d{1,3}(?:,\d{3})+)\.\d{2})$");
        string unit=m.Groups["currency"].Value;
        if(unit is "Rs." or "රු.") unit="LKR";
        if(!m.Success||unit!=currency||!decimal.TryParse(m.Groups["amount"].Value,NumberStyles.Number,Inv,out var amount))
            throw new FormatException("Missing, masked or incompatible currency or amount.");
        return amount;
    }

    public static BankExport Outbound(Book data, string portfolio, string account, DateTime from, DateTime to, Method method,string otherAccount)
    {
        RequireScope(data,portfolio,account);
        if(string.IsNullOrWhiteSpace(otherAccount)||otherAccount.Trim().Length<3||otherAccount.Length>100||otherAccount.Any(char.IsControl))
            throw new ArgumentException("Enter the exact MoneyFlow broker account name (at least 3 characters).");
        if(from.Date>to.Date||to.Date>DateTime.Today)throw new ArgumentException("Choose a date range through today.");
        var lines=new List<BankLine>();int inbound=0,precision=0;
        foreach(var leg in Engine.Calculate(data,to,portfolio,account,method).Ledger)
        {
            var e=leg.Entry;
            if(e.Date.Date<from.Date || !(e.Kind is Kind.Deposit or Kind.Withdrawal || e.Kind==Kind.Dividend&&e.ToBank&&leg.Dividend>0))continue;
            if(e.ImportKey.StartsWith(Prefix,StringComparison.Ordinal)){inbound++;continue;}
            if(!leg.Settled)continue;
            decimal amount=e.Kind==Kind.Dividend?leg.Dividend:-leg.Amount;
            if(amount==0||decimal.Round(amount,2)!=amount||Math.Abs(amount)>long.MaxValue/100m){precision++;continue;}
            var description=e.Kind==Kind.Dividend?"EquityFlow dividend "+e.Code:"EquityFlow transfer "+otherAccount.Trim();
            if(description.Any(char.IsControl))throw new InvalidDataException("Invalid security code or account name.");
            lines.Add(new(e.Date,description,amount,"EF-"+e.Id));
        }
        return new(lines,inbound,precision);
    }

    public static void WriteCsv(string path,BankExport export)
    {
        if(!Path.GetExtension(path).Equals(".csv",StringComparison.OrdinalIgnoreCase)||export.Rows.Count is 0 or >25000)
            throw new InvalidOperationException("Select a new CSV file for 1 to 25,000 movements.");
        static string Quote(string value)=>"\""+value.Replace("\"","\"\"")+"\"";
        var lines=export.Rows.Select(x=>string.Join(",",x.Date.ToString("yyyy-MM-dd HH:mm:ss",Inv),Quote(x.Description),x.Amount.ToString("0.00",Inv),Quote(x.Reference)));
        var temp=Path.GetFullPath(path)+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllLines(temp,lines.Prepend("Date,Description,Amount,Reference"),new UTF8Encoding(true));
            File.Move(temp,path,false);
        }
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
