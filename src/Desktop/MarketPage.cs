using System.Text.Json;
namespace EquityFlow;
public partial class Shell
{
    bool fetching;
    DateTime retry=DateTime.MinValue;
    string feedError="";
    bool favoritesOnly;
    bool Favorite(string code)=>vm.Get("Favorite."+code)=="yes";
    void FeedSettings()
    {
        var f=new Form(this,"Authorized price feed",545,580);
        f.Note("Leave the URL blank for offline use. Supply an authorized HTTPS JSON endpoint following the guide. An update fetches the feed without sending your holdings or trades.");
        f.Text("Feed URL",vm.Store.GetSecret("Feed"));
        f.Secret("Bearer token (enter again to save)");
        f.Choice("Automatic updates",["Off","5","15","30","60","240"],vm.Get("Interval","Off"));
        f.Note("Interval in minutes while the application is open. Data is labeled cached. Existing timestamps are never replaced.");
        if(f.Run(()=>{
            var url=f.S("Feed URL");
            if(url!=""&&(!Uri.TryCreate(url,UriKind.Absolute,out var u)||u.Scheme!="https"||u.UserInfo.Length>0))throw new ArgumentException("Enter an HTTPS endpoint.");
            vm.Store.SetSecret("FeedToken","");vm.Store.SetSecret("Feed",url);vm.Store.SetSecret("FeedToken",f.S("Bearer token (enter again to save)"));
            vm.Set("Interval",f.S("Automatic updates"));vm.Set("LastRefresh","");vm.Set("MarketStatus","");retry=DateTime.MinValue;return true;
        }))Render();
    }
    async void Fetch(bool manual)
    {
        if(fetching)return;
        fetching=true;
        try{
            var address=vm.Store.GetSecret("Feed");
            if(address.Length==0){if(manual)FeedSettings();return;}
            if(manual)Mouse.OverrideCursor=Cursors.Wait;
            IMarketProvider provider=new AuthorizedFeed(new Uri(address),vm.Store.GetSecret("FeedToken"));
            var batch=await provider.ReadAsync(default);
            if(!IsVisible||SessionLocked||vm.Store.GetSecret("Feed")!=address)return;
            var records=AuthorizedFeed.Changes(book,batch);
            if(records.Length>0)vm.Save(records);
            vm.Set("MarketStatus",batch.Status+"   •   "+batch.Source);vm.Set("LastRefresh",DateTime.Now.ToString("s"));
            retry=DateTime.MinValue;feedError="";
            if(manual||vm.Page is 0 or 1 or 6 or 7 or 10)Render();
            if(manual)Info($"{records.OfType<Price>().Count()} new price observations saved.");
        }catch(Exception e){
            retry=DateTime.Now.AddMinutes(5);feedError="Feed unavailable. Previous quotes were retained.";
            if(manual&&!SessionLocked)Error(feedError+"\n"+e.Message);
        }finally{fetching=false;if(manual)Mouse.OverrideCursor=null;}
    }
    decimal? Change(string code)
    {
        var q=vm.Prices(code);if(q.Count<2)return null;
        var prior=q.LastOrDefault(x=>x.Date.Date<q[^1].Date.Date);
        return prior==null?null:Calc.Percent(q[^1].Close-prior.Close,prior.Close);
    }
    FrameworkElement MarketPage()
    {
        var quotes=book.Securities.Where(c=>!favoritesOnly||Favorite(c.Code)).Select(c=>{
            var p=vm.Prices(c.Code).LastOrDefault();
            return new{c.Code,c.Name,Favorite=Favorite(c.Code)?"★":"",Price=p?.Close,Change=Pct(Change(c.Code)),AsOf=p?.Date,Source=p?.Source??"Unavailable",
              Age=p==null?"—":(vm.AsOf-p.Date.Date).Days+" d",c.Sector,c.Class,p?.Volume,p?.MarketCap,c.Tags};
        }).OrderByDescending(x=>x.Favorite.Length).ThenBy(x=>x.Code);
        var notices=vm.Items("Notice").ToList();
        return Col(Bar(Btn("＋  Price",()=>PriceEdit(),true),Btn("Add company",()=>CompanyEdit()),Btn("Import prices",ImportFile),Btn("Refresh",()=>Fetch(true)),Btn("Data source",FeedSettings),
            Btn("Research",()=>ResearchEdit()),Btn("Announcement",()=>ItemEdit(new Item("Notice","",Date:DateTime.Today))),
            Btn(favoritesOnly?L("All securities","සියලු කොටස්"):L("★  Favorites","★  ප්‍රියතම"),()=>{favoritesOnly=!favoritesOnly;Render();})).Gap(bottom:8),
            Txt((vm.Store.GetSecret("Feed")==""?"Offline   •   Manual and imported prices":vm.Get("MarketStatus","Status unavailable")+"   •   Last success "+vm.Get("LastRefresh","—"))+"    "+feedError,13,"Soft").Gap(bottom:12),
            GridList("Securities & indices",quotes,x=>Details(x.Code),340,favoritesOnly?"Open All securities, choose a company and select Add favorite.":"Enter a security or index (ASPI or S&P SL20), or import a price file.").Gap(bottom:14),
            ResearchGrid().Gap(bottom:14),
            GridList("Announcements and disclosures",notices.Select(x=>new{_=x,x.Date,x.Code,x.Name,x.Category,x.Link,x.Notes}),x=>ItemEdit(x._)));
    }
    void CompanyEdit(Security? c=null)
    {
        var f=new Form(this,"Company directory",475,665);
        f.Text("Security code",c?.Code).IsReadOnly=c!=null;f.Text("Company name",c?.Name);
        f.Text("Sector",c?.Sector);f.Text("Share class",c?.Class);f.Text("Exchange",c?.Exchange??"CSE");f.Text("Tags",c?.Tags);f.Text("Notes",c?.Notes,true);
        if(f.Run(()=>{
            var s=new Security(f.Required("Security code").ToUpperInvariant(),f.Required("Company name"),f.S("Sector"),f.S("Share class"),f.Required("Exchange"),f.S("Notes"),f.S("Tags"));
            if(c!=null)s=s with{Id=c.Id};vm.Save(s);return true;
        }))Render();
    }
    void PriceEdit(string code="",Price? q=null)
    {
        var f=new Form(this,"Manual market observation",480,710);
        f.Text("Security or index",q?.Code??code);f.Text("As of",q?.Date??DateTime.Now);f.Text("Close",q?.Close);
        f.Text("Source",q?.Source??"Manual");f.Text("Open",q?.Open);f.Text("High",q?.High);f.Text("Low",q?.Low);f.Text("Volume",q?.Volume);f.Text("Market cap",q?.MarketCap);
        if(q!=null)Remove(f,q);
        if(f.Run(()=>{
            var symbol=f.Required("Security or index").ToUpperInvariant();
            var source=f.Required("Source");
            var price=new Price(symbol,f.Date("As of"),f.N("Close"),source.StartsWith("Manual")?source:"Manual • "+source,f.Opt("Open"),f.Opt("High"),f.Opt("Low"),f.Opt("Volume"),f.Opt("Market cap"));
            if(price.Date>DateTime.Now)throw new ArgumentException("The quote must be observed in the past.");
            if(q!=null){
                if(!Yes("Replace this price observation? Historical valuations may change."))return false;
                price=price with{Id=q.Id};}
            vm.Save(vm.Company(symbol)==null?[new Security(symbol,symbol),price]:[price]);return true;
        }))Render();
    }
    void Details(string code)
    {
        var q=vm.Prices(code);
        var c=vm.Company(code);
        var f=new Form(this,code+"    /    "+vm.Name(code),990,780);
        f.Note($"{c?.Exchange}    •    {c?.Sector}    •    {c?.Class}    •    {c?.Tags}\n{c?.Notes}");
        void Next(Action a){f.Close();a();}
        f.Footer.Children.Add(Btn(Favorite(code)?L("★  Remove favorite","★  ඉවත් කරන්න"):L("☆  Add favorite","☆  ප්‍රියතම ලෙස එක් කරන්න"),
            ()=>Next(()=>vm.Set("Favorite."+code,Favorite(code)?"no":"yes"))));
        f.Add(Bar(Btn("New trade",()=>Next(()=>Trade(code)),true),Btn("Price",()=>Next(()=>PriceEdit(code))),Btn("Profile",()=>Next(()=>CompanyEdit(c))),
            Btn("Research",()=>Next(()=>ResearchEdit(code))),Btn("Journal",()=>Next(()=>ItemEdit(new Item("Journal","",vm.P??"",Code:code,Date:DateTime.Today)))),
            Btn("Watch",()=>Next(()=>ItemEdit(new Item("Watch","",Code:code)))),Btn("Alert",()=>Next(()=>ItemEdit(new Item("Alert","",vm.P??"",vm.A??"",code))))));
        f.Add(Plot(q.Select(x=>(x.Date,(decimal?)x.Close)),code,210,q));
        f.Add(GridList("Price history",q.AsEnumerable().Reverse().Select(x=>new{_=x,x.Date,x.Close,x.Open,x.High,x.Low,x.Volume,x.Source}),x=>Next(()=>PriceEdit(code,x._)),218).Gap(bottom:12));
        f.Add(Activity(vm.Entries.Where(x=>x.Code==code||x.NewCode==code),"Trades, dividends & corporate actions").Gap(bottom:12));
        f.Add(ResearchGrid(code).Gap(bottom:12));
        f.Add(GridList("Documents & notes",new[]{"Notice","Journal","Research"}.SelectMany(vm.Items).Where(x=>x.Code==code).Select(x=>new{_=x,x.Name,x.Category,x.Date,x.Attachment,x.Link}),x=>Next(()=>ItemEdit(x._))));
        f.Run();Render();
    }
    static readonly string[] ratios=["EPS","NAV per share","ROE %","ROA %","Revenue","Net profit","Operating profit","Debt to equity","Dividend per share"];
    void ResearchEdit(string code="",Item? item=null)
    {
        var f=new Form(this,"Financial statement",510,750);
        f.Note("Enter disclosed figures for one reporting period. Leave missing values blank. Use the same units across comparisons.");
        f.Text("Security code",item?.Code??code);f.Text("Period",item?.Name);f.Text("Period end",item?.Date);f.Text("Source",item?.Link);
        var map=item==null?[]:JsonSerializer.Deserialize<Dictionary<string,decimal?>>(item.Tags)!;
        foreach(var key in ratios)f.Text(key,map.GetValueOrDefault(key));
        f.Text("Notes",item?.Notes,true);f.File(item?.Attachment??"");
        if(item!=null)Remove(f,item);
        if(f.Run(()=>{
            var doc=(item??new Item("Research","")) with{Code=f.Required("Security code").ToUpperInvariant(),Name=f.Required("Period"),Date=f.Date("Period end"),
                Link=f.Required("Source"),Notes=f.S("Notes"),Attachment=f.S("Attachment"),Tags=JsonSerializer.Serialize(ratios.ToDictionary(x=>x,x=>f.Opt(x)))};
            SaveWithCode(doc);return true;
        }))Render();
    }
    FrameworkElement ResearchGrid(string? code=null)
    {
        var rows=vm.Items("Research").Where(x=>code==null||x.Code==code).Select(x=>{
            var data=JsonSerializer.Deserialize<Dictionary<string,decimal?>>(x.Tags)!;
            decimal? Get(string key)=>data.GetValueOrDefault(key);
            decimal? price=vm.Prices(x.Code).LastOrDefault()?.Close;
            decimal? Multiple(decimal? n)=>n==0?null:price/n;
            return new{_=x,x.Code,Period=x.Name,x.Date,Price=price,EPS=Get("EPS"),NAV=Get("NAV per share"),PE=Multiple(Get("EPS")),PB=Multiple(Get("NAV per share")),
                ROE=Get("ROE %"),ROA=Get("ROA %"),Revenue=Get("Revenue"),Operating=Get("Operating profit"),NetProfit=Get("Net profit"),
                Margin=Pct(Calc.Percent(Get("Net profit"),Get("Revenue"))),DebtEquity=Get("Debt to equity"),Yield=Pct(Calc.Percent(Get("Dividend per share"),price)),Source=x.Link,x.Attachment};});
        return GridList("Company comparison    •    ratios at selected closing prices",rows,x=>ResearchEdit(item:x._),300);
    }
}
