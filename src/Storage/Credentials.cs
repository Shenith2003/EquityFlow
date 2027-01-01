using System.Security.Cryptography;
using System.Text;

namespace EquityFlow;

public sealed partial class Store
{
    private const int PinIterations = 600_000;
    private string ProtectedBase => Cloud==null ? DatabasePath :
        Path.Combine(Profile,"Google","device-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Cloud.AccountId))));
    private string PinPath => ProtectedBase + ".pin";
    public bool HasPin => File.Exists(PinPath);

    private string ReadOrCreateKey()
    {
        string path = DatabasePath + ".key";
        if (!File.Exists(path))
        {
            if (File.Exists(DatabasePath))
                throw new InvalidDataException("Database key missing. Preserve the original files and recover from an encrypted backup.");
            var bytes = RandomNumberGenerator.GetBytes(32);
            try { WriteProtected(path, bytes); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        var key = ReadProtected(path);
        try { return Convert.ToBase64String(key); }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    private static byte[] Entropy(string path) =>
        Encoding.UTF8.GetBytes("EquityFlow/v1/" + Path.GetFileName(path));

    private static byte[] ReadProtected(string path) =>
        ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy(path), DataProtectionScope.CurrentUser);

    private static void WriteProtected(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var encrypted = ProtectedData.Protect(bytes, Entropy(path), DataProtectionScope.CurrentUser);
        var temp = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(encrypted);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    private string SecretPath(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return ProtectedBase + ".secret." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
    }

    public string GetSecret(string name)
    {
        lock (gate)
        {
            string path = SecretPath(name);
            if (!File.Exists(path)) return "";
            var secret = ReadProtected(path);
            try { return Encoding.UTF8.GetString(secret); }
            finally { CryptographicOperations.ZeroMemory(secret); }
        }
    }

    public void SetSecret(string name, string value)
    {
        lock (gate)
        {
            string path = SecretPath(name);
            if (value.Length == 0)
            {
                File.Delete(path);
                return;
            }
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            try { WriteProtected(path, bytes); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
    }

    public void SetPin(string current, string next)
    {
        lock (gate)
        {
            if (!CheckPin(current)) throw new UnauthorizedAccessException("Incorrect current PIN.");
            if (next.Length == 0)
            {
                File.Delete(PinPath);
                return;
            }
            if (next.Length < 4 || string.IsNullOrWhiteSpace(next))
                throw new ArgumentException("Choose a PIN or password of at least four characters.");
            Span<byte> credential = stackalloc byte[48];
            RandomNumberGenerator.Fill(credential[..16]);
            Rfc2898DeriveBytes.Pbkdf2(next, credential[..16], credential[16..], PinIterations, HashAlgorithmName.SHA256);
            var bytes = credential.ToArray();
            try { WriteProtected(PinPath, bytes); }
            finally
            {
                CryptographicOperations.ZeroMemory(credential);
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
    }

    public bool CheckPin(string value)
    {
        lock (gate)
        {
            if (!HasPin) return true;
            var credential = ReadProtected(PinPath);
            Span<byte> check = stackalloc byte[32];
            try
            {
                if (credential.Length != 48) throw new InvalidDataException("Invalid PIN file.");
                Rfc2898DeriveBytes.Pbkdf2(value, credential.AsSpan(0, 16), check, PinIterations, HashAlgorithmName.SHA256);
                return CryptographicOperations.FixedTimeEquals(check, credential.AsSpan(16));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(credential);
                CryptographicOperations.ZeroMemory(check);
            }
        }
    }
}
