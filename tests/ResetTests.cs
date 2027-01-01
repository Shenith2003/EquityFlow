namespace EquityFlow.Tests;

public sealed class ResetTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EquityFlow-reset-fixture-");
    private string FileAt(string name) => Path.Combine(folder.FullName,name);
    private const string Password="Test backup only";
    private const string Pin="1234";
    private static readonly DateTime Day=new(2025,1,1);

    static void Seed(Store store)
    {
        var portfolio=new Portfolio("Synthetic portfolio");
        var paper=new Portfolio("Paper simulation",true);
        var account=new Account("Fixture broker");
        var cash=new Entry{Kind=Kind.Deposit,Date=Day,Amount=2500.25m,PortfolioId=portfolio.Id,AccountId=account.Id,
            Reference="Synthetic deposit",ImportKey="synthetic-deposit"};
        var order=new Entry{Kind=Kind.Buy,State=State.Pending,Date=Day.AddDays(1),Code="TEST",Quantity=10,Price=20,
            PortfolioId=portfolio.Id,AccountId=account.Id};
        store.Save(portfolio,paper,account,cash,order,
            order with{Id="fill",ParentId=order.Id,Quantity=5,State=State.Filled,Fee=1m,Date=Day.AddDays(2)},
            cash with{Id="simulated",PortfolioId=paper.Id,Amount=50m},
            new Schedule(account.Id,Day,.01m,.01m),
            new Security("TEST","Synthetic company"),new Price("TEST",Day.AddDays(2),25,"Synthetic"),
            new Item("Journal","Fixture note",portfolio.Id,account.Id,"TEST",Attachment:"linked.txt"),
            new Item("Alert","Reminder",paper.Id,account.Id,"TEST"),
            new Item("Import","Synthetic source",portfolio.Id,account.Id));
        store.Set("Theme","Dark");
        store.Set("Language","සිංහල");
        store.Set("LockMinutes","15");
        store.Set("Method","FIFO");
        store.Set("Portfolio",portfolio.Id);
        store.Set("Account",account.Id);
        store.Set("Favorite.TEST","yes");
        store.Set("Interval","60");
        store.Set("LastRefresh","Synthetic refresh");
        store.Set("Table.Names.filter","Synthetic company");
    }

    [Fact]
    public void CompleteResetReopensEmptyAndPortableBackupRestoresHistory()
    {
        string db=FileAt("fixture.db"), archive=FileAt("before.efbackup");
        File.WriteAllText(FileAt("linked.txt"),"Separate source");
        var earlier=FileAt("previous.efbackup");
        File.WriteAllText(earlier,"Preserve prior backup");
        using(var store=new Store(db))
        {
            Seed(store);
            store.SetPin("",Pin);
            store.SetSecret("backup.schedule.v1","Synthetic schedule");
            store.SetSecret("FeedToken","Synthetic service setting");
            store.ClearAllData(Store.ClearConfirmation,archive,Password,Pin);
            store.CheckIntegrity();
            Assert.Equal(0m,Engine.Calculate(store.Load(),Day.AddYears(1)).Equity);
            Assert.Equal("Reset",Assert.Single(store.Audit()).Action);
            Assert.Equal(archive,Assert.Single(store.Backups()).Path);
            Assert.False(File.ReadAllBytes(archive).AsSpan().StartsWith("SQLite format 3"u8));
            Assert.Throws<InvalidDataException>(()=>store.Preview(archive,"Wrong fixture password"));
        }
        using(var reopened=new Store(db))
        {
            reopened.CheckIntegrity();
            var data=reopened.Load();
            var profile=Assert.Single(data.Portfolios);
            var account=Assert.Single(data.Accounts);
            Assert.False(profile.Virtual);
            Assert.Equal("Personal",profile.Name);
            Assert.Equal("Primary account",account.Name);
            Assert.Empty(data.Items);
            Assert.Empty(data.Entries);
            Assert.Empty(data.Securities);
            Assert.Empty(data.Prices);
            Assert.Empty(data.Schedules);
            Assert.Equal("Dark",data.Settings["Theme"]);
            Assert.Equal("සිංහල",data.Settings["Language"]);
            Assert.Equal("15",data.Settings["LockMinutes"]);
            Assert.Equal("FIFO",data.Settings["Method"]);
            Assert.Equal(4,data.Settings.Count);
            Assert.True(reopened.CheckPin(Pin));
            Assert.Equal("Synthetic schedule",reopened.GetSecret("backup.schedule.v1"));
            Assert.Equal("Synthetic service setting",reopened.GetSecret("FeedToken"));
            reopened.Save(new Entry{Kind=Kind.Deposit,Amount=1,Date=Day,PortfolioId=profile.Id,AccountId=account.Id});
            Assert.Equal(1m,Engine.Calculate(reopened.Load(),Day).Cash);
            Assert.Equal("Separate source",File.ReadAllText(FileAt("linked.txt")));
            Assert.Equal("Preserve prior backup",File.ReadAllText(earlier));
        }
        // A separate database, with a different local key, can preview and restore.
        using var restored=new Store(FileAt("fresh-profile.db"));
        Assert.Contains("4 ledger",restored.Preview(archive,Password));
        restored.Restore(archive,Password);
        restored.CheckIntegrity();
        var original=restored.Load();
        Assert.Equal(4,original.Entries.Count);
        Assert.Equal(3,original.Items.Count);
        Assert.Equal(2399.25m,Engine.Calculate(original,Day.AddYears(1)).Cash);
        Assert.Equal(50m,Engine.Calculate(original,Day.AddYears(1),simulated:true).Cash);
        Assert.Contains(restored.Audit(),entry=>entry.After.Contains("Synthetic deposit"));
        Assert.Empty(restored.GetSecret("FeedToken"));
        Assert.False(restored.HasPin);
    }

    [Theory]
    [InlineData("clear equityflow","backup.efbackup",Password,Pin)]
    [InlineData("CLEAR EQUITYFLOW ","backup.efbackup",Password,Pin)]
    [InlineData(Store.ClearConfirmation,"backup.txt",Password,Pin)]
    [InlineData(Store.ClearConfirmation,"backup.efbackup","short",Pin)]
    [InlineData(Store.ClearConfirmation,"backup.efbackup",Password,"wrong")]
    public void IncompleteConfirmationOrAuthenticationLeavesAllRecordsUntouched(
        string typed,string name,string password,string pin)
    {
        using var store=new Store(FileAt("fixture.db"));
        Seed(store);
        store.SetPin("",Pin);
        var before=store.Audit().ToArray();
        var error=Record.Exception(()=>store.ClearAllData(typed,FileAt(name),password,pin));
        Assert.True(error is ArgumentException or UnauthorizedAccessException);
        Assert.False(File.Exists(FileAt(name)));
        Assert.Empty(store.Backups());
        Assert.Equal(before,store.Audit());
        Assert.Equal(4,store.Load().Entries.Count);
        store.CheckIntegrity();
    }

    [Fact]
    public void ExistingFileOrUnwritableDestinationAbortsBeforePublication()
    {
        var path=FileAt("already.efbackup");
        File.WriteAllText(path,"Keep this file");
        using var store=new Store(FileAt("fixture.db"));
        Seed(store);
        Assert.Throws<IOException>(()=>store.ClearAllData(Store.ClearConfirmation,path,Password));
        Assert.ThrowsAny<IOException>(()=>store.ClearAllData(Store.ClearConfirmation,Path.Combine(path,"new.efbackup"),Password));
        Assert.Equal("Keep this file",File.ReadAllText(path));
        Assert.Equal(4,store.Load().Entries.Count);
        Assert.Empty(store.Backups());
        store.CheckIntegrity();
    }

    [Fact]
    public void ResetWithoutPinCanBeRestoredInPlace()
    {
        using var store=new Store(FileAt("fixture.db"));
        Seed(store);
        string archive=FileAt("reset.efbackup");
        store.ClearAllData(Store.ClearConfirmation,archive,Password);
        Assert.Empty(store.Load().Entries);
        store.Preview(archive,Password);
        store.Restore(archive,Password);
        Assert.Equal(4,store.Load().Entries.Count);
        Assert.Equal("yes",store.Load().Settings["Favorite.TEST"]);
        store.CheckIntegrity();
    }

    public void Dispose()=>folder.Delete(true);
}
