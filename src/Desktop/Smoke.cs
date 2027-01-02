using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Automation;

namespace EquityFlow;
public partial class Shell
{
    // Isolated UI regression mode. It never opens the installed user's database.
    internal async void Smoke(string[] args)
    {
        try{
            string root=Path.GetFullPath(Path.Combine("artifacts","smoke"));Directory.CreateDirectory(root);
            string log=Path.Combine(root,"results.txt");
            File.WriteAllText(log,"EquityFlow Windows UI • test data only\n");
            Width=1366;Height=720;
            await VerifyFullScreen();
            File.AppendAllText(log,"F11 full screen, repeat toggle, Escape and maximized restore verified\n");
            vm.ChangeRange("All");
            foreach(var mode in new[]{"Light","Dark","සිංහල"})
            {
                if(mode=="Dark"){
                    string p=vm.P!,a=vm.A!;
                    var now=DateTime.Today;
                    vm.Save(new Security("TEST","Test fixture","Test sector"),
                        new Entry{Kind=Kind.Deposit,Date=now.AddDays(-45),PortfolioId=p,AccountId=a,Amount=5000},
                        new Entry{Kind=Kind.Buy,Code="TEST",Date=now.AddDays(-35),PortfolioId=p,AccountId=a,Quantity=100,Price=25,Fee=25},
                        new Entry{Kind=Kind.Sell,Code="TEST",Date=now.AddDays(-13),PortfolioId=p,AccountId=a,Quantity=40,Price=30,Fee=12},
                        new Schedule(a,now.AddDays(-50),.01m,.01m),
                        new Item("Watch","Test",Code:"TEST",Category:"Test"),
                        new Item("Goal","Goal",p,Target:5600,Category:"Equity"),
                        new Item("Journal","Test",p,Code:"TEST",Date:now));
                    vm.Save(Enumerable.Range(0,36).Select(i=>(Entity)new Price("TEST",now.AddDays(-35+i),25m+i%4,"TEST DATA")).ToArray());
                    vm.ChangeRange("3M");
                    if(snap.Realized!=178||snap.Cost!=1515)throw new InvalidOperationException("Unexpected sample ledger.");
                }
                if(mode=="සිංහල")vm.Set("Language",mode);
                Theme(mode);
                foreach(var id in Enumerable.Range(0,pages.Length)){
                    Go(id);
                    await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                    await Task.Delay(180);
                    UpdateLayout();
                    if(id is 0 or 1 or 2 or 8 or 16 or 17 or 19){
                        var bmp=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
                        bmp.Render(this);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
                        using var stream=File.Create(Path.Combine(root,$"{mode}-{id}.png"));png.Save(stream);
                    }
                    File.AppendAllText(log,$"{mode}  {id}   {pages[id]}\n");
                }
            }
            VerifySinhala(root);
            File.AppendAllText(log,"Sinhala display, status choices, date fields and PDF rendering verified\n");
            VerifyMapping(root);
            File.AppendAllText(log,"Offline file load, mapped price preview and Sinhala field names verified\n");
            vm.Set("Language","English");
            Theme("Light");
            for(int i=0;i<ReportNames.Length;i++){
                reportIndex=i;Go(16);UpdateLayout();
                File.AppendAllText(log,"Report   "+ReportNames[i]+"\n");
            }
            Go(8);
            UpdateLayout();
            var dropdown=Descendants(this).OfType<ComboBox>().First(x=>AutomationProperties.GetName(x)=="Calculator");
            for(int i=0;i<dropdown.Items.Count;i++){
                dropdown.SelectedIndex=i;UpdateLayout();
                File.AppendAllText(log,"Calculator   "+dropdown.SelectedItem+"\n");
            }
            var paper=new Portfolio("Simulation test",true);
            vm.Save(paper,new Entry{PortfolioId=paper.Id,AccountId=vm.A!,Kind=Kind.OpeningCash,Amount=8000,Date=DateTime.Today});
            vm.P=paper.Id;vm.Refresh();Go(0);UpdateLayout();
            if(snap.Equity!=8000 || snap.Holdings.Count!=0)throw new InvalidOperationException("Incorrect simulated balance.");
            vm.P=null;vm.Refresh();Go(0);UpdateLayout();
            if(snap.Equity!=5343m||snap.Cash!=3663m)throw new InvalidOperationException("Real consolidation includes test simulation.");
            vm.Set("Favorite.TEST","yes");favoritesOnly=true;
            vm.Load();Go(6);UpdateLayout();
            if(!Favorite("TEST"))throw new InvalidOperationException("Favorite did not persist.");
            if(ManagedRows().Count(x=>x._ is Entry)!=3)throw new InvalidOperationException("Manage records missed ledger entries.");
            await VerifyPriceUpdates(root);
            File.AppendAllText(log,"Automatic broker file refresh, exact valuation, stale responses, failure, recovery and disconnect verified\n");
            await VerifyUnlockOptions(root);
            File.AppendAllText(log,"Google passkey guide, Windows Hello opt-in, hidden prompt rejection and PIN fallback verified\n");
            await VerifyDriveUI(root);
            File.AppendAllText(log,"Manage records, cloud settings, in-memory save, close warning, automatic retry and back up & close verified\n");
            await VerifyHoldingsPanel(root);
            File.AppendAllText(log,"Five holdings, day change, dated P/L, trading day rollover and price history readback verified\n");
            File.AppendAllText(log,"Simulation and consolidation verified\nPASS\n");
            Application.Current.Shutdown(0);
        }catch(Exception e){File.WriteAllText("smoke-error.log",e.ToString());Application.Current.Shutdown(2);}
    }
    async Task VerifyPriceUpdates(string root)
    {
        string path=Path.Combine(root,"synthetic-quotes.csv");
        var settings=new MarketFeedSettings(FilePath:path,Seconds:5);
        var at=DateTime.Now.AddSeconds(-5);
        void Write(int offset,decimal price)=>File.WriteAllText(path,
            $"Code,Date,Close,Source\r\nTEST,{at.AddSeconds(offset):yyyy-MM-ddTHH:mm:ss.fff},{price},Synthetic only\r\n");
        async Task WaitUntil(Func<bool> ready)
        {
            for(int i=0;i<200 && !ready();i++)await Task.Delay(100);
            if(!ready())throw new InvalidOperationException("Price timer did not run: "+feedError);
        }
        int count=book.Prices.Count;
        try
        {
            Write(0,31.25m);
            settings.Save(vm.Store);
            ResetMarket();
            Go(6);
            var inspect=Dispatcher.InvokeAsync(()=>{
                var f=OwnedWindows.OfType<Form>().Single(w=>w.IsVisible);
                try{
                    f.UpdateLayout();
                    var bmp=new RenderTargetBitmap((int)f.ActualWidth,(int)f.ActualHeight,96,96,PixelFormats.Pbgra32);
                    bmp.Render(f);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
                    using var output=File.Create(Path.Combine(root,"PriceUpdates.png"));png.Save(output);
                }finally{f.Close();}
            },DispatcherPriority.ApplicationIdle);
            FeedSettings();await inspect;
            Go(0);
            StartMarketTimer();
            await WaitUntil(()=>!fetching && lastCheck!=null);
            if(snap.Equity!=3663m+60m*31.25m||vm.LivePrices.Count!=1)throw new InvalidOperationException("Wrong automatic market value.");
            CheckDashboard("+360.00","+538.00");
            Write(1,32.125m);
            await WaitUntil(()=>!fetching && snap.Equity==3663m+60m*32.125m);
            CheckDashboard("+412.50","+590.50");
            marketTimer.Stop();
            vm.AsOf=DateTime.Today.AddDays(-1);vm.Range="Custom";vm.Refresh();
            if(vm.Prices("TEST").Any(q=>q.Date.Date>vm.AsOf))throw new InvalidOperationException("Today's price leaked into a historical view.");
            vm.ChangeRange("3M");vm.Refresh();
            if(vm.Store.Load().Prices.Count!=count)throw new InvalidOperationException("A preview changed price history.");
            File.WriteAllText(path,"Code,Date,Close\r\nTEST,invalid,0");
            await FetchAsync(false);
            if(feedError=="" || snap.Equity!=3663m+60m*32.125m)throw new InvalidOperationException("Invalid prices replaced the last snapshot.");
            if(marketLabel==null||!marketLabel.Text.Contains("Last prices retained."))throw new InvalidOperationException("Missing dashboard feed warning.");
            Write(2,33.05m);
            await FetchAsync(false);
            if(feedError!=""||snap.Equity!=3663m+60m*33.05m)throw new InvalidOperationException("Price recovery failed.");
            Write(3,40m);
            var stale=FetchAsync(false);
            ResetMarket(new());
            await stale;
            if(vm.LivePrices.Count!=0||snap.Equity!=5343m)throw new InvalidOperationException("Disconnected source changed the book.");
        }
        finally
        {
            marketTimer.Stop();
            new MarketFeedSettings().Save(vm.Store);
            ResetMarket(new());
        }
    }

