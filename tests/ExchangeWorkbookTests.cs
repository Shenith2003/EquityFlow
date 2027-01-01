using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace EquityFlow.Tests;

public class ExchangeWorkbookTests
{
    [Fact]
    public void MultipleYearsReconcileAfterSqliteReopenAndReplayIsIdempotent()
    {
        var dir = Directory.CreateTempSubdirectory("EquityFlow-Migration-");
        string file = Path.Combine(dir.FullName,"Demo.xlsx");
        string db = Path.Combine(dir.FullName,"Test.db");
        try
        {
            using (var doc = SpreadsheetDocument.Create(file, SpreadsheetDocumentType.Workbook))
            {
                var wb = doc.AddWorkbookPart();
                var sheets = new Sheets();
                wb.Workbook = new Workbook(sheets);
                void Sheet(string title, params string[][] source)
                {
                    var part = wb.AddNewPart<WorksheetPart>();
                    var data = new SheetData();
                    part.Worksheet = new Worksheet(data);
                    sheets.Append(new Sheet { Name = title, SheetId = 1U + (uint)sheets.Count(), Id = wb.GetIdOfPart(part) });
                    uint n = 0;
                    foreach (var values in source)
                    {
                        var row = new Row { RowIndex = ++n };
                        for (int i = 0; i < values.Length; i++)
                        {
                            var value = values[i];
                            if (string.IsNullOrWhiteSpace(value)) continue;
                            var cell = new Cell { CellReference = ((char)('A' + i)).ToString() + n };
                            if (value.StartsWith('#')) { cell.DataType = CellValues.Error; cell.CellValue = new(value); }
                            else if (value.StartsWith('=')) { cell.CellFormula = new("1+1"); cell.CellValue = new(value[1..]); }
                            else { cell.DataType = CellValues.InlineString; cell.InlineString = new(new Text(value)); }
                            row.Append(cell);
                        }
                        data.Append(row);
                    }
                }
                string[] headers = ["BUY/SELL","ORDERED DATE","FILLED DATE","SECURITY","NAME","BUY QTY","BUYING PRICE (LKR)",
                    "SELL QTY","SELLING PRICE (LKR)","AMOUNT (LKR)","COMMISSION (LKR)"];
                Sheet("DEPOSIT", ["DATE","DIPOSIT AMOUNT"], ["2024-09-01","800"]);
                Sheet("2024 RECORDS", headers,
                    ["BUY","2024-09-02","2024-09-03","ABC.N","Demo","10","25","","","250","=2.0000000000000001"],
                    ["","","","","","","","","","=0","=0","","#DIV/0!"]);
                Sheet("2025 RECORDS", headers, ["SELL","2025-01-02","2025-01-02","ABC.N","Demo","","","3","30","90","1"]);
                Sheet("DIVIDENDS", ["SECURITY","NAME","DATE","DIVIDENDS"], ["ABC.N","Demo","2025-03-01","6"]);
                Sheet("SHARES", ["SECURITY","NAME","TOTAL QTY","TOTAL OF BUY","TOTAL OF SELL"], ["ABC.N","Demo","7","10","3"]);
                Sheet("PROFIT CALCULATOR", ["SECURITY","NAME"], ["ABC.N","Demo","7","","","176.4","0.12","","","","2"]);
            }
            var sheetsForMapping=Importer.MappingSheets(file);
            Assert.Equal(["DEPOSIT","2024 RECORDS","2025 RECORDS","DIVIDENDS"], sheetsForMapping.Select(s=>s.Name));
            var deposits=sheetsForMapping[0];
            var mapped=Importer.PreviewMapping(deposits,1,deposits.Columns(1).ToDictionary(c=>c.Index,c=>c.Suggested),
                file,new Book(),"p","a");
            Assert.Equal(800m,Assert.Single(mapped.Changes().OfType<Entry>()).Amount);
            var portfolio = new Portfolio("Synthetic migration test");
            var account = new Account("Test");
            using (var store = new Store(db))
            {
                store.Save(account,portfolio);
                var plan = Importer.Preview(file,store.Load(),portfolio.Id,account.Id);
                Assert.All(plan.Rows,r => Assert.True(r.Include,r.Status));
                store.Save(plan.Changes());
            }
            using (var store = new Store(db))
            {
                store.CheckIntegrity();
                var book = store.Load();
                Assert.Equal(4,book.Entries.Count);
                Assert.Equal(2m,book.Entries.Single(e => e.Kind == Kind.Buy).Fee);
                Assert.Equal(.12m,book.Items.Single(i => i.Type == "Target").Value);
                var snapshot = Engine.Calculate(book,DateTime.MaxValue);
                Assert.Equal(637m,snapshot.Cash);
                Assert.Equal(176.4m,snapshot.Cost);
                Assert.Equal(13.4m,snapshot.Realized);
                Assert.Equal(6m,snapshot.BankDividends);
                var again = Importer.Preview(file,book,portfolio.Id,account.Id);
                Assert.Empty(again.Changes());
                Assert.DoesNotContain("Difference",again.Reconcile(snapshot));
            }
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void DistinctExecutionReferencesAllowFillsOnOneContract()
    {
        var data = "Date,Side,Code,Quantity,Price,Fee,Reference,Contract\n2025-01-04,BUY,TEST,10,25,2,F1,C1\n2025-01-04,BUY,TEST,10,25,2,F2,C1";
        var plan = Importer.FromText(data,new Book(),"p","a");
        Assert.Equal(2,plan.Changes().OfType<Entry>().Count());
    }
}

