using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
namespace EquityFlow;

public sealed partial class Store
{
    void RequireWritable()
    {
        if(IsSaving || HasPendingChanges || SyncError!="")throw new CloudException("Use Sync now before making another change.");
    }

    async Task SaveImageAsync(byte[] bytes,CancellationToken ct)
    {
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(3));
            await Cloud!.SaveAsync(bytes,timeout.Token).ConfigureAwait(false);
        }
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }

    void Confirmed()
    {
        syncError="";
        backupConflict=false;
        dirty=false;
    }

    CloudException RecordFailure(Exception error,bool editCommitted=false)
    {
        if(error is CloudConflictException)backupConflict=true;
        syncError=SafeCloudMessage(error);
        string prefix=dirty?"Save unconfirmed. The edit remains in memory. ":"";
        return new CloudException(prefix+syncError,error){EditCommitted=editCommitted};
    }

    void PublishChanges()
    {
        if(Cloud==null)return;
        dirty=saving=true;
        Task Save()=>SaveImageAsync(Encode(db),CancellationToken.None);
        try
        {
            SyncChanged?.Invoke();
            if(WaitForSave!=null)WaitForSave(Save);
            else Task.Run(Save).GetAwaiter().GetResult();
            Confirmed();
        }
        catch(Exception e){throw RecordFailure(e,editCommitted:true);}
        finally{saving=false;SyncChanged?.Invoke();}
    }

    // Never refresh the local book in a background retry. SaveAsync checks the digest,
    // reuses the exact encrypted attempt and verifies the Drive readback before returning.
    public async Task<bool> RetryPendingBackupAsync(CancellationToken ct)
    {
        if(!gate.TryEnter())return false;
        try
        {
            if(Cloud==null || !dirty || saving || backupConflict)return false;
            saving=true;
        }
        finally{gate.Exit();}
        try
        {
            SyncChanged?.Invoke();
            await Task.Run(async ()=>{
                ct.ThrowIfCancellationRequested();
                byte[] bytes;
                lock(gate)bytes=Encode(db);
                await SaveImageAsync(bytes,ct).ConfigureAwait(false);
            },ct).ConfigureAwait(false);
            Confirmed();
            return true;
        }
        catch(Exception e){throw RecordFailure(e);}
        finally
        {
            lock(gate)
            {
                saving=false;
                SyncChanged?.Invoke();
            }
        }
    }
    public static string SafeCloudMessage(Exception e)=>e is CloudException ? e.Message :
        e is OperationCanceledException ? "Drive request cancelled or timed out." :
        "Could not verify the Drive operation. Check the connection, storage space and book version.";

    public void Synchronize()
    {
        lock(gate)
        {
            if(Cloud==null || IsSaving)throw new InvalidOperationException();
            if(dirty && !Cloud.Pending){PublishChanges();return;}
            saving=true;
            try{
                SyncChanged?.Invoke();
                using var ct=new CancellationTokenSource(TimeSpan.FromMinutes(3));
                byte[]? data=Task.Run(()=>Cloud.RefreshAsync(ct.Token)).GetAwaiter().GetResult();
                if(data==null)throw new CloudException("The remote book is unavailable.");
                try{ReplaceMemory(Decode(data));}
                finally{CryptographicOperations.ZeroMemory(data);}
            }
            catch(Exception e){throw RecordFailure(e);}
            finally{saving=false;SyncChanged?.Invoke();}
        }
    }
    void ReplaceMemory(SqliteConnection replacement)
    {
        var old=db;
        db=replacement;old.Dispose();Confirmed();
    }
    public void RestoreCloudImage(byte[] data)
    {
        lock(gate)
        {
            if(!IsCloud)throw new InvalidOperationException();
            RequireWritable();ReplaceMemory(Decode(data));PublishChanges();
        }
    }
    public void AcceptResolution(byte[] data)
    {
        lock(gate)
        {
            if(Cloud==null || Cloud.Pending || IsSaving)throw new InvalidOperationException();
            ReplaceMemory(Decode(data));
            SyncChanged?.Invoke();
        }
    }
    public void ClearDriveBook(string confirm,string pin)
    {
        lock(gate)
        {
            if(Cloud==null || confirm!=ClearConfirmation || !CheckPin(pin))throw new InvalidOperationException("Confirmation or PIN incorrect.");
            RequireWritable();
            var clean=Memory();
            try{SeedFreshBook(clean,Inspect(db),null);Inspect(clean);}
            catch{clean.Dispose();throw;}
            ReplaceMemory(clean);PublishChanges();
        }
    }
    public string CreateUpdateBackup()
    {
        lock(gate)
        {
            RequireWritable();
            Inspect(db);
            if(Cloud!=null)
            {
                var previous=MigrationPreview();
                using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(2));
                var remote=Task.Run(()=>Cloud.RefreshAsync(timeout.Token)).GetAwaiter().GetResult()??throw new CloudException("Drive backup unavailable.");
                try{
                    if(previous!=ReviewImage(remote,useCurrentSchema:true)){
                        syncError="Drive changed since the last sync. Use Sync now before updating.";
                        throw new CloudException(SyncError);
                    }
                }finally{CryptographicOperations.ZeroMemory(remote);}
                return "Google Drive";
            }
            string path=DatabasePath+".before-update-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff");
            using(var copy=Open(path,key,SqliteOpenMode.ReadWriteCreate))db.BackupDatabase(copy);
            using(var check=Open(path,key,SqliteOpenMode.ReadOnly)){VerifySchema(check);Inspect(check);}
            AddHistory(db,path,"Recovery copy");
            return path;
        }
    }
}
