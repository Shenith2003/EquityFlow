using System.Diagnostics;
using System.Windows.Threading;

namespace EquityFlow;

public partial class Shell
{
    readonly DispatcherTimer marketTimer=new(){Interval=TimeSpan.FromSeconds(1)};
    readonly CancellationTokenSource marketLifetime=new();
    MarketFeedSettings? marketConfig;
    TextBlock? marketLabel;
    DateTime nextCheck=DateTime.MinValue;
    DateTime nextHistoryCheck=DateTime.MinValue;
    DateTime? lastCheck, newestQuote;
    string lastSource="";
    bool fetching,marketRenderPending;
    int failedRefreshes, feedVersion;
    string feedError="";
    static readonly int[] intervals=[0,5,15,30,60,300,900,1800,3600,14400];

    MarketFeedSettings PriceSource
    {
        get {
            if(marketConfig!=null)return marketConfig;
            try{return marketConfig=MarketFeedSettings.Read(vm.Store,vm.Get("Interval","Off"));}
            catch(Exception){
                feedError=L("Cannot read this PC's price settings. Choose Data source and save Offline to reset.",
                    "මිල සැකසුම් කියවිය නොහැක. දත්ත මූලාශ්‍රයෙන් Offline සුරකින්න.");
                return marketConfig=new();
            }
        }
    }

    static IMarketProvider Provider(MarketFeedSettings source)=>source.Cse?new CseTradeSummary():source.FilePath!=""?
        new LocalMarketFeed(source.FilePath):new AuthorizedFeed(AuthorizedFeed.Address(source.Url),source.Token);
    string IntervalLabel(int seconds)=>seconds switch{
        0=>L("Manual refresh","අතින් යාවත්කාලීන කිරීම"),
        <60=>L($"Every {seconds} seconds",$"තත්පර {seconds}කට වරක්"),
        _=>L($"Every {seconds/60} min",$"මිනිත්තු {seconds/60}කට වරක්")
    };

    static void OpenMarketBoard()=>Process.Start(new ProcessStartInfo(
        "https://www.tradingview.com/markets/stocks-sri-lanka/market-movers-all-stocks/"){UseShellExecute=true})?.Dispose();

