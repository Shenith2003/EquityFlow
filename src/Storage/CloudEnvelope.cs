using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace EquityFlow;

public sealed partial class CloudSession
{
    // The v1 format fixes the KDF parameters. A random per-vault salt and account binding
    // prevent moving even identically named snapshots between Google subjects or apps.
    private async Task<byte[]> KeyAsync(string salt, CancellationToken ct)
    {
        if (keys.TryGetValue(salt, out var existing)) return existing;
        if (keys.Count >= 8) throw new CloudException("Unexpected number of cloud vaults. Check your account.");
        byte[] context = Encoding.UTF8.GetBytes("EquityFlow/appDataFolder/v1/" + AccountId + "/" + salt);
        var material = await Task.Run(() =>
        {
            var root = Rfc2898DeriveBytes.Pbkdf2(password, context, 600_000, HashAlgorithmName.SHA256, 32);
            try
            {
                return HKDF.DeriveKey(HashAlgorithmName.SHA256, root, 64, context,
                    "EquityFlow/v1/AES256-GCM+HMAC-SHA256"u8.ToArray());
            }
            finally { CryptographicOperations.ZeroMemory(root); }
        }, ct).ConfigureAwait(false);
        keys.Add(salt, material);
        return material;
    }

    private static CloudException Damaged() => new("Damaged or invalid EquityFlow cloud snapshot. No changes were applied.");
    private static bool IsHex(string s, int length) => s.Length == length && s.All(char.IsAsciiHexDigit);
    private static byte[] Mac(byte[] key, string body, long bytes) =>
        HMACSHA256.HashData(key.AsSpan(32), Encoding.ASCII.GetBytes(body + "." + bytes.ToString(CultureInfo.InvariantCulture)));

    private async Task<Attempt> EncryptAsync(byte[] plain, string[] parents, CancellationToken ct)
    {
        string salt = activeSalt ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var key = await KeyAsync(salt, ct).ConfigureAwait(false);
        string id = Guid.NewGuid().ToString("N");
        var utc = DateTime.UtcNow;
        string descriptor = $"{Prefix}{salt}.{id}.{utc.Ticks:X16}." + (parents.Length == 0 ? "0" : string.Join("_", parents));
        var encrypted = new byte[plain.Length + EnvelopeBytes];
        RandomNumberGenerator.Fill(encrypted.AsSpan(0,12));
        using (var cipher = new AesGcm(key.AsSpan(0,32),16))
            cipher.Encrypt(encrypted.AsSpan(0,12), plain, encrypted.AsSpan(EnvelopeBytes),
                encrypted.AsSpan(12,16), Encoding.ASCII.GetBytes(descriptor));
        var digest = Convert.ToHexString(SHA256.HashData(encrypted));
        var body = descriptor + "." + digest;
        var name = body + "." + Convert.ToHexString(Mac(key,body,encrypted.Length));
        var node = new Node(id, salt, utc, parents, descriptor, digest, name, encrypted.Length, []);
        return new Attempt(node, encrypted, SHA256.HashData(plain));
    }

    private async Task<Node> ParseNodeAsync(string name, long size, CancellationToken ct)
    {
        if (name.Length > 1024 || !name.StartsWith(Prefix, StringComparison.Ordinal)
            || size is <= EnvelopeBytes or > MaxObjectBytes) throw Damaged();
        var parts = name[Prefix.Length..].Split('.');
        if (parts.Length != 6 || !IsHex(parts[0],32) || !IsHex(parts[1],32)
            || !IsHex(parts[2],16) || !IsHex(parts[4],64) || !IsHex(parts[5],64)) throw Damaged();
        var ticks = long.Parse(parts[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        if (ticks <= 0 || ticks > DateTime.MaxValue.Ticks) throw Damaged();
        string[] parents = parts[3] == "0" ? [] : parts[3].Split('_');
        if (parents.Length > MaxParents || parents.Distinct().Count() != parents.Length ||
            parents.Any(p => !IsHex(p,32) || p == parts[1])) throw Damaged();
        string body = name[..^65];
        var key = await KeyAsync(parts[0],ct).ConfigureAwait(false);
        if (!CryptographicOperations.FixedTimeEquals(Mac(key, body, size), Convert.FromHexString(parts[5])))
        {
            keys.Remove(parts[0]);
            CryptographicOperations.ZeroMemory(key);
            throw new CloudException("The cloud passphrase or Google account is incorrect, or the snapshot was altered.");
        }
        return new Node(parts[1], parts[0], new DateTime(ticks, DateTimeKind.Utc), parents,
            body[..^65], parts[4], name, size, []);
    }

    private byte[] Decrypt(Node node, ReadOnlySpan<byte> encrypted)
    {
        if (encrypted.Length != node.Size || Convert.ToHexString(SHA256.HashData(encrypted)) != node.Digest) throw Damaged();
        var plain = new byte[encrypted.Length - EnvelopeBytes];
        try
        {
            using var cipher = new AesGcm(keys[node.Salt].AsSpan(0,32), 16);
            cipher.Decrypt(encrypted[..12], encrypted[EnvelopeBytes..], encrypted.Slice(12,16),
                plain, Encoding.ASCII.GetBytes(node.Descriptor));
            return plain;
        }
        catch (CryptographicException)
        {
            CryptographicOperations.ZeroMemory(plain);
            throw Damaged();
        }
    }

    private async Task<byte[]> ReadNodeAsync(Node node, CancellationToken ct)
    {
        CheckAccount();
        var encrypted = await remote.ReadAsync(node.Copies[0],ct).ConfigureAwait(false);
        CheckAccount();
        return Decrypt(node,encrypted);
    }

    /// <summary>Authenticated document for an explicit user-requested portable export.</summary>
    public Task<byte[]> ExportAsync(string id, CancellationToken ct) => Run(async () =>
    {
        var graph = await IndexAsync(ct).ConfigureAwait(false);
        if (!graph.Nodes.TryGetValue(id, out var node)) throw new CloudException("This backup is no longer available.");
        var payload = await remote.ReadAsync(node.Copies[0],ct).ConfigureAwait(false);
        CheckAccount();
        CryptographicOperations.ZeroMemory(Decrypt(node,payload));
        var header = Encoding.ASCII.GetBytes(node.Name + "\n");
        var package = new byte[header.Length + payload.Length];
        header.CopyTo(package,0);
        payload.CopyTo(package,header.Length);
        return package;
    },ct);

    /// <summary>Authenticate a backup for preview only. The caller must approve and save separately.</summary>
    public Task<byte[]> ImportBackupAsync(byte[] encryptedFile, CancellationToken ct) => Run(async () =>
    {
        if (encryptedFile.Length > MaxObjectBytes + 1025) throw Damaged();
        int split = Array.IndexOf(encryptedFile, (byte)'\n');
        if (split is < 1 or > 1024) throw Damaged();
        var header = Encoding.ASCII.GetString(encryptedFile,0,split);
        var node = await ParseNodeAsync(header, encryptedFile.Length-split-1,ct).ConfigureAwait(false);
        return Decrypt(node,encryptedFile.AsSpan(split+1));
    },ct);
}
