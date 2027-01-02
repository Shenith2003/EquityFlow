using System.Security.Cryptography;
namespace EquityFlow.Tests;

public class MemoryBookTests
{
    const string Passphrase="Synthetic secure passphrase";
    static readonly CancellationToken CT=CancellationToken.None;
    [Fact]
    public async Task MigrationRestoresExactJournalBalancesSettingsAndOriginalDatabase()
    {
        var dir=Directory.CreateTempSubdirectory("EquityFlow-Memory-");
        try
        {
            string file=Path.Combine(dir.FullName,"test.db");
            var drive=new CloudSessionTests.Drive();
            using var cloud=new CloudSession(drive,Passphrase);
            var p=new Portfolio("Synthetic");var a=new Account("Demo");
            using(var local=new Store(file))
            {
                var now=DateTime.Today.AddDays(-5);
                local.Save(p,a,new Security("TEST","Test"),new Price("TEST",now,29.001m,"Test"),
                    new Entry{Kind=Kind.Deposit,Amount=5000.000010001m,Date=now,PortfolioId=p.Id,AccountId=a.Id},
                    new Entry{Kind=Kind.Buy,Quantity=100,Price=25,Fee=25,Date=now,PortfolioId=p.Id,AccountId=a.Id,Code="TEST"},
                    new Entry{Kind=Kind.Sell,Quantity=40,Price=30,Fee=12,Date=now,PortfolioId=p.Id,AccountId=a.Id,Code="TEST"});
                string preview=local.MigrationPreview();
                local.Set("Language","සිංහල");
                await Assert.ThrowsAsync<InvalidOperationException>(()=>local.MigrateToEmptyDriveAsync(cloud,preview,CT));
                Assert.Empty(drive.Data);
                preview=local.MigrationPreview();
                await local.MigrateToEmptyDriveAsync(cloud,preview,CT);
                Assert.Equal(preview,local.MigrationPreview());
                await Assert.ThrowsAsync<CloudException>(()=>local.MigrateToEmptyDriveAsync(cloud,preview,CT));
                using var next=new CloudSession(drive,Passphrase);
                using var memory=Store.FromDrive(next,(await next.OpenAsync(CT))!);
                Assert.True(memory.IsCloud);
                Assert.False(memory.CanRelocate);
                Assert.Equal(preview,memory.MigrationPreview());
                Assert.Equal(local.Audit(),memory.Audit());
                var view=Engine.Calculate(memory.Load(),DateTime.Today);
                Assert.Equal(178,view.Realized);
                Assert.Equal(1515,view.Cost);
                Assert.Equal(3663.000010001m,view.Cash);
                Assert.Equal("Google Drive",memory.CreateUpdateBackup());
                Assert.Throws<InvalidOperationException>(()=>memory.Backup(Path.Combine(dir.FullName,"test.efbackup"),Passphrase));
                Assert.False(File.Exists(Path.Combine(dir.FullName,"test.efbackup")));
                Assert.Throws<InvalidOperationException>(()=>memory.Relocate(dir.FullName));
                Assert.True(File.Exists(local.CreateUpdateBackup()));
            }
            using var reopened=new Store(file);
            Assert.Equal(3,reopened.Load().Entries.Count);
        }
        finally{dir.Delete(true);}
    }