    void FeedSettings()=>FeedSettings(false);
    void FeedSettings(bool selectCse)
    {
        var old=PriceSource;
        var f=new Form(this,L("Price updates on this PC","මෙම පරිගණකයේ මිල යාවත්කාලීන"),600,658);
        var sources=new[]{L("Offline • manual prices","Offline • අතින් මිල"),L("Local file • CSV, TSV, JSON","දේශීය ගොනුව • CSV, TSV, JSON"),
            L("Authorized feed • HTTPS","අවසර ඇති මිල සේවාව • HTTPS"),
            L("CSE • public trade summary (LKR)","CSE • පොදු ගනුදෙනු සාරාංශය (LKR)")};
        var choice=f.Field(L("Data source","දත්ත මූලාශ්‍රය"),Pick(sources,sources[selectCse||old.Cse?3:old.FilePath!=""?1:old.Enabled?2:0],localize:false));
        var history=new CheckBox{Content=L("Auto-save daily price history","දෛනික මිල ඉතිහාසය ස්වයංක්‍රීයව සුරකින්න"),
            IsChecked=old.AutoHistory,Foreground=B("Ink"),FontWeight=FontWeights.SemiBold};
        var cse=Col(Txt(L("Automatic CSE prices","ස්වයංක්‍රීය CSE මිල"),16,"Ink",true),
            Txt(L("EquityFlow reads the trade summary at www.cse.lk and matches your full tickers on this PC. No API key, holdings or account details are sent.",
            "EquityFlow විසින් www.cse.lk වෙතින් ගනුදෙනු සාරාංශය ලබාගෙන මෙම PC එකේදී සම්පූර්ණ කොටස් සංකේත සසඳයි. යතුරු, කොටස් නම් හෝ ගිණුම් විස්තර යවන්නේ නැහැ."),13,"Soft").Gap(top:10),
            Txt(L("Checks on opening, every minute on weekdays from 09:00 to 16:00 Sri Lanka time, and hourly otherwise while unlocked.",
            "යෙදුම විවෘත කළ විට සහ අගුළු හැර ඇති විට ශ්‍රී ලංකා වේලාවෙන් සතියේ දිනවල 09:00 සිට 16:00 දක්වා මිනිත්තුවකට වරක්ද, අනෙක් වේලාවල පැයකට වරක්ද මිල බලයි."),13,"Soft").Gap(top:10),
            history.Gap(top:16),
            Txt(L("Keep one observation per trading date for each stock held in real portfolios. Saves on the first check, about every 15 minutes and on Refresh when prices change. Saved prices are included in Drive backups in cloud mode. Use version 1.7 or later on all devices.",
                "සැබෑ කළඹවල ඇති කොටසකට දිනකට එක මිලක් තබයි. පළමු පරීක්ෂාවේදී, විනාඩි 15කට වරක් සහ Refresh කළ විට වෙනස්කම් සුරකියි. Drive කළඹේ මිලත් උපස්ථ වෙනවා. සියලු PC වල 1.7 හෝ අලුත් අනුවාදයක් භාවිත කරන්න."),12,"Soft").Gap(top:6),
            Txt(L("This public source can change or be delayed. Check each trade time. Only enable it if you have permission to use these prices for personal portfolio calculations.",
            "මෙම පොදු සේවාව වෙනස් වීමට හෝ මිල ප්‍රමාද වීමට හැකියි. ගනුදෙනු වේලාව බලන්න. පුද්ගලික කළඹ ගණනයට මේ මිල භාවිත කිරීමට ඔබට අවසර ඇත්නම් පමණක් සක්‍රිය කරන්න."),13,"Warning").Gap(top:10));
        f.Add(cse.Gap(top:8,bottom:15));
        var offline=Col(Txt(L("Import files or enter prices manually. For a delayed overview without a feed, open the Sri Lankan market on TradingView in your browser. This link sends no portfolio data.",
            "අතින් හෝ ගොනුවකින් මිල දෙන්න. බ්‍රවුසරයෙන් TradingView හි ප්‍රමාද වූ මිල බලන්න. කළඹේ දත්ත යවන්නේ නැහැ."),13,"Soft").Gap(bottom:10),
            Bar(Btn(L("View delayed CSE prices ↗","ප්‍රමාද වූ CSE මිල බලන්න ↗"),OpenMarketBoard)));
        f.Add(offline);
        var path=new TextBox{Text=old.FilePath,IsReadOnly=true};
        var local=Col(Txt(L("Choose a broker export that updates in place. Required columns are Code, Date and Close. Use ISO timestamps for intraday changes.",
            "යාවත්කාලීන වන මිල ගොනුවක් තෝරන්න. Code, Date සහ Close අවශ්‍යයි. දිනය හා වේලාව ISO ලෙස තබන්න."),13,"Soft").Gap(bottom:8),
            path.Gap(bottom:6),Bar(Btn(L("Choose price file…","මිල ගොනුව තෝරන්න…"),()=>{
                var file=OpenFile("Market prices|*.csv;*.tsv;*.json");
                if(file!=null)path.Text=LocalMarketFeed.ValidatePath(file);
            })));
        f.Add(local);
        var url=new TextBox{Text=old.Url};
        var token=new PasswordBox{Padding=new(8),MinHeight=35,Background=B("Card"),Foreground=B("Ink"),CaretBrush=B("Accent")};
        var keep=new CheckBox{Content=L("Reuse key for this exact URL","මෙම URL සඳහාම සුරැකි යතුර භාවිත කරන්න"),
            Foreground=B("Ink"),IsChecked=old.Token!="",Visibility=old.Token==""?Visibility.Collapsed:Visibility.Visible};
        var online=Col(Txt(L("Feed URL • HTTPS or local loopback","මිල සේවාවේ URL • HTTPS හෝ දේශීය සබැඳිය"),12,"Soft",true),url.Gap(top:4,bottom:8),
            Txt(L("Bearer token (optional)","සේවා යතුර (අවශ්‍ය නම්)"),12,"Soft",true),token.Gap(top:4,bottom:8),keep);
        f.Add(online);
        var modes=new[]{L("Session prices • existing tickers only","සැසියේ මිල • දැනට ඇති සංකේත පමණයි"),
            L("Save snapshots • prices and notices","මිල සහ නිවේදන ස්වයංක්‍රීයව සුරකින්න")};
        var mode=Pick(modes,modes[old.Preview?0:1],localize:false);
        var cadence=Pick(intervals.Select(IntervalLabel),IntervalLabel(old.Enabled?old.Seconds:15),localize:false);
        var note=Txt("",13,"Soft");
        var controls=Col(Txt(L("How to use new prices","නව මිල භාවිත කරන ආකාරය"),12,"Soft",true),mode.Gap(top:4,bottom:10),
            Txt(L("Refresh interval","යාවත්කාලීන කාලය"),12,"Soft",true),cadence.Gap(top:4,bottom:8),note);
        f.Add(controls.Gap(top:12,bottom:14));
        MarketFeedSettings Candidate(){
            if(choice.SelectedIndex==0)return new();
            if(choice.SelectedIndex==3){
                if(vm.Currency!="LKR")throw new ArgumentException(L("CSE prices require an LKR book.","CSE මිල සඳහා LKR කළඹක් අවශ්‍යයි."));
                return new(Seconds:60,Cse:true,AutoHistory:history.IsChecked==true);
            }
            int seconds=intervals[cadence.SelectedIndex];
            bool preview=mode.SelectedIndex==0;
            if(!preview && seconds is >0 and <300)
                throw new ArgumentException(L("Choose 5 minutes or longer for saved snapshots.","සුරකින පිටපත් සඳහා මිනිත්තු 5ක් හෝ වැඩි කාලයක් තෝරන්න."));
            if(choice.SelectedIndex==1)return new(FilePath:LocalMarketFeed.ValidatePath(path.Text),Seconds:seconds,Preview:preview);
            string address=AuthorizedFeed.Address(url.Text.Trim()).AbsoluteUri;
            string key=token.Password.Trim();
            if(keep.IsChecked==true && key==""){
                if(AuthorizedFeed.Address(old.Url).AbsoluteUri!=address)
                    throw new ArgumentException(L("Clear the saved key option before changing the URL.","URL වෙනස් කිරීමට පෙර පැරණි යතුර භාවිතය නවතන්න."));
                key=old.Token;
            }
            return new(address,key,Seconds:seconds,Preview:preview);
        }
        var test=Btn(L("Test without saving","සුරැකීමෙන් තොරව පරීක්ෂා කරන්න"),()=>{
            var candidate=Candidate();
            if(candidate.Url!="" && !Yes(L("Read one snapshot from ","මිල පිටපතක් කියවන්නද? ")+new Uri(candidate.Url).GetLeftPart(UriPartial.Authority)+
                (candidate.Token==""?"":"\n"+L("The bearer key will be sent.","සේවා යතුර යවනු ලැබේ."))))return;
            ReadMarketPreview(f,Provider(candidate).ReadAsync,candidate.FilePath!="",true);
        });
        var actions=Bar(test,Btn(L("Use offline mode","සබැඳිය විසන්ධි කරන්න"),()=>choice.SelectedIndex=0));
        f.Add(actions);
        void Adapt(){
            offline.Visibility=choice.SelectedIndex==0?Visibility.Visible:Visibility.Collapsed;
            local.Visibility=choice.SelectedIndex==1?Visibility.Visible:Visibility.Collapsed;
            online.Visibility=choice.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;
            cse.Visibility=choice.SelectedIndex==3?Visibility.Visible:Visibility.Collapsed;
            controls.Visibility=choice.SelectedIndex is 1 or 2?Visibility.Visible:Visibility.Collapsed;
            actions.Visibility=choice.SelectedIndex==0?Visibility.Collapsed:Visibility.Visible;
            if(mode.SelectedIndex==1&&cadence.SelectedIndex is >0 and <5)cadence.SelectedIndex=5;
            note.Text=mode.SelectedIndex==0?
                L("Prices update valuations while open and unlocked. Use Save prices for history and alerts. Check provider limits and delays.",
                  "යෙදුම විවෘතව හා අගුළු හැර ඇති විට අගයන් වෙනස් වේ. ඉතිහාසය සහ ඇඟවීම් සඳහා මිල සුරකින්න. සේවා සීමා සහ ප්‍රමාද බලන්න."):
                L("Each new snapshot can add companies, prices and notices to your book and Drive. Allow at least 5 minutes. No trades are posted.",
                  "නව සමාගම්, මිල හා නිවේදන කළඹට සහ Drive වෙත එක් වේ. අවම කාලය මිනිත්තු 5යි. ගනුදෙනු සිදු නොවේ.");
        }
        choice.SelectionChanged+=(_,_)=>Adapt();mode.SelectionChanged+=(_,_)=>Adapt();Adapt();
        try{
            if(f.Run(()=>{
                var candidate=Candidate();
                if(candidate.Cse && old.Cse){
                    candidate.Save(vm.Store);
                    marketConfig=candidate;
                    feedVersion++;
                    nextHistoryCheck=nextCheck=DateTime.MinValue;
                    return true;
                }
                if(vm.LivePrices.Count>0 && !Yes(L("Discard the session quotes and reload the source? Saved prices are preserved.",
                    "සැසියේ මිල ඉවත් කර මූලාශ්‍රය නැවත කියවන්නද? සුරැකි මිල වෙනස් නොවේ.")))return false;
                candidate.Save(vm.Store);
                ResetMarket(candidate);
                return true;
            })){
                Render();
                MarketTick();
            }
        }finally{token.Clear();}
    }

