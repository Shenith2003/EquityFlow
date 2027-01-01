namespace EquityFlow;

public sealed class MappingTests
{
    [Theory]
    [InlineData("\t")]
    [InlineData(";")]
    public void QuotedNamesAndThousandsSeparatorsDoNotOverrideHeadings(string separator)
    {
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".csv");
        try{
            string Line(params string[] values)=>string.Join(separator,values);
            var rows=Enumerable.Range(1,50).Select(i=>Line("2025-06-01","TEST"+i,
                "1,234.55","1,002,003,004","123,456,789,012","\"Bank, Local, \"\"CSE\"\", Desk\""));
            File.WriteAllLines(file,rows.Prepend(Line("Date","Code","Close","Volume","MarketCap","Source")));
            var plan=Importer.Preview(file,new Book(),"p","a");
            var prices=plan.Changes().OfType<Price>().ToArray();
            Assert.Equal(50,prices.Length);
            Assert.Equal(1234.55m,prices[0].Close);
            Assert.Equal(1002003004m,prices[0].Volume);
            Assert.Contains("Local, \"CSE\", Desk",prices[0].Source);
        }finally{File.Delete(file);}
    }

    [Fact]
    public void AmbiguousMappingsNeverTurnFinancialEventsIntoPrices()
    {
        var file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".tsv");
        try{
            File.WriteAllText(file,"Date\tCode\tPrice\tDividend\n2025-01-02\tDEMO\t21\t3");
            var book=new Book();
            var automatic=Importer.Preview(file,book,"p","b");
            Assert.Empty(automatic.Changes());
            Assert.Contains(automatic.Warnings,s=>s.Contains("Map columns"));
            var sheet=Assert.Single(Importer.MappingSheets(file));
            var map=sheet.Columns(1).ToDictionary(c=>c.Index,c=>c.Suggested);
            ImportPlan Read()=>Importer.PreviewMapping(sheet,1,map,file,book,"p","b");
            foreach(string field in new[]{"Dividend","Deposit","Withdrawal","Quantity","Close","Filled","Fee"}){
                map[4]=field;
                Assert.Throws<ArgumentException>(()=>Read());
            }
            map[3]="Dividend";map[4]="Deposit";
            Assert.Throws<ArgumentException>(()=>Read());
            map[3]="Ignore";map[4]="Dividend";
            Assert.Equal(3,Assert.Single(Read().Changes().OfType<Entry>()).Amount);
            map[3]="Close";map[4]="Ignore";
            Assert.Equal(21,Assert.Single(Read().Changes().OfType<Price>()).Close);
        }finally{File.Delete(file);}
    }

    [Fact]
    public void HeadersRoundTripAndQuotesUseTheReviewedSnapshot()
    {
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".csv");
        try{
            File.WriteAllText(file,"Daily price list\nවෙළෙඳ දිනය,Instrument,Value,Trading volume,Agency\n2025-03-12,DEMO,22.456,3000,Test\n2025-03-13,DEMO,-5,20,Test");
            var sheet=Assert.Single(Importer.MappingSheets(file));
            var columns=sheet.Columns(2);
            Assert.Equal("DEMO",columns[1].Example);
            var map=new Dictionary<int,string>{{1,"Date"},{2,"Code"},{3,"Close"},{4,"Volume"},{5,"Source"}};
            File.WriteAllText(file,"Changed after review");
            var plan=Importer.PreviewMapping(sheet,2,map,file,new Book(),"p","b");
            Assert.Equal(2,plan.Rows.Count);
            Assert.False(plan.Rows[1].CanImport);
            var price=Assert.Single(plan.Changes().OfType<Price>());
            Assert.Equal("DEMO",price.Code);Assert.Equal(22.456m,price.Close);
            Assert.Equal(3000,price.Volume);Assert.Contains("Test",price.Source);
            map[4]="Close";
            Assert.Throws<ArgumentException>(()=>Importer.PreviewMapping(sheet,2,map,file,new Book(),"p","b"));
        }finally{File.Delete(file);}
    }

    [Fact]
    public void TradeMappingsUseTheStandardFeeAndDuplicateChecks()
    {
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".csv");
        try{
            File.WriteAllText(file,"When,Instrument,Direction,Units,Paid,Charge,Ref\n2025-05-01,DEMO,B,4,25.50,1.15,AB12\n2025-05-02,DEMO,B,4,25.5,,AB13");
            var sheet=Assert.Single(Importer.MappingSheets(file));
            var map=new Dictionary<int,string>{{1,"Date"},{2,"Code"},{3,"Side"},{4,"Quantity"},{5,"Price"},{6,"Fee"},{7,"Reference"}};
            var book=new Book();
            ImportPlan Read()=>Importer.PreviewMapping(sheet,1,map,file,book,"p","b");
            var plan=Read();
            var trade=Assert.Single(plan.Changes().OfType<Entry>());
            Assert.Equal(1.15m,trade.Fee);Assert.Equal("AB12",trade.Reference);
            Assert.False(plan.Rows[1].CanImport);
            book.Entries.Add(trade);
            Assert.Empty(Read().Changes());
            map[6]="Ignore";
            Assert.Empty(Read().Changes());
        }finally{File.Delete(file);}
    }
}
