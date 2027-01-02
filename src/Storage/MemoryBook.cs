using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
using System.Text.Json;
namespace EquityFlow;

public sealed partial class Store
{
    // Only values cross the trust boundary. The schema and all SQL originate in this assembly.
    static readonly string[] TransferTables=["Settings","Portfolios","Accounts","Symbols","Securities","Prices","Schedules",
        "Entries","Items","AuditLog","BackupHistory","sqlite_sequence"];
    const string TransferFormat="equityflow.drive.book/1";
    sealed record Image(string Format,int Schema,Dictionary<string,List<string?[]>> Tables);
    public CloudSession? Cloud {get;}
    public bool IsCloud=>Cloud!=null;
    public bool HasPendingChanges=>dirty || Cloud?.Pending==true;
    public bool IsSaving => saving;
    public bool BackupConflict => backupConflict;
    public string SyncError => syncError;
    public Action<Func<Task>>? WaitForSave {get;set;}
    public event Action? SyncChanged;
    volatile bool dirty, saving, backupConflict;
    volatile string syncError="";
    static string Profile=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EquityFlow");
    public static bool HasLocalProfile=>File.Exists(Path.Combine(Profile,"equityflow.db")) || File.Exists(Path.Combine(Profile,"location.dat"));

    static SqliteConnection Memory(int schema=SchemaVersion)
    {
        var result=Open(":memory:","",SqliteOpenMode.Memory);
        try{
            using var init=Cmd(result,null,"PRAGMA journal_mode=MEMORY; PRAGMA temp_store=MEMORY;");
            init.ExecuteNonQuery();Migrate(result,true,schema);return result;
        }catch{result.Dispose();throw;}
    }
    Store(CloudSession session,SqliteConnection connection)
    {
        Cloud=session;DatabasePath="Google Drive • appDataFolder";key="";db=connection;
    }
    static byte[] Encode(SqliteConnection connection)
    {
        var image=new Image(TransferFormat,Version(connection,false),[]);
        foreach(var table in TransferTables)
        {
            using var command=Cmd(connection,null,$"SELECT * FROM {table} ORDER BY "+(table=="sqlite_sequence"?"name":"rowid"));
            using var reader=command.ExecuteReader();
            var rows=image.Tables[table]=[];
            while(reader.Read())
            {
                var row=new string?[reader.FieldCount];
                for(int i=0;i<row.Length;i++)row[i]=reader.IsDBNull(i)?null:reader.GetString(i);
                rows.Add(row);
            }
        }
        return JsonSerializer.SerializeToUtf8Bytes(image);
    }
    static SqliteConnection Decode(byte[] bytes)
    {
        var image=JsonSerializer.Deserialize<Image>(bytes)??throw new InvalidDataException("Missing book.");
        if(image.Format!=TransferFormat || image.Schema is < 2 or > SchemaVersion ||
            image.Tables==null || image.Tables.Count!=TransferTables.Length || !TransferTables.All(image.Tables.ContainsKey))
            throw new InvalidDataException("Unsupported EquityFlow cloud schema. Check for an update.");
        var result=Memory(image.Schema);
        try
        {
            using(var tx=result.BeginTransaction())
            {
                using var defer=Cmd(result,tx,"PRAGMA defer_foreign_keys=ON");
                defer.ExecuteNonQuery();
                foreach(var table in TransferTables)
                {
                    if(table=="sqlite_sequence"){
                        using var clear=Cmd(result,tx,"DELETE FROM sqlite_sequence");
                        clear.ExecuteNonQuery();
                    }
                    using var columns=Cmd(result,tx,$"SELECT count(*) FROM pragma_table_info('{table}')");
                    int count=Convert.ToInt32(columns.ExecuteScalar());
                    string parameters=string.Join(",",Enumerable.Range(0,count).Select(i=>"@v"+i));
                    using var insert=Cmd(result,tx,$"INSERT INTO {table} VALUES ({parameters})");
                    for(int i=0;i<count;i++)insert.Parameters.Add("@v"+i,SqliteType.Text);
                    insert.Prepare();
                    foreach(var row in image.Tables[table])
                    {
                        if(row.Length!=count)throw new InvalidDataException("Invalid cloud record.");
                        for(int i=0;i<count;i++)insert.Parameters[i].Value=(object?)row[i]??DBNull.Value;
                        insert.ExecuteNonQuery();
                    }
                }
                tx.Commit();
            }
            // Verify byte-for-byte using the original column layout, then migrate only in memory.
            var check=Encode(result);
            try{
                if(!bytes.AsSpan().SequenceEqual(check))throw new InvalidDataException("Cloud restore checksum mismatch.");
            }finally{CryptographicOperations.ZeroMemory(check);}
            Migrate(result,false);
            VerifySchema(result);
            var book=Inspect(result);
            if(!book.Portfolios.Any(p=>!p.Virtual) || book.Accounts.Count==0)
                throw new InvalidDataException("Cloud book is missing a real portfolio or account.");
            return result;
        }catch{result.Dispose();throw;}
    }

