using System.Security.Cryptography;
using System.Text;

namespace EquityFlow;

public sealed partial class Store
{
    internal string HelloPinPath => PinPath;
}

/// <summary>
/// Windows-profile protection for optional quick unlock. The desktop application
/// must supply the native Hello prompt for every enrollment and every unlock.
/// </summary>
internal sealed class HelloUnlock
{
    const string Failure = "Windows Hello quick unlock is unavailable. Use your PIN or passphrase.";
    static readonly UTF8Encoding Utf8 = new(false,true);
    readonly string path;
    readonly Func<byte[]?> binding;
    readonly bool appLock;

    static byte[] Digest(string purpose) =>
        SHA256.HashData(Utf8.GetBytes("EquityFlow/Hello/v1/" + purpose));

    internal HelloUnlock(string directory,string purpose)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        var identity=Digest("Drive/"+purpose);
        path=Path.Combine(directory,Convert.ToHexString(identity)+".dpapi");
        binding=()=>identity;
    }

    public static HelloUnlock ForDrive(GoogleDrive drive)
    {
        ArgumentNullException.ThrowIfNull(drive);
        if(string.IsNullOrWhiteSpace(drive.AccountId))throw new CloudException(Failure);
        return drive.QuickUnlock;
    }

    public static HelloUnlock ForApp(Store store) => new(store);

    HelloUnlock(Store store)
    {
        ArgumentNullException.ThrowIfNull(store);
        appLock=true;
        string pin=store.HelloPinPath;
        path=pin+".hello.dpapi";
        // Bind only the marker to this specific encrypted PIN file. Replacing the
        // PIN invalidates old enrollments even when the same PIN is chosen again.
        binding=()=>{
            if(store.HelloPinPath!=pin || !File.Exists(pin))return null;
            using var file=File.OpenRead(pin);
            return Digest("App/"+pin+"/"+Convert.ToHexString(SHA256.HashData(file)));
        };
    }

    public bool Enrolled
    {
        get
        {
            if(!File.Exists(path))return false;
            try
            {
                var expected=binding();
                if(expected==null)return false;
                using var file=File.OpenRead(path);
                Span<byte> header=stackalloc byte[SHA256.HashSizeInBytes];
                file.ReadExactly(header);
                return file.Length is > SHA256.HashSizeInBytes and <= 16384 &&
                    CryptographicOperations.FixedTimeEquals(header,expected);
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException){return false;}
        }
    }

    public async Task<bool> EnrollAsync(string value, Func<Task<bool>> verify)
    {
        ArgumentNullException.ThrowIfNull(verify);
        if(appLock ? value!="enabled" : string.IsNullOrWhiteSpace(value) || value.Length is <12 or >1024)
            throw new CloudException(Failure);
        try
        {
            var expected=binding();
            if(expected==null || !await verify() || !StillBound(expected))return false;
            var clear=Utf8.GetBytes(value);
            byte[] encrypted;
            try {encrypted=ProtectedData.Protect(clear,expected,DataProtectionScope.CurrentUser);}
            finally {CryptographicOperations.ZeroMemory(clear);}
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp=path+"."+Guid.NewGuid().ToString("N")+".dpapi";
            try
            {
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    stream.Write(expected);
                    stream.Write(encrypted);
                    stream.Flush(true);
                }
                File.Move(temp,path,true);
                return true;
            }
            finally {File.Delete(temp);}
        }
        catch(OperationCanceledException){return false;}
        catch(Exception){throw new CloudException(Failure);}
    }

    bool StillBound(byte[] expected) =>
        binding() is { } current && CryptographicOperations.FixedTimeEquals(expected,current);

    public async Task<string?> UnlockAsync(Func<Task<bool>> verify)
    {
        ArgumentNullException.ThrowIfNull(verify);
        try
        {
            if(!Enrolled || binding() is not { } expected || !await verify() ||
                !StillBound(expected) || !File.Exists(path))return null;
            using var file=File.OpenRead(path);
            if(file.Length is <= SHA256.HashSizeInBytes or > 16384)throw new CloudException(Failure);
            var header=new byte[SHA256.HashSizeInBytes];
            file.ReadExactly(header);
            if(!CryptographicOperations.FixedTimeEquals(header,expected))return null;
            var encrypted=new byte[checked((int)file.Length-header.Length)];
            file.ReadExactly(encrypted);
            var clear=ProtectedData.Unprotect(encrypted,expected,DataProtectionScope.CurrentUser);
            try
            {
                var value=Utf8.GetString(clear);
                if(appLock && value!="enabled")throw new CloudException(Failure);
                return value;
            }
            finally {CryptographicOperations.ZeroMemory(clear);}
        }
        catch(OperationCanceledException){return null;}
        catch(Exception){throw new CloudException(Failure);}
    }

    public void Remove()
    {
        try {File.Delete(path);}
        catch(DirectoryNotFoundException){}
        catch(Exception){throw new CloudException("Could not remove Windows Hello quick unlock.");}
    }
}
