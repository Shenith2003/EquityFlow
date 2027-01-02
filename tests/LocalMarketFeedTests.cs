using System.Text;

namespace EquityFlow.Tests;

public sealed class LocalMarketFeedTests : IDisposable
{
    readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EquityFlow-LocalMarket-");
    string Sample(string name) => Path.Combine(folder.FullName, name);
    public void Dispose() => folder.Delete(true);

    [Fact]
    public async Task QuotedCsvPreservesClassSourcePrecisionAndOffsetWithoutChangingTheFile()
    {
        var file = Sample("quotes.CSV");
        const string csv = """
            Symbol,Timestamp,Last traded price,Open,High,Low,Volume,Market Cap,Source,Name,Sector,Class
            test.n0000,2024-01-01T12:34:56.1234567+05:30,10.123456789123456789,10,11,9,400,9000.05,"Test, feed","Test ""A"", Inc",Demo,Voting
            TEST.X0000,2024-01-01T12:34:56Z,8.125,,,,,,"Test, feed",Test,Demo,Other
            """;
        await File.WriteAllTextAsync(file, csv, new UTF8Encoding(true));
        var original = await File.ReadAllBytesAsync(file);
        Assert.Equal(file, LocalMarketFeed.ValidatePath(file));
        IMarketProvider feed = new LocalMarketFeed(file);
        var result = await feed.ReadAsync(default);
        Assert.Equal("Test, feed", result.Source);
        var first = result.Prices[0];
        Assert.Equal("TEST.N0000", first.Code);
        Assert.Equal("Test \"A\", Inc", first.Name);
        Assert.Equal("Voting", first.Class);
        Assert.Equal("TEST.X0000", result.Prices[1].Code);
        Assert.Equal(10.123456789123456789m, first.Close);
        Assert.Equal(9000.05m, first.MarketCap);
        Assert.Equal(new DateTime(2024,1,1,7,4,56,DateTimeKind.Utc).AddTicks(1234567), first.Date.ToUniversalTime());
        Assert.Null(result.Prices[1].High);
        Assert.Equal(original, await File.ReadAllBytesAsync(file));
    }

    [Fact]
    public async Task ReadBrokerPreviousCloseWithoutOverwritingLastPrice()
    {
        var file=Sample("history.csv");
        await File.WriteAllTextAsync(file,"Code,Date,Close,Previous Close\nSAMPLE.N0000,2024-03-05,12.30,11.125\n");
        var data=await new LocalMarketFeed(file).ReadAsync(default);
        var price=Assert.Single(AuthorizedFeed.Changes(new Book(),data,true).OfType<Price>());
        Assert.Equal(12.30m,price.Close);
        Assert.Equal(11.125m,price.PreviousClose);
    }

    [Fact]
    public async Task TsvReadsCurrentFileEachTimeAndRepeatsAreFilteredByTheBook()
    {
        var path = Sample("export.tsv");
        const string header = "Ticker\tDate\tTime\tLTP\n";
        const string row = "ABC.N0000\t2024-01-01\t10:43:05\t21.25\n";
        await File.WriteAllTextAsync(path, header + row + row);
        var feed = new LocalMarketFeed(path);
        var input = await feed.ReadAsync(default);
        Assert.Equal("Local file", input.Source);
        Assert.DoesNotContain(folder.FullName, input.Source);
        var book = new Book();
        var first = AuthorizedFeed.Changes(book, input, true);
        var price = Assert.Single(first.OfType<Price>());
        Assert.Equal(new DateTime(2024,1,1,10,43,5), price.Date);
        book.Securities.Add(Assert.Single(first.OfType<Security>()));
        book.Prices.Add(price);
        Assert.Empty(AuthorizedFeed.Changes(book, await feed.ReadAsync(default), true));
        var next = Sample("replacement.tsv");
        await File.WriteAllTextAsync(next, header + row + "ABC.N0000\t2024-01-01\t10:44\t21.35\n");
        File.Move(next, path, true);
        var change = Assert.IsType<Price>(Assert.Single(AuthorizedFeed.Changes(book, await feed.ReadAsync(default), true)));
        Assert.Equal(21.35m, change.Close);
        Assert.Equal(21.25m, Assert.Single(book.Prices).Close);
    }