    public static Store FromDrive(CloudSession session,byte[] data)=>new(session,Decode(data));
    public static Store NewDrive(CloudSession session)
    {
        var result=new Store(session,Memory());
        try{result.Save(new Portfolio("Personal"),new Account("Primary account"));return result;}
        catch{result.Dispose();throw;}
    }
    public static string ReviewImage(byte[] data)=>ReviewImage(data,false);
    static string ReviewImage(byte[] data,bool useCurrentSchema)
    {
        using var decoded=Decode(data);
        var book=Inspect(decoded);
        if(!useCurrentSchema)return Summary(book,data);
        // Update checks must compare both books in the same schema before the first upgraded save.
        var current=Encode(decoded);
        try{return Summary(book,current);}
        finally{CryptographicOperations.ZeroMemory(current);}
    }
    static string Summary(Book b,byte[] data)
    {
        var s=Engine.Calculate(b,DateTime.Today,null,null,Enum.Parse<Method>(b.Settings.GetValueOrDefault("Method","WeightedAverage")));
        return $"{b.Portfolios.Count} portfolios    •    {b.Accounts.Count} accounts    •    {b.Entries.Count} ledger entries\n"+
            $"{b.Prices.Count} prices    •    {b.Schedules.Count} fee schedules    •    {b.Items.Count} related records\n"+
            $"Cash {s.Cash:G29}    •    Cost {s.Cost:G29}    •    Realized {s.Realized:G29}\n"+
            "SHA-256   "+Convert.ToHexString(SHA256.HashData(data));
    }
    public string MigrationPreview()
    {
        lock(gate)
        {
            var source=Inspect(db);
            var bytes=Encode(db);
            try{
                string expected=Summary(source,bytes);
                if(ReviewImage(bytes)!=expected)throw new InvalidDataException("Test restore failed.");
                return expected;
            }finally{CryptographicOperations.ZeroMemory(bytes);}
        }
    }
    public async Task MigrateToEmptyDriveAsync(CloudSession target,string expected,CancellationToken ct)
    {
        if(IsCloud)throw new InvalidOperationException("Open a local book to migrate it.");
        byte[] data;
        lock(gate)data=Encode(db);
        try{
            if(ReviewImage(data)!=expected)throw new InvalidOperationException("The local book changed. Review it again.");
            var prior=await target.OpenAsync(ct).ConfigureAwait(false);
            if(prior!=null)
            {
                CryptographicOperations.ZeroMemory(prior);
                throw new CloudException("This Google account already has a book. Migration cannot replace it.");
            }
            await target.SaveAsync(data,ct).ConfigureAwait(false);
            var restored=await target.RefreshAsync(ct).ConfigureAwait(false)??throw new CloudException("Remote copy missing.");
            try{
                if(!restored.AsSpan().SequenceEqual(data) || ReviewImage(restored)!=expected)
                    throw new CloudException("Drive verification failed. Your original database is intact.");
            }finally{CryptographicOperations.ZeroMemory(restored);}
        }finally{CryptographicOperations.ZeroMemory(data);}
    }
}
