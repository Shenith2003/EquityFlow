namespace EquityFlow;

public partial class Shell
{
    bool ConfirmRemoval(Window owner, Entity entity)
    {
        var review=vm.Store.PreviewDelete(entity);
        var item=Describe(entity);
        var f=new Form(owner,L("Review deletion","මැකීමට පෙර පරීක්ෂාව"),640,570);
        f.Add(H(item.Type+"   •   "+item.Name));
        f.Note(string.Join("    ",new[]{item.Date?.ToString("yyyy-MM-dd"),item.Portfolio,item.Account,item.Code,item.Reference}.Where(s=>!string.IsNullOrEmpty(s))));
        if(entity is Entry e)
        {
            bool paper=review.Before.Portfolios.Single(p=>p.Id==e.PortfolioId).Virtual;
            foreach(var account in new[]{e.AccountId,e.ToAccountId}.Where(id=>!string.IsNullOrEmpty(id)).Distinct())
            {
                Snapshot View(Book b)=>Engine.Calculate(b,DateTime.Today,e.PortfolioId,account,vm.Method,paper);
                f.Add(H(vm.Broker(account)));
                f.Note(Impact(View(review.Before),View(review.After),e.Code));
            }
        }
        if(entity is Item {Type:"Import"})f.Note(L("Only the import report will be removed. The transactions will stay in your ledger.",
            "ආනයන වාර්තාව පමණක් මැකේ. ගනුදෙනු ලෙජරයේ පවතී."));
        f.Note(L("The deletion will be recorded in the audit history. Linked files stay in place.",
            "මැකීම වෙනස්කම් ඉතිහාසයේ සටහන් වේ. අමුණා ඇති ගොනු මැකෙන්නේ නැහැ."));
        return f.Run(()=>{vm.Store.ConfirmDelete(review);return true;},L("Confirm deletion","මැකීම තහවුරු කරන්න"));
    }

    sealed record ManagedRow(Entity _, string Type, DateTime? Date, string Code, string Name,
        string Portfolio = "", string Account = "", string Reference = "")
    {
        public string Id => _.Id;
    }

    string RecordType(Entity record) => record switch
    {
        Entry e => Label(UI.Title(e.Kind.ToString())),
        Price => Label("Price"),
        Schedule => Label("Dated fee schedule"),
        Security => Label("Security"),
        Account => Label("Broker account"),
        Portfolio { Virtual: true } => Label("Virtual portfolio"),
        Portfolio => Label("Portfolio"),
        Item { Type: "Notice" } => Label("Announcement"),
        Item { Type: "Target" } => L("Sale target","විකුණුම් ඉලක්කය"),
        Item { Type: "Reconcile" } => L("Balance comparison","ශේෂ සැසඳීම"),
        Item i => Label(i.Type),
        _ => throw new ArgumentOutOfRangeException(nameof(record))
    };

    ManagedRow Describe(Entity record)
    {
        string type = RecordType(record);
        return record switch
        {
            Entry e => new(e, type, e.Date, e.Code, EntryLabel(e), vm.Port(e.PortfolioId),
                vm.Broker(e.AccountId) + (e.ToAccountId == "" ? "" : " → " + vm.Broker(e.ToAccountId)), e.Reference),
            Price p => new(p, type, p.Date, p.Code, Number(p.Close), Reference: p.Source),
            Schedule s => new(s, type, s.Date, "", Label("Buy")+" "+Number(s.BuyRate*100)+"%   •   "+
                Label("Sell")+" "+Number(s.SellRate*100)+"%", Account: vm.Broker(s.AccountId)),
            Security s => new(s, type, null, s.Code, s.Name, Reference: s.Exchange),
            Account a => new(a, type, null, "", a.Name, Account: a.Broker, Reference: a.Reference),
            Portfolio p => new(p, type, null, "", p.Name, Reference: p.Strategy),
            Item i => new(i, type, i.Date, i.Code, i.Type=="Reconcile" ? Number(i.Value) : i.Name,
                i.PortfolioId=="" ? "" : vm.Port(i.PortfolioId), i.AccountId=="" ? "" : vm.Broker(i.AccountId), i.Link),
            _ => throw new ArgumentOutOfRangeException(nameof(record))
        };
    }

    string EntryLabel(Entry e)
    {
        string details = e.Kind switch
        {
            Kind.Buy or Kind.Sell or Kind.Rights => Number(e.Quantity)+" × "+Number(e.Price),
            Kind.OpeningShares or Kind.TransferShares or Kind.Adjustment or Kind.StockDividend or Kind.Bonus =>
                Number(e.Quantity)+" "+Label("shares"),
            Kind.SymbolChange or Kind.Merger or Kind.Acquisition => "→ "+e.NewCode,
            Kind.Split or Kind.ReverseSplit or Kind.Consolidation => "× "+Number(e.Ratio),
            _ => Number(e.Amount)
        };
        return Label(e.State.ToString())+"   •   "+details;
    }

