namespace EquityFlow;

public partial class Shell
{
    void MoneyFlowFiles()
    {
        if(vm.Paper||vm.P==null||vm.A==null)throw new ArgumentException(L("Select a single real portfolio and broker account first.","පළමුව එක් සැබෑ කළඹක් සහ තැරැව් ගිණුමක් තෝරන්න."));
        string p=vm.P,a=vm.A;
        var f=new Form(this,L("MoneyFlow file exchange","MoneyFlow ගොනු හුවමාරුව"),640,526);
        f.Note($"{vm.Port(p)}   /   {vm.Broker(a)}   /   {vm.Currency}");
        f.Add(H(L("Import bank transfers","බැංකු මාරු ආනයනය")));
        f.Note(L("In MoneyFlow export Internal transfers as CSV or Excel. Include the bank and broker accounts in the same report. You will review each transfer before posting.",
            "MoneyFlow හි අභ්‍යන්තර මාරු වාර්තාව CSV හෝ Excel ලෙස සුරකින්න. බැංකු සහ තැරැව් ගිණුම් දෙකම ඇතුළත් කරන්න. සුරැකීමට පෙර සෑම මාරුවක්ම පරීක්ෂා කරන්න."));
        f.Add(Btn(L("Choose MoneyFlow report…","MoneyFlow වාර්තාව තෝරන්න…"),()=>{
            string? path=OpenFile("MoneyFlow|*.xlsx;*.csv");
            if(path==null)return;
            f.Close();ReceiveMoneyFlow(path,p,a);
        },true).Gap(bottom:22));
        f.Add(H(L("Export a bank statement","බැංකු ප්‍රකාශයක් සාදන්න")));
        f.Note(L("Prepare deposits, withdrawals and dividends paid to your bank. Only include transactions belonging to the same bank account. No application database is shared.",
            "තැන්පතු, ආපසු ගැනීම් සහ බැංකුවට ලැබුණු ලාභාංශ සඳහා ගොනුවක් සාදන්න. එකම බැංකු ගිණුමේ ගනුදෙනු පමණක් තෝරන්න. දත්ත ගබඩා හුවමාරු නොවේ."));
        f.Add(Btn(L("Review bank movements…","ගනුදෙනු සමාලෝචනය…"),()=>{f.Close();SendMoneyFlow(p,a);}));
        f.Run();
    }

    void ReceiveMoneyFlow(string path,string p,string a)
    {
        MoneyFlowStatement sheet;
        try{Mouse.OverrideCursor=Cursors.Wait;sheet=Importer.ReadMoneyFlow(path);}
        finally{Mouse.OverrideCursor=null;}
        if(sheet.Accounts.Length<2)throw new ArgumentException(L("Include both accounts in the report.","ගිණුම් දෙකම වාර්තාවට ඇතුළත් කරන්න."));
        var f=new Form(this,L("1    Link MoneyFlow accounts","1    MoneyFlow ගිණුම් සම්බන්ධ කරන්න"),590,598);
        string account=$"{vm.Port(p)}  /  {vm.Broker(a)}  /  {vm.Currency}";
        f.Note(account);
        f.Note(L("Keep the same source label every time you export from this MoneyFlow database. Use different labels for independent databases.",
            "මෙම MoneyFlow දත්ත ගබඩාව සඳහා සෑම විටම එකම නම භාවිත කරන්න. වෙනත් දත්ත ගබඩාවලට වෙනත් නම් යොදන්න."));
        string source=L("Source label","මූලාශ්‍ර නම"),bank=L("Bank in MoneyFlow","MoneyFlow බැංකු ගිණුම"),
            mirror=L("Broker in MoneyFlow","MoneyFlow තැරැව් ගිණුම"),date=L("MoneyFlow date format","MoneyFlow දින ආකෘතිය");
        f.Text(source,vm.Get("Bridge.Source."+a,"MoneyFlow"));
        f.Field(bank,Pick(sheet.Accounts,vm.Get("Bridge.Bank."+a),localize:false));
        f.Field(mirror,Pick(sheet.Accounts,vm.Get("Bridge.Mirror."+a),localize:false));
        f.Choice(date,MoneyFlowBridge.DateFormats,vm.Get("Bridge.Format."+a));
        f.Note(L("Only balanced, two-sided transfers are eligible. Same-day matches and reversals are held. Check the date format before continuing.",
            "ගිණුම් දෙකෙහි හර සහ බැර අගයන් ගැළපිය යුතුය. සමාන සහ ආපසු හැරවූ ගනුදෙනු රඳවා ගනියි. දින ආකෘතිය පරීක්ෂා කරන්න."));
        ImportPlan? plan=null;
        if(f.Run(()=>{
            plan=MoneyFlowBridge.Prepare(sheet,book,p,a,f.Required(source),f.Required(bank),f.Required(mirror),f.Required(date),vm.Currency,path);
            return true;
        },L("Review transfers","මාරු සමාලෝචනය")))
        {
            vm.Set("Bridge.Source."+a,f.S(source));vm.Set("Bridge.Bank."+a,f.S(bank));
            vm.Set("Bridge.Mirror."+a,f.S(mirror));vm.Set("Bridge.Format."+a,f.S(date));
            ReviewPlan(plan!,book,p,a,account,Path.GetFileName(path));
        }
    }

