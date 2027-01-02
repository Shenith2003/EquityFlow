using System.Text.Json;
namespace EquityFlow;
public partial class Shell
{
    bool favoritesOnly;
    bool Favorite(string code)=>vm.Get("Favorite."+code)=="yes";
    string FeedMessage(Exception e)=>e switch{
        System.Net.Http.HttpRequestException {StatusCode:{} code}=>L("Provider returned HTTP ","සේවාවේ HTTP කේතය ")+(int)code,
        OperationCanceledException=>L("The request timed out.","ඉල්ලීමේ කාලය අවසන් විය."),
        InvalidDataException=>e.Message,
        _=>L("Could not read or validate the market snapshot. Check the file, connection and settings.",
            "වෙළෙඳපොළ දත්ත කියවීමට නොහැක. ගොනුව, සම්බන්ධතාවය සහ සැකසුම් පරීක්ෂා කරන්න.")
    };

    void ImportMarketFile()
    {
        var path=OpenFile("Market snapshot|*.json");
        if(path!=null)ReadMarketPreview(this,ct=>AuthorizedFeed.ReadFileAsync(path,ct),true);
    }

    void ReadMarketPreview(Window owner,Func<CancellationToken,Task<MarketBatch>> read,bool fromFile,bool testOnly=false)
    {
        var wait=new Form(owner,L("Checking prices","මිල ගණන් පරීක්ෂාව"),445,210);
        wait.Add(new ProgressBar{IsIndeterminate=true,Height=4});
        using var cancel=new CancellationTokenSource();
        wait.Closed+=(_,_)=>cancel.Cancel();
        MarketBatch? staged=null;
        Entity[] records=[];
        var original=book;
        wait.Loaded+=async (_,_)=>{
            try{
                var batch=await read(cancel.Token);
                var changes=await Task.Run(()=>AuthorizedFeed.Changes(original,batch,fromFile),cancel.Token);
                if(!wait.IsVisible||SessionLocked)return;
                staged=batch;records=changes;
            }catch(Exception ex){if(wait.IsVisible&&!SessionLocked)Error(FeedMessage(ex));}
            finally{if(wait.IsVisible)wait.Close();}
        };
        wait.Run();
        if(staged==null||SessionLocked)return;
        var prices=records.OfType<Price>().ToList();
        bool import=fromFile && !testOnly;
        var preview=new Form(owner,import?L("Review imported market data","ආනයනය කළ දත්ත පරීක්ෂා කරන්න"):L("Connection verified","සම්බන්ධතාවය තහවුරු විය"),930,660);
        preview.Note(staged.Source+"   •   "+staged.Status+"\n"+L("New observations","නව මිල ගණන්")+"    "+prices.Count+
            "    •    "+L("Existing or repeated","පෙර ඇති හෝ නැවත ඇති")+"   "+(staged.Prices.Count-prices.Count));
        preview.Note(import?L("Quotes are shared across portfolios. Confirming adds new timestamps and notices only. No transaction is posted.",
            "මිල සියලු කළඹ සමඟ බෙදා ගනී. නව මිල හා නිවේදන පමණක් එක් කරයි. ගනුදෙනු කිසිවක් සටහන් නොකරයි."):
            L("Read-only check. Nothing was saved.","මෙය පරීක්ෂාවක් පමණි. කිසිවක් සුරැකුවේ නැත."));
        preview.Add(GridList(L("New prices","නව මිල"),prices.Select(q=>new{q.Code,q.Date,q.Close,q.Open,q.High,q.Low,q.Volume,q.MarketCap,q.Source}),height:235,filter:false));
        preview.Add(GridList(L("New notices","නව නිවේදන"),records.OfType<Item>().Select(n=>new{n.Code,n.Date,n.Name,n.Category,n.Link}),height:160,filter:false));
        if(!import||records.Length==0){preview.Run();return;}
        if(preview.Run(()=>{
            if(!ReferenceEquals(original,book))throw new InvalidOperationException("The database changed. Reopen the price file.");
            vm.Save(records);
            return true;
        },L("Import market data","වෙළෙඳපොළ දත්ත ආනයනය කරන්න")))Render();
    }
    decimal? Change(string code)
    {
        var q=vm.Prices(code);
        if(q.LastOrDefault()?.PreviousClose is decimal reference)return Calc.Percent(q[^1].Close-reference,reference);
        if(q.Count<2)return null;
        var prior=q.LastOrDefault(x=>x.Date.Date<q[^1].Date.Date);
        return prior==null?null:Calc.Percent(q[^1].Close-prior.Close,prior.Close);
    }
    FrameworkElement MarketPage()
    {
        var quotes=book.Securities.Where(c=>!favoritesOnly||Favorite(c.Code)).Select(c=>{
            var p=vm.Prices(c.Code).LastOrDefault();
            return new{c.Code,c.Name,Favorite=Favorite(c.Code)?"★":"",Price=p?.Close,Change=Pct(Change(c.Code)),AsOf=p?.Date,Source=p?.Source??"Unavailable",
              Age=p==null?"—":vm.AsOf==DateTime.Today&&p.Date.Date==DateTime.Today?
                Math.Max(0,(int)(DateTime.Now-p.Date).TotalMinutes)+" min":(vm.AsOf-p.Date.Date).Days+" d",c.Sector,c.Class,p?.Volume,p?.MarketCap,c.Tags};
        }).OrderByDescending(x=>x.Favorite.Length).ThenBy(x=>x.Code);
        var notices=vm.Items("Notice").ToList();
        var source=PriceSource;
        marketLabel=Txt(MarketStatus()+(feedError==""?"":"\n"+feedError),13,feedError==""?"Soft":"Warning");
        var updates=Bar(Btn(L("Price updates","මිල යාවත්කාලීන"),FeedSettings,true),
            Btn(L("Delayed CSE prices ↗","ප්‍රමාද වූ CSE මිල ↗"),OpenMarketBoard,false,"TradingView"));
        if(source.Enabled){
            updates.Children.Add(Btn("Refresh",()=>_=FetchAsync(true)));
            if(source.Preview)updates.Children.Add(Btn(L("Save prices","මිල සුරකින්න"),SaveSessionPrices));
        }
        return Col(Card(Col(updates,marketLabel.Gap(top:5)),14,"Tint").Gap(bottom:12),
            Bar(Btn("＋  Price",()=>PriceEdit()),Btn("Add company",()=>CompanyEdit()),Btn("Import prices",ImportFile),
            Btn(L("Open JSON snapshot","JSON ගොනුව විවෘත කරන්න"),ImportMarketFile),
            Btn("Research",()=>ResearchEdit()),Btn("Announcement",()=>ItemEdit(new Item("Notice","",Date:DateTime.Today))),
            Btn(favoritesOnly?L("All securities","සියලු කොටස්"):L("★  Favorites","★  ප්‍රියතම"),()=>{favoritesOnly=!favoritesOnly;Render();})).Gap(bottom:8),
            GridList("Securities & indices",quotes,x=>Details(x.Code),340,favoritesOnly?"Open All securities, choose a company and select Add favorite.":"Enter a security or index (ASPI or S&P SL20), or import a price file.").Gap(bottom:14),
            ResearchGrid().Gap(bottom:14),
            GridList("Announcements and disclosures",notices.Select(x=>new{_=x,x.Date,x.Code,x.Name,x.Category,x.Link,x.Notes}),x=>ItemEdit(x._)));
    }
    void CompanyEdit(Security? c=null)
    {
        var f=new Form(this,"Company directory",475,665);
        f.Text("Security code",c?.Code).IsReadOnly=c!=null;f.Text("Company name",c?.Name);
        f.Text("Sector",c?.Sector);f.Text("Share class",c?.Class);f.Text("Exchange",c?.Exchange??"CSE");f.Text("Tags",c?.Tags);f.Text("Notes",c?.Notes,true);
        if(c!=null)Remove(f,c);
        if(f.Run(()=>{
            var s=new Security(f.Required("Security code").ToUpperInvariant(),f.Required("Company name"),f.S("Sector"),f.S("Share class"),f.Required("Exchange"),f.S("Notes"),f.S("Tags"));
            if(c!=null)s=s with{Id=c.Id};vm.Save(s);return true;
        }))Render();
    }
    void PriceEdit(string code="",Price? q=null)
    {
        var f=new Form(this,"Manual market observation",480,710);
        f.Text("Security or index",q?.Code??code);f.Text("As of",q?.Date??DateTime.Now);f.Text("Close",q?.Close);
        f.Text("Previous close",q?.PreviousClose);
        f.Text("Source",q?.Source??"Manual");f.Text("Open",q?.Open);f.Text("High",q?.High);f.Text("Low",q?.Low);f.Text("Volume",q?.Volume);f.Text("Market cap",q?.MarketCap);
        if(q!=null)Remove(f,q);
        if(f.Run(()=>{
            var symbol=f.Required("Security or index").ToUpperInvariant();
            var source=f.Required("Source");
            var price=new Price(symbol,f.Date("As of"),f.N("Close"),source.StartsWith("Manual")?source:"Manual • "+source,f.Opt("Open"),f.Opt("High"),f.Opt("Low"),f.Opt("Volume"),f.Opt("Market cap"),f.Opt("Previous close"));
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
        f.Add(GridList("Price history",q.AsEnumerable().Reverse().Select(x=>new{_=x,x.Date,x.Close,x.PreviousClose,
            Change=x.Close-x.PreviousClose,ChangePct=Pct(Calc.Percent(x.Close-x.PreviousClose,x.PreviousClose)),x.Source,x.Open,x.High,x.Low,x.Volume}),x=>{
            if(book.Prices.Contains(x._))Next(()=>PriceEdit(code,x._));
            else Info(L("Choose Save prices in CSE market before editing a session quote.",
                "සැසියේ මිල වෙනස් කිරීමට පෙර කොටස් වෙළෙඳපොළ පිටුවෙන් මිල සුරකින්න."));
        },218).Gap(bottom:12));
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
