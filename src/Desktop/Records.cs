namespace EquityFlow;
public partial class Shell
{
    Entry New(Kind k,string code="")=>new(){Kind=k,PortfolioId=vm.P??vm.Portfolios[0].Id,AccountId=vm.A??book.Accounts.First().Id,
        Date=DateTime.Now,State=k switch{Kind.Dividend=>State.Expected,>=Kind.Split=>State.Announced,_=>State.Filled},Code=code};
    void Trade(string code="")
    {
        var f=new Form(this,L("New trade","ගනුදෙනුවක්"),380,252);
        f.Choice("Side",["Buy","Sell","OpeningShares","TransferShares"]);
        if(f.Run(()=>true,"Continue"))Edit(New(Enum.Parse<Kind>(f.S("Side")),code));
    }
    void ScopeFields(Form f,string portfolio,string account)
    {
        f.Choice("Portfolio",vm.Portfolios.Select(x=>x.Name),vm.Port(portfolio));
        f.Choice("Broker account",book.Accounts.Select(x=>x.Name),vm.Broker(account));
    }
    string Pid(Form f)=>vm.Portfolios.Single(p=>p.Name==f.S("Portfolio")).Id;
    string Aid(Form f,string key="Broker account")=>book.Accounts.Single(p=>p.Name==f.S(key)).Id;
    string Status(Entry e)
    {
        if(e.State is not (State.Pending or State.PartiallyFilled)||e.Kind is not (Kind.Buy or Kind.Sell))return UI.Title(e.State.ToString());
        var q=book.Entries.Where(x=>x.ParentId==e.Id && x.State==State.Filled).Sum(x=>x.Quantity);
        return q==0?"Pending":q==e.Quantity?"Fully executed":$"Partial  {Number(q)}/{Number(e.Quantity)}";
    }
    void Remove(Form f,Entity entity)
    {
        f.Footer.Children.Add(Btn(L("Delete","මකන්න"),()=>{
            if(Yes("Delete this record and recalculate all later balances? The audit history is retained.")){vm.Store.Delete(entity);f.Close();Reload();}
        }));
    }
    void Edit(Entry e)
    {
        bool existing=book.Entries.Any(r=>r.Id==e.Id);
        bool trade=e.Kind is Kind.Buy or Kind.Sell,div=e.Kind==Kind.Dividend,action=e.Kind>=Kind.Split;
        bool cash=e.Kind<=Kind.Correction,transfer=e.Kind is Kind.TransferCash or Kind.TransferShares;
        var f=new Form(this,(vm.Paper?"SIMULATION    •    ":"")+(existing?"Edit ":"New ")+UI.Title(e.Kind.ToString()),555,750);
        if(existing)
        {
            f.Note("ID    "+e.Id+"\n"+(vm.IsSi?SinhalaCell.Display(Status(e),"Status").ToString():Status(e)));
            if(trade && e.State is State.Pending or State.PartiallyFilled && Status(e)!="Fully executed")
                f.Add(Btn("Add execution to this order",()=>{
                    var q=e.Quantity-book.Entries.Where(x=>x.ParentId==e.Id&&x.State==State.Filled).Sum(x=>x.Quantity);
                    f.Close();Edit(New(e.Kind,e.Code) with{PortfolioId=e.PortfolioId,AccountId=e.AccountId,ParentId=e.Id,Quantity=q,Ordered=e.Ordered??e.Date,Reference=e.Reference});
                },true));
            if(div&&e.State is State.Received or State.PartiallyReceived)
                f.Add(Btn("Record reinvestment",()=>{f.Close();Edit(New(Kind.Buy,e.Code) with{ParentId=e.Id,PortfolioId=e.PortfolioId,AccountId=e.AccountId});}));
        }
        if(e.ParentId!="")f.Note("Linked to   "+e.ParentId);
        ScopeFields(f,e.PortfolioId,e.AccountId);
        if(transfer)f.Choice("To account",book.Accounts.Select(x=>x.Name),vm.Broker(e.ToAccountId));
        string[] states=trade?["Draft","Pending","PartiallyFilled","Filled","Cancelled","Rejected"]:div?
            ["Announced","Expected","PartiallyReceived","Received","Cancelled"]:action?["Announced","Confirmed","Cancelled"]:["Filled","Draft","Cancelled"];
        f.Choice("Status",states,e.State.ToString());
        if(!cash){
            f.Text("Security code",e.Code);
            f.Text("Company name",vm.Company(e.Code)?.Name).IsReadOnly=vm.Company(e.Code)!=null;
        }
        if(trade)f.Text("Ordered",e.Ordered);
        var dateLabel=div?"Payment or expected date":action?"Effective date":trade?"Execution or open order date":"Date";
        f.Text(dateLabel,e.Date);
        if(trade||cash)f.Text("Settlement (blank if immediate)",e.Settlement);
        if(div||action){
            f.Text("Announcement",e.Announcement);f.Text("Ex date",e.ExDate);f.Text("Record date",e.RecordDate);f.Text("Due date",e.Due);
            var eligible=f.Text("Eligible shares",e.Eligible);
            f.Add(Btn("Look up historical shares",()=>{
                if(f.When("Ex date")==null&&f.When("Record date")==null)throw new ArgumentException("Supply the ex date or record date.");
                eligible.Text=Number(Engine.Eligible(book,e with{Code=f.Required("Security code"),PortfolioId=Pid(f),AccountId=Aid(f),ExDate=f.When("Ex date"),RecordDate=f.When("Record date")},vm.Method));
            }));
            f.Note("Check the entitlement against the actual terms. Ex date uses the prior closing position.");
        }
        if(div){
            f.Choice("Type",["Cash","Interim","Final","Special"],e.Category);
            f.Text("Dividend per share",e.Price==0?null:e.Price);
            var gross=f.Text("Gross amount",existing?e.Amount:null);
            f.Add(Btn("Compute gross from eligible shares",()=>gross.Text=Number(f.N("Dividend per share")*f.N("Eligible shares"))));
            f.Text("Withholding",e.Tax);f.Text("Net received (optional if fully paid)",e.Received);
            f.Choice("Destination",["Bank","Broker"],e.ToBank?"Bank":"Broker");
        }
        if(e.Kind is Kind.SymbolChange or Kind.Acquisition or Kind.Merger)f.Text("Successor code",e.NewCode);
        if(e.Kind is Kind.Split or Kind.ReverseSplit or Kind.Consolidation or Kind.Merger or Kind.Acquisition)
            f.Text("Ratio (new ÷ old)",existing?e.Ratio:null);
        if(trade||e.Kind is Kind.OpeningShares or Kind.TransferShares or Kind.Bonus or Kind.StockDividend or Kind.Adjustment or Kind.Rights)
            f.Text("Quantity",e.Quantity==0?null:e.Quantity);
        if(trade||e.Kind==Kind.Rights)f.Text("Price",e.Price==0?null:e.Price);
        if(e.Kind is Kind.OpeningShares or Kind.Adjustment)f.Text("Cost basis or signed change",existing?e.Basis:null);
        if(cash||action&&e.Kind!=Kind.Rights)f.Text("Amount",existing||action?e.Amount:null);
        if(trade||action){
            var fee=f.Text("Commission",existing||action?e.Fee:null);
            if(trade){
                f.Note("Enter the actual charge, including an explicit 0 if fee-free. For pending orders, enter an estimate.");
                void SetFee(bool day){
                    var s=Engine.Fees(book,Aid(f),f.Date(dateLabel))??throw new ArgumentException("Add an effective fee schedule in Broker accounts first.");
                    fee.Text=Number(Calc.Fee(f.N("Quantity")*f.N("Price"),s,e.Kind==Kind.Sell,day));}
                f.Add(Bar(Btn("Use fee schedule",()=>SetFee(false)),Btn("Day trade rate",()=>SetFee(true))));
            }
            f.Text("Other fees",e.OtherFee);
        }
        f.Text("Reference",e.Reference);if(trade)f.Text("Contract note",e.Contract);
        f.Text("Notes",e.Notes,true);f.File(e.Attachment);
        if(existing)Remove(f,e);
        if(f.Run(()=>{
            var state=Enum.Parse<State>(f.S("Status"));
            var code=cash?"":f.Required("Security code").ToUpperInvariant();
            var revised=e with{
                PortfolioId=Pid(f),AccountId=Aid(f),ToAccountId=transfer?Aid(f,"To account"):"",
                State=state,Code=code,NewCode=f.S("Successor code").ToUpperInvariant(),Date=f.Date(dateLabel),Ordered=f.When("Ordered"),
                Settlement=f.When("Settlement (blank if immediate)"),Announcement=f.When("Announcement"),ExDate=f.When("Ex date"),RecordDate=f.When("Record date"),Due=f.When("Due date"),
                Eligible=f.Opt("Eligible shares"),Quantity=f.N("Quantity",0),Price=div?f.N("Dividend per share",0):f.N("Price",0),
                Ratio=f.Fields.ContainsKey("Ratio (new ÷ old)")?f.N("Ratio (new ÷ old)"):0,
                Basis=f.Fields.ContainsKey("Cost basis or signed change")?f.N("Cost basis or signed change"):0,
                Fee=trade?f.N("Commission"):f.N("Commission",0),OtherFee=f.N("Other fees",0),Tax=f.N("Withholding",0),
                Amount=div?f.N("Gross amount"):f.N("Amount",0),Received=f.Opt("Net received (optional if fully paid)"),ToBank=f.S("Destination")=="Bank",
                Category=f.S("Type",e.Category),Reference=f.S("Reference"),Contract=f.S("Contract note"),Notes=f.S("Notes"),Attachment=f.S("Attachment")};
            if(revised.Date.Year<1900)throw new ArgumentException("Check the event year.");
            if(revised.Date.Date>DateTime.Today && state is State.Received or State.PartiallyReceived or State.Filled)throw new ArgumentException("Use a pending or expected status for a future event.");
            var changes=new List<Entity>();
            if(code!="" && vm.Company(code)==null)changes.Add(new Security(code,f.S("Company name")==""?code:f.S("Company name")));
            if(revised.NewCode!=""&&vm.Company(revised.NewCode)==null)changes.Add(new Security(revised.NewCode,revised.NewCode));
            changes.Add(revised);
            var projected=vm.Project(changes);
            var at=revised.Date.Date>DateTime.Today?revised.Date.Date:DateTime.Today;
            Snapshot At(Book b)=>Engine.Calculate(b,at,revised.PortfolioId,revised.AccountId,vm.Method,vm.Paper);
            var before=At(book);var after=At(projected);
            string prompt=$"{Label(revised.Kind.ToString())}    •    {Label(state.ToString())}    •    {vm.Port(revised.PortfolioId)}    •    {vm.Broker(revised.AccountId)}\n{Label("As of")} {at:yyyy-MM-dd}\n\n"+Impact(before,after,code);
            if(revised.NewCode!="")prompt+="\n\n"+Impact(before,after,revised.NewCode);
            if(div)prompt+=$"\n\n{L("Net dividend","ශුද්ධ ලාභාංශය")}   {Number(revised.Amount-revised.Tax)}    •    {Label(f.S("Destination"))}";
            if(transfer)prompt+="\n\n"+L("Transfer to ","ලැබෙන ගිණුම    ")+vm.Broker(revised.ToAccountId);
            if(!existing&&book.Entries.Any(x=>x.PortfolioId==revised.PortfolioId&&x.AccountId==revised.AccountId&&x.Kind==revised.Kind&&x.Date.Date==revised.Date.Date&&x.Amount==revised.Amount&&x.Code==code&&x.Quantity==revised.Quantity&&x.Price==revised.Price))
                prompt+="\n\n"+L("Possible duplicate. Verify this is a separate event.","මෙය අනුපිටපතක් විය හැක. වෙනම ගනුදෙනුවක් බව තහවුරු කරන්න.");
            if(!Yes(prompt+"\n\n"+L("Save this record?","මෙම සටහන සුරකින්නද?"),"Review ledger impact"))return false;
            vm.Save(changes.ToArray());return true;
        },"Review changes"))Render();
    }
    FrameworkElement Activity(IEnumerable<Entry> entries,string label)
    {
        var lines=snap.Ledger.ToLookup(x=>x.Entry.Id);
        return GridList(label,entries.Select(x=>new{_=x,x.Date,Type=x.Kind.ToString(),x.Code,Status=Status(x),x.Quantity,x.Price,Fees=x.Fee+x.OtherFee,
          Net=lines[x.Id].FirstOrDefault()?.Amount,Realized=lines[x.Id].FirstOrDefault()?.Realized,Account=vm.Broker(x.AccountId),Portfolio=vm.Port(x.PortfolioId),x.Reference,x.Ordered,x.Settlement,x.Contract,x.Notes,x.Id}),x=>Edit(x._),440);
    }
    FrameworkElement Transactions()
    {
        var all=vm.Entries.Where(x=>x.Kind is Kind.Buy or Kind.Sell or Kind.OpeningShares or Kind.TransferShares).ToArray();
        var year=temporary.GetValueOrDefault("Year","All years");
        var view=temporary.GetValueOrDefault("TradePeriod","Full history");
        return Col(Bar(Btn("Import statement",()=>Go(17)),Pick(["Full history","Selected dates"],view,150,s=>{temporary["TradePeriod"]=s;Render();}).Gap(right:8),
            Pick(new[]{"All years"}.Concat(all.Select(x=>x.Date.Year.ToString()).Distinct()),year,120,y=>{temporary["Year"]=y;Render();})).Gap(bottom:10),
            Txt("Open a pending order to add executions. The remaining amount stays reserved.",13,"Soft").Gap(bottom:12),
            Activity(all.Where(x=>(year=="All years"||year==x.Date.Year.ToString())&&(view=="Full history"||x.Date.Date>=vm.From&&x.Date.Date<=vm.AsOf)),"Orders and executions"));
    }
    FrameworkElement DividendsPage()
    {
        var rows=vm.Entries.Where(x=>x.Kind==Kind.Dividend).ToArray();
        var received=snap.Ledger.Where(x=>x.Entry.Kind==Kind.Dividend).ToArray();
        var pending=rows.Where(x=>x.State is State.Expected or State.Announced or State.PartiallyReceived);
        return Col(Bar(Btn("＋  Dividend",()=>Edit(New(Kind.Dividend)),true),Btn("Stock dividend",()=>Edit(New(Kind.StockDividend)))).Gap(bottom:9),
          Metrics(("Dividends",M(snap.Dividends),L(received.Length+" receipts","ලැබීම් "+received.Length),"\uE8A5"),("Direct to bank",M(snap.BankDividends),"Outside broker cash","\uE825"),
            ("Outstanding",M(pending.Sum(x=>x.Amount-x.Tax-(x.Received??0))),"Unconfirmed income","\uE823"),("Yield on cost",Pct(snap.YieldPct),"Remaining basis","\uE9D9")),
          GridList("Payment calendar",rows.OrderByDescending(x=>x.Due??x.Date).Select(x=>new{_=x,x.Code,x.Date,x.Due,x.State,Destination=x.ToBank?"Bank":"Broker",x.Amount,x.Tax,Net=x.Amount-x.Tax,Received=received.FirstOrDefault(r=>r.Entry.Id==x.Id)?.Dividend,x.Eligible,x.ExDate,x.RecordDate,Category=Label(x.Category)}),x=>Edit(x._)).Gap(bottom:15),
          Split(GridList("Monthly income",received.GroupBy(x=>x.Entry.Date.ToString("yyyy MMM",vm.IsSi?System.Globalization.CultureInfo.GetCultureInfo("si-LK"):System.Globalization.CultureInfo.InvariantCulture)).Select(g=>new{Month=g.Key,Total=g.Sum(x=>x.Dividend)}),filter:false),
            GridList("By company and year",received.GroupBy(x=>(x.Entry.Code,x.Entry.Date.Year)).Select(g=>new{g.Key.Year,g.Key.Code,Total=g.Sum(x=>x.Dividend)}),filter:false)));
    }
    FrameworkElement ActionsPage()
    {
        var pick=Pick(Enum.GetValues<Kind>().Where(k=>k>=Kind.Split).Select(x=>x.ToString()),null,188);
        return Col(Bar(pick.Gap(right:8,bottom:6),Btn("＋  Record action",()=>Edit(New(Enum.Parse<Kind>((string)pick.SelectedItem))),true),Btn("Share transfer",()=>Edit(New(Kind.TransferShares)))),
            Txt("Only confirmed actions change shares or cash. Record cash in lieu as a separate fractional sale after the conversion.",13,"Soft").Gap(top:5,bottom:15),
            Activity(vm.Entries.Where(x=>x.Kind>=Kind.Split||x.Kind==Kind.TransferShares),"Corporate action history"));
    }
}
