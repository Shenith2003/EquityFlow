namespace EquityFlow;
public partial class Shell
{
    System.Windows.Forms.NotifyIcon? tray;
    void SaveWithCode(Item item)
    {
        var records=new List<Entity>();
        if(item.Code!=""&&vm.Company(item.Code)==null)records.Add(new Security(item.Code,item.Code));
        records.Add(item);
        vm.Save(records.ToArray());
    }
    void BackgroundTasks()
    {
        if(SessionLocked||!IsEnabled)return;
        if(retry<DateTime.Now&&int.TryParse(vm.Get("Interval"),out int minutes)&&minutes>0&&
            (!DateTime.TryParse(vm.Get("LastRefresh"),out var last)||last<DateTime.Now.AddMinutes(-minutes)))Fetch(false);
        Guard(()=>CheckAlerts(false));
    }
    void CheckAlerts(bool clicked)
    {
        var due=Alerts.Evaluate(book,DateTime.Now,vm.Method,feedError.Length>0,vm.Store.Backups().Select(x=>(DateTime?)x.Date).Max()).ToArray();
        if(due.Length>0){
            vm.Save(due.Cast<Entity>().ToArray());
            if(vm.Get("Notifications","In app")=="Desktop"){
                tray??=new System.Windows.Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??System.Drawing.SystemIcons.Information,Text="EquityFlow",Visible=true};
                tray.ShowBalloonTip(4000,"EquityFlow",L($"{due.Length} portfolio alerts. Open the notification center to review.",$"කළඹේ ඇඟවීම් {due.Length}ක් ඇත. දැනුම්දීම් මධ්‍යස්ථානය විවෘත කරන්න."),System.Windows.Forms.ToolTipIcon.Info);
            }
            if(vm.Page is 0 or 15)Render();
        }
        if(clicked)Info(L($"{due.Length} new alerts across portfolios. Each rule can notify once a day.",$"සියලු කළඹවල නව ඇඟවීම් {due.Length}ක් ඇත. එක් නීතියකට දිනකට එක් දැනුම්දීමකි."));
    }
    FrameworkElement AlertsPage()
    {
        return Col(Bar(Btn("＋  Alert",()=>ItemEdit(new Item("Alert","",vm.P??"",vm.A??"")),true),Btn("Check now",()=>CheckAlerts(true)),
            Btn("Mark all read",()=>{var unread=vm.Items("Notification").Where(i=>!i.Disabled).Select(i=>(Entity)(i with{Disabled=true})).ToArray();if(unread.Length>0)vm.Save(unread);Render();})).Gap(bottom:7),
            Txt("Checks run while EquityFlow is open and unlocked. Cached quotes can trigger rules. One notification per rule per day.",13,"Soft").Gap(bottom:14),
            GridList("Notification center",vm.Items("Notification").Select(i=>new{_=i,Status=i.Disabled?"Read":"New",i.Date,i.Name,i.Code,Category=Label(i.Category),Quote=i.Value,i.Target,i.Notes}),x=>{vm.Save(x._ with{Disabled=true});Render();},280).Gap(bottom:14),
            GridList("Alert rules",vm.Items("Alert").Select(x=>new{_=x,x.Name,x.Code,Condition=x.Category,x.Target,SnoozedUntil=x.Due,Active=!x.Disabled}),x=>ItemEdit(x._)));
    }
    void ItemEdit(Item x)
    {
        if(x.Type=="Research"){ResearchEdit(item:x);return;}
        bool goal=x.Type=="Goal",watch=x.Type=="Watch",alert=x.Type=="Alert",journal=x.Type=="Journal",notice=x.Type=="Notice";
        bool existing=book.Items.Any(i=>i.Id==x.Id);
        var f=new Form(this,UI.Title(x.Type),494,720);
        f.Text("Name",x.Name);
        if(goal||journal)f.Choice("Portfolio",vm.Portfolios.Select(p=>p.Name),vm.Port(x.PortfolioId));
        if(!goal)f.Text("Security code",x.Code);
        if(watch){
            f.Text("Watchlist",x.Category==""?"Main":x.Category);
            f.Text("Buy target",x.Value);f.Text("Sell target",x.Target);f.Text("Research status",x.Tags);
            f.Text("Priority (highest first)",x.Priority);
        }
        if(goal){
            f.Choice("Measure",["Equity","Contributions","Monthly deposits","Annual dividends","Manual"],x.Category);
            f.Text("Target",x.Target);f.Text("Manual progress",x.Value);f.Text("Start date",x.Date??DateTime.Today);
            f.Text("Target date",x.Due);f.Text("Projected increase per month",x.Tags);
        }
        if(alert){
            f.Note(vm.Port(x.PortfolioId)+"   •   "+vm.Broker(x.AccountId));
            f.Choice("Condition",Alerts.Conditions,x.Category);
            f.Text("Threshold",x.Target);f.Text("Snooze until",x.Due);f.Choice("Enabled",["Yes","No"],x.Disabled?"No":"Yes");
        }
        if(journal||notice){
            f.Text("Date",x.Date??DateTime.Today);
            f.Text("Category",x.Category);
            f.Text("Tags",x.Tags);
            f.Text(notice?"Source URL":"Transaction ID or link",x.Link);
            if(journal){
                f.Text("Review date",x.Due);f.Text("Entry target",x.Value);f.Text("Exit target",x.Target);
                f.Note("Capture the thesis, strategy, risks, decisions and lessons learned.");
            }
        }
        f.Text("Notes",x.Notes,true);if(!alert)f.File(x.Attachment);
        if(existing)Remove(f,x);
        if(x.Code!="")f.Footer.Children.Add(Btn("Company",()=>{f.Close();Details(x.Code);}));
        if(alert&&existing)f.Footer.Children.Add(Btn("Snooze 1 day",()=>{vm.Save(x with{Due=DateTime.Now.AddDays(1)});f.Close();Render();}));
        if(f.Run(()=>{
            var item=x with{Name=f.Required("Name"),Notes=f.S("Notes"),Attachment=f.S("Attachment"),Code=f.S("Security code").ToUpperInvariant()};
            if(goal){
                item=item with{PortfolioId=Pid(f),Category=f.S("Measure"),Date=f.Date("Start date"),Due=f.Date("Target date"),Target=f.N("Target"),Value=f.Opt("Manual progress"),Tags=f.N("Projected increase per month",0).ToString()};
                if(item.Due<item.Date||item.Target<=0)throw new ArgumentException("Check target date and positive amount.");
            }
            if(watch){
                item=item with{Code=f.Required("Security code").ToUpperInvariant(),Category=f.Required("Watchlist"),Value=f.Opt("Buy target"),Target=f.Opt("Sell target"),Tags=f.S("Research status"),Priority=int.Parse(f.Required("Priority (highest first)"))};
                if(book.Items.Any(i=>i.Id!=item.Id&&i.Type=="Watch"&&i.Code==item.Code&&i.Category==item.Category))throw new ArgumentException("Already on this list.");
            }
            if(alert){
                var condition=f.S("Condition");int i=Array.IndexOf(Alerts.Conditions,condition);
                if((i is 0 or 1 or 2 or 4 or 5 or 14)&&item.Code=="")throw new ArgumentException("Enter a security for this rule.");
                item=item with{Category=condition,Due=f.When("Snooze until"),Target=i is <=5 or 10 or 11 or 14 or 15?f.N("Threshold"):null,Disabled=f.S("Enabled")=="No"};
                if(item.Target<0)throw new ArgumentException("Use a non-negative threshold.");
            }
            if(journal||notice)item=item with{PortfolioId=journal?Pid(f):"",Date=f.Date("Date"),Due=f.When("Review date"),Value=f.Opt("Entry target"),Target=f.Opt("Exit target"),Tags=f.S("Tags"),Category=f.S("Category"),Link=f.S(notice?"Source URL":"Transaction ID or link")};
            SaveWithCode(item);return true;
        }))Render();
    }
    FrameworkElement ItemsPage(string type)
    {
        var list=vm.Items(type).ToArray();
        var add=Btn("＋  "+(type=="Journal"?"Journal entry":type=="Watch"?"Watch security":"Goal"),()=>ItemEdit(new Item(type,"",type=="Watch"?"":vm.P??"",Date:DateTime.Today)),true);
        if(type=="Goal"){
            var goals=list.Select(i=>{
                var current=vm.Goal(i);decimal? pct=Calc.Percent(current,i.Target);
                decimal? projected=decimal.TryParse(i.Tags,out var monthly)&&i.Due is DateTime d?current+monthly*Math.Max(0,(d.Year-vm.AsOf.Year)*12+d.Month-vm.AsOf.Month):null;
                return new{_=i,i.Name,Measure=i.Category,Portfolio=vm.Port(i.PortfolioId),i.Target,Current=current,Progress=Pct(pct),Status=pct>=100?"Reached":"In progress",i.Due,Projection=projected};});
            return Col(Bar(add),Txt("Projections use the monthly increases you enter. Actual progress uses posted records or an explicit manual amount.",13,"Soft").Gap(0,7,0,14),
                GridList("Investment goals",goals,x=>ItemEdit(x._)).Gap(bottom:14),Activity(vm.Entries.Where(x=>x.Kind is Kind.Deposit or Kind.Withdrawal),"Contribution history"));
        }
        if(type=="Watch"){
            var group=temporary.GetValueOrDefault("Watch",Label("All lists"));
            if(!list.Any(x=>x.Category==group))group=Label("All lists");
            var select=Pick(new[]{Label("All lists")}.Concat(list.Select(x=>x.Category).Distinct()),group,173,s=>{temporary["Watch"]=s;Render();},localize:false);
            var rows=list.Where(i=>group==Label("All lists")||i.Category==group).Select(i=>{
                var price=vm.Prices(i.Code).LastOrDefault();
                return new{_=i,i.Code,i.Name,List=i.Category,Latest=price?.Close,Change=Pct(Change(i.Code)),Buy=i.Value,Sell=i.Target,
                ToBuy=Pct(Calc.Percent(i.Value-price?.Close,price?.Close)),ToSell=Pct(Calc.Percent(i.Target-price?.Close,price?.Close)),i.Priority,ResearchStatus=i.Tags,i.Notes,Updated=price?.Date};});
            return Col(Bar(add,select.Gap(right:8),Btn("Manage alerts",()=>Go(15))).Gap(bottom:12),GridList("Watchlists",rows,x=>ItemEdit(x._),450));
        }
        return Col(Bar(add).Gap(bottom:9),GridList("Journal entries",list.Select(x=>new{_=x,x.Date,x.Name,x.Code,x.Category,x.Tags,Review=x.Due,Entry=x.Value,Exit=x.Target,x.Notes,x.Link,x.Attachment}),x=>ItemEdit(x._),480));
    }
}