    void CheckDashboard(params string[] captions)
    {
        UpdateLayout();
        var labels=Descendants(this).OfType<TextBlock>().Select(x=>x.Text).ToHashSet();
        foreach(string caption in captions)
            if(!labels.Contains(caption))throw new InvalidOperationException("Dashboard missing: "+caption);
    }

    async Task VerifyHoldingsPanel(string root)
    {
        var modal=Dispatcher.InvokeAsync(()=>{
            var form=OwnedWindows.OfType<Form>().Single(w=>w.IsVisible);
            try{
                if(form.Fields["Data source"] is not ComboBox {SelectedIndex:3} ||
                    !Descendants(form).OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text.Contains("www.cse.lk")) ||
                    !Descendants(form).OfType<CheckBox>().Any(c=>c.IsVisible&&c.IsChecked==false&&c.Content as string=="Auto-save daily price history"))
                    throw new InvalidOperationException("Missing CSE opt-in.");
            }finally{form.Close();}
        },DispatcherPriority.ApplicationIdle);
        FeedSettings(true);
        await modal;
        if(PriceSource.Enabled)throw new InvalidOperationException("Cancelled CSE selection persisted.");
        var sample=new Portfolio("Sample portfolio");
        vm.Save(sample);
        vm.P=sample.Id;
        var now=DateTime.Today;
        var entry=new Entry{PortfolioId=sample.Id,AccountId=vm.A!,Kind=Kind.Deposit,Date=now.AddDays(-40),Amount=10000m};
        vm.Save(entry);
        string[] codes=["DEMO.N0000","DEMO.X0000","MOCK.N0000","SYN.N0000","TEST2.N0000"];
        decimal[] values=[29.75m,19m,24.50m,28.25m,21m];
        for(int i=0;i<codes.Length;i++)
            vm.Save(new Security(codes[i],"Sample company"),new Entry{PortfolioId=sample.Id,AccountId=vm.A!,Kind=Kind.Buy,
                Code=codes[i],Date=now.AddDays(-10),Quantity=50,Price=25,Fee=10});
        vm.Save(new Entry{PortfolioId=sample.Id,AccountId=vm.A!,Kind=Kind.Dividend,Code=codes[1],Date=now.AddDays(-3),
            State=State.Received,ToBank=true,Amount=40});
        var stamp=new DateTimeOffset(now.AddDays(-1).AddHours(14)).ToUnixTimeMilliseconds();
        ResetMarket(new(Seconds:60,Cse:true,AutoHistory:true));
        foreach(int count in new[]{4,5}){
            var payload=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new{
                reqTradeSummery=codes.Take(count).Select((code,i)=>new{symbol=code,price=values[i],previousClose=24m,lastTradedTime=stamp+i*1000})});
            var batch=CseTradeSummary.Parse(payload);
            var changes=CseHistory.Changes(book,batch);
            if(changes.Length!=(count==4?4:1)||!ApplyPrices(PriceSource,batch,changes)||CseHistory.Changes(book,batch).Length!=0)
                throw new InvalidOperationException("Daily price history did not deduplicate.");
            Theme("Dark");
            Go(0);
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            if(count==4)CheckDashboard("4/5 priced","No price","N/A");
            else CheckDashboard("5/5 priced","-175.00","-135.00","14:00:04","+227.50","-310.00",
                "Today's P/L","N/A","Last day P/L","+125.00","+5.75","+23.96%","+287.50","-250.00");
        }
        var bmp=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
        bmp.Render(this);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using var output=File.Create(Path.Combine(root,"Holdings.png"));png.Save(output);
        var openHistory=Dispatcher.InvokeAsync(()=>{
            var dialog=OwnedWindows.OfType<Form>().Single(w=>w.IsVisible);
            try{
                if(Descendants(dialog).OfType<DataGrid>().Single().Items.Count!=5)
                    throw new InvalidOperationException("Saved price history rows missing.");
            }finally{dialog.Close();}
        },DispatcherPriority.ApplicationIdle);
        HoldingHistory(snap.Holdings);
        await openHistory;
        var today=new MarketBatch("Synthetic","Test",codes.Select((code,i)=>
            new Quote(code,now,values[i]+.25m,PreviousClose:values[i])).ToList());
        ApplyPrices(PriceSource,today,CseHistory.Changes(book,today));
        vm.Load();Go(0);
        CheckDashboard("Today's P/L","+62.50","+12.50","+0.25","-112.50","-72.50");
        if(book.Prices.Count(q=>q.Source==CseHistory.Source)!=10||vm.LivePrices.Count!=0)
            throw new InvalidOperationException("Trading day rollover lost a saved price.");
    }

    async Task VerifyUnlockOptions(string root)
    {
        if(WindowsHello.Supported && await WindowsHello.VerifyAsync(new Window(),"Synthetic hidden window"))
            throw new InvalidOperationException("An invisible owner must never authorize access.");
        void Capture(Form dialog,string name)
        {
            dialog.UpdateLayout();
            var preview=new RenderTargetBitmap((int)dialog.ActualWidth,(int)dialog.ActualHeight,96,96,PixelFormats.Pbgra32);
            preview.Render(dialog);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(preview));
            using var output=File.Create(Path.Combine(root,name+".png"));png.Save(output);
        }
        var guide=DriveAccess.PasskeyGuide(this);
        guide.ContentRendered+=(_,_)=>{try{Capture(guide,"Passkeys");}finally{guide.Close();}};
        guide.Run();
        var check=Dispatcher.InvokeAsync(()=>{
            var form=OwnedWindows.OfType<Form>().Single(w=>w.IsVisible);
            try{
                var hello=form.ContentPanel.Children.OfType<CheckBox>().Single();
                if(hello.IsChecked!=false || hello.IsEnabled!=WindowsHello.Supported)
                    throw new InvalidOperationException("Incorrect Windows Hello opt-in.");
                Capture(form,"AppLock");
            }finally{form.Close();}
        },DispatcherPriority.ApplicationIdle);
        PrivacySettings();
        await check;
        // The smoke store lives exclusively in a new test folder.
        string sample=Guid.NewGuid().ToString("N");
        vm.Store.SetPin("",sample);
        try{
            var unlock=Dispatcher.InvokeAsync(()=>{
                var form=OwnedWindows.OfType<Form>().Single(w=>w.IsVisible);
                try{
                    form.Fields.Values.OfType<PasswordBox>().Single().Password=sample;
                    form.Footer.Children.OfType<Button>().Single(b=>b.IsDefault).Command.Execute(null);
                }finally{if(form.IsVisible)form.Close();}
            },DispatcherPriority.ApplicationIdle);
            bool accepted=AskForPin(this);
            await unlock;
            if(!accepted)throw new InvalidOperationException("PIN fallback failed.");
        }finally{vm.Store.SetPin(sample,"");}
    }

    sealed class SmokeRemote : ICloudRemote
    {
        public string AccountId=>"synthetic-ui-only";
        readonly Dictionary<string,(string Name,byte[] Data)> files=[];
        public bool Offline;
        public Task<IReadOnlyList<RemoteObject>> ListAsync(CancellationToken ct)
        {
            if(Offline)throw new IOException("Synthetic offline test");
            return Task.FromResult<IReadOnlyList<RemoteObject>>(files.Select(x=>new RemoteObject(x.Key,x.Value.Name,x.Value.Data.Length)).ToArray());
        }
        public Task<byte[]> ReadAsync(string id,CancellationToken ct)=>Task.FromResult(files[id].Data.ToArray());
        public Task<string> CreateAsync(string name,byte[] data,CancellationToken ct)
        {
            string id=Guid.NewGuid().ToString("N");files.Add(id,(name,data.ToArray()));return Task.FromResult(id);
        }
        public Task DeleteAsync(string id,CancellationToken ct){files.Remove(id);return Task.CompletedTask;}
    }
    async Task VerifyDriveUI(string root)
    {
        DriveAccess.Start(out _,f=>{
            var cover=new RenderTargetBitmap((int)f.ActualWidth,(int)f.ActualHeight,96,96,PixelFormats.Pbgra32);
            cover.Render(f);var image=new PngBitmapEncoder();image.Frames.Add(BitmapFrame.Create(cover));
            using var output=File.Create(Path.Combine(root,"Welcome.png"));image.Save(output);
        });
        var fake=new SmokeRemote();
        using var session=new CloudSession(fake,Guid.NewGuid().ToString());
        await session.OpenAsync(default);
        using var store=Store.NewDrive(session);
        var model=new Workspace(store);
        model.Load(true);model.Page=19;
        var window=new Shell(model){Width=1366,Height=720};
        window.AttachDrive(null);
        window.Show();
        await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
        model.Save(new Item("Journal","Test record"));
        fake.Offline=true;
        try{model.Save(new Item("Journal","Retry record"));throw new InvalidOperationException("False acknowledgement.");}
        catch(CloudException)when(store.HasPendingChanges){}
        if(model.Data.Items.Count!=2)throw new InvalidOperationException("The editor retained a stale book.");
        void AttemptClose(string action)
        {
            bool seen=false;
            Dispatcher.InvokeAsync(()=>{
                var warning=window.OwnedWindows.OfType<Form>().FirstOrDefault(w=>w.IsVisible);
                if(warning==null)return;
                var button=warning.Footer.Children.OfType<Button>().FirstOrDefault(b=>b.Content as string==action);
                if(button==null){warning.Close();return;}
                seen=true;
                button.Command.Execute(null);
            },DispatcherPriority.ApplicationIdle);
            window.Close();
            if(!seen)throw new InvalidOperationException("Missing exit choice: "+action);
        }
        AttemptClose("Keep open");
        if(!window.IsVisible||!store.HasPendingChanges)throw new InvalidOperationException("Unconfirmed edit lost.");
        fake.Offline=false;
        for(int i=0;i<120 && (store.HasPendingChanges||model.Data.Items.Count!=2);i++)await Task.Delay(150);
        if(store.HasPendingChanges||model.Data.Items.Count!=2)throw new InvalidOperationException("Automatic Drive retry failed.");
        window.Go(18);await Task.Delay(230);
        window.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);
        bmp.Render(window);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var stream=File.Create(Path.Combine(root,"Cloud.png")))png.Save(stream);
        model.Set("Language","සිංහල");window.Go(19);window.UpdateLayout();
        model.Set("Language","English");window.Go(19);
        fake.Offline=true;
        try{model.Save(new Item("Journal","Back up before closing"));throw new InvalidOperationException("False acknowledgement.");}
        catch(CloudException)when(store.HasPendingChanges){}
        fake.Offline=false;
        AttemptClose("Back up & close");
        if(window.IsVisible||store.HasPendingChanges||model.Data.Items.Count!=3)throw new InvalidOperationException("Exit backup failed.");
    }

    async Task VerifyFullScreen()
    {
        void Press(Key key)
        {
            var input=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this),0,key)
                {RoutedEvent=Keyboard.PreviewKeyDownEvent};
            RaiseEvent(input);
            if(!input.Handled)throw new InvalidOperationException("Full screen shortcut not handled.");
        }
        Task WaitForLayout()=>Dispatcher.InvokeAsync(UpdateLayout,DispatcherPriority.ApplicationIdle).Task;
        await WaitForLayout();
        var bounds=new Rect(Left,Top,ActualWidth,ActualHeight);
        Press(Key.F11);await WaitForLayout();
        var display=System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).Bounds;
        var scale=VisualTreeHelper.GetDpi(this);
        if(!fullScreen || WindowStyle!=WindowStyle.None || Math.Abs(ActualWidth*scale.DpiScaleX-display.Width)>2 ||
            Math.Abs(ActualHeight*scale.DpiScaleY-display.Height)>2)throw new InvalidOperationException($"Full screen bounds {ActualWidth} x {ActualHeight}, expected {display}.");
        Press(Key.F11);await WaitForLayout();
        if(fullScreen || WindowStyle==WindowStyle.None || Math.Abs(ActualWidth-bounds.Width)>2 || Math.Abs(ActualHeight-bounds.Height)>2)
            throw new InvalidOperationException("F11 did not restore the previous window.");
        WindowState=WindowState.Maximized;await WaitForLayout();
        Press(Key.F11);await WaitForLayout();
        Press(Key.Escape);await WaitForLayout();
        if(fullScreen || WindowState!=WindowState.Maximized)throw new InvalidOperationException("Escape did not restore maximize.");
        WindowState=WindowState.Normal;await WaitForLayout();
    }
    void VerifyMapping(string root)
    {
        var selector=Pick(Importer.MappingFields,"Close",localize:false);
        SinhalaCell.Bind(selector,"Mapping");
        if((string)selector.SelectedItem!="Close" || (string)SinhalaCell.Display("Close","Mapping")!="අවසාන මිල")
            throw new InvalidOperationException("Incorrect closing price field.");
        var path=Path.Combine(root,"test-prices.tsv");
        File.WriteAllText(path,"දිනය\tසංකේතය\tඅවසාන මිල\n2025-01-01\tDEMO\t100.5");
        var sheet=ReadDocument(this,"Test prices",()=>Importer.MappingSheets(path))?.Single()
            ?? throw new InvalidOperationException("Test price sheet missing.");
        var fields=new Dictionary<int,string>{{1,"Date"},{2,"Code"},{3,(string)selector.SelectedItem}};
        var data=new Book();
        var preview=ReadDocument(this,"Test prices",()=>Importer.PreviewMapping(sheet,1,fields,path,data,"p","a"));
        if(preview?.Changes().OfType<Price>().Single().Close!=100.5m || data.Prices.Count!=0)
            throw new InvalidOperationException("Mapped price review failed.");
    }
    static void VerifySinhala(string root)
    {
        if(!UI.Sinhala)throw new InvalidOperationException("Required Sinhala display mode is missing.");
        var selector=Pick(["Pending","Filled"],"Pending");
        if(selector.ItemTemplate==null || (string)selector.SelectedItem!="Pending" ||
           (string)SinhalaCell.Display("Pending","Status")=="Pending" ||
           (string)SinhalaCell.Display("Pending","Company")!="Pending")
            throw new InvalidOperationException("Display localization changed data or was bypassed.");
        var form=new Form(null,"New Buy");
        form.Choice("Status",["Filled","Pending"],"Filled");
        form.Text("Date",new DateTime(2025,4,1));
        if(form.S("Status")!="Filled"||form.Date("Date")!=new DateTime(2025,4,1)||
            UI.Heading("Open")!="ආරම්භක මිල"||UI.Heading("Close")!="අවසාන මිල")
            throw new InvalidOperationException("Incorrect localization of canonical inputs.");
        form.Close();
        var pdf=Path.Combine(root,"Sinhala.pdf");
        SinhalaReport.WritePdf(pdf,"ආයෝජන කළඹ","පරීක්ෂණ දත්ත • LKR",["සමාගම","ප්‍රමාණය","පිරිවැය"],
           Enumerable.Range(1,32).Select(n=>new object?[]{"පරීක්ෂණ සමාගම "+n,n,n*10.50m}).ToArray());
        using var document=UglyToad.PdfPig.PdfDocument.Open(pdf);
        if(document.NumberOfPages<2||document.GetPages().Any(p=>!p.GetImages().Any()))
            throw new InvalidOperationException("Sinhala PDF page image missing.");
    }
    static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for(int n=0;n<VisualTreeHelper.GetChildrenCount(parent);n++)
        {
            var child=VisualTreeHelper.GetChild(parent,n);
            yield return child;
            foreach(var nested in Descendants(child))yield return nested;
        }
    }
}
