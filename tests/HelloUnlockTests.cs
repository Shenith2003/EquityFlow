using System.Security.Cryptography;
using System.Text;

namespace EquityFlow.Tests;

public sealed class HelloUnlockTests : IDisposable
{
    const string Passphrase="sample only quick unlock";
    readonly DirectoryInfo root=Directory.CreateTempSubdirectory("EquityFlow-HelloTest-");
    HelloUnlock Vault(string purpose="desktop-a/account-a")=>new(root.FullName,purpose);
    static Task<bool> Allow()=>Task.FromResult(true);
    static Task<bool> Deny()=>Task.FromResult(false);
    public void Dispose()=>root.Delete(true);

    [Fact]
    public void EnrollmentConfirmationRequiresTheExactActiveSessionPassphrase()
    {
        const string sample="සඳ sample phrase 42";
        var remote=new CloudSessionTests.Drive();
        using var session=new CloudSession(remote,sample);
        Assert.True(session.MatchesPassphrase(sample));
        Assert.False(session.MatchesPassphrase("සඳ Sample phrase 42"));
        Assert.False(session.MatchesPassphrase(sample+" "));
        Assert.False(session.MatchesPassphrase(sample+"\ud800"));
        Assert.True(session.MatchesPassphrase(sample));
        remote.AccountId="other-synthetic-account";
        Assert.False(session.MatchesPassphrase(sample));
        remote.AccountId=session.AccountId;
        session.Dispose();
        Assert.False(session.MatchesPassphrase(sample));
    }

    [Fact]
    public async Task OptInAndEveryUnlockNeedVerificationAndNeverSavePlaintext()
    {
        var first=Vault();
        Assert.False(first.Enrolled);
        Assert.False(await first.EnrollAsync(Passphrase,Deny));
        Assert.Empty(root.GetFiles());
        Assert.True(await first.EnrollAsync(Passphrase,Allow));
        var stored=File.ReadAllBytes(Assert.Single(root.GetFiles()).FullName);
        Assert.DoesNotContain(Passphrase,Encoding.UTF8.GetString(stored));
        var restarted=Vault();
        Assert.True(restarted.Enrolled);
        Assert.Null(await restarted.UnlockAsync(Deny));
        Assert.False(await restarted.EnrollAsync("other sample passphrase",Deny));
        Assert.Equal(Passphrase,await restarted.UnlockAsync(Allow));
        Assert.Null(await restarted.UnlockAsync(()=>throw new OperationCanceledException()));
        Assert.Equal(Passphrase,await restarted.UnlockAsync(Allow));
        restarted.Remove();
        restarted.Remove();
        Assert.Null(await first.UnlockAsync(Allow));
        Assert.Empty(root.GetFiles());
    }

    [Theory]
    [InlineData("desktop-a/account-b")]
    [InlineData("desktop-b/account-a")]
    public async Task CopiedVaultCannotUnlockAnotherAccountOrClient(string purpose)
    {
        var first=Vault();
        Assert.True(await first.EnrollAsync(Passphrase,Allow));
        var source=Assert.Single(root.GetFiles());
        var second=Vault(purpose);
        Assert.False(second.Enrolled);
        Assert.True(await second.EnrollAsync("different test secret",Allow));
        var dest=Assert.Single(root.GetFiles(),f=>f.Name!=source.Name);
        var other=File.ReadAllBytes(dest.FullName);
        File.Copy(source.FullName,dest.FullName,true);
        Assert.Null(await second.UnlockAsync(Allow));
        // Even a copy with the correct destination header must fail DPAPI authentication.
        var copied=File.ReadAllBytes(dest.FullName);
        other.AsSpan(0,SHA256.HashSizeInBytes).CopyTo(copied);
        File.WriteAllBytes(dest.FullName,copied);
        await Assert.ThrowsAsync<CloudException>(()=>second.UnlockAsync(Allow));
        Assert.Equal(Passphrase,await first.UnlockAsync(Allow));
    }

    [Fact]
    public async Task CorruptOrInterruptedVerificationNeverDisclosesSecrets()
    {
        var vault=Vault();
        Assert.True(await vault.EnrollAsync(Passphrase,Allow));
        var error=await Assert.ThrowsAsync<CloudException>(()=>vault.UnlockAsync(()=>throw new IOException(Passphrase)));
        Assert.DoesNotContain(Passphrase,error.ToString());
        var path=Assert.Single(root.GetFiles()).FullName;
        var bytes=File.ReadAllBytes(path);
        bytes[^1]^=1;
        File.WriteAllBytes(path,bytes);
        Assert.Null(await vault.UnlockAsync(Deny));
        await Assert.ThrowsAsync<CloudException>(()=>vault.UnlockAsync(Allow));
        Assert.Null(await vault.UnlockAsync(()=>{vault.Remove();return Allow();}));
    }

    [Fact]
    public async Task AppMarkerRequiresAnExistingUnchangedPinAndCannotStoreThePin()
    {
        using var store=new Store(Path.Combine(root.FullName,"synthetic.db"));
        var app=HelloUnlock.ForApp(store);
        Assert.False(await app.EnrollAsync("enabled",Allow));
        store.SetPin("","4321");
        await Assert.ThrowsAsync<CloudException>(()=>app.EnrollAsync("4321",Allow));
        Assert.True(await app.EnrollAsync("enabled",Allow));
        Assert.Null(await app.UnlockAsync(Deny));
        Assert.Equal("enabled",await HelloUnlock.ForApp(store).UnlockAsync(Allow));
        Assert.Null(await app.UnlockAsync(()=>{store.SetPin("4321","9876");return Allow();}));
        Assert.False(app.Enrolled);
        Assert.Null(await HelloUnlock.ForApp(store).UnlockAsync(Allow));
        Assert.True(await app.EnrollAsync("enabled",Allow));
        store.SetPin("9876","");
        Assert.False(app.Enrolled);
        Assert.Null(await app.UnlockAsync(Allow));
        app.Remove();
        Assert.False(store.HasPin);
    }
}
