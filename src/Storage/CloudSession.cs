using System.Security.Cryptography;
using System.Text;

namespace EquityFlow;

public sealed record RemoteObject(string Id, string Name, long Size);

public interface ICloudRemote
{
    string AccountId { get; }
    Task<IReadOnlyList<RemoteObject>> ListAsync(CancellationToken ct);
    Task<byte[]> ReadAsync(string id, CancellationToken ct);
    Task<string> CreateAsync(string name, byte[] data, CancellationToken ct);
    Task DeleteAsync(string id, CancellationToken ct);
}

public class CloudException(string message, Exception? inner = null) : Exception(message, inner)
{
    // A submitted edit already changed the in-memory ledger. Retry the backup,
    // not the original financial operation.
    public bool EditCommitted {get;init;}
}

public sealed class CloudConflictException() : CloudException(
    "The Drive history changed on another device. Review the current revisions before continuing.");

public sealed record CloudRevision(string Id, DateTime Utc, long Size)
{
    public bool IsHead { get; init; }
}

/// <summary>
/// One authenticated, immutable Drive object per committed SQLite image. Each object names
/// its direct predecessors. Two writers racing from the same tip leave two readable tips.
/// Data never goes through a temporary file. A session is bound to one Google subject.
/// </summary>
public sealed partial class CloudSession : IDisposable
{
    public const string Prefix = "equityflow-v1-";
    public const int HistoryLimit = 13; // current plus twelve previous versions
    public const int MaxObjectBytes = 128 * 1024 * 1024;
    private const int MaxParents = 16;
    private const int EnvelopeBytes = 12 + 16;
    private readonly ICloudRemote remote;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly byte[] password;
    private readonly Dictionary<string, byte[]> keys = new(StringComparer.Ordinal);
    private bool disposed, initialized;
    private string? current;
    private string? activeSalt;
    private Attempt? pending;
    private byte[]? currentDigest;

    private sealed record Node(string Id, string Salt, DateTime Utc, string[] Parents,
        string Descriptor, string Digest, string Name, long Size, List<string> Copies);
    private sealed record Attempt(Node Node, byte[] Ciphertext, byte[] PlainDigest);
    private sealed record Graph(Dictionary<string, Node> Nodes, HashSet<string> Heads);

    public string AccountId { get; }
    public bool Pending => pending != null;
    public string? CurrentRevision=>current;
    public bool HasPendingChanges => Pending;
    public DateTime? LastSyncUtc { get; private set; }
    public bool CleanupDeferred { get; private set; }

    public CloudSession(ICloudRemote remote, string passphrase)
    {
        ArgumentNullException.ThrowIfNull(remote);
        ArgumentException.ThrowIfNullOrWhiteSpace(remote.AccountId);
        if (string.IsNullOrWhiteSpace(passphrase) || passphrase.Length is < 12 or > 1024)
            throw new CloudException("Use a cloud passphrase of 12 to 1,024 characters.");
        this.remote = remote;
        AccountId = remote.AccountId;
        password = new UTF8Encoding(false, true).GetBytes(passphrase);
    }

