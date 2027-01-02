namespace EquityFlow;
public partial class Shell
{
    void PortfolioEdit(Portfolio? p=null,bool simulation=false)
    {
        var f=new Form(this,p!=null?"Edit portfolio":simulation?"Create virtual portfolio":"Create portfolio",450,344);
        f.Text("Name",p?.Name);f.Text("Strategy",p?.Strategy);
        if(p!=null)Remove(f,p);
        if(f.Run(()=>{
            string name=f.Required("Name");
            if(book.Portfolios.Any(q=>q.Id!=p?.Id&&q.Name.Equals(name,StringComparison.OrdinalIgnoreCase))||name==vm.Port(null))throw new ArgumentException("Choose a unique portfolio name.");
            var val=(p??new Portfolio(name,simulation)) with{Name=name,Strategy=f.S("Strategy")};
            vm.Save(val);vm.P=val.Id;vm.Refresh();return true;
        }))Render();
    }
    void AccountEdit(Account? a=null)
    {
        var f=new Form(this,a==null?"New broker account":"Broker profile",450,515);
        f.Note("Add the opening balance separately in Cash & funds, assigned to a portfolio.");
        f.Text("Nickname",a?.Name);f.Text("Broker",a?.Broker);f.Text("Account reference",a?.Reference);
        f.Choice("Status",["Active","Inactive"],a?.Active==false?"Inactive":"Active");
        if(a!=null)Remove(f,a);
        if(f.Run(()=>{
            string name=f.Required("Nickname");
            if(book.Accounts.Any(q=>q.Id!=a?.Id&&q.Name.Equals(name,StringComparison.OrdinalIgnoreCase))||name==vm.Broker(null))throw new ArgumentException("Choose a unique nickname.");
            var val=(a??new Account(name)) with{Name=name,Broker=f.S("Broker"),Reference=f.S("Account reference"),Active=f.S("Status")=="Active"};
            vm.Save(val);vm.A=val.Id;vm.Refresh();return true;
        }))Render();
    }
    void FeeEdit(Schedule? s=null)
    {
        var f=new Form(this,"Dated fee schedule",475,670);
        f.Note("Use percentage points (enter 1 for 1%). Fixed charge is added to the higher of the percentage fee and minimum. Saved executions keep their charges.");
        f.Choice("Broker account",book.Accounts.Select(x=>x.Name),vm.Broker(s?.AccountId??vm.A));
        f.Text("Effective date",s?.Date??DateTime.Today);f.Text("Buy %",s?.BuyRate*100);f.Text("Sell %",s?.SellRate*100);f.Text("Day trade %",s?.DayRate*100);
        f.Text("Minimum",s?.Minimum??0);f.Text("Fixed",s?.Fixed??0);
        if(s!=null)Remove(f,s);
        if(f.Run(()=>{
            var val=new Schedule(Aid(f),f.Date("Effective date").Date,f.N("Buy %")/100,f.N("Sell %")/100,f.N("Minimum"),f.N("Fixed"),f.Opt("Day trade %")/100);
            if(s!=null)val=val with{Id=s.Id};
            vm.Save(val);return true;
        }))Render();
    }
    FrameworkElement Accounts()
    {
        var accounts=book.Accounts.Select(a=>(a,s:vm.Scope(a:a.Id)));
        return Col(Bar(Btn("＋  Broker account",()=>AccountEdit(),true),Btn("＋  Fee schedule",()=>FeeEdit()),Btn("Transfer cash",()=>Edit(New(Kind.TransferCash))),Btn("Transfer shares",()=>Edit(New(Kind.TransferShares))),Btn("Broker statement",()=>Go(17))).Gap(bottom:10),
            GridList(L("Accounts in ","ගිණුම්    •    ")+vm.Port(vm.P),accounts.Select(t=>new{_=t.a,t.a.Name,t.a.Broker,t.a.Reference,t.a.Active,t.s.BuyingPower,t.s.Settled,t.s.Unsettled,t.s.Reserved,t.s.MarketValue,t.s.Cost,t.s.Equity}),x=>AccountEdit(x._)).Gap(bottom:14),
            GridList("Fee schedules",book.Schedules.OrderByDescending(x=>x.Date).Select(x=>new{_=x,Account=vm.Broker(x.AccountId),Effective=vm.Day(x.Date),Buy=Pct(x.BuyRate*100),Sell=Pct(x.SellRate*100),DayTrade=Pct(x.DayRate*100),x.Minimum,x.Fixed}),x=>FeeEdit(x._),empty:"Set a schedule to calculate break-even prices and estimate fees. Actual charges are entered on each trade."));
    }
    FrameworkElement CashPage()
    {
        var choice=Pick(Enum.GetValues<Kind>().Where(k=>k<=Kind.Correction).Select(k=>k.ToString()),null,160);
        return Col(Bar(choice.Gap(right:8,bottom:6),Btn("＋  Record movement",()=>Edit(New(Enum.Parse<Kind>((string)choice.SelectedItem))),true),Btn("Reconcile statement",ReconcileCash),Btn("Import",()=>Go(17))).Gap(bottom:10),
            Metrics(("Settled",M(snap.Settled),"Cleared balance","\uE8FB"),("Unsettled",M(snap.Unsettled),"Includes payables","\uE823"),("Reserved",M(snap.Reserved),"Open orders","\uE72E"),("Buying power",M(snap.BuyingPower),"Available","\uE8C7")),
            GridList(Label("Cash ledger")+"    •    "+vm.Currency,snap.Ledger.AsEnumerable().Reverse().Select(x=>new{_=x.Entry,x.Entry.Date,x.Entry.Kind,Account=vm.Broker(x.AccountId),x.Entry.Code,x.Amount,x.Balance,x.Settled,x.Entry.Settlement,x.Fees,x.Entry.Reference}),x=>Edit(x._),370).Gap(bottom:15),
            GridList("Reconciliation history",vm.Items("Reconcile").Select(x=>new{_=x,x.Date,Account=vm.Broker(x.AccountId),Reported=x.Value,Calculated=x.Target,Difference=x.Value-x.Target,x.Notes,x.Attachment}),x=>ReconcileCash(x._)).Gap(bottom:14),
            Activity(vm.Entries.Where(x=>x.Kind<=Kind.Correction&&x.State is State.Draft or State.Cancelled),"Unposted movements"));
    }
    void ReconcileCash()=>ReconcileCash(null);
    void ReconcileCash(Item? current)
    {
        var f=new Form(this,"Compare broker balance",470,640);
        f.Note("Use the balance for this portfolio and account, including unsettled proceeds. A comparison makes no ledger changes.");
        ScopeFields(f,current?.PortfolioId??vm.P??"",current?.AccountId??vm.A??"");
        f.Text("Closing date",current?.Date??vm.AsOf);f.Text("Reported balance",current?.Value);f.Text("Notes",current?.Notes);f.File(current?.Attachment??"");
        if(current!=null)Remove(f,current);
        if(f.Run(()=>{
            var s=vm.Scope(f.Date("Closing date"),Pid(f),Aid(f));
            decimal n=f.N("Reported balance");
            if(!Yes($"{L("Ledger","ලෙජරය")}     {Number(s.Cash)}\n{Label("Reported")}     {Number(n)}\n{Label("Difference")}     {Number(n-s.Cash)}\n\n{L("Save this comparison?","සැසඳීම සුරකින්නද?")}"))return false;
            vm.Save((current??new Item("Reconcile","Broker balance")) with{PortfolioId=Pid(f),AccountId=Aid(f),Date=f.Date("Closing date"),Value=n,Target=s.Cash,Notes=f.S("Notes"),Attachment=f.S("Attachment")});return true;
        },"Compare"))Render();
    }
    FrameworkElement PortfolioPage()
    {
        return Col(Bar(Btn("＋  Portfolio",()=>PortfolioEdit(simulation:vm.Paper)),Btn("Add opening shares",()=>Edit(New(Kind.OpeningShares))),Btn("Transfer",()=>Edit(New(Kind.TransferShares))),Btn("Update price",()=>PriceEdit())).Gap(bottom:8),
            GridList(L("Holdings as of ","සතු කොටස්    •    ")+vm.Day(vm.AsOf),snap.Holdings.OrderByDescending(x=>x.Quantity>0).Select(h=>{
                var c=vm.Company(h.Code);var t=vm.Items("Target").FirstOrDefault(t=>t.Code==h.Code&&t.AccountId==h.AccountId&&t.PortfolioId==h.PortfolioId);
                var s=Engine.Fees(book,h.AccountId,vm.AsOf);
                return new{h.Code,Company=vm.Name(h.Code),h.Quantity,h.Available,h.Average,h.Cost,h.Price,h.MarketValue,h.Unrealized,Return=Pct(h.ReturnPct),h.Realized,h.Dividends,h.Profit,h.BreakEven,
                   TargetPrice=t?.Value is decimal rate&&s!=null&&h.Quantity>0?(decimal?)Calc.Target(h.Cost,h.Quantity,h.Cost*rate,s):null,
                   Weight=Pct(h.AllocationPct),h.Reserved,QuoteTime=h.Quote?.Date,Source=h.Quote?.Source??"Unavailable",Account=vm.Broker(h.AccountId),Portfolio=vm.Port(h.PortfolioId),
                   h.Bought,h.Sold,h.Purchases,h.Sales,h.FirstPurchase,Days=(vm.AsOf-h.FirstPurchase?.Date)?.Days,c?.Exchange,c?.Sector,c?.Class,c?.Notes,c?.Tags};
            }),x=>Details(x.Code),430,"Add a filled purchase or import your workbook to calculate holdings.").Gap(bottom:16),
            PortfoliosList(vm.Paper));
    }
    FrameworkElement PortfoliosList(bool paper)
    {
        return GridList(paper?"Simulated portfolios":"Portfolio comparisons",book.Portfolios.Where(x=>x.Virtual==paper).Select(p=>{
            var s=Engine.Calculate(vm.ValuationBook,vm.AsOf,p.Id,vm.A,vm.Method,p.Virtual);
            return new{_=p,p.Name,p.Strategy,s.Cost,s.Cash,s.Equity,s.Realized,s.Profit,Return=Pct(s.ReturnPct)};
        }),x=>PortfolioEdit(x._),270);
    }
    FrameworkElement Virtual()
    {
        var sims=book.Portfolios.Where(p=>p.Virtual).ToList();
        var actions=Bar(Btn("＋  Virtual portfolio",()=>PortfolioEdit(simulation:true),true));
        foreach(var sim in sims)actions.Children.Add(Btn(Label("Open")+" "+sim.Name,()=>{vm.P=sim.Id;vm.Refresh();Go(0);}));
        if(vm.Paper)actions.Children.Add(Btn("Add virtual cash",()=>Edit(New(Kind.OpeningCash))));
        return Col(Card(Col(H("Paper trading"),Txt("Select a simulation to use the normal trading, ledger and dividend tools with virtual cash. Quotes and broker profiles are shared. Simulated entries stay separate from actual returns.",14,"Soft").Gap(bottom:14),actions),20,"Tint").Gap(bottom:14),PortfoliosList(true));
    }
}
