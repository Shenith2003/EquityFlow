using Microsoft.Data.Sqlite;
using System.Text;

namespace EquityFlow;

public sealed partial class Store
{
    private readonly string? profileFolder;
    private const string DefaultFile = "equityflow.db";
    private string LocationFile => Path.Combine(profileFolder!, "location.dat");
    public bool CanRelocate => profileFolder != null;

    public static Store OpenProfile(string folder) => new(null, Path.GetFullPath(folder));

    private static FileStream LockDatabase(string path) =>
        new(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

    private string ProfileDatabase()
    {
        if (!File.Exists(LocationFile)) return Path.Combine(profileFolder!, DefaultFile);
        string path = Encoding.UTF8.GetString(ReadProtected(LocationFile));
        if (!File.Exists(path))
            throw new FileNotFoundException($"EquityFlow database unavailable. Reconnect its storage or recover from backup. Expected {path}");
        return path;
    }

    /// <summary>Copy, verify, then switch to the destination. The former database stays intact.</summary>
    public void Relocate(string folder)
    {
        lock (gate)
        {
            if (!CanRelocate) throw new InvalidOperationException("An explicitly opened database cannot be relocated.");
            var destination = Path.GetFullPath(folder);
            var path = Path.Combine(destination, DefaultFile);
            if (!Directory.Exists(destination) || new Uri(destination).IsUnc ||
                new DriveInfo(Path.GetPathRoot(destination)!).DriveType != DriveType.Fixed)
                throw new InvalidOperationException("Choose a folder on a local fixed drive.");
            if (Directory.EnumerateFileSystemEntries(destination, DefaultFile + "*").Any())
                throw new IOException("This folder already has EquityFlow data. Choose a different folder.");
            var nextLease = LockDatabase(path);
            SqliteConnection? next = null;
            try
            {
                using (File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
                using (var stage = Open(path, key, SqliteOpenMode.ReadWrite))
                    db.BackupDatabase(stage);
                var source = Path.GetDirectoryName(DatabasePath)!;
                foreach (string file in Directory.EnumerateFiles(source, DefaultFile + ".*"))
                {
                    string suffix = Path.GetFileName(file)[DefaultFile.Length..];
                    if (suffix is ".key" or ".pin" || suffix.StartsWith(".secret.", StringComparison.Ordinal))
                        File.Copy(file, path + suffix, false);
                }
                if (!File.Exists(path + ".key")) throw new InvalidDataException("Missing key file.");
                next = Open(path, key, SqliteOpenMode.ReadWrite);
                Inspect(next);
                AddHistory(next, DatabasePath, "Previous location");
                WriteProtected(LocationFile, Encoding.UTF8.GetBytes(path));
            }
            catch
            {
                next?.Dispose();
                nextLease.Dispose();
                throw;
            }
            var old = db;
            var priorLease = lease;
            db = next;
            lease = nextLease;
            DatabasePath = path;
            old.Dispose();
            priorLease!.Dispose();
        }
    }
}