    IEnumerable<ManagedRow> ManagedRows()
    {
        var portfolios = vm.Portfolios;
        var ids = portfolios.Select(p=>p.Id).ToHashSet();
        IEnumerable<Entity> records = book.Entries.Where(e=>ids.Contains(e.PortfolioId)).OrderByDescending(e=>e.Sequence);
        return records.Concat(book.Items.Where(i=>i.PortfolioId=="" || ids.Contains(i.PortfolioId)))
            .Concat(book.Prices).Concat(book.Schedules).Concat(portfolios).Concat(book.Accounts).Concat(book.Securities)
            .Select(Describe).OrderByDescending(x=>x.Date);
    }

    void ManageRecords()
    {
        string all = L("All record types","සියලු වාර්තා වර්ග");
        string filter = all, query = "";
        while (!SessionLocked)
        {
            var f = new Form(this,L("Manage records","වාර්තා කළමනාකරණය"),1070,740);
            f.Note((vm.Paper ? L("All simulated portfolios.","සියලු අතථ්‍ය කළඹ.") : L("All real portfolios.","සියලු සැබෑ කළඹ."))+
                L(" Includes all accounts, dates and shared market data. Select a row to edit or review its deletion.",
                  " සියලු ගිණුම්, දින සහ පොදු වෙළෙඳපොළ දත්ත ඇතුළත් වේ. වෙනස් කිරීමට හෝ මැකීම පරීක්ෂා කිරීමට පේළියක් තෝරන්න."));
            var rows = ManagedRows().ToArray();
            var types = rows.Select(r=>r.Type).Distinct().Order().Prepend(all).ToArray();
            var pick = Pick(types,filter,230,localize:false);
            var search = new TextBox {Text=query,Width=325};
            System.Windows.Automation.AutomationProperties.SetName(search,Label("Search"));
            System.Windows.Automation.AutomationProperties.SetName(pick,Label("Type"));
            var count = Txt("",13,"Soft");
            f.Add(Bar(pick.Gap(right:12),Txt("Search").Gap(right:8),search.Gap(right:14),count).Gap(bottom:12));
            Action? next = null;
            void Open(Action operation) { next=operation; f.Close(); }
            var grid = Table(rows,440,row=>Open(()=>EditManaged(row._)));
            f.Add(grid);
            var add = Btn(L("＋  New","＋  නව වාර්තාව"),()=>Open(CreateManaged));
            var edit = Btn("Edit",()=>{if(grid.SelectedItem is ManagedRow r)Open(()=>EditManaged(r._));},true);
            var delete = Btn("Delete",()=>{
                if(grid.SelectedItem is ManagedRow r && ConfirmRemoval(f,r._))Open(Reload);
            });
            f.Footer.Children.Add(add);
            f.Footer.Children.Add(edit);
            f.Footer.Children.Add(delete);
            grid.SelectionChanged+=(_,_)=>edit.IsEnabled=delete.IsEnabled=grid.SelectedItem is ManagedRow;
            void RefreshList()
            {
                query=search.Text;
                filter=pick.SelectedItem as string ?? all;
                var term=query.Trim();
                var visible=rows.Where(r=>(filter==all||r.Type==filter) &&
                    (term==""||Matches(r,term))).ToList();
                grid.SelectedItem=null;
                grid.ItemsSource=visible;
                edit.IsEnabled=delete.IsEnabled=false;
                count.Text=visible.Count+" / "+rows.Length;
            }
            pick.SelectionChanged+=(_,_)=>RefreshList();
            search.TextChanged+=(_,_)=>RefreshList();
            RefreshList();
            f.Run();
            if(next==null || SessionLocked)break;
            Guard(next);
        }

        static bool Matches(ManagedRow row,string term)
        {
            var notes=row._ switch {Entry e=>e.Notes,Item i=>i.Notes,Security s=>s.Notes,_=>""};
            return new[]{row.Name,row.Type,row.Account,row.Portfolio,row.Id,row.Reference,row.Code,notes,
                row.Date?.ToString("yyyy-MM-dd")??""}.Any(v=>v.Contains(term,StringComparison.OrdinalIgnoreCase));
        }
    }

    void EditManaged(Entity record)
    {
        switch(record)
        {
            case Entry e: Edit(e);break;
            case Portfolio p: PortfolioEdit(p);break;
            case Account a: AccountEdit(a);break;
            case Schedule s: FeeEdit(s);break;
            case Price p: PriceEdit(q:p);break;
            case Security s: CompanyEdit(s);break;
            case Item {Type:"Reconcile"} i: ReconcileCash(i);break;
            case Item {Type:"Target"} i: TargetEdit(i);break;
            case Item {Type:"Journal" or "Goal" or "Notice" or "Research" or "Watch" or "Alert"} i: ItemEdit(i);break;
            case Item i: AuxiliaryEdit(i);break;
        }
    }

