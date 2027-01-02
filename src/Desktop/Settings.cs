namespace EquityFlow;
public partial class Shell
{
    FrameworkElement SettingsPage()
    {
        var look=Col(H(L("Appearance & display","පෙනුම සහ භාෂාව")));
        void Setting(string title,ComboBox choice)=>look.Children.Add(Pair(Txt(title),choice).Gap(bottom:11));
        Setting("Language",Pick(["English","සිංහල"],vm.Get("Language","English"),175,s=>{vm.Set("Language",s);Render();}));
        Setting("Theme",Pick(["System","Light","Dark"],vm.Get("Theme","System"),175,s=>{vm.Set("Theme",s);Theme(s);Render();}));
        Setting("Date format",Pick(["yyyy-MM-dd","dd/MM/yyyy","dd MMM yyyy"],vm.Get("Format","yyyy-MM-dd"),175,s=>{vm.Set("Format",s);Render();}));
        Setting("Decimal places",Pick(["2","4"],vm.Get("Decimals","2"),175,s=>{vm.Set("Decimals",s);Render();}));
        Setting("Base currency",Pick(["LKR","USD","EUR","GBP","INR"],vm.Currency,175,s=>{
            if(Yes("Currency is a display label for a single-currency book. No conversion is performed. Relabel every portfolio?")){
                vm.Set("Currency",s);
                if(PriceSource.Cse)ResetMarket(PriceSource);
                vm.Refresh();
            }
            Render();
        }));
        Setting("Notifications",Pick(["In app","Desktop"],vm.Get("Notifications","In app"),175,s=>vm.Set("Notifications",s)));
        var behavior=Col(H("Accounting & startup"));
        behavior.Children.Add(Txt(Label("Cost basis")+"    •    "+Label(vm.Method.ToString()),14,"Soft").Gap(bottom:10));
        behavior.Children.Add(Bar(Btn("Preview method change",ChangeMethod),Btn("Fee schedules",()=>Go(3))).Gap(bottom:8));
        behavior.Children.Add(Txt("Start on",12,"Soft").Gap(bottom:4));
        behavior.Children.Add(Pick(pages,vm.Get("Startup","0") is string v&&int.TryParse(v,out int i)&&i>=0&&i<pages.Length?pages[i]:pages[0],double.NaN,s=>vm.Set("Startup",Array.IndexOf(pages,s).ToString())).Gap(bottom:12));
        behavior.Children.Add(Bar(Btn("Use current portfolio and broker at startup",()=>{
            if(vm.Paper)throw new InvalidOperationException("Choose a real portfolio first.");
            vm.Set("Portfolio",vm.P??"");vm.Set("Account",vm.A??"");Info(vm.Port(vm.P)+"   •   "+vm.Broker(vm.A));
        }),Btn("Dashboard widgets",Widgets)));
        return Col(DriveCard().Gap(bottom:15),Split(Card(look),Card(behavior)).Gap(bottom:15),
            Card(Col(H(L("Your records","ඔබේ වාර්තා")),
                Bar(Btn(L("Manage records","වාර්තා කළමනාකරණය"),ManageRecords,true,"Ctrl+M"),
                    Btn(L("Clear all portfolio data…","සියලු ආයෝජන දත්ත ඉවත් කරන්න…"),vm.Store.IsCloud?ClearCloud:ClearAllData)))).Gap(bottom:15),
            Card(Col(H("Privacy & services"),Bar(Btn("App lock",PrivacySettings),Btn("Lock now",LockNow),Btn("Backup & database",()=>Go(18)),Btn("Price feed",FeedSettings),Btn("AI provider",AssistantSettings),
            Btn("OCR engine",()=>{
                string? file=OpenFile("Tesseract|tesseract.exe");
                if(file!=null&&Yes(L("Allow EquityFlow to run this local OCR engine on selected documents?","තෝරාගත් ලේඛන සඳහා මෙම පරිගණකයේ OCR යෙදුම ක්‍රියාත්මක කිරීමට අවසර දෙන්නද?")+"\n"+file))vm.Store.SetSecret("OCR",file);
            }),Btn("Disable OCR",()=>{vm.Store.SetSecret("OCR","");Info("Local OCR disabled.");})),
            Txt(Label("Data")+"   •   "+vm.Store.DatabasePath,12,"Soft").Gap(top:10))).Gap(bottom:15),
            UpdateCard().Gap(bottom:15),
            Card(Col(H("About EquityFlow"),Txt($"{L("Version","අනුවාදය")} {typeof(Shell).Assembly.GetName().Version?.ToString(3)}   •   Windows x64   •   {L("Personal equity ledger","පුද්ගලික කොටස් ආයෝජන ලෙජරය")}",14,"Soft"),
            Txt("Ctrl D   Dashboard      Ctrl K   Search      Ctrl N   New trade      Ctrl I   Import      Ctrl L   Lock      Ctrl M   Records      F11   Full screen",13,"Soft").Gap(0,10,0,10),
            Txt("Microsoft .NET, CommunityToolkit.Mvvm, OxyPlot, Open XML SDK and PDFsharp (MIT). PdfPig (Apache 2.0). Microsoft.Data.Sqlite with SQLite3 Multiple Ciphers. See the bundled notices for third-party licenses.",12,"Soft"))));
    }
    void ChangeMethod()
    {
        var next=vm.Method==Method.FIFO?Method.WeightedAverage:Method.FIFO;
        Engine.Validate(book,next);
        var f=new Form(this,L("Change cost basis to ","පිරිවැය ක්‍රමය වෙනස් කිරීම    •    ")+Label(next.ToString()),750,610);
        f.Note("The method applies across all portfolios and brokers. Historical balances will be recalculated. Actual fees, prices and cash records are preserved.");
        var rows=book.Portfolios.Select(p=>{
            Snapshot Get(Method m)=>Engine.Calculate(book,DateTime.Today,p.Id,null,m,p.Virtual);
            var a=Get(vm.Method);var b=Get(next);
            return new{p.Name,Simulation=p.Virtual,Before=a.Cost,After=b.Cost,RealizedBefore=a.Realized,RealizedAfter=b.Realized};});
        f.Add(GridList("All accounts today",rows,filter:false));
        if(f.Run(()=>{if(!Yes(L($"Apply {next} to all real and simulated portfolios?",$"සියලු සැබෑ හා අතථ්‍ය කළඹ සඳහා {Label(next.ToString())} ක්‍රමය යොදන්නද?")))return false;vm.Set("Method",next.ToString());vm.Refresh();return true;},"Recalculate"))Render();
    }
    void Widgets()
    {
        var f=new Form(this,"Dashboard widgets",411,520);
        string[] widgets=["Holdings","History","Returns","Allocation","Activity","Planning"];
        foreach(var w in widgets)f.Choice(w,["On","Off"],ShowWidget(w)?"On":"Off");
        f.Run(()=>{foreach(var w in widgets)vm.Set("Widget."+w,f.S(w).ToLowerInvariant());return true;});
    }
}