    void ResetMarket(MarketFeedSettings? source=null)
    {
        feedVersion++;marketConfig=source;marketRenderPending=false;
        feedError=lastSource="";failedRefreshes=0;
        lastCheck=newestQuote=null;nextHistoryCheck=nextCheck=DateTime.MinValue;
        if(vm.LivePrices.Clear())vm.Refresh();
    }

    void StartMarketTimer()
    {
        marketTimer.Tick+=(_,_)=>MarketTick();
        marketTimer.Start();
        MarketTick();
    }
    bool CanReadMarket()=>IsVisible && IsEnabled && !SessionLocked && !vm.Store.IsSaving && !Pending &&
        vm.Store.SyncError=="" && !backupRunning && !checkingRelease && !driveChecking &&
        !marketLifetime.IsCancellationRequested && !OwnedWindows.Cast<Window>().Any(w=>w.IsVisible);

    void MarketTick()
    {
        if(vm.Range!="Custom" && vm.AsOf!=DateTime.Today && !fetching && CanReadMarket()){
            vm.ChangeRange(vm.Range);
            vm.Refresh();
            marketRenderPending=true;
        }
        if(marketRenderPending && !fetching && CanReadMarket())Guard(RenderMarketChange);
        if(fetching || DateTime.UtcNow<nextCheck || !CanReadMarket() || !PriceSource.Enabled || PriceSource.Seconds<=0 ||
            PriceSource.Cse && vm.Currency!="LKR")return;
        _=FetchAsync(false);
    }
    string MarketStatus()
    {
        var source=PriceSource;
        if(!source.Enabled)return L("Offline • Manual and imported prices","Offline • අතින් සහ ගොනුවලින් ලබාගත් මිල");
        if(source.Cse && vm.Currency!="LKR")return L("CSE paused • Requires LKR","CSE නවත්වා ඇත • LKR අවශ්‍යයි");
        string state=source.Cse?
            L("CSE trade summary • Delay unknown","CSE ගනුදෙනු සාරාංශය • ප්‍රමාදය නොදනී")+"   •   "+
                (CsePolling.NextSeconds(DateTimeOffset.UtcNow)==60?IntervalLabel(60):L("Off-hours checks","අඩු වාර ගණනකින් පරීක්ෂා කෙරේ")):
            (source.FilePath==""?L("Feed","සේවාව"):L("File","ගොනුව"))+" • "+IntervalLabel(source.Seconds);
        if(lastCheck!=null)state+="   •   "+L("Checked ","පරීක්ෂාව ")+lastCheck.Value.ToString("yyyy-MM-dd HH:mm:ss");
        if(source.Cse)state+=source.AutoHistory?L("   •   History auto-save on","   •   ඉතිහාසය ස්වයංක්‍රීයව සුරකියි"):
            L("   •   History off","   •   ඉතිහාසය සුරකින්නේ නැහැ");
        if(vm.Page==6){
            state+=source.Preview?L($" • {vm.LivePrices.Count} session prices",$" • සැසියේ මිල {vm.LivePrices.Count}"):L(" • Saved snapshots"," • සුරැකි පිටපත්");
            if(lastCheck!=null)state+="\n"+lastSource+"   •   "+L("Newest source quote ","මූලාශ්‍රයේ නවතම මිල ")+newestQuote?.ToString("yyyy-MM-dd HH:mm:ss");
        }else if(lastCheck!=null && !source.Cse)state+="   •   "+lastSource;
        if(fetching)state+=L("   •   Checking…","   •   පරීක්ෂා කරමින්…");
        if(vm.AsOf!=DateTime.Today)state+="   •   "+L("Viewing historical prices","පැරණි මිල පෙන්වයි");
        if(failedRefreshes>0 && source.Seconds>0)state+="   •   "+L("Retry after ","නැවත උත්සාහය ")+nextCheck.ToLocalTime().ToString("HH:mm:ss");
        return state;
    }
    void ShowPriceStatus()
    {
        if(marketLabel==null||!marketLabel.IsLoaded||SessionLocked)return;
        marketLabel.Text=MarketStatus()+(feedError==""?"":"\n"+feedError);
        marketLabel.Foreground=B(feedError==""?"Soft":"Warning");
    }