    [Fact]
    public async Task JsonKeepsTheExistingSchemaAndRejectsCorruptOrAmbiguousData()
    {
        const string sample = """
            {"source":"Synthetic","status":"Delayed","prices":[{"code":"TEST","date":"2024-01-01","close":5.0123}]}
            """;
        var path = Sample("feed.json");
        var feed = new LocalMarketFeed(path);
        await File.WriteAllTextAsync(path, sample, new UTF8Encoding(true));
        var data = await feed.ReadAsync(default);
        Assert.Equal("Synthetic", data.Source);
        Assert.Equal("Delayed", data.Status);
        Assert.Equal(5.0123m, Assert.Single(data.Prices).Close);
        foreach (var invalid in new[] { sample[..^2], sample.Replace("5.0123", "0"), sample.Replace("5.0123", "3,\"close\":2") })
        {
            await File.WriteAllTextAsync(path, invalid);
            await Assert.ThrowsAsync<InvalidDataException>(() => feed.ReadAsync(default));
        }
    }

    [Theory]
    [InlineData("Code,Date,Close\nSHORT,2024-01-01")]
    [InlineData("Code,Date,Close\nTEST,2024-01-01,10\nTEST,2024-01-01,22")]
    [InlineData("Code,Date,Close\nTEST,2024-01-01,10\nOTHER,2024-01-01,\"12")]
    [InlineData("Code,Date,Close\nTEST,01/02/2024,10")]
    [InlineData("Code,Date,Close\nTEST,2024-01-01T25:30,10")]
    [InlineData("Code,Date,Close\nTEST,2999-01-01,10")]
    [InlineData("Code,Date,Close\nTEST,2024-01-01,\"1,25\"")]
    [InlineData("Code,Date,Close\nTEST,2024-01-01,1.00000000000000000000000000001")]
    [InlineData("Code,Date,Close\nTEST,2024-01-01,12.")]
    [InlineData("Code,Date,Close,High\nTEST,2024-01-01,20,18")]
    [InlineData("Code,Date,Close,Volume\nTEST,2024-01-01,20,-2")]
    [InlineData("Code,Date,Close,Source\nTEST,2024-01-01,5,A\nOTHER,2024-01-01,8,B")]
    [InlineData("Code,Date,Time,Close\nTEST,2024-01-01T10:00:00,11:00,20")]
    [InlineData("Code,Date,Close,Price\nTEST,2024-01-01,20,23")]
    [InlineData("Code,Date,Price,Side\nTEST,2024-01-01,20,BUY")]
    [InlineData("Code,Date,Close\n")]
    public async Task MalformedOrMixedSnapshotsAreRejectedAsAWhole(string text)
    {
        string file = Sample("invalid.csv");
        await File.WriteAllTextAsync(file, text);
        await Assert.ThrowsAsync<InvalidDataException>(() => new LocalMarketFeed(file).ReadAsync(default));
    }

    [Fact]
    public void NonLocalRelativeMissingDeviceAndUnsupportedInputsAreRejected()
    {
        string file = Sample("sample.xlsx");
        File.WriteAllText(file, "fixture");
        foreach (var path in new[] { "relative.csv", "https://example.invalid/file.csv", "file:///C:/quotes.csv",
            @"\\example.invalid\feed\a.csv", @"\\?\C:\feed.csv", @"\\.\NUL.csv", @"C:\NUL.csv",
            file, file + ":quotes.csv", Sample("missing.csv"), Directory.CreateDirectory(Sample("folder.tsv")).FullName })
            Assert.Throws<ArgumentException>(() => LocalMarketFeed.ValidatePath(path));
    }

    [Fact]
    public async Task OversizeInvalidEncodingAndOpenWriterAreRejectedAndCancellationIsObserved()
    {
        string path = Sample("local.csv");
        var feed = new LocalMarketFeed(path);
        using (var writer = File.Create(path)) writer.SetLength(12_000_001);
        await Assert.ThrowsAsync<InvalidDataException>(() => feed.ReadAsync(default));
        await File.WriteAllBytesAsync(path, new byte[] { 0xFF, 0xFF, 0xFF });
        await Assert.ThrowsAsync<InvalidDataException>(() => feed.ReadAsync(default));
        await File.WriteAllTextAsync(path, "Code,Date,Close\nTEST,2024-01-01,3");
        if (OperatingSystem.IsWindows())
        {
            using var writer = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            await Assert.ThrowsAnyAsync<IOException>(() => feed.ReadAsync(default));
        }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => feed.ReadAsync(new CancellationToken(true)));
        Assert.Single((await feed.ReadAsync(default)).Prices);
    }
}