    [Fact]
    public async Task OfflineSaveStaysPendingAndSyncRetriesWithoutRepeatingTransfer()
    {
        var drive=new CloudSessionTests.Drive();
        using var cloud=new CloudSession(drive,Passphrase);
        Assert.Null(await cloud.OpenAsync(CT));
        using var memory=Store.NewDrive(cloud);
        var book=memory.Load();
        var source=book.Accounts.Single();var target=new Account("Second");
        memory.Save(target);
        var movement=new Entry{Kind=Kind.TransferCash,AccountId=source.Id,ToAccountId=target.Id,
            PortfolioId=book.Portfolios.Single().Id,Date=DateTime.Today,Amount=100.05m};
        drive.LoseReply=true;
        Assert.Throws<CloudException>(()=>memory.Save(movement));
        Assert.True(memory.HasPendingChanges);
        Assert.Throws<CloudException>(()=>memory.Set("Language","සිංහල"));
        Assert.Throws<CloudException>(()=>memory.CreateUpdateBackup());
        drive.LoseReply=false;
        memory.Synchronize();
        Assert.False(memory.HasPendingChanges);
        Assert.Single(memory.Load().Entries);
        var data=memory.Load();
        Assert.Equal(0,Engine.Calculate(data,DateTime.Today).Cash);
        Assert.Equal(100.05m,Engine.Calculate(data,DateTime.Today,null,target.Id).Cash);
        var before=(await cloud.HistoryAsync(CT)).Single(x=>x.IsHead);
        memory.ClearDriveBook(Store.ClearConfirmation,"");
        Assert.Empty(memory.Load().Entries);
        var old=await cloud.ReadRevisionAsync(before.Id,CT);
        memory.RestoreCloudImage(old);
        CryptographicOperations.ZeroMemory(old);
        Assert.Single(memory.Load().Entries);
        memory.ConfirmDelete(memory.PreviewDelete(memory.Load().Entries.Single()));
        using var fresh=new CloudSession(drive,Passphrase);
        using var restored=Store.FromDrive(fresh,(await fresh.OpenAsync(CT))!);
        Assert.Empty(restored.Load().Entries);
        Assert.Contains(restored.Audit(),a=>a.Action=="Delete");
    }

