using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace EquityFlow.Tests;

public class PreviousCloseTests
{
    const string Password = "Only for the synthetic book";
    const decimal Reference = 8.123456789012345678901234567m;
    static readonly Price Existing = new("TEST.N0000", new DateTime(2025, 1, 2), 8.375m, "Test") { Id="old" };

    [Fact]
    public void CseReferenceKeepsFullPrecisionAndZeroOrMissingIsUnknown()
    {
        var batch = CseTradeSummary.Parse("""
            {"reqTradeSummery":[
              {"symbol":"TEST.N0000","price":12.3,"previousClose":8.123456789012345678901234567,"lastTradedTime":1704103200123},
              {"symbol":"TEST.X0000","price":9,"previousClose":0,"lastTradedTime":1704103200123},
              {"symbol":"OTHER.N0000","price":14,"lastTradedTime":1704103200123}
            ]}
            """u8);
        var quotes = AuthorizedFeed.Changes(new Book(),batch).OfType<Price>().ToArray();
        Assert.Equal(3, quotes.Length);
        Assert.Equal(Reference, quotes[0].PreviousClose);
        Assert.Null(quotes[1].PreviousClose);
        Assert.Null(quotes[2].PreviousClose);
        var book = new Book { Securities = [new Security("TEST.N0000","Test")] };
        var window = new LivePriceWindow();
        Assert.True(window.Apply(book,batch,false));
        Assert.Equal(Reference,Assert.Single(window.View(book).Prices).PreviousClose);
    }

    [Fact]
    public void InvalidReferenceCannotEnterTheBook()
    {
        Assert.Throws<InvalidDataException>(() => CseTradeSummary.Parse("""
            {"reqTradeSummery":[{"symbol":"TEST.N0000","price":2,"previousClose":-1,"lastTradedTime":1704103200123}]}
            """u8));
        foreach (decimal bad in new[] { 0m, -1m })
        {
            var quote = new Quote(Existing.Code,Existing.Date,Existing.Close,PreviousClose:bad);
            Assert.Throws<InvalidDataException>(() => AuthorizedFeed.Changes(new Book(),new("Test","",[quote])));
            var book = new Book { Prices = [Existing with { PreviousClose=bad }] };
            Assert.Throws<InvalidOperationException>(() => Engine.Validate(book));
        }
    }

    [Fact]
    public void LegacyLocalBackupMigratesWithUnknownReferenceAndRoundTripsNewDecimal()
    {
        var root = Directory.CreateTempSubdirectory("EquityFlow-Reference-");
        try
        {
            string path = Path.Combine(root.FullName,"book.db");
            string backup = Path.Combine(root.FullName,"legacy.efbackup");
            using (var old = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource=backup,Password=Password,Pooling=false }.ToString()))
            {
                old.Open();
                using var command=old.CreateCommand();
                foreach (int schema in new[] {1,2})
                {
                    using var resource = typeof(Store).Assembly.GetManifestResourceStream($"EquityFlow.Migrations.{schema:000}.sql")!;
                    using var reader = new StreamReader(resource);
                    command.CommandText=reader.ReadToEnd();
                    command.ExecuteNonQuery();
                }
                command.CommandText="""
                    PRAGMA application_id=0x4551464C;
                    PRAGMA user_version=2;
                    INSERT INTO Symbols VALUES ('TEST.N0000');
                    INSERT INTO Prices VALUES ('old','TEST.N0000','2025-01-02T00:00:00.0000000','8.375','Test',NULL,NULL,NULL,NULL,NULL);
                    """;
                command.ExecuteNonQuery();
            }
            using (var store = new Store(path))
            {
                var original = File.ReadAllBytes(backup);
                store.Preview(backup,Password);
                store.Restore(backup,Password);
                Assert.Equal(original,File.ReadAllBytes(backup));
                Assert.Equal(Existing,Assert.Single(store.Load().Prices));
                store.Save(Existing with { PreviousClose=Reference });
            }
            using var reopened = new Store(path);
            reopened.CheckIntegrity();
            Assert.Equal(Reference,Assert.Single(reopened.Load().Prices).PreviousClose);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task VersionTwoDriveReadIsNonWritingAndUpgradePreservesPricesAndChecksums()
    {
        var image = new
        {
            Format="equityflow.drive.book/1",Schema=2,
            Tables=new Dictionary<string,string?[][]>
            {
                ["Settings"]=[],["Portfolios"]=[["p","Test","0",""]],["Accounts"]=[["a","Test","","","1"]],
                ["Symbols"]=[["TEST.N0000"]],["Securities"]=[],
                ["Prices"]=[["old","TEST.N0000","2025-01-02T00:00:00.0000000","8.375","Test",null,null,null,null,null]],
                ["Schedules"]=[],["Entries"]=[],["Items"]=[],["AuditLog"]=[],["BackupHistory"]=[],["sqlite_sequence"]=[]
            }
        };
        var original = JsonSerializer.SerializeToUtf8Bytes(image);
        Assert.Throws<InvalidDataException>(() => Store.ReviewImage([..original,(byte)' ']));
        var drive = new CloudSessionTests.Drive();
        using var session = new CloudSession(drive,Password);
        Assert.Null(await session.OpenAsync(default));
        await session.SaveAsync(original,default);
        int count = drive.Creates;
        using var memory = Store.FromDrive(session,original);
        Assert.Equal("Google Drive",memory.CreateUpdateBackup());
        memory.Synchronize();
        Assert.Equal(count,drive.Creates);
        Assert.Equal(Existing,Assert.Single(memory.Load().Prices));
        memory.Save(Existing with { PreviousClose=Reference });
        using var remote = new CloudSession(drive,Password);
        var updated = (await remote.OpenAsync(default))!;
        using var parsed=JsonDocument.Parse(updated);
        Assert.Equal(3,parsed.RootElement.GetProperty("Schema").GetInt32());
        using var restored = Store.FromDrive(remote,updated);
        Assert.Equal(Reference,Assert.Single(restored.Load().Prices).PreviousClose);
        Assert.Equal(memory.MigrationPreview(),restored.MigrationPreview());
        restored.RestoreCloudImage(original);
        Assert.Equal(Existing,Assert.Single(restored.Load().Prices));
    }
}
