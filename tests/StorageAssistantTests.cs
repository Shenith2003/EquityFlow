using System.Text;

namespace EquityFlow.Tests;

public sealed class StorageAssistantTests
{
    [Theory]
    [InlineData("http://example.invalid/chat")]
    [InlineData("https://example.invalid/chat?token=demo")]
    [InlineData("file:///C:/example.txt")]
    [InlineData("https://demo:demo@example.invalid/chat")]
    [InlineData("https://example.invalid/chat#fragment")]
    public void RejectAmbiguousOrPlainExternalEndpoints(string input) =>
        Assert.Throws<ArgumentException>(() => AssistantClient.Address(input));

    [Theory]
    [InlineData("http://127.0.0.1:12345/chat")]
    [InlineData("http://localhost:8888/generate")]
    [InlineData("https://example.invalid/chat")]
    public void ConfiguredLocalOrEncryptedEndpointsAreAccepted(string input) =>
        Assert.Equal(input,AssistantClient.Address(input).AbsoluteUri);

    [Fact]
    public void IncompleteOrToolOnlyResponseCannotReachImport()
    {
        var value = Encoding.UTF8.GetBytes("""
            {"choices":[{"message":{"content":"Partial CSV"},"finish_reason":"length"}]}
            """);
        Assert.Throws<InvalidDataException>(() => AssistantClient.ReadResponse(value));
        Assert.Throws<InvalidDataException>(() => AssistantClient.ReadResponse("{\"choices\":[]}"u8.ToArray()));
        Assert.Equal("Text",AssistantClient.ReadResponse("""
            {"choices":[{"message":{"content":" Text "},"finish_reason":"stop"}]}
            """u8.ToArray()));
    }

    [Fact]
    public void OfflineBilingualAnswersUseFilteredProjectionAndFlagSimulation()
    {
        var p = new Portfolio("Paper",true);
        var a = new Account("Test");
        var day = new DateTime(2026,7,17);
        var b = new Book
        {
            Accounts=[a],Portfolios=[p],
            Entries=[new Entry { Kind=Kind.Deposit,Date=day,PortfolioId=p.Id,AccountId=a.Id,Amount=53.725m }]
        };
        var simulated = Engine.Calculate(b,day,simulated:true);
        string si = LocalAssistant.Answer(simulated,"LKR",true,"මුදල්",true);
        Assert.Contains("අත්හදා බැලීමක්",si);
        Assert.Contains("53.725",si);
        Assert.True(LocalAssistant.IsSinhala(si));
        Assert.DoesNotContain("53.725",LocalAssistant.Answer(Engine.Calculate(b,day),"LKR",false,"overview",false));
    }

    [Fact]
    public void GeneratedRecordFormatRequiresConfirmationAndARecordedFee()
    {
        var p = new Portfolio("Test"); var a = new Account("Demo");
        var book = new Book { Portfolios=[p], Accounts=[a] };
        var row = AssistantClient.RecordColumns + "\n2025-02-01,BUY,TEST.N,100,25,25,,2525,T123,,,,,,";
        var preview = Importer.FromText(row,book,p.Id,a.Id);
        Assert.Empty(book.Entries);
        Assert.NotEmpty(preview.Rows);
        var invalid = Importer.FromText(row.Replace(",25,25,,",",25,,,"),book,p.Id,a.Id);
        Assert.DoesNotContain(invalid.Rows,x=>x.Record is Entry && x.CanImport);
        Assert.Contains(preview.Rows,x=>x.Record is Entry && x.CanImport);
    }
}
