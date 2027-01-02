using CommunityToolkit.Mvvm.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using static System.String;

namespace EquityFlow;

public sealed class Workspace(Store store) : ObservableObject
{
    public Store Store { get; } = store;
    public Book Data { get; private set; } = null!;
    internal LivePriceWindow LivePrices { get; } = new();
    internal Book ValuationBook { get; private set; } = null!;
    public Snapshot Current { get; private set; } = null!;
    public string? P, A;
    public DateTime AsOf = DateTime.Today;
    public DateTime From = DateTime.Today.AddMonths(-3);
    public string Range = "3M";
    public int Page;
    public bool Paper => P != null && Data.Portfolios.Any(x => x.Id == P && x.Virtual);
    public Method Method => Enum.Parse<Method>(Get("Method","WeightedAverage"));
    public string Currency => Get("Currency","LKR");
    public string Get(string key, string fallback = "") => Data.Settings.GetValueOrDefault(key, fallback);
    public bool IsSi => Get("Language") == "සිංහල";
    public string T(string en,string si) => IsSi ? si : en;
    public void Set(string key, string val)
    {
        try { Store.Set(key,val); }
        catch (CloudException e) when (e.EditCommitted) { Data.Settings[key]=val; throw; }
        Data.Settings[key]=val;
    }
    public string Money(decimal? n) => n?.ToString(Get("Decimals","2")=="4"?"N4":"N2", CultureInfo.InvariantCulture) ?? "N/A";
    public static string Number(decimal? n) => n?.ToString("0.##########",CultureInfo.InvariantCulture)??"N/A";
    public string Day(DateTime? value) => value?.ToString(Get("Format","yyyy-MM-dd"),CultureInfo.InvariantCulture)??"—";
    public static string Pct(decimal? value) => value?.ToString("+0.00;-0.00;0.00",CultureInfo.InvariantCulture) is string s ? s+"%" : "N/A";
    public string Port(string? id) => Data.Portfolios.FirstOrDefault(x=>x.Id==id)?.Name??T("All portfolios","සියලු කළඹ");
    public string Broker(string? id) => Data.Accounts.FirstOrDefault(x=>x.Id==id)?.Name??T("All accounts","සියලු ගිණුම්");
    public Security? Company(string? code) => Data.Securities.FirstOrDefault(x=>x.Code==code);
    public string Name(string code) => Company(code)?.Name??code;
    public List<Portfolio> Portfolios => Data.Portfolios.Where(x=>x.Virtual==Paper).ToList();
    public List<Price> Prices(string code) => ValuationBook.Prices.Where(x=>x.Code==code && x.Date.Date<=AsOf).OrderBy(x=>x.Date).ToList();
    public IEnumerable<Entry> Entries => Data.Entries.Where(e=>(P==null?Data.Portfolios.Any(x=>x.Id==e.PortfolioId&&!x.Virtual):e.PortfolioId==P)
        && (A==null||e.AccountId==A||e.ToAccountId==A)).OrderByDescending(x=>x.Date).ThenByDescending(x=>x.Sequence);
    public IEnumerable<Item> Items(string type) => Data.Items.Where(x=>x.Type==type &&
        (x.PortfolioId=="" || (P==null?Data.Portfolios.Any(p=>p.Id==x.PortfolioId&&!p.Virtual):P==x.PortfolioId))
        && (A==null||x.AccountId==""||A==x.AccountId)).OrderByDescending(x=>x.Priority).ThenByDescending(x=>x.Date);
    public Snapshot Scope(DateTime? date=null,string? p=null,string? a=null,Book? book=null,Method? method=null)
        => Engine.Calculate(book??ValuationBook,date??AsOf,p??P,a??A,method??Method,Paper);
    public Performance History(DateTime? start=null,DateTime? end=null) => Analytics.Measure(ValuationBook,start??From,end??AsOf,P,A,Method,Paper);
    public void Load(bool startup=false)
    {
        Data=Store.Load();
        if(Data.Portfolios.Count==0 || Data.Accounts.Count==0)
        {
            if(Data.Portfolios.Count==0) Store.Save(new Portfolio("Personal"));
            if(Data.Accounts.Count==0) Store.Save(new Account("Primary account"));
            Data=Store.Load();
        }
        if(startup)
        {
            LivePrices.Clear();
            P=Get("Portfolio",Data.Portfolios.First(x=>!x.Virtual).Id);
            A=Get("Account",Data.Accounts[0].Id);
            Page=int.TryParse(Get("Startup"),out var start) && start is >=0 and <=19 ? start:0;
        }
        if(!Data.Portfolios.Any(x=>x.Id==P)) P=null;
        if(!Data.Accounts.Any(x=>x.Id==A)) A=null;
        Refresh();
    }
    public void Refresh()
    {
        ValuationBook=LivePrices.View(Data);
        Current=Scope();
        OnPropertyChanged(nameof(Current));
    }
    public void Save(params Entity[] records)
    {
        // A failed remote acknowledgement can follow a successful local transaction.
        // Subsequent previews must already see that edit while Drive retries.
        try { Store.Save(records); }
        catch (CloudException e) when (e.EditCommitted) { Load(); throw; }
        Load();
    }
    public Book Project(IEnumerable<Entity> records)
    {
        var copy=Store.Load();
        long last=copy.Entries.Select(x=>x.Sequence).DefaultIfEmpty().Max();
        foreach(var record in records)
        {
            static void Put<T>(List<T> list,T x) where T:Entity{list.RemoveAll(a=>a.Id==x.Id);list.Add(x);}
            switch(record)
            {
                case Entry e: Put(copy.Entries,e.Sequence==0?e with{Sequence=++last}:e);break;
                case Schedule s: Put(copy.Schedules,s);break;
                case Price q: Put(copy.Prices,q);break;
                case Security c: Put(copy.Securities,c);break;
                case Item i: Put(copy.Items,i);break;
            }
        }
        Engine.Validate(copy,Method);
        return copy;
    }
    public static string Impact(Snapshot before,Snapshot after,string code)
    {
        static string F(Snapshot s,string c)
        {
            var h=s.Holdings.FirstOrDefault(x=>x.Code==c);
            return $"{Label("Cash")}   {Number(s.Cash)}    •    {Label("Buying power")}   {Number(s.BuyingPower)}\n{Label("Basis")}   {Number(s.Cost)}    •    {Label("Realized")}   {Number(s.Realized)}" +
                (c.Length==0?"":$"\n{c}    {Number(h?.Quantity??0)} {Label("shares")}    •    {Label("Average")}   {Number(h?.Average)}    •    {Label("Cost")}   {Number(h?.Cost??0)}");
        }
        return $"{Label("Before")}\n{F(before,code)}\n\n{Label("After")}\n{F(after,code)}"+(after.Warnings.Count>0?"\n\n"+Join("\n",after.Warnings.Take(4).Select(UI.Message)):"");
    }
    public decimal? Goal(Item g)
    {
        var snap=Engine.Calculate(ValuationBook,AsOf,g.PortfolioId.Length==0?null:g.PortfolioId,null,Method,Paper);
        DateTime start=g.Date??DateTime.MinValue;
        return g.Category switch {
            "Contributions"=>snap.NetCapital,
            "Monthly deposits"=>snap.Ledger.Where(x=>x.Entry.Kind==Kind.Deposit && x.Entry.Date>=start && x.Entry.Date.Month==AsOf.Month && x.Entry.Date.Year==AsOf.Year).Sum(x=>x.Amount),
            "Annual dividends"=>snap.Ledger.Where(x=>x.Entry.Date.Year==AsOf.Year && x.Entry.Date>=start).Sum(x=>x.Dividend),
            "Manual"=>g.Value, _=>snap.Equity};
    }
    public void ChangeRange(string range)
    {
        Range=range;
        AsOf=DateTime.Today;
        From=range switch{
          "1D"=>AsOf,"1W"=>AsOf.AddDays(-6),"1M"=>AsOf.AddMonths(-1),"3M"=>AsOf.AddMonths(-3),"6M"=>AsOf.AddMonths(-6),
          "YTD"=>new(AsOf.Year,1,1),"1Y"=>AsOf.AddYears(-1),
          _=>Entries.Where(e=>e.Date.Date<=AsOf).Select(e=>e.Date.Date).DefaultIfEmpty(AsOf).Min()};
    }
    public void MoneyFlow(string path)
    {
        if(Paper)throw new InvalidOperationException("Switch to a real portfolio to export.");
        if(!Path.GetExtension(path).Equals(".json",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Use a JSON file for the MoneyFlow export.");
        var events=Current.Ledger.Where(x=>x.Entry.Date.Date>=From && !x.Entry.ImportKey.StartsWith(MoneyFlowBridge.Prefix,StringComparison.Ordinal) && (x.Entry.Kind is Kind.Deposit or Kind.Withdrawal or Kind.Dividend || x.Fees!=0))
          .Select(x=>new {id=x.Entry.Id, origin="EquityFlow",x.Entry.PortfolioId,x.Entry.AccountId,date=x.Entry.Date,kind=x.Entry.Kind.ToString(),
          transferReference=x.Entry.Reference,brokerCash=x.Entry.Kind is Kind.Deposit or Kind.Withdrawal ? x.Amount:0,dividend=x.Dividend,x.Entry.ToBank,
          embeddedFee=x.Fees});
        File.WriteAllText(path,JsonSerializer.Serialize(new{schema="equityflow.moneyflow/1",currency=Currency,asOf=AsOf,portfolio=P,account=A,equity=Current.Equity,events},new JsonSerializerOptions{WriteIndented=true}));
    }
}