    internal bool MatchesPassphrase(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length is < 12 or > 1024) return false;
        byte[] candidate;
        try { candidate = new UTF8Encoding(false, true).GetBytes(value); }
        catch (EncoderFallbackException) { return false; }
        try
        {
            // A background upload may hold the network gate for some time.
            // Only coordinate with disposal while reading the session password.
            lock (password)
                return !disposed && remote.AccountId == AccountId &&
                    CryptographicOperations.FixedTimeEquals(password, candidate);
        }
        finally { CryptographicOperations.ZeroMemory(candidate); }
    }

    private void CheckAccount()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!string.Equals(remote.AccountId, AccountId, StringComparison.Ordinal))
            throw new CloudException("Google account changed. Reconnect before synchronizing.");
    }

    private async Task<T> Run<T>(Func<Task<T>> operation, CancellationToken ct)
    {
        await gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            CheckAccount();
            ct.ThrowIfCancellationRequested();
            return await operation().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (CloudException) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or TimeoutException)
        {
            throw new CloudException("Could not confirm the Drive operation. Check your connection and retry Sync Now.");
        }
        finally { gate.Release(); }
    }

    public Task<byte[]?> OpenAsync(CancellationToken ct) => Run(async () =>
    {
        if (Pending) throw new CloudException("An unconfirmed save is pending. Retry Sync Now.");
        return await LoadAsync(ct).ConfigureAwait(false);
    }, ct);

    public Task<byte[]?> RefreshAsync(CancellationToken ct) => Run(async () =>
    {
        if (pending is { } retry)
            return await CommitAsync(retry, ct).ConfigureAwait(false);
        return await LoadAsync(ct).ConfigureAwait(false);
    }, ct);

    private async Task<byte[]?> LoadAsync(CancellationToken ct)
    {
        var index = await IndexAsync(ct).ConfigureAwait(false);
        if (index.Heads.Count > 1) throw new CloudConflictException();
        if (index.Heads.Count == 0)
        {
            if (current != null) throw new CloudException("The previous Drive history is missing. No local changes were discarded.");
            initialized = true;
            LastSyncUtc = DateTime.UtcNow;
            return null;
        }
        var head = index.Nodes[index.Heads.Single()];
        var data = await ReadNodeAsync(head, ct).ConfigureAwait(false);
        Accept(head, SHA256.HashData(data));
        return data;
    }

    public Task SaveAsync(byte[] data, CancellationToken ct) => Run(async () =>
    {
        if (!initialized) throw new CloudException("Open the Drive ledger before saving.");
        if (data.Length == 0 || data.Length > MaxObjectBytes - EnvelopeBytes)
            throw new CloudException("The snapshot is empty or exceeds the 128 MiB Drive limit. No changes were sent.");
        var digest = SHA256.HashData(data);
        if (pending is not null && !CryptographicOperations.FixedTimeEquals(pending.PlainDigest, digest))
            throw new CloudException("An earlier save has not been confirmed. Retry Sync Now before editing.");
        if (pending == null)
        {
            string[] parents = current == null ? [] : [current];
            if (currentDigest != null && CryptographicOperations.FixedTimeEquals(currentDigest, digest))
            {
                // A successful save can be retried after the caller loses its acknowledgement.
                var fresh = await IndexAsync(ct).ConfigureAwait(false);
                if (!fresh.Heads.SetEquals(parents)) throw new CloudConflictException();
                var confirmed = await ReadNodeAsync(fresh.Nodes[current!], ct).ConfigureAwait(false);
                try
                {
                    if (!CryptographicOperations.FixedTimeEquals(confirmed, data)) throw Damaged();
                    LastSyncUtc = DateTime.UtcNow;
                    return true;
                }
                finally { CryptographicOperations.ZeroMemory(confirmed); }
            }
            pending = await EncryptAsync(data, parents, ct).ConfigureAwait(false);
        }
        var result = await CommitAsync(pending, ct).ConfigureAwait(false);
        CryptographicOperations.ZeroMemory(result);
        return true;
    }, ct);

    private async Task<byte[]> CommitAsync(Attempt attempt, CancellationToken ct)
    {
        var node = attempt.Node;
        var before = await IndexAsync(ct).ConfigureAwait(false);
        Graph after;
        if (before.Nodes.TryGetValue(node.Id, out var existing))
        {
            // Create may have succeeded even when its HTTP response was lost.
            if (existing.Name != node.Name) throw Damaged();
            after = before;
        }
        else
        {
            if (!before.Heads.SetEquals(node.Parents)) throw new CloudConflictException();
            CheckAccount();
            string created = await remote.CreateAsync(node.Name, attempt.Ciphertext, ct).ConfigureAwait(false);
            CheckAccount();
            if (string.IsNullOrWhiteSpace(created)) throw Damaged();
            after = await IndexAsync(ct).ConfigureAwait(false);
        }
        if (!after.Nodes.TryGetValue(node.Id, out var actual) || actual.Name != node.Name)
            throw new CloudException("Drive has not confirmed this revision yet. Retry Sync Now.");
        if (after.Heads.Count != 1 || !after.Heads.Contains(node.Id)) throw new CloudConflictException();
        byte[] verified = await ReadNodeAsync(actual, ct).ConfigureAwait(false);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(verified), attempt.PlainDigest))
        {
            CryptographicOperations.ZeroMemory(verified);
            throw Damaged();
        }
        Accept(actual, attempt.PlainDigest);
        // Retention is housekeeping after confirmation. Never turn a successful write into
        // an ambiguous save when the network drops during removal of older backups.
        try { await PruneAsync(after, ct).ConfigureAwait(false); CleanupDeferred = false; }
        catch (Exception) { CleanupDeferred = true; }
        return verified;
    }

    private void Accept(Node node, byte[] digest)
    {
        current = node.Id;
        activeSalt = node.Salt;
        currentDigest = digest;
        pending = null;
        initialized = true;
        LastSyncUtc = DateTime.UtcNow;
    }

    public Task<IReadOnlyList<CloudRevision>> HistoryAsync(CancellationToken ct) =>
        Run<IReadOnlyList<CloudRevision>>(async () =>
        {
            var graph = await IndexAsync(ct).ConfigureAwait(false);
            return graph.Nodes.Values.Select(n => new CloudRevision(n.Id, n.Utc, n.Size)
                { IsHead = graph.Heads.Contains(n.Id) })
                .OrderByDescending(n => n.IsHead).ThenByDescending(n => n.Utc).ToArray();
        }, ct);

    public Task<byte[]> ReadRevisionAsync(string id, CancellationToken ct) => Run(async () =>
    {
        var graph = await IndexAsync(ct).ConfigureAwait(false);
        if (!graph.Nodes.TryGetValue(id, out var node)) throw new CloudException("This backup is no longer available.");
        return await ReadNodeAsync(node, ct).ConfigureAwait(false);
    }, ct);

    /// <summary>Only use after the user has reviewed every tip and approved the selected revision.
    /// No remote file is overwritten. All known tips become parents of a new merged revision.</summary>
    public Task<byte[]> ResolveAsync(string id, IReadOnlyCollection<string> reviewedHeads, CancellationToken ct)
        => Run(async () =>
    {
        var graph = await IndexAsync(ct).ConfigureAwait(false);
        if (!graph.Heads.SetEquals(reviewedHeads) || !graph.Heads.Contains(id))
            throw new CloudConflictException();
        if (graph.Heads.Count > MaxParents)
            throw new CloudException("Too many conflicting copies. Export the versions separately before continuing.");
        var selected = graph.Nodes[id];
        var data = await ReadNodeAsync(selected, ct).ConfigureAwait(false);
        if (graph.Heads.Count == 1)
        {
            Accept(selected, SHA256.HashData(data));
            return data;
        }
        try
        {
            activeSalt = selected.Salt;
            pending = await EncryptAsync(data, graph.Heads.Order(StringComparer.Ordinal).ToArray(), ct).ConfigureAwait(false);
            return await CommitAsync(pending, ct).ConfigureAwait(false);
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }, ct);

    private async Task<Graph> IndexAsync(CancellationToken ct)
    {
        CheckAccount();
        var objects = await remote.ListAsync(ct).ConfigureAwait(false);
        CheckAccount();
        var nodes = new Dictionary<string, Node>(StringComparer.Ordinal);
        var parents = new HashSet<string>(StringComparer.Ordinal);
        var remoteIds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in objects)
        {
            if (!file.Name.StartsWith(Prefix, StringComparison.Ordinal)) continue;
            if (string.IsNullOrWhiteSpace(file.Id)) throw Damaged();
            if (!remoteIds.TryAdd(file.Id, file.Name))
            {
                if (remoteIds[file.Id] != file.Name) throw Damaged();
                continue;
            }
            var node = await ParseNodeAsync(file.Name, file.Size, ct).ConfigureAwait(false);
            if (nodes.TryGetValue(node.Id, out var found))
            {
                if (found.Name != node.Name || found.Size != node.Size) throw Damaged();
                found.Copies.Add(file.Id);
                continue;
            }
            nodes.Add(node.Id, node);
            node.Copies.Add(file.Id);
            parents.UnionWith(node.Parents);
        }
        var heads = nodes.Keys.Where(k => !parents.Contains(k)).ToHashSet(StringComparer.Ordinal);
        // Missing predecessors are normal after retention. A cycle with no reachable tip is not.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var visit = new Stack<string>(heads);
        while (visit.TryPop(out var id))
            if (seen.Add(id) && nodes.TryGetValue(id, out var item))
                foreach (var parent in item.Parents) visit.Push(parent);
        if (nodes.Keys.Any(id => !seen.Contains(id))) throw Damaged();
        return new(nodes, heads);
    }

    private async Task PruneAsync(Graph graph, CancellationToken ct)
    {
        // Delete authenticated roots first. A failure can leave extra recoverable history,
        // never a gap between remaining snapshots. Never prune more than one proved lineage.
        if (graph.Heads.Count != 1) return;
        while (graph.Nodes.Count > HistoryLimit)
        {
            var oldest = graph.Nodes.Values.Where(n => !graph.Heads.Contains(n.Id)
                && !n.Parents.Any(graph.Nodes.ContainsKey)).OrderBy(n => n.Utc).FirstOrDefault();
            if (oldest == null) throw Damaged();
            foreach (var id in oldest.Copies)
            {
                CheckAccount();
                await remote.DeleteAsync(id, ct).ConfigureAwait(false);
            }
            graph.Nodes.Remove(oldest.Id);
        }
    }

    public void Dispose()
    {
        gate.Wait();
        try
        {
            lock (password)
            {
                disposed = true;
                CryptographicOperations.ZeroMemory(password);
            }
            foreach (var secret in keys.Values) CryptographicOperations.ZeroMemory(secret);
            keys.Clear();
            if (currentDigest != null) CryptographicOperations.ZeroMemory(currentDigest);
            pending = null;
        }
        finally { gate.Release(); }
    }
}
