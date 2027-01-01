using System.Globalization;

namespace EquityFlow;

public class MoneyFlowTests
{
    static readonly DateTime Day=new(2025,7,3,14,30,0);
    static Book Book()=>new(){
        Accounts=[new("Broker"){Id="a"},new("Other"){Id="b"}],
        Portfolios=[new("Equity"){Id="p"},new("Simulation",true){Id="v"}]};
    static Entry Cash(decimal amount)=>new(){AccountId="a",PortfolioId="p",Amount=amount,Date=Day,Kind=Kind.Deposit};
    static MoneyFlowStatement Statement(string debit="LKR -1,009.75",string credit="LKR 1,009.75",string kind="Transfer")=>
        new(["Bank","Broker"],[new(2,"03/07/2025 14:30","Bank","#57 "+kind,debit),new(3,"03/07/2025 14:30","Broker","#57 "+kind,credit)],false);
    static ImportPlan Read(Book b,MoneyFlowStatement s,string acct="a",string p="p")=>
        MoneyFlowBridge.Prepare(s,b,p,acct,"demo","Bank","Broker","dd/MM/yyyy","LKR","sample.csv");

    [Fact]
    public void ReviewedTransfersAreIdempotentAcrossDestinationsAndNotSentBack()
    {
        var b=Book();var plan=Read(b,Statement());
        Assert.Empty(plan.Changes());
        var row=Assert.Single(plan.Rows);Assert.True(row.CanImport);
        row.Include=true;
        var e=Assert.Single(plan.Changes().OfType<Entry>());
        Assert.Equal(Kind.Deposit,e.Kind);Assert.Equal(1009.75m,e.Amount);
        Assert.Equal(Day,e.Date);Assert.Equal("MF/demo/57",e.Reference);
        b.Entries.Add(e);
        Assert.False(Assert.Single(Read(b,Statement()).Rows).CanImport);
        Assert.False(Assert.Single(Read(b,Statement(),"b").Rows).CanImport);
        var csv=MoneyFlowBridge.Outbound(b,"p","a",Day,Day,Method.WeightedAverage,"Broker");
        Assert.Empty(csv.Rows);Assert.Equal(1,csv.Inbound);
    }

    [Theory]
    [InlineData("USD -100.00","USD 100.00","Transfer")]
    [InlineData("LKR -100.00","LKR 99.00","Transfer")]
    [InlineData("LKR -100.00","LKR 100.00","Reversal")]
    [InlineData("LKR -100.00","LKR 100.00","Expense")]
    [InlineData("LKR -100.00","••••","Transfer")]
    [InlineData("LKR -100.005","LKR 100.005","Transfer")]
    public void ExcludesUnverifiedTransfers(string from,string to,string kind)
        =>Assert.False(Assert.Single(Read(Book(),Statement(from,to,kind)).Rows).CanImport);

    [Fact]
    public void DirectionFollowsBrokerLegAndSinhalaRupeeLabels()
    {
        var row=Assert.Single(Read(Book(),Statement("රු. 100.00","රු. -100.00","මුදල් මාරුව")).Rows);
        Assert.True(row.CanImport);
        Assert.Equal(Kind.Withdrawal,Assert.IsType<Entry>(row.Record).Kind);
        Assert.Equal(100m,row.Amount);
    }

    [Fact]
    public void MatchingLedgerAndReversalsPreventAccidentalInflows()
    {
        var b=Book();b.Entries.Add(Cash(1009.75m));
        Assert.False(Assert.Single(Read(b,Statement()).Rows).CanImport);
        var s=Statement();
        var reversed=s with{Legs=[.. s.Legs,new(4,"03/07/2025 15:00","Broker","#58 Reversal","LKR -1,009.75")]};
        Assert.DoesNotContain(Read(Book(),reversed).Rows,r=>r.CanImport);
        Assert.Throws<InvalidOperationException>(()=>Read(Book(),s,p:"v"));
    }

    [Fact]
    public void OnlyBankAmountsAreExportedAndSubCentAmountsAreHeld()
    {
        var b=Book();
        b.Entries.AddRange([Cash(50),Cash(30) with{Kind=Kind.Withdrawal},Cash(1.001m),Cash(900) with{PortfolioId="v"},
            Cash(50) with{Kind=Kind.Dividend,State=State.Received,Tax=2,Code="ABC",ToBank=true},
            Cash(60) with{Kind=Kind.Dividend,State=State.Received,Tax=2,Code="ABC"},
            Cash(100) with{Settlement=Day.AddDays(1)}]);
        var result=MoneyFlowBridge.Outbound(b,"p","a",Day,Day,Method.WeightedAverage,"Broker");
        Assert.Equal([-50m,30m,48m],result.Rows.Select(x=>x.Amount).ToArray());
        Assert.Equal(1,result.BeyondPrecision);
        Assert.All(result.Rows,x=>Assert.StartsWith("EF-",x.Reference));
        Assert.Throws<InvalidOperationException>(()=>MoneyFlowBridge.Outbound(b,"v","a",Day,Day,Method.WeightedAverage,"Broker"));
    }
}
