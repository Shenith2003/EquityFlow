using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Text.RegularExpressions;
using System.Reflection;
using System.ComponentModel;
using System.Text.Json;

namespace EquityFlow;

public partial class Shell : Window
{
    readonly Workspace vm;
    readonly string[] pages=["Dashboard","Portfolio","Transactions","Broker accounts","Cash & funds","Dividends","CSE market","Watchlist","Calculators","Corporate actions","Analytics","Investment goals","Virtual portfolio","Investment journal","AI assistant","Alerts","Reports","Import & export","Backup & restore","Settings"];
    readonly string[] siPages=["මුල් පිටුව","ආයෝජන කළඹ","ගනුදෙනු","තැරැව් ගිණුම්","මුදල් ප්‍රවාහ","ලාභාංශ","කොටස් වෙළෙඳපොළ","නිරීක්ෂණ ලැයිස්තුව","ගණක යන්ත්‍ර","සමාගම් ක්‍රියාමාර්ග","විශ්ලේෂණ","ආයෝජන ඉලක්ක","අතථ්‍ය කළඹ","ආයෝජන සටහන්","AI සහායක","දැනුම්දීම්","වාර්තා","ආනයන හා අපනයන","උපස්ථ හා ප්‍රතිසාධන","සැකසුම්"];
    readonly string[] icons=["\uE80F","\uE8B7","\uE8AB","\uE825","\uE8C7","\uE8A5","\uE9D2","\uE734","\uE8EF","\uE8F1","\uE9D9","\uE7C1","\uE7B8","\uE70B","\uE8F2","\uEA8F","\uE9F9","\uE8B5","\uE896","\uE713"];
    string L(string en,string si)=>vm.T(en,si);
    string PageName(int i)=>(vm.IsSi?siPages:pages)[i];
    string M(decimal? value)=>vm.Money(value);
    Book book=>vm.Data;
    Snapshot snap=>vm.Current;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(30)};
    bool compact;
    readonly Dictionary<string,string> temporary=[];
    public Shell(Workspace model)
    {
        vm=model;
        DataContext=vm;
        UI.Sinhala=vm.IsSi;Theme(vm.Get("Theme","System"));
        Title="EquityFlow";Icon=new BitmapImage(new Uri("pack://application:,,,/Assets/EquityFlow.ico"));
        FontFamily=new("Segoe UI, Nirmala UI");FontSize=13;
        UseLayoutRounding=true;SnapsToDevicePixels=true;
        Width=Math.Min(1450,SystemParameters.WorkArea.Width);Height=Math.Min(925,SystemParameters.WorkArea.Height);
        MinWidth=Math.Min(950,Width);MinHeight=Math.Min(590,Height);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        compact=vm.Get("Compact")=="yes";
        PreviewKeyDown+=(_,e)=>{
            if(Keyboard.Modifiers==ModifierKeys.None && (e.Key==Key.F11 || e.Key==Key.Escape && fullScreen))
            {
                e.Handled=true;
                if(!e.IsRepeat)Guard(ToggleFullScreen);
                return;
            }
            if(Keyboard.Modifiers!=ModifierKeys.Control)return;
            e.Handled=true;
            Guard(()=>{switch(e.Key){
              case Key.K: Search();break;case Key.N: Trade();break;case Key.I:Go(17);break;case Key.M:ManageRecords();break;
              case Key.L:LockNow();break;case Key.D:Go(0);break;default:e.Handled=false;break;
            }});
        };
        Loaded+=(_,_)=>{Render();if(!Environment.GetCommandLineArgs().Contains("--smoke")){timer.Start();StartUpdateCheck();StartMarketTimer();}};
        timer.Tick+=(_,_)=>{if(IsEnabled && IsVisible && !SessionLocked && !vm.Store.IsSaving && !vm.Store.HasPendingChanges &&
            !OwnedWindows.Cast<Window>().Any(w=>w.IsVisible)){Guard(BackupTick);if(IsEnabled)BackgroundTasks();}};
        Closed+=(_,_)=>{timer.Stop();marketTimer.Stop();marketLifetime.Cancel();tray?.Dispose();};
    }
    void Go(int page){vm.Page=page;Render();}
    void Reload(){vm.Load();Render();}
    public void Render()
    {
        marketRenderPending=false;
        UI.Sinhala=vm.IsSi;Background=B("Canvas");Foreground=B("Ink");
        var frame=new DockPanel();
        var rail=Sidebar();DockPanel.SetDock(rail,Dock.Left);frame.Children.Add(rail);
        var head=Header();DockPanel.SetDock(head,Dock.Top);frame.Children.Add(head);
        if(vm.Store.IsCloud){
            var status=DriveBar();DockPanel.SetDock(status,Dock.Top);frame.Children.Add(status);
        }
        var p=Col().Gap(24,20,24,28);
        if(vm.LivePrices.Count>0 && vm.Page!=6)
            p.Children.Add(Txt(L("Session prices • Unsaved quotes are included in current valuations. Check timestamps in CSE market.",
                "සැසියේ මිල • සුරැකී නැති මිල ගණනයට ඇතුළත්. වේලාවන් කොටස් වෙළෙඳපොළ පිටුවෙන් බලන්න."),12,"Warning",true).Gap(bottom:8));
        if(vm.Paper)p.Children.Add(Card(Pair(Txt(L("SIMULATION    •    Paper trading only","අත්හදා බැලීමක් පමණි"),14,"Warning",true),Btn("Exit simulation",()=>{vm.P=book.Portfolios.First(x=>!x.Virtual).Id;Go(0);})),10).Gap(bottom:10));
        var sub=Txt(vm.Day(vm.AsOf)+"    /    "+vm.Currency+"    /    "+(vm.Method==Method.FIFO?"FIFO":L("Weighted average","බරිත සාමාන්‍යය")),12,"Soft").Gap(top:4);
        var tools=Bar();
        if(vm.Page is 0 or 1 or 2 or 4 or 5 or 6 or 10 or 16)
        {
            tools.Children.Add(Btn(vm.Range=="Custom"?vm.Day(vm.From)+"  –  "+vm.Day(vm.AsOf):L("Date range","කාලය")+"   ·   "+Label(vm.Range),Dates,false,"Portfolio as of the end date. Reports and charts use the full range."));
        }
        if(vm.Page is 0 or 1 or 2)tools.Children.Add(Btn(L("＋  New trade","＋  ගනුදෙනුවක්"),()=>Trade(),true,"Ctrl+N"));
        p.Children.Add(Pair(Col(Txt(PageName(vm.Page),25,"Ink",true),sub),tools.Gap(top:6)).Gap(bottom:18));
        FrameworkElement view=vm.Page switch{
            0=>Dashboard(),1=>PortfolioPage(),2=>Transactions(),3=>Accounts(),4=>CashPage(),5=>DividendsPage(),6=>MarketPage(),7=>ItemsPage("Watch"),
            8=>CalculatorPage(),9=>ActionsPage(),10=>AnalyticsPage(),11=>ItemsPage("Goal"),12=>Virtual(),13=>ItemsPage("Journal"),
            14=>AssistantPage(),15=>AlertsPage(),16=>Reports(),17=>ImportPage(),18=>BackupPage(),19=>SettingsPage(),_=>throw new ArgumentException()
        };
        p.Children.Add(view);
        frame.Children.Add(Scroll(p));
        Content=frame;
        if(SystemParameters.ClientAreaAnimation)view.BeginAnimation(OpacityProperty,new DoubleAnimation(.6,1,TimeSpan.FromMilliseconds(150)));
    }
    FrameworkElement Sidebar()
    {
        var d=new DockPanel{Width=compact?70:218,Background=B("#0F172A")};
        var menu=Btn("",()=>{compact=!compact;vm.Set("Compact",compact?"yes":"no");Render();},false,L("Toggle navigation","මෙනුව"));
        menu.Content=Glyph("\uE700","#ABBBD3",16);menu.Background=Brushes.Transparent;menu.BorderThickness=new(0);menu.Padding=new(6);
        var brand=Row(new Image{Source=Icon,Height=34,Width=34},Txt("EquityFlow",20,"#FFFFFF",true).Gap(10));
        var top=compact?(FrameworkElement)menu.Gap(12,20,12,20):Pair(brand,menu.Gap(0,2)).Gap(17,20,10,17);
        DockPanel.SetDock(top,Dock.Top);d.Children.Add(top);
        Button Nav(int i)
        {
            bool on=vm.Page==i;
            var b=Btn("",()=>Go(i),false,PageName(i));
            AutomationProperties.SetName(b,PageName(i));
            b.Margin=new(9,1,9,1);b.VerticalContentAlignment=VerticalAlignment.Center;
            b.Padding=new(compact?16:13,9,5,9);b.HorizontalContentAlignment=HorizontalAlignment.Left;
            b.BorderThickness=new(0);b.Background=on?B("#2563EB"):Brushes.Transparent;
            var icon=Glyph(icons[i],on?"#FFFFFF":"#A7BCD7",16);icon.Width=19;
            b.Content=compact?icon:Row(icon,Txt(PageName(i),13,on?"#FFFFFF":"#D3DFF1",on).Gap(11));
            return b;
        }
        var foot=Col(Nav(19)).Gap(bottom:12);DockPanel.SetDock(foot,Dock.Bottom);d.Children.Add(foot);
        var n=Col();
        foreach(var (label,ids) in new (string,int[])[]{(L("PORTFOLIO","කළඹ"),[0,1,2,3,4,5]),(L("RESEARCH","පර්යේෂණ"),[6,7,8,9,10]),(L("PLANNING","සැලසුම්"),[11,12,13,14,15]),(L("DATA","දත්ත"),[16,17,18])})
        {
            if(!compact)n.Children.Add(Txt(label,10.5,"#91A6C3",true).Gap(22,12,0,5));
            foreach(var id in ids)n.Children.Add(Nav(id));
        }
        var scroll=Scroll(n);
        scroll.VerticalScrollBarVisibility=ScrollBarVisibility.Hidden;
        var more=Btn("",()=>scroll.ScrollToVerticalOffset(scroll.VerticalOffset+scroll.ViewportHeight*.67),false,"Scroll through navigation");
        more.Background=B("#18263F");more.BorderThickness=new(0);more.Padding=new(3);
        more.Content=compact?Glyph("\uE70D","#9CC7FF",11):Row(Txt(L("More sections","තවත් කොටස්"),12,"#BBD7FF"),Glyph("\uE70D","#BBD7FF",10).Gap(9));
        more.Margin=new(10,3,10,3);
        DockPanel.SetDock(more,Dock.Bottom);d.Children.Add(more);
        var previous=Btn("",()=>scroll.ScrollToVerticalOffset(scroll.VerticalOffset-scroll.ViewportHeight*.67),false,"Previous sections");
        previous.Background=more.Background;previous.BorderThickness=new(0);previous.Padding=new(4);
        previous.Content=Glyph("\uE70E","#BBD7FF",10);previous.Margin=more.Margin;
        DockPanel.SetDock(previous,Dock.Top);d.Children.Add(previous);
        scroll.ScrollChanged+=(_,_)=>{
            previous.Visibility=scroll.VerticalOffset>1?Visibility.Visible:Visibility.Collapsed;
            more.Visibility=scroll.VerticalOffset<scroll.ScrollableHeight-1?Visibility.Visible:Visibility.Collapsed;
        };
        d.Children.Add(scroll);
        int current=vm.Page;
        if(current!=19)n.Loaded+=(_,_)=>n.Dispatcher.InvokeAsync(()=>{
            if(!n.IsLoaded)return;
            var selected=n.Children.OfType<Button>().ElementAt(current);
            var y=selected.TranslatePoint(new Point(0,0),n).Y;
            scroll.ScrollToVerticalOffset(Math.Max(0,y-scroll.ViewportHeight*.45));
        },DispatcherPriority.Loaded);
        return d;
    }
    FrameworkElement Header()
    {
        var select=Pick((vm.Paper?Enumerable.Empty<string>():[vm.Port(null)]).Concat(vm.Portfolios.Select(x=>x.Name)),vm.Port(vm.P),163,
            name=>{vm.P=vm.Portfolios.Find(x=>x.Name==name)?.Id;vm.Refresh();Render();},localize:false);
        var account=Pick(new[]{vm.Broker(null)}.Concat(book.Accounts.Select(x=>x.Name)),vm.Broker(vm.A),163,
            name=>{vm.A=book.Accounts.Find(x=>x.Name==name)?.Id;vm.Refresh();Render();},localize:false);
        var search=Btn("",Search,false,"Ctrl+K").Gap(right:14);search.Content=Row(Glyph("\uE721"),Txt(L("Search","සොයන්න")+"      Ctrl K",12,"Soft").Gap(8));
        var bell=Btn("",()=>Go(15),false,PageName(15)).Gap();bell.Content=Glyph("\uEA8F",vm.Items("Notification").Any(x=>!x.Disabled)?"Accent":"Soft");
        var expand=FullScreenButton();
        var l=Row(Glyph("\uE8B7","Accent",19).Gap(right:11),select,account.Gap(10));
        return new Border{Background=B("Card"),Padding=new(25,13,24,13),BorderBrush=B("Edge"),BorderThickness=new(0,0,0,1),Child=Pair(l,Row(search,expand,bell))};
    }
    void Dates()
    {
        var f=new Form(this,"Reporting period",460,425);
        f.Note("Balances use the closing date. Activity charts and reports use both dates.");
        f.Choice("Range",["1D","1W","1M","3M","6M","YTD","1Y","All","Custom"],vm.Range);
        f.Text("Custom start",vm.From.ToString("yyyy-MM-dd"));
        f.Text("Custom close",vm.AsOf.ToString("yyyy-MM-dd"));
        if(f.Run(()=>{
            if(f.S("Range")=="Custom"){
                var (start,end)=(f.Date("Custom start").Date,f.Date("Custom close").Date);
                if(start>end||end>DateTime.Today||start.Year<1900)throw new ArgumentException("Choose ordered dates up to today, starting from 1900.");
                vm.Range="Custom";vm.From=start;vm.AsOf=end;
            }else vm.ChangeRange(f.S("Range"));
            vm.Refresh();return true;
        },"Apply"))Render();
    }
    FrameworkElement GridList<T>(string label,IEnumerable<T> values,Action<T>? action=null,double height=360,string empty="No matching records.",bool filter=true)
    {
        var items=values.ToList();
        var prop=typeof(T).GetProperties().Where(x=>x.Name!="_").ToArray();
        var grid=Table(items,height,action);
        string key="Table."+string.Join(".",prop.Select(x=>x.Name));
        var filterBox=new TextBox{Text=temporary.GetValueOrDefault(key,vm.Get(key+".filter")),ToolTip=Label("Filter by any field"),Width=148};
        var count=Txt("",12,"Soft");
        void Apply()
        {
            string term=filterBox.Text.Trim();
            grid.Items.Filter=x=>term.Length==0||prop.Any(c=>c.GetValue(x)?.ToString()?.Contains(term,StringComparison.OrdinalIgnoreCase)==true);
            count.Text=grid.Items.Count+" / "+items.Count;
        }
        filterBox.TextChanged+=(_,_)=>{temporary[key]=filterBox.Text;Apply();};
        var hidden=vm.Get(key).Split('|');
        foreach(var c in grid.Columns)if(hidden.Contains(c.SortMemberPath)||hidden.Contains(c.Header))c.Visibility=Visibility.Collapsed;
        var layout=vm.Get(key+".layout");
        if(layout!=""&&filter)
        {
            try
            {
                var saved=JsonSerializer.Deserialize<ColumnChoice[]>(layout);
                if(saved!=null && saved.Length==grid.Columns.Count && saved.Select(x=>x.Field).Distinct().Count()==saved.Length &&
                   saved.All(x=>grid.Columns.Any(c=>c.SortMemberPath==x.Field))){
                    foreach(var pref in saved)
                    {
                        var column=grid.Columns.Single(c=>c.SortMemberPath==pref.Field);
                        column.DisplayIndex=Array.IndexOf(saved,pref);
                        if(pref.Width>0)column.Width=new DataGridLength(Math.Clamp(pref.Width,76,480));
                        if(pref.Direction.HasValue && Enum.IsDefined(pref.Direction.Value)){
                            column.SortDirection=pref.Direction;
                            grid.Items.SortDescriptions.Add(new SortDescription(pref.Field,pref.Direction.Value));
                        }
                    }
                }
            }catch(JsonException){/* Invalid layout preferences cannot block ledger access. */}
        }
        void Options()
        {
            var f=new Form(this,"Table preferences",435,560);
            f.Note(L("Save the current filter, column order, custom widths and sorting. Select columns to show.","පෙරහන, තීරු අනුපිළිවෙළ, පළල සහ වර්ග කිරීම සුරකින්න. පෙන්විය යුතු තීරු තෝරන්න."));
            var checks=grid.Columns.Select(c=>new CheckBox{Content=c.Header,Tag=c.SortMemberPath,Foreground=B("Ink"),IsChecked=c.Visibility==Visibility.Visible,Margin=new(0,4,0,4)}).ToArray();
            foreach(var c in checks)f.Add(c);
            f.Footer.Children.Add(Btn(L("Reset table","යළි සකසන්න"),()=>{
                temporary.Remove(key);vm.Set(key,"");vm.Set(key+".filter","");vm.Set(key+".layout","");
                f.Close();Render();
            }));
            if(f.Run(()=>{
                if(!checks.Any(x=>x.IsChecked==true))throw new ArgumentException("Select at least one column.");
                var prefs=grid.Columns.OrderBy(c=>c.DisplayIndex)
                    .Select(c=>new ColumnChoice(c.SortMemberPath,c.Width.IsAbsolute?c.Width.Value:0,c.SortDirection));
                vm.Set(key+".layout",JsonSerializer.Serialize(prefs));
                vm.Set(key,string.Join("|",checks.Where(c=>c.IsChecked!=true).Select(c=>c.Tag)));
                vm.Set(key+".filter",filterBox.Text);return true;
            }))for(int j=0;j<grid.Columns.Count;j++)grid.Columns[j].Visibility=checks[j].IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        }
        var right=filter?Row(count.Gap(right:9),filterBox,Btn("⋯",Options,false,"Columns and saved filter").Gap(7)):Row();
        var wrap=Col(Pair(Txt(label,15,"Ink",true),right).Gap(bottom:12));
        if(items.Count==0)wrap.Children.Add(Txt(empty,13,"Soft").Gap(0,12,0,16));
        else{
            if(filter)Apply();
            if(action!=null)wrap.Children.Add(Txt(L("Double-click a row or press Enter to open it.","විස්තර සඳහා පේළිය දෙවරක් ක්ලික් කරන්න."),12,"Soft").Gap(bottom:8));
            grid.Height=Math.Min(height,items.Count*39+61);
            wrap.Children.Add(grid);
        }
        return Card(wrap,16);
    }
    record ColumnChoice(string Field,double Width,ListSortDirection? Direction);
    void Search()
    {
        var f=new Form(this,L("Search EquityFlow","සොයන්න"),760,560);
        var query=f.Text("Search current scope");
        var result=Col();f.Add(result);
        List<(string Type,string Text,Action Open)> rows=[];
        foreach(var p in pages.Select((name,i)=>(name,i)))rows.Add(("Page",PageName(p.i),()=>Go(p.i)));
        foreach(var c in book.Securities)rows.Add(("Company",c.Code+"  "+c.Name+"  "+c.Tags+"  "+c.Notes,()=>Details(c.Code)));
        foreach(var e in vm.Entries)rows.Add((e.Kind.ToString(),$"{e.Date:yyyy-MM-dd}   {e.Code}  {e.Reference}  {e.Contract}  {e.Notes}",()=>Edit(e)));
        foreach(var a in book.Accounts)rows.Add(("Broker",a.Broker+"  "+a.Name,()=>AccountEdit(a)));
        foreach(var p in vm.Portfolios)rows.Add(("Portfolio",p.Name,()=>PortfolioEdit(p)));
        foreach(var i in new[]{"Journal","Research","Watch","Goal","Alert"}.SelectMany(vm.Items))rows.Add((i.Type,i.Name+" "+i.Code+" "+i.Tags+" "+i.Notes,()=>ItemEdit(i)));
        void Update()
        {
            var found=rows.Where(r=>(r.Type+" "+r.Text).Contains(query.Text,StringComparison.OrdinalIgnoreCase)).Take(100).ToArray();
            result.Children.Clear();if(found.Length==0)result.Children.Add(Txt("No matches.",13,"Soft"));
            foreach(var row in found)result.Children.Add(Btn(Label(row.Type)+"   ·   "+row.Text[..Math.Min(72,row.Text.Length)],()=>{f.Close();row.Open();}));
        }
        query.TextChanged+=(_,_)=>Update();f.Loaded+=(_,_)=>query.Focus();Update();f.Run();
    }
}