    async Task FetchAsync(bool manual)
    {
        if(fetching)return;
        if(!PriceSource.Enabled){if(manual)FeedSettings();return;}
        if(PriceSource.Cse && vm.Currency!="LKR"){if(manual)Info(MarketStatus());return;}
        if(!CanReadMarket()){
            if(manual)Info(L("Finish the current sync or update first.","දැනට සිදුවන යාවත්කාලීනය අවසන් වන තුරු රැඳෙන්න."));
            return;
        }
        fetching=true;
        ShowPriceStatus();
        int version=feedVersion;
        var original=book;
        var source=PriceSource;
        bool fromFile=source.FilePath!="";
        try{
            if(manual)Mouse.OverrideCursor=Cursors.Wait;
            var ct=marketLifetime.Token;
            var batch=await Task.Run(()=>Provider(source).ReadAsync(ct),ct);
            bool saveDaily=source.AutoHistory && (manual || DateTime.UtcNow>=nextHistoryCheck);
            Entity[] records=saveDaily?await Task.Run(()=>CseHistory.Changes(original,batch),ct):
                source.Preview?[]:await Task.Run(()=>AuthorizedFeed.Changes(original,batch,fromFile),ct);
            if(!CanReadMarket()||version!=feedVersion||!ReferenceEquals(book,original))return;
            bool changed=ApplyPrices(source,batch,records);
            if(saveDaily)nextHistoryCheck=DateTime.UtcNow.AddMinutes(15);
            lastCheck=DateTime.Now;
            newestQuote=batch.Prices.Max(q=>q.Date.Kind==DateTimeKind.Utc?q.Date.ToLocalTime():q.Date);
            lastSource=batch.Source+" • "+(string.IsNullOrWhiteSpace(batch.Status)?L("Delay unknown","ප්‍රමාදය නොදනී"):batch.Status);
            failedRefreshes=0;feedError="";
            if(!SessionLocked && IsVisible && IsEnabled){
                if(changed && vm.Page is 0 or 1 or 3 or 6 or 7 or 10 or 11 or 12 or 15 or 16)
                    RenderMarketChange();
                if(records.Length>0)Guard(()=>CheckAlerts(false));
                if(manual && !changed && vm.Page!=0)Info(L("No newer matching prices. Check the full ticker and source time.",
                    "ගැළපෙන අලුත් මිල නැහැ. සම්පූර්ණ සංකේතය සහ වේලාව පරීක්ෂා කරන්න."));
            }
        }catch(Exception e){
            if(version!=feedVersion||!IsVisible||marketLifetime.IsCancellationRequested)return;
            failedRefreshes++;
            feedError=e is CloudException ? L("Check the Drive backup status.","Drive උපස්ථ තත්ත්වය බලන්න.") :
                FeedMessage(e)+"   •   "+L("Last prices retained.","පෙර මිල තබාගෙන ඇත.");
            if(manual&&!SessionLocked&&IsEnabled)Error(feedError);
        }finally{
            fetching=false;
            if(manual)Mouse.OverrideCursor=null;
            if(version==feedVersion && IsVisible){
                int seconds=source.Cse?CsePolling.NextSeconds(DateTimeOffset.UtcNow):source.Seconds;
                if(failedRefreshes>0)seconds=source.Preview?
                    Math.Max(seconds,Math.Min(300,Math.Max(5,seconds)*(1<<Math.Min(failedRefreshes,6)))):
                    Math.Max(seconds,(int)(AuthorizedFeed.NextRetry(DateTime.UnixEpoch,failedRefreshes)-DateTime.UnixEpoch).TotalSeconds);
                nextCheck=DateTime.UtcNow.AddSeconds(seconds);
                ShowPriceStatus();
            }
        }
    }