    [Fact]
    public async Task AutomaticRetryIsSingleFlightAndDoesNotBlockLedgerReads()
    {
        var drive=new CloudSessionTests.Drive();
        using var cloud=new CloudSession(drive,Passphrase);
        await cloud.OpenAsync(CT);
        using var store=Store.NewDrive(cloud);
        Assert.False(await store.RetryPendingBackupAsync(CT));
        var book=store.Load();
        var observed=new List<(bool Saving,bool Pending)>();
        store.SyncChanged+=()=>observed.Add((store.IsSaving,store.HasPendingChanges));
        drive.Offline=true;
        const decimal amount=1234.000000000001m;
        var edit=new Entry{Kind=Kind.Deposit,Amount=amount,Date=DateTime.Today,
            PortfolioId=book.Portfolios.Single().Id,AccountId=book.Accounts.Single().Id};
        var failure=Assert.Throws<CloudException>(()=>store.Save(edit));
        Assert.True(failure.EditCommitted);
        Assert.Equal([(true,true),(false,true)],observed);
        Assert.False(Assert.Throws<CloudException>(()=>store.Save(edit)).EditCommitted);
        drive.Offline=false;
        var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        drive.BeforeCreate=()=>{
            started.TrySetResult();
            return resume.Task.WaitAsync(TimeSpan.FromSeconds(10));
        };
        int count=drive.Creates;
        var retry=store.RetryPendingBackupAsync(CT);
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(store.IsSaving && store.HasPendingChanges);
            Assert.False(await store.RetryPendingBackupAsync(CT));
            Assert.Equal(amount,Assert.Single(store.Load().Entries).Amount);
            Assert.Throws<CloudException>(()=>store.Set("Language","සිංහල"));
            Assert.Throws<InvalidOperationException>(()=>store.Synchronize());
        }
        finally{resume.TrySetResult();}
        Assert.True(await retry);
        Assert.Equal([(true,true),(false,true),(true,true),(false,false)],observed);
        Assert.False(store.HasPendingChanges || store.IsSaving || store.BackupConflict);
        Assert.Equal("",store.SyncError);
        Assert.False(await store.RetryPendingBackupAsync(CT));
        Assert.Equal(count+1,drive.Creates);
        using var reopened=new CloudSession(drive,Passphrase);
        using var restored=Store.FromDrive(reopened,(await reopened.OpenAsync(CT))!);
        Assert.Equal(amount,Engine.Calculate(restored.Load(),DateTime.Today).Cash);
    }

    [Fact]
    public async Task FailedReadbackAndLostReplyStayPendingUntilVerifiedWithoutDuplicateRevision()
    {
        var drive=new CloudSessionTests.Drive();
        using var cloud=new CloudSession(drive,Passphrase);
        await cloud.OpenAsync(CT);
        using var store=Store.NewDrive(cloud);
        var verified=cloud.LastSyncUtc;
        drive.LoseReply=true;
        Assert.Throws<CloudException>(()=>store.Set("Currency","LKR"));
        var count=drive.Creates;
        drive.LoseReply=false;
        drive.BadRead=true;
        var retry=await Assert.ThrowsAsync<CloudException>(()=>store.RetryPendingBackupAsync(CT));
        Assert.False(retry.EditCommitted);
        Assert.True(store.HasPendingChanges);
        Assert.False(store.IsSaving || store.BackupConflict);
        Assert.Equal(verified,cloud.LastSyncUtc);
        drive.BadRead=false;
        Assert.True(await store.RetryPendingBackupAsync(CT));
        Assert.False(store.HasPendingChanges);
        Assert.Equal(count,drive.Creates);
        Assert.Equal("LKR",store.Load().Settings["Currency"]);
    }

    [Fact]
    public async Task RetryCanRecoverWhenCancelledBeforeTheFirstUploadAttempt()
    {
        var drive=new CloudSessionTests.Drive();
        using var cloud=new CloudSession(drive,Passphrase);
        await cloud.OpenAsync(CT);
        using var store=Store.NewDrive(cloud);
        store.WaitForSave=_=>throw new OperationCanceledException();
        Assert.Throws<CloudException>(()=>store.Set("Language","සිංහල"));
        Assert.True(store.HasPendingChanges);
        Assert.False(cloud.Pending);
        using var cancelled=new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAsync<CloudException>(()=>store.RetryPendingBackupAsync(cancelled.Token));
        Assert.True(store.HasPendingChanges);
        Assert.False(store.IsSaving);
        Assert.True(await store.RetryPendingBackupAsync(CT));
        Assert.False(store.HasPendingChanges);
        using var reopened=new CloudSession(drive,Passphrase);
        using var restored=Store.FromDrive(reopened,(await reopened.OpenAsync(CT))!);
        Assert.Equal("සිංහල",restored.Load().Settings["Language"]);
    }

    [Fact]
    public async Task ConflictingDevicePausesRetryAndPreservesLocalEditUntilExplicitResolution()
    {
        var drive=new CloudSessionTests.Drive();
        using var cloud=new CloudSession(drive,Passphrase);
        await cloud.OpenAsync(CT);
        using var store=Store.NewDrive(cloud);
        using var other=new CloudSession(drive,Passphrase);
        using var remote=Store.FromDrive(other,(await other.OpenAsync(CT))!);
        drive.Offline=true;
        Assert.Throws<CloudException>(()=>store.Set("Language","සිංහල"));
        drive.Offline=false;
        remote.Set("Language","English");
        int count=drive.Creates;
        var error=await Assert.ThrowsAsync<CloudException>(()=>store.RetryPendingBackupAsync(CT));
        Assert.IsType<CloudConflictException>(error.InnerException);
        Assert.True(store.BackupConflict && store.HasPendingChanges);
        Assert.False(await store.RetryPendingBackupAsync(CT));
        Assert.IsType<CloudConflictException>(Assert.Throws<CloudException>(store.Synchronize).InnerException);
        Assert.Equal("සිංහල",store.Load().Settings["Language"]);
        Assert.Equal(count,drive.Creates);
        var current=Assert.Single(await cloud.HistoryAsync(CT),x=>x.IsHead);
        var bytes=await cloud.ResolveAsync(current.Id,[current.Id],CT);
        try{store.AcceptResolution(bytes);}
        finally{CryptographicOperations.ZeroMemory(bytes);}
        Assert.False(store.BackupConflict || store.HasPendingChanges);
        Assert.Equal("English",store.Load().Settings["Language"]);
    }
}