    void CreateManaged()
    {
        var f = new Form(this,L("New record","නව වාර්තාව"),460,270);
        List<(string Label,Action Create)> actions = [];
        foreach(var kind in Enum.GetValues<Kind>())
            actions.Add((Label(UI.Title(kind.ToString())),()=>Edit(New(kind))));
        actions.Add((Label("Portfolio"),()=>PortfolioEdit(simulation:vm.Paper)));
        actions.Add((Label("Broker account"),()=>AccountEdit()));
        actions.Add((Label("Security"),()=>CompanyEdit()));
        actions.Add((Label("Price"),()=>PriceEdit()));
        actions.Add((Label("Dated fee schedule"),()=>FeeEdit()));
        actions.Add((Label("Compare broker balance"),ReconcileCash));
        actions.Add((L("Sale target","විකුණුම් ඉලක්කය"),()=>TargetEdit(null)));
        foreach(string type in new[]{"Journal","Goal","Notice","Research","Watch","Alert"})
        {
            var item = new Item(type,"",type is "Goal" or "Journal" or "Alert" ? vm.P??"" : "",
                type=="Alert" ? vm.A??"" : "",Date:DateTime.Today);
            actions.Add((RecordType(item),()=>ItemEdit(item)));
        }
        var typeBox=f.Field("Type",Pick(actions.Select(a=>a.Label),localize:false));
        if(f.Run(()=>true,"Continue"))actions[typeBox.SelectedIndex].Create();
    }

    void TargetEdit(Item? current)
    {
        var f = new Form(this,L("Sale target","විකුණුම් ඉලක්කය"),495,595);
        ScopeFields(f,current?.PortfolioId??vm.P??"",current?.AccountId??vm.A??"");
        var rate=L("Target return %","ඉලක්ක ප්‍රතිලාභය %");
        var quantity=L("Intended sale quantity","විකිණීමට අපේක්ෂිත ප්‍රමාණය");
        f.Text("Security code",current?.Code);
        f.Text(rate,current?.Value*100);
        f.Text(quantity,current?.Target);
        f.Text("Notes",current?.Notes,true);
        if(current!=null)Remove(f,current);
        if(f.Run(()=>{
            string code=f.Required("Security code").ToUpperInvariant(),p=Pid(f),a=Aid(f);
            decimal value=f.N(rate)/100;
            decimal? target=f.Opt(quantity);
            if(value<0 || target<0)throw new ArgumentException(L("Use a non-negative return and quantity.","ප්‍රතිලාභය සහ ප්‍රමාණය සෘණ විය නොහැක."));
            if(book.Items.Any(i=>i.Id!=current?.Id && i.Type=="Target" && i.AccountId==a && i.PortfolioId==p &&
                i.Code.Equals(code,StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException(L("Edit the existing target for this security and account.","මෙම ගිණුමේ අදාළ කොටසට පවතින ඉලක්කය වෙනස් කරන්න."));
            SaveWithCode((current??new Item("Target",code)) with{PortfolioId=p,AccountId=a,Code=code,Name=code,
                Value=value,Target=target,Notes=f.S("Notes")});
            return true;
        }))Render();
    }

    void AuxiliaryEdit(Item item)
    {
        var f=new Form(this,RecordType(item),545,590);
        f.Note(vm.Port(item.PortfolioId)+"   •   "+vm.Broker(item.AccountId)+"   •   "+vm.Day(item.Date));
        f.Text("Name",item.Name);
        if(item.Type=="Notification")f.Choice("Status",["New","Read"],item.Disabled?"Read":"New");
        if(item.Type=="Import")
        {
            f.Note(L("The source report and imported rows are retained. Edit individual rows separately.",
                "මුල් වාර්තාව සහ ආනයනය කළ පේළි සුරැකේ. එක් එක් පේළිය වෙන වෙනම සංස්කරණය කරන්න."));
            f.Text("Report",item.Notes,true).IsReadOnly=true;
            f.Text("Tags",item.Tags);
        }
        else f.Text("Notes",item.Notes,true);
        Remove(f,item);
        if(f.Run(()=>{
            vm.Save(item with{Name=f.Required("Name"),Notes=f.S("Notes",item.Notes),Tags=f.S("Tags",item.Tags),
                Disabled=item.Type=="Notification" ? f.S("Status")=="Read" : item.Disabled});
            return true;
        }))Render();
    }
}
