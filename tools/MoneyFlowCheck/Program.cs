using EquityFlow;
using MoneyFlow.Infrastructure;
using MF=MoneyFlow.Domain;
using System.Globalization;

static void Require(bool ok,string reason){if(!ok)throw new InvalidOperationException(reason);}
var folder=Directory.CreateTempSubdirectory("EquityFlow-interop-");
try
{
    DateTime start=new(2025,1,1);
    using var store=new Store(Path.Combine(folder.FullName,"equity.db"));
    var p=new Portfolio("Synthetic");var a=new Account("Broker");
    var deposit=new Entry{PortfolioId=p.Id,AccountId=a.Id,Kind=Kind.Deposit,Date=start.AddDays(1),Amount=2500.50m};
    store.Save(p,a,deposit,deposit with{Id=Guid.NewGuid().ToString("N"),Date=start.AddDays(2),Kind=Kind.Withdrawal,Amount=200},
        deposit with{Id=Guid.NewGuid().ToString("N"),Date=start.AddDays(3),Code="DEMO",Kind=Kind.Dividend,State=State.Received,Amount=15,Tax=2,ToBank=true});
    var mf=new Ledger(Path.Combine(folder.FullName,"money.db"));
    var profile=mf.CreateProfile("Fixture",false);
    string name="Broker mirror";
    var bank=mf.CreateAccount(new MF.Account("Bank",MF.AccountKind.Current,profile,Created:start),1000000);
    var broker=mf.CreateAccount(new MF.Account(name,MF.AccountKind.Other,profile,Created:start));
    var path=Path.Combine(folder.FullName,"statement.csv");
    var export=MoneyFlowBridge.Outbound(store.Load(),p.Id,a.Id,start,start.AddDays(5),Method.WeightedAverage,name);
    MoneyFlowBridge.WriteCsv(path,export);
    var previewer=new StatementImporter(mf);
    var map=new ImportMap(0,1,2,Reference:3,DatePattern:"yyyy-MM-dd");
    var acct=mf.Accounts().Single(x=>x.Id==bank);
    var draft=previewer.Preview(Tabular.Read(path),acct,map);
    Require(draft.Count==3&&draft.Count(x=>x.Draft?.Kind==MF.Kind.Transfer)==2,"Expected two recognized internal transfers.");
    Require(draft.Single(x=>x.Draft?.Kind==MF.Kind.Income).SignedAmount==1300,"Net dividend mismatch.");
    mf.PostBatch(draft.Select(x=>x.Draft!.Kind==MF.Kind.Income?x.Draft with{Category="Dividends"}:x.Draft).ToArray());
    Require(mf.Accounts().Single(x=>x.Id==broker).Balance==230050,"Broker cash mismatch.");
    Require(mf.Accounts().Single(x=>x.Id==bank).Balance==771250,"Bank cash mismatch.");
    Require(previewer.Preview(Tabular.Read(path),acct,map).All(x=>x.Draft==null),"MoneyFlow replay not blocked.");

    var transfer=mf.Post(new MF.Posting(MF.Kind.Transfer,bank,55550,start.AddDays(4),broker));
    string Money(long value)=>"LKR "+(value/100m).ToString("N2",CultureInfo.InvariantCulture);
    var rows=mf.History().Where(x=>x.Data.Kind==MF.Kind.Transfer).SelectMany(j=>j.Entries.Where(x=>x.AccountId.HasValue)
        .Select(x=>new[]{j.Data.Date.ToString("dd MMM yyyy HH:mm",CultureInfo.InvariantCulture),x.AccountId==bank?"Bank":name,
             $"#{j.Id} Transfer",Money(x.Amount),Money(mf.Accounts().Single(a=>a.Id==x.AccountId).Balance)})).ToArray();
    foreach(bool excel in new[]{false,true})
    {
        var file=Path.Combine(folder.FullName,excel?"input.xlsx":"input.csv");
        Tabular.Export(file,["When","Account","Journal","Change","Balance"],rows,excel);
        var input=Importer.ReadMoneyFlow(file);
        ImportPlan Read()=>MoneyFlowBridge.Prepare(input,store.Load(),p.Id,a.Id,"ledger","Bank",name,"dd MMM yyyy","LKR",file);
        var plan=Read();
        Require(plan.Changes().Length==0,"Must explicitly include a row.");
        var candidate=plan.Rows.Single(x=>x.CanImport);
        Require(candidate.Amount==555.50m&&candidate.Reference=="MF/ledger/"+transfer,"Expected one new deposit.");
        if(excel)
        {
            candidate.Include=true;
            store.Save(plan.Changes());
            Require(!Read().Rows.Any(x=>x.CanImport),"Reimport must skip both origins.");
            var back=MoneyFlowBridge.Outbound(store.Load(),p.Id,a.Id,start,start.AddDays(5),Method.WeightedAverage,name);
            Require(back.Inbound==1&&back.Rows.Count==3,"Imported movement must not cycle back.");
            Require(Engine.Calculate(store.Load(),start.AddDays(5)).Cash==2856m,"EquityFlow cash mismatch.");
        }
    }
    Console.WriteLine("PASS • MoneyFlow parser, posting, duplicate detection, paired CSV and Excel exports, local journal replay and cycle prevention.");
}
finally{folder.Delete(true);}
