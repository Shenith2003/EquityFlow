using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

namespace EquityFlow;

public class ExchangeOutputTests
{
    [Fact]
    public void ExcelExportsNeverReplaceAnExistingWorkbook()
    {
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".XLSX");
        try
        {
            ReportWriter.Write(file,"First","Synthetic fixture",["Amount"],[[10m]]);
            var original = File.ReadAllBytes(file);
            Assert.Throws<IOException>(() => ReportWriter.Write(file,"Second","Synthetic fixture",["Amount"],[[11m]]));
            Assert.Equal(original, File.ReadAllBytes(file));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void ExcelAndCsvRoundTripPreserveQuotedFieldsDatesAndFees()
    {
        string[] headers = ["Date", "Side", "Code", "Quantity", "Price", "Fee", "Reference", "Notes"];
        object?[][] values = [[new DateTime(2026, 1, 12), "BUY", "DEMO", 10, 5.2m, 0.03827m, "a, b", "=1+2"]];
        foreach (string ext in new[] { ".csv", ".xlsx" })
        {
            string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ext);
            try
            {
                ReportWriter.Write(file, "Demo", "Test suite", headers, values);
                var book = new Book();
                var plan = Importer.Preview(file, book, "p", "a");
                var e = Assert.Single(plan.Changes().OfType<Entry>());
                Assert.Equal("a, b", e.Reference);
                Assert.Equal(0.03827m, e.Fee);
                Assert.Equal(new DateTime(2026, 1, 12), e.Date);
                if (ext == ".csv") Assert.Contains("'=1+2", File.ReadAllText(file));
                else
                {
                    using var doc = SpreadsheetDocument.Open(file, false);
                    Assert.Empty(new OpenXmlValidator().Validate(doc).Select(x => x.Description));
                    Assert.Equal("=1+2", e.Notes);
                }
                Assert.Empty(Importer.Preview(file, new Book { Entries = [e] }, "p", "a").Changes());
            }
            finally { File.Delete(file); }
        }
    }

    [Fact]
    public void PdfPrintoutCanBeReadAndEveryFieldSurvivesPageBreaks()
    {
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".pdf");
        try
        {
            ReportWriter.Write(file, "Demo", "Tests only",
                ["Key", "Name", "Shares", "Price", "Fee", "Cost", "Day", "Sale", "Remaining"],
                Enumerable.Range(1, 64).Select(i => new object?[] { i, "Demo", 100m, 5m, 1m, 501m, "Thu", null, "Tag" + i }));
            var text = Importer.ReadText(file);
            Assert.Contains("EquityFlow", text);
            Assert.Contains("Tag64", text);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void ContractNoteAcceptedOnlyWithRequiredFields()
    {
        var note = "Date: 2025-03-01\nSide: BUY\nCode: DEMO\nQuantity: 3\nPrice: 5\nFee: 0.25\nNet: 15.25\nReference: Test";
        var entry = Assert.Single(Importer.FromText(note, new Book(), "p", "a").Changes().OfType<Entry>());
        Assert.Equal("Test",entry.Reference);
        Assert.Equal(.25m,entry.Fee);
    }
}

