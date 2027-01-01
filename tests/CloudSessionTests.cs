using System.Text;
using System.Text.Json;
using Xunit;

namespace EquityFlow.Tests;

public class CloudSessionTests
{
    const string Password = "Synthetic test only 12644";
    static readonly CancellationToken CT = CancellationToken.None;
    static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
    // Synthetic immutable store with controllable visibility and responses.
    internal sealed class Drive(string account = "test-subject-1") : ICloudRemote
    {
        public string AccountId { get; set; } = account;
        public readonly Dictionary<string,(string Name, byte[] Data)> Data = new();
        public bool Offline, Quota, LoseReply, BadRead, FailDelete;
        public int Creates;
        public Func<Task>? BeforeCreate;
        private void Check(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (Offline) throw new HttpRequestException("synthetic network error");
        }
        public Task<IReadOnlyList<RemoteObject>> ListAsync(CancellationToken ct)
        {
            Check(ct);
            return Task.FromResult<IReadOnlyList<RemoteObject>>(Data.Select(x =>
                new RemoteObject(x.Key, x.Value.Name, x.Value.Data.LongLength)).Reverse().ToArray());
        }
        public Task<byte[]> ReadAsync(string id,CancellationToken ct)
        {
            Check(ct);
            var data = Data[id].Data.ToArray();
            if (BadRead) data[^1] ^= 8;
            return Task.FromResult(data);
        }
        public async Task<string> CreateAsync(string name, byte[] data, CancellationToken ct)
        {
            Check(ct);
            if (Quota) throw new CloudException("Drive quota exceeded.");
            if (BeforeCreate is { } intercept)
            {
                BeforeCreate = null;
                await intercept();
            }
            string id = (++Creates).ToString();
            Data[id] = (name,data.ToArray());
            if (LoseReply) throw new IOException("lost create acknowledgement");
            return id;
        }
        public Task DeleteAsync(string id,CancellationToken ct)
        {
            Check(ct);
            if (FailDelete) throw new IOException("synthetic cleanup failure");
            Data.Remove(id);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task AuthenticatesAccountNamespacePayloadAndLedgerPrecision()
    {
        var drive = new Drive();
        drive.Data.Add("unrelated", ("moneyflow-v1-file", Bytes("unrelated")));
        var exact = new[]{125001.123456789012345678901m, -125001.123456789012345678901m};
        var record = JsonSerializer.SerializeToUtf8Bytes(exact);
        using var a = new CloudSession(drive,Password);
        Assert.Null(await a.OpenAsync(CT));
        await a.SaveAsync(record,CT);
        var encrypted = drive.Data["1"];
        Assert.StartsWith("equityflow-v1-",encrypted.Name);
        Assert.DoesNotContain("125001",Encoding.UTF8.GetString(encrypted.Data));
        Assert.DoesNotContain(drive.AccountId,encrypted.Name);
        Assert.DoesNotContain(Password,encrypted.Name);
        using var b = new CloudSession(drive,Password);
        var restored = await b.OpenAsync(CT);
        Assert.Equal(record,restored);
        Assert.Equal(exact, JsonSerializer.Deserialize<decimal[]>(restored!));
        Assert.Equal(0m,JsonSerializer.Deserialize<decimal[]>(restored!)!.Sum());
        using var wrong = new CloudSession(drive,"incorrect 12345");
        await Assert.ThrowsAsync<CloudException>(()=>wrong.OpenAsync(CT));
        drive.AccountId="different-user";
        await Assert.ThrowsAsync<CloudException>(()=>b.SaveAsync(Bytes("unauthorized"),CT));
        using var other = new CloudSession(drive,Password);
        await Assert.ThrowsAsync<CloudException>(()=>other.OpenAsync(CT));
        Assert.Equal(1,drive.Creates);
        Assert.Equal(Bytes("unrelated"),drive.Data["unrelated"].Data);
    }

    [Fact]
    public async Task RemoteAcknowledgementLostRetryKeepsOneLogicalRevision()
    {
        var drive = new Drive{LoseReply=true};
        using var a = new CloudSession(drive,Password);
        Assert.Null(await a.OpenAsync(CT));
        var prior = a.LastSyncUtc;
        var data = Bytes("deposit and withdrawal");
        await Assert.ThrowsAsync<CloudException>(()=>a.SaveAsync(data,CT));
        Assert.True(a.Pending);
        Assert.Equal(prior,a.LastSyncUtc);
        await Assert.ThrowsAsync<CloudException>(()=>a.OpenAsync(CT));
        await Assert.ThrowsAsync<CloudException>(()=>a.SaveAsync(Bytes("different"),CT));
        drive.LoseReply=false;
        Assert.Equal(data,await a.RefreshAsync(CT));
        Assert.False(a.Pending);
        await a.SaveAsync(data,CT);
        Assert.Equal(1,drive.Creates);
        drive.Data["duplicate"]=drive.Data["1"];
        Assert.Single(await a.HistoryAsync(CT));
        Assert.Equal(data,await a.RefreshAsync(CT));
    }

    [Fact]
    public async Task SaveIsPendingUntilReadBackAndQuotaFailuresDoNotAdvanceHistory()
    {
        var drive = new Drive();
        using var a = new CloudSession(drive,Password);
        await a.OpenAsync(CT);
        drive.Offline=true;
        var initial = Bytes("initial snapshot");
        var err=await Assert.ThrowsAsync<CloudException>(()=>a.SaveAsync(initial,CT));
        Assert.DoesNotContain("synthetic",err.Message);
        Assert.True(a.Pending);
        Assert.Empty(drive.Data);
        drive.Offline=false;
        drive.Quota=true;
        Assert.Contains("quota",(await Assert.ThrowsAsync<CloudException>(()=>a.RefreshAsync(CT))).Message);
        Assert.Empty(drive.Data);
        drive.Quota=false;
        drive.BadRead=true;
        await Assert.ThrowsAsync<CloudException>(()=>a.RefreshAsync(CT));
        Assert.True(a.HasPendingChanges);
        Assert.Single(drive.Data);
        drive.BadRead=false;
        Assert.Equal(initial,await a.RefreshAsync(CT));
        Assert.False(a.Pending);
        Assert.Equal(1,drive.Creates);
    }

    [Fact]
    public async Task ConcurrentCreatesBranchAndRequireExplicitFreshChoice()
    {
        var drive = new Drive();
        using var a = new CloudSession(drive,Password);
        await a.OpenAsync(CT);
        await a.SaveAsync(Bytes("shared"),CT);
        using var b = new CloudSession(drive,Password);
        await b.OpenAsync(CT);
        drive.BeforeCreate=()=>b.SaveAsync(Bytes("branch B"),CT);
        await Assert.ThrowsAsync<CloudConflictException>(()=>a.SaveAsync(Bytes("branch A"),CT));
        Assert.True(a.Pending);
        await Assert.ThrowsAsync<CloudConflictException>(()=>a.RefreshAsync(CT));
        await Assert.ThrowsAsync<CloudConflictException>(()=>b.OpenAsync(CT));
        var history=await a.HistoryAsync(CT);
        var heads=history.Where(x=>x.IsHead).Select(x=>x.Id).ToArray();
        Assert.Equal(2,heads.Length);
        string? selected=null;
        foreach (var id in heads)
            if ((await a.ReadRevisionAsync(id,CT)).SequenceEqual(Bytes("branch B")))selected=id;
        Assert.NotNull(selected);
        await Assert.ThrowsAsync<CloudConflictException>(()=>a.ResolveAsync(selected,[selected],CT));
        Assert.Equal(Bytes("branch B"),await a.ResolveAsync(selected,heads,CT));
        Assert.False(a.Pending);
        Assert.Equal(Bytes("branch B"),await b.RefreshAsync(CT));
        Assert.Single(await b.HistoryAsync(CT),x=>x.IsHead);
        Assert.Equal(4,drive.Data.Count);
    }

    [Fact]
    public async Task StalePreflightAndBindingProtectAgainstOverwriteOrRollback()
    {
        var drive = new Drive();
        using var a = new CloudSession(drive,Password);
        using var b = new CloudSession(drive,Password);
        await a.OpenAsync(CT);
        await b.OpenAsync(CT);
        await a.SaveAsync(Bytes("remote"),CT);
        await Assert.ThrowsAsync<CloudConflictException>(()=>b.SaveAsync(Bytes("stale"),CT));
        Assert.Single(drive.Data);
        var head=Assert.Single(await b.HistoryAsync(CT));
        Assert.Equal(Bytes("remote"),await b.ResolveAsync(head.Id,[head.Id],CT));
        var file=drive.Data["1"];
        drive.Data["1"]=(file.Name[..^1]+(file.Name[^1]=='A'?"B":"A"),file.Data);
        await Assert.ThrowsAsync<CloudException>(()=>b.RefreshAsync(CT));
        drive.Data.Clear();
        await Assert.ThrowsAsync<CloudException>(()=>a.RefreshAsync(CT));
        Assert.Equal(1,drive.Creates);
    }

    [Fact]
    public async Task EncryptedExportSurvivesRetentionAndPreviewNeverMutatesTheLedger()
    {
        var drive = new Drive();
        using var a = new CloudSession(drive,Password);
        await a.OpenAsync(CT);
        var first = Bytes("private historical balance 8850.16");
        await a.SaveAsync(first,CT);
        var original = Assert.Single(await a.HistoryAsync(CT));
        byte[] package = await a.ExportAsync(original.Id, CT);
        Assert.DoesNotContain("private historical", Encoding.UTF8.GetString(package));
        drive.FailDelete=true;
        for(int i=0;i<CloudSession.HistoryLimit;i++)await a.SaveAsync(Bytes("entry "+i),CT);
        Assert.True(a.CleanupDeferred);
        Assert.False(a.Pending);
        drive.FailDelete=false;
        var last=Bytes("latest position");
        await a.SaveAsync(last,CT);
        Assert.False(a.CleanupDeferred);
        Assert.Equal(CloudSession.HistoryLimit,drive.Data.Count);
        await Assert.ThrowsAsync<CloudException>(()=>a.ReadRevisionAsync(original.Id,CT));
        using var b=new CloudSession(drive,Password);
        Assert.Equal(last,await b.OpenAsync(CT));
        Assert.Equal(first,await b.ImportBackupAsync(package,CT));
        Assert.Equal(last,await b.RefreshAsync(CT));
        await b.SaveAsync(first,CT);
        Assert.Equal(first,await a.RefreshAsync(CT));
        Assert.Equal(last,await a.ReadRevisionAsync((await a.HistoryAsync(CT))[1].Id, CT));
        package[^1]^=1;
        await Assert.ThrowsAsync<CloudException>(()=>b.ImportBackupAsync(package,CT));
        using var wrong=new CloudSession(new Drive("other"),Password);
        await Assert.ThrowsAsync<CloudException>(()=>wrong.ImportBackupAsync(package,CT));
    }
}