    bool ApplyPrices(MarketFeedSettings source,MarketBatch batch,Entity[] records)
    {
        // Store the batch atomically before rebuilding the view. LivePriceWindow prunes
        // persisted quotes and keeps newer or watchlist-only observations in memory.
        if(records.Length>0)vm.Save(records);
        bool changed=source.Preview && vm.LivePrices.Apply(book,batch,source.FilePath!="",source.Cse);
        if(changed)vm.Refresh();
        return changed || records.Length>0;
    }

    void RenderMarketChange()
    {
        // Avoid replacing the editor, keyboard focus or position while a user is reading.
        if(Keyboard.FocusedElement is TextBox or PasswordBox or ComboBox){
            marketRenderPending=true;
            return;
        }
        marketRenderPending=false;
        var old=(Content as DockPanel)?.Children.OfType<ScrollViewer>().LastOrDefault();
        double y=old?.VerticalOffset??0;
        Render();
        if(y>0 && Content is DockPanel frame)frame.Children.OfType<ScrollViewer>().LastOrDefault()?.ScrollToVerticalOffset(y);
    }

    void SaveSessionPrices()
    {
        var quotes=vm.ValuationBook.Prices.Skip(book.Prices.Count).ToList();
        if(quotes.Count==0){Info(L("No session prices to save.","සුරැකීමට මිල නැහැ."));return;}
        var f=new Form(this,L("Save session prices","සැසියේ මිල සුරකින්න"),840,525);
        f.Note(L("Review the source and time. Only these observations will enter the book and its backups.",
            "මූලාශ්‍රය හා වේලාව පරීක්ෂා කරන්න. මෙම මිල පමණක් කළඹට සහ උපස්ථයට එක් වේ."));
        f.Add(GridList(L("New prices","නව මිල"),quotes.Select(q=>new{q.Code,q.Date,q.Close,q.Source}),height:285,filter:false));
        var original=book;
        if(f.Run(()=>{
            if(original!=book||fetching||Pending)throw new InvalidOperationException("Refresh and review again.");
            vm.Save(quotes.Select(q=>q with{Source=q.Source.Replace("Unsaved session • ","Cached • ",StringComparison.Ordinal)}).ToArray());
            return true;
        }))Render();
    }
}
