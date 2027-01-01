using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
namespace EquityFlow;

public sealed partial class Store
{
    void RequireWritable()
    {
        if(IsSaving || HasPendingChanges || SyncError!="")throw new CloudException("Use Sync now before making another change.");
    }
    void PublishChanges()
    {
        if(Cloud==null)return;
        dirty=IsSaving=true;
        async Task Save()
        {
            var bytes=Encode(db);
            try{
                using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(3));
                await Cloud.SaveAsync(bytes,timeout.Token).ConfigureAwait(false);
            }finally{CryptographicOperations.ZeroMemory(bytes);}
        }
        try
        {
            if(WaitForSave!=null)WaitForSave(Save);
            else Task.Run(Save).GetAwaiter().GetResult();
            dirty=false;
            SyncError="";
        }
        catch(Exception e)
        {
            SyncError=SafeCloudMessage(e);
            throw new CloudException("Save unconfirmed. The edit remains in memory. "+SyncError);
        }
        finally{IsSaving=false;SyncChanged?.Invoke();}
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
            IsSaving=true;
            try{
                using var ct=new CancellationTokenSource(TimeSpan.FromMinutes(3));
                byte[]? data=Task.Run(()=>Cloud.RefreshAsync(ct.Token)).GetAwaiter().GetResult();
                if(data==null)throw new CloudException("The remote book is unavailable.");
                try{ReplaceMemory(Decode(data));}
                finally{CryptographicOperations.ZeroMemory(data);}
            }
            catch(Exception e){SyncError=SafeCloudMessage(e);throw new CloudException(SyncError,e);}
            finally{IsSaving=false;}
        }
    }
    void ReplaceMemory(SqliteConnection replacement)
    {
        var old=db;
        db=replacement;old.Dispose();dirty=false;SyncError="";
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
            if(Cloud==null || Cloud.Pending)throw new InvalidOperationException();
            ReplaceMemory(Decode(data));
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
                    if(previous!=ReviewImage(remote)){
                        SyncError="Drive changed since the last sync. Use Sync now before updating.";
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
