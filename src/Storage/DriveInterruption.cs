namespace EquityFlow;

/// <summary>Only the presence of an empty file records that a Drive save needs checking.</summary>
public sealed class DriveInterruption
{
    readonly string marker;

    internal DriveInterruption(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        marker = Path.Combine(folder, "drive-save-unconfirmed.flag");
    }

    public static DriveInterruption ForCurrentUser()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local)) throw new IOException("Windows profile storage is unavailable.");
        return new DriveInterruption(Path.Combine(local, "EquityFlow"));
    }

    public bool Unconfirmed
    {
        get
        {
            // File.Exists would also return false for access failures.
            try
            {
                if (File.GetAttributes(marker).HasFlag(FileAttributes.Directory))
                    throw new IOException("The Drive save marker is a directory.");
                return true;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }
    }

    public void Mark()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        // Creation alone is sufficient, even if the application stops mid-call.
        using var file = new FileStream(marker, FileMode.OpenOrCreate, FileAccess.Write,
            FileShare.ReadWrite, 1, FileOptions.WriteThrough);
        file.Flush(flushToDisk: true);
    }

    public void Clear()
    {
        try { File.Delete(marker); }
        catch (DirectoryNotFoundException) { }
    }
}