    void SendMoneyFlow(string p,string a)
    {
        var setup=new Form(this,L("Bank-side export","බැංකු ගනුදෙනු අපනයනය"),554,502);
        setup.Note(L("Name the matching broker cash account in MoneyFlow. Deposits are bank debits. Withdrawals and bank dividends are credits. Use the same currency in both apps.",
            "MoneyFlow තැරැව් මුදල් ගිණුමේ නම දෙන්න. තැන්පතු බැංකුවට හර වේ. ආපසු ගැනීම් හා බැංකු ලාභාංශ බැර වේ. යෙදුම් දෙකෙහිම එකම මුදල් ඒකකය භාවිත කරන්න."));
        string mirror=L("Broker in MoneyFlow","MoneyFlow තැරැව් ගිණුම"),start=L("Start date","ආරම්භක දිනය"),end=L("End date","අවසාන දිනය");
        setup.Text(mirror,vm.Get("Bridge.Mirror."+a));setup.Text(start,vm.From.ToString("yyyy-MM-dd"));setup.Text(end,vm.AsOf.ToString("yyyy-MM-dd"));
        BankExport? batch=null;
        if(!setup.Run(()=>{
            batch=MoneyFlowBridge.Outbound(book,p,a,setup.Date(start),setup.Date(end),vm.Method,setup.Required(mirror));return true;
        },L("Preview CSV","CSV පෙරදසුන")))return;
        var f=new Form(this,L("Select movements for one bank account","එක් බැංකු ගිණුමක ගනුදෙනු තෝරන්න"),970,630);
        f.Note($"{vm.Port(p)}   /   {vm.Broker(a)}    •    {vm.Currency}    •    "+L($"Skipped {batch!.Inbound} imported and {batch.BeyondPrecision} sub-cent or out-of-range movements.",
            $"ආනයනය කළ ගනුදෙනු {batch!.Inbound}ක් සහ නිවැරදිව දැක්විය නොහැකි අගයන් {batch.BeyondPrecision}ක් මඟ හැරිණි."));
        f.Note(L("Use Ctrl or Shift to select rows. In MoneyFlow import this CSV into the bank account. Map Reference and verify the other account for each transfer before confirming. Do not post transfers as income or expenses.",
            "පේළි තේරීමට Ctrl හෝ Shift භාවිත කරන්න. CSV ගොනුව MoneyFlow බැංකු ගිණුමට ආනයනය කරන්න. යොමුව සහ අනෙක් ගිණුම තහවුරු කරන්න. මාරු ආදායම් හෝ වියදම් ලෙස සටහන් නොකරන්න."));
        var table=Table(batch.Rows,330);
        table.SelectionMode=DataGridSelectionMode.Extended;
        var totals=Txt("",13,"Accent",true);
        void RefreshSelected(){
            var lines=table.SelectedItems.Cast<BankLine>().ToArray();
            totals.Text=L("Selected","තෝරාගත්")+"   "+lines.Length+" / "+batch.Rows.Count+"    •    "+vm.Currency+"   "+M(lines.Sum(x=>x.Amount));
        }
        table.SelectionChanged+=(_,_)=>RefreshSelected();
        RefreshSelected();f.Add(table);f.Add(totals.Gap(top:8));
        f.Footer.Children.Add(Btn(L("Select all","සියල්ල තෝරන්න"),table.SelectAll));
        if(batch.Rows.Count==0){f.Note(L("No eligible posted bank movements.","සුදුසු බැංකු ගනුදෙනු නැත."));f.Run();return;}
        f.Run(()=>{
            var selected=table.SelectedItems.Cast<BankLine>().OrderBy(x=>x.Date).ToList();
            if(selected.Count==0)throw new ArgumentException(L("Choose bank movements first.","ගනුදෙනු තෝරන්න."));
            var file=OutFile("EquityFlow-bank-"+DateTime.Today.ToString("yyyyMMdd")+".csv","CSV|*.csv");
            if(file==null)return false;
            MoneyFlowBridge.WriteCsv(file,batch with{Rows=selected});
            Info(L("Saved the statement locally. Review and import it in MoneyFlow.","ගොනුව සුරැකිණි. එය පරීක්ෂා කර MoneyFlow වෙත ආනයනය කරන්න."));return true;
        },L("Save CSV…","CSV සුරකින්න…"));
    }
}
