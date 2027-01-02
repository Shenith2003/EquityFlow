using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using EquityFlow;

namespace EquityFlow.Tests;

public sealed class ReleaseTests
{
    static readonly Version Current=new(1,2,0,0);
    static readonly byte[] Fixture=[3,12,39,0,99,1];
    static readonly AppRelease Next=new(new Version(1,2,1),Fixture.Length,Convert.ToHexString(SHA256.HashData(Fixture)));

    static string Metadata(string tag="v1.2.1",bool draft=false,bool preview=false,string? url=null,
        int? length=null,string? digest=null,int assets=1)
    {
        var file=new
        {
            name=AppRelease.Installer,
            state="uploaded",
            size=length??Fixture.Length,
            digest=digest??"sha256:"+Next.Sha256.ToLowerInvariant(),
            browser_download_url=url??Next.Download
        };
        return JsonSerializer.Serialize(new{tag_name=tag,draft,prerelease=preview,assets=Enumerable.Repeat(file,assets)});
    }

    [Fact]
    public void OnlyANewerStableReleaseWithOneProjectInstallerIsEligible()
    {
        Assert.Equal(Next,ReleaseClient.Parse(Metadata(),Current));
        Assert.Null(ReleaseClient.Parse(Metadata("v1.2.0"),Current));
        Assert.Null(ReleaseClient.Parse(Metadata("v1.1.9"),Current));
        Assert.Null(ReleaseClient.Parse(Metadata(preview:true),Current));
        Assert.Null(ReleaseClient.Parse(Metadata(draft:true),Current));
        foreach(var metadata in new[]{
            Metadata("v1.2.3-alpha"),Metadata("v01.2.2"),Metadata("v1.2.65536"),
            Metadata(url:Next.Download+"?redirect=https://example.test"),
            Metadata(url:Next.Download.Replace("github.com","github.com.example.test")),
            Metadata(assets:2),Metadata(assets:0),Metadata(length:0),Metadata(length:int.MaxValue),
            Metadata(digest:"md5:"+Next.Sha256),Metadata(digest:"sha256:invalid")})
            Assert.Throws<InvalidDataException>(()=>ReleaseClient.Parse(metadata,Current));
    }

    sealed class Server(Func<HttpRequestMessage,HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Assert.Equal(HttpMethod.Get,request.Method);
            Assert.Null(request.Content);
            Assert.Null(request.Headers.Authorization);
            Assert.False(request.Headers.Contains("Cookie"));
            return Task.FromResult(responder(request));
        }
    }

    static string NewPath()=>Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".msi");

    [Fact]
    public async Task PublicFetchFollowsGitHubAssetRedirectAndDoesNotOverwriteFiles()
    {
        const string redirect="https://release-assets.githubusercontent.com/github-production-release-asset/fixture";
        using var client=new ReleaseClient(new Server(r=>r.RequestUri!.AbsoluteUri switch
        {
            "https://api.github.com/repos/Shenith2003/EquityFlow/releases/latest"=>new(){Content=new StringContent(Metadata())},
            var url when url==Next.Download=>new(HttpStatusCode.Found){Headers={Location=new Uri(redirect)}},
            redirect=>new(){Content=new ByteArrayContent(Fixture)},
            _=>throw new InvalidOperationException("Unexpected request")
        }));
        Assert.Equal(Next,await client.Latest(Current,default));
        var path=NewPath();
        try
        {
            await client.Download(Next,path,default);
            Assert.Equal(Fixture,File.ReadAllBytes(path));
            Assert.Throws<InvalidDataException>(()=>ReleaseInstaller.HoldVerified(path,Next).Dispose());
            await Assert.ThrowsAsync<IOException>(()=>client.Download(Next,path,default));
            Assert.Equal(Fixture,File.ReadAllBytes(path));
        }
        finally{File.Delete(path);}
    }

    [Fact]
    public async Task InvalidDownloadsNeverLeaveAnInstaller()
    {
        foreach(var reply in new Func<HttpResponseMessage>[]{
            ()=>new(){Content=new ByteArrayContent([4,12,39,0,99,1])},
            ()=>new(){Content=new ByteArrayContent([4,12])},
            ()=>new(){Content=new ByteArrayContent([4,12,39,0,99,1,2])},
            ()=>new(HttpStatusCode.Found){Headers={Location=new Uri("https://github.com.evil.test/fixture")}},
            ()=>new(HttpStatusCode.Found){Headers={Location=new Uri("http://github.com/fixture")}},
            ()=>new(HttpStatusCode.Found){Headers={Location=new Uri("https://github.com/fixture")}},
            ()=>new(HttpStatusCode.InternalServerError)})
        {
            using var client=new ReleaseClient(new Server(r=>reply()));
            string path=NewPath();
            await Assert.ThrowsAsync<InvalidDataException>(()=>client.Download(Next,path,default));
            Assert.False(File.Exists(path));
        }
    }

    [Fact]
    public async Task UnpublishedOfflineAndCancelledCasesAreDistinct()
    {
        using var missing=new ReleaseClient(new Server(_=>new(HttpStatusCode.NotFound)));
        Assert.Null(await missing.Latest(Current,default));
        using var outage=new ReleaseClient(new Server(_=>new(HttpStatusCode.ServiceUnavailable)));
        await Assert.ThrowsAsync<IOException>(()=>outage.Latest(Current,default));
        using var cancelled=new CancellationTokenSource();
        cancelled.Cancel();
        var path=NewPath();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>missing.Download(Next,path,cancelled.Token));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void VerifyLocalReleaseInstallerWithoutRunningItsActions()
    {
        var path=Environment.GetEnvironmentVariable("EQUITYFLOW_MSI_TEST");
        if(string.IsNullOrEmpty(path))return;
        var version=Version.Parse(Environment.GetEnvironmentVariable("EQUITYFLOW_MSI_VERSION")??"1.4.0");
        AppRelease release;
        using(var file=File.OpenRead(path))
            release=new(version,file.Length,Convert.ToHexString(SHA256.HashData(file)));
        using(var check=ReleaseInstaller.HoldVerified(path,release))
        {
            Assert.Throws<IOException>(()=>new FileStream(path,FileMode.Open,FileAccess.Write).Dispose());
        }
        Assert.Throws<InvalidDataException>(()=>ReleaseInstaller.HoldVerified(path,release with{Version=new Version(0,1,0)}).Dispose());
        Assert.Throws<InvalidDataException>(()=>ReleaseInstaller.HoldVerified(path,release with{Sha256=new string('0',64)}).Dispose());
    }
}
