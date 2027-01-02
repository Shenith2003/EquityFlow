using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace EquityFlow.Tests;

// No Google account, developer configuration or portfolio files. Only the temporary localhost
// browser callback uses a real socket. Every provider request goes through a mock handler.
public sealed class GoogleDriveTests
{
    const string Revision = "equityflow-v1-001.snapshot";
    const string Folder = "appDataFolder";

    sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> handle) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct) => handle(request,ct);
    }
    static HttpResponseMessage Json(object value,HttpStatusCode status=HttpStatusCode.OK) =>
        new(status) { Content=new StringContent(JsonSerializer.Serialize(value),Encoding.UTF8,"application/json") };
    static Dictionary<string,string> Parse(string query) => query.TrimStart('?').Split('&')
        .Select(p=>p.Split('=',2)).ToDictionary(p=>WebUtility.UrlDecode(p[0]),p=>WebUtility.UrlDecode(p[1]));

    sealed class Fixture : IDisposable
    {
        public readonly DirectoryInfo Root=Directory.CreateTempSubdirectory("EquityFlow-GoogleTest-");
        public readonly GoogleIdentity Auth;
        internal const string Client="12345-equityflow-test.apps.googleusercontent.com";
        public string Subject="sample-001";
        public bool Verified=true;
        public string Scope="https://www.googleapis.com/auth/userinfo.email openid "+GoogleIdentity.DriveScope;
        public int BrowserVisits,Refreshes,Revocations;
        public bool OfflineRevoke;
        public string Challenge="";
        public string Redirect="";
        public Task? Callback;
        public Func<HttpRequestMessage,Task<HttpResponseMessage>> Drive = _=>throw new InvalidOperationException("Unexpected HTTP request.");
        public Fixture(bool builtIn=false)
        {
            Auth=Identity(builtIn);
            if(!builtIn)Import(Client);
        }
        public GoogleIdentity Identity(bool bundled) =>
            new(Root.FullName,()=>new Handler(Request),OpenBrowser,
                bundled?new GoogleIdentity.Client(Client,"synthetic-desktop-value"):null);
        public void Import(string id)
        {
            var file=Path.Combine(Root.FullName,"test.json");
            File.WriteAllText(file,JsonSerializer.Serialize(new {installed=new{
                client_id=id,client_secret="synthetic-desktop-value",redirect_uris=new[]{"http://localhost"},
                auth_uri="https://invalid.example",token_uri="https://invalid.example"
            }}));
            try { Auth.Configure(file); }
            finally { File.Delete(file); }
        }
        public void Dispose()=>Root.Delete(true);

        public async Task<GoogleDrive> Open(bool force=false)
        {
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var api=await Auth.ConnectAsync(force,deadline.Token);
            if(Callback!=null)await Callback;
            return api;
        }

        void OpenBrowser(Uri uri)
        {
            BrowserVisits++;
            Assert.Equal("https://accounts.google.com/o/oauth2/v2/auth",uri.GetLeftPart(UriPartial.Path));
            var parameters=Parse(uri.Query);
            Assert.Equal(Client,parameters["client_id"]);
            Assert.Equal("code",parameters["response_type"]);
            Assert.Equal("S256",parameters["code_challenge_method"]);
            Assert.Equal("openid email "+GoogleIdentity.DriveScope,parameters["scope"]);
            Assert.Equal("offline",parameters["access_type"]);
            Assert.DoesNotContain("synthetic-desktop-value",uri.AbsoluteUri);
            Assert.False(parameters.ContainsKey("code_verifier"));
            Assert.True(parameters["state"].Length>=43);
            Challenge=parameters["code_challenge"];
            Redirect=parameters["redirect_uri"];
            Assert.Equal("127.0.0.1",new Uri(Redirect).Host);
            Callback=ReturnCode(Redirect,parameters["state"]);
        }

        static async Task ReturnCode(string redirect,string state)
        {
            using var browser=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false})
                {Timeout=TimeSpan.FromSeconds(10)};
            using var other=await browser.GetAsync(redirect+"?state=other&code=test");
            Assert.Equal(HttpStatusCode.BadRequest,other.StatusCode);
            using var valid=await browser.GetAsync(redirect+"?state="+state+"&code=demo%2Fcode");
            Assert.Equal(HttpStatusCode.OK,valid.StatusCode);
            Assert.True(valid.Headers.CacheControl?.NoStore);
            Assert.DoesNotContain("demo",await valid.Content.ReadAsStringAsync());
        }

        async Task<HttpResponseMessage> Request(HttpRequestMessage req,CancellationToken ct)
        {
            var uri=req.RequestUri!;
            Assert.Equal("https",uri.Scheme);
            Assert.True(req.Headers.CacheControl?.NoStore);
            if(uri.Host=="oauth2.googleapis.com")
            {
                var form=Parse(await req.Content!.ReadAsStringAsync(ct));
                Assert.Null(req.Headers.Authorization);
                Assert.Equal(HttpMethod.Post,req.Method);
                if(uri.AbsolutePath=="/revoke")
                {
                    Revocations++;
                    Assert.Equal("test-refresh",form["token"]);
                    if(OfflineRevoke)throw new HttpRequestException("test-refresh");
                    return Json(new{});
                }
                Assert.Equal("/token",uri.AbsolutePath);
                Assert.Equal(Client,form["client_id"]);
                Assert.Equal("synthetic-desktop-value",form["client_secret"]);
                if(form["grant_type"]=="authorization_code")
                {
                    Assert.Equal(Redirect,form["redirect_uri"]);
                    Assert.Equal("demo/code",form["code"]);
                    string hash=Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"])))
                        .Replace('+','-').Replace('/','_').TrimEnd('=');
                    Assert.Equal(Challenge,hash);
                    return Json(new{ access_token="test-access",token_type="Bearer",expires_in=3600,refresh_token="test-refresh",scope=Scope });
                }
                Refreshes++;
                Assert.Equal("refresh_token",form["grant_type"]);
                Assert.Equal("test-refresh",form["refresh_token"]);
                return Json(new{access_token="test-access",token_type="Bearer",expires_in=3600,scope=Scope});
            }
            Assert.Equal("Bearer test-access",req.Headers.Authorization?.ToString());
            if(uri.AbsoluteUri=="https://openidconnect.googleapis.com/v1/userinfo")
                return Json(new{sub=Subject,email=Subject+"@test.example",email_verified=Verified});
            Assert.Equal("www.googleapis.com",uri.Host);
            return await Drive(req);
        }
    }

    [Fact]
    public async Task FreshInstallSignsInAndRefreshesWithoutImportingAnyClientFile()
    {
        using var f=new Fixture(builtIn:true);
        Assert.True(f.Auth.Configured && f.Auth.UsesBuiltInClient);
        Assert.Empty(f.Root.GetFiles());
        using var first=await f.Open();
        Assert.Equal("session-v1.dpapi",Assert.Single(f.Root.GetFiles()).Name);
        Assert.Throws<GoogleDriveException>(()=>f.Import("12345-other.apps.googleusercontent.com"));
        var restarted=f.Identity(true);
        using var next=await restarted.ConnectAsync(false,default);
        Assert.Equal(first.AccountId,next.AccountId);
        Assert.Equal(1,f.BrowserVisits);
        Assert.Equal(1,f.Refreshes);
        await next.SignOutAsync(default);
        Assert.Empty(f.Root.GetFiles());
        Assert.True(restarted.Configured);
        Assert.False(restarted.HasSession);
    }

    [Fact]
    public async Task UpgradeKeepsTheImportedClientAndDoesNotResetSignedInUsers()
    {
        using var f=new Fixture();
        using var first=await f.Open();
        var upgraded=new GoogleIdentity(f.Root.FullName,builtIn:
            new GoogleIdentity.Client("56789-different.apps.googleusercontent.com","synthetic"));
        Assert.True(upgraded.HasBuiltInClient && upgraded.HasSession && !upgraded.UsesBuiltInClient);
        Assert.Throws<GoogleDriveException>(()=>upgraded.UseBuiltInClient());
        await first.SignOutAsync(default);
        upgraded.UseBuiltInClient();
        Assert.True(upgraded.UsesBuiltInClient);
        Assert.False(upgraded.HasSession);
        Assert.Empty(f.Root.GetFiles());
        Assert.False(f.Auth.Configured);
        Assert.Throws<GoogleDriveException>(()=>f.Auth.UseBuiltInClient());
    }

    [Fact]
    public async Task UnreadableOverrideAndMismatchedGrantsCannotFallBackToThePublicProject()
    {
        using var f=new Fixture(builtIn:true);
        using var api=await f.Open();
        var different=new GoogleIdentity(f.Root.FullName,builtIn:
            new GoogleIdentity.Client("56789-other.apps.googleusercontent.com","synthetic"));
        await Assert.ThrowsAsync<GoogleDriveException>(()=>different.ConnectAsync(false,default));
        File.WriteAllText(Path.Combine(f.Root.FullName,"desktop-v1.dpapi"),"broken");
        Assert.False(f.Auth.UsesBuiltInClient);
        await Assert.ThrowsAsync<GoogleDriveException>(()=>f.Open());
        Assert.Equal(1,f.BrowserVisits);
        Assert.Equal(0,f.Refreshes);
    }

    [Fact]
    public void DesktopResourceAcceptsOnlyAnInstalledAppIdentifierAndOneValue()
    {
        static GoogleIdentity.Client? ParseClient(string s) =>
            GoogleIdentity.ParseBuiltIn(new MemoryStream(Encoding.UTF8.GetBytes(s)));
        string demo=Fixture.Client+"\nsynthetic-desktop-value";
        var client=ParseClient(demo);
        Assert.NotNull(client);
        Assert.Equal(Fixture.Client,client.Id);
        Assert.DoesNotContain("synthetic",client.ToString());
        foreach(string invalid in new[]{"",Fixture.Client,Fixture.Client+"\n ","bad\nvalue",demo+"\nother",demo+"\u0000",
            "{\"web\":{}}",new string('x',2049)})
            Assert.Null(ParseClient(invalid));
    }

    [Fact]
    public async Task DesktopPkceRefreshAndRevokeProtectLocalCredentials()
    {
        using var f=new Fixture();
        Assert.True(f.Auth.Configured);
        Assert.False(f.Auth.HasSession);
        using (var api=await f.Open())
        {
            Assert.Equal("sample-001",api.AccountId);
            Assert.Equal("sample-001@test.example",api.Email);
            Assert.True(f.Auth.HasSession);
            Assert.Equal(2,f.Root.GetFiles("*.dpapi").Length);
            foreach(var file in f.Root.GetFiles())
            {
                string stored=Encoding.UTF8.GetString(File.ReadAllBytes(file.FullName));
                Assert.DoesNotContain("test-refresh",stored);
                Assert.DoesNotContain("test-access",stored);
                Assert.DoesNotContain("synthetic-desktop-value",stored);
                Assert.DoesNotContain("sample-001",stored);
            }
        }
        using var next=await f.Open();
        Assert.Equal(1,f.BrowserVisits);
        Assert.Equal(1,f.Refreshes);
        await next.SignOutAsync(default);
        Assert.False(f.Auth.HasSession);
        Assert.True(f.Auth.Configured);
        Assert.Equal(1,f.Revocations);
    }

    [Fact]
    public async Task StaleSignOutCannotClearHelloForAnotherUserAndOfflineSignOutClearsOnlyCurrentUser()
    {
        using var f=new Fixture(builtIn:true);
        using var first=await f.Open();
        var previous=HelloUnlock.ForDrive(first);
        Assert.True(await previous.EnrollAsync("first sample passphrase",()=>Task.FromResult(true)));
        Assert.Single(Directory.GetFiles(Path.Combine(f.Root.FullName,"Hello")));
        f.Subject="sample-002";
        using var second=await f.Open(true);
        var current=HelloUnlock.ForDrive(second);
        Assert.False(current.Enrolled);
        Assert.True(await current.EnrollAsync("second sample passphrase",()=>Task.FromResult(true)));
        await first.SignOutAsync(default);
        Assert.True(current.Enrolled);
        f.OfflineRevoke=true;
        await Assert.ThrowsAsync<GoogleDriveException>(()=>second.SignOutAsync(default));
        Assert.False(current.Enrolled);
        Assert.False(f.Auth.HasSession);
        Assert.True(previous.Enrolled);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ForgetOnDeviceRemovesHelloOnlyForTheIdentifiableGrant(bool damaged)
    {
        using var f=new Fixture();
        using var api=await f.Open();
        var vault=HelloUnlock.ForDrive(api);
        Assert.True(await vault.EnrollAsync("temporary sample only",()=>Task.FromResult(true)));
        if(damaged)File.WriteAllText(Path.Combine(f.Root.FullName,"session-v1.dpapi"),"broken");
        f.Auth.ForgetOnDevice();
        f.Auth.ForgetOnDevice();
        Assert.False(f.Auth.HasSession);
        Assert.Equal(damaged,vault.Enrolled);
        Assert.Equal(0,f.Revocations);
    }

    [Fact]
    public async Task WrongSubjectCannotCrossARefreshAndSwitchInvalidatesTheOldClient()
    {
        using var f=new Fixture();
        using var first=await f.Open();
        f.Subject="sample-002";
        await Assert.ThrowsAsync<GoogleDriveException>(()=>f.Open());
        using var second=await f.Open(true);
        Assert.Equal(f.Subject,second.AccountId);
        await Assert.ThrowsAsync<GoogleDriveException>(()=>first.ListAsync(default));
        await first.SignOutAsync(default);
        Assert.True(f.Auth.HasSession);
        Assert.Equal(0,f.Revocations);
        f.OfflineRevoke=true;
        var error=await Assert.ThrowsAsync<GoogleDriveException>(()=>second.SignOutAsync(default));
        Assert.False(f.Auth.HasSession);
        Assert.DoesNotContain("test-refresh",error.ToString());
    }

    [Fact]
    public async Task RejectUnverifiedEmailUnrelatedScopesAndWrongClientFiles()
    {
        using var f=new Fixture{Verified=false};
        string file=Path.Combine(f.Root.FullName,"invalid.json");
        foreach(string json in new[]{"{}","{\"web\":{}}","{\"installed\":{\"client_id\":\"invalid\"}}"})
        {
            File.WriteAllText(file,json);
            Assert.Throws<GoogleDriveException>(()=>f.Auth.Configure(file));
        }
        await Assert.ThrowsAsync<GoogleDriveException>(()=>f.Open());
        f.Verified=true;
        f.Scope+=" https://www.googleapis.com/auth/drive";
        await Assert.ThrowsAsync<GoogleDriveException>(()=>f.Open());
        Assert.False(f.Auth.HasSession);
        Assert.Null(GoogleIdentity.ParseCallback("GET /?state=1&code=a HTTP/1.1\r\nHost: attacker\r\n\r\n","localhost","1"));
        Assert.Null(GoogleIdentity.ParseCallback("GET /?state=1&state=2&code=a HTTP/1.1\r\nHost: localhost\r\n\r\n","localhost","1"));
        Assert.Equal("",GoogleIdentity.ParseCallback("GET /?state=1&error=denied HTTP/1.1\r\nHost: localhost\r\n\r\n","localhost","1"));
    }

    [Fact]
    public async Task OnlyPrivateEquityFlowFilesAreAvailableForReadOrRetention()
    {
        using var f=new Fixture();
        using var api=await f.Open();
        int pages=0,deletes=0;
        f.Drive=req=>
        {
            string path=req.RequestUri!.AbsolutePath;
            var query=req.RequestUri.Query;
            if(path.EndsWith("/about",StringComparison.Ordinal))
                return Task.FromResult(Json(new{storageQuota=new{usage="1073741824",limit="2147483648"}}));
            if(path.EndsWith("/files",StringComparison.Ordinal))
            {
                pages++;
                var items=Parse(query);
                Assert.Equal(Folder,items["spaces"]);
                Assert.Contains("equityflow-v1-",items["q"]);
                if(pages==1)return Task.FromResult(Json(new{nextPageToken="next+token",
                    files=new[]{new{id="other",name="moneyflow-v1-000",size="3"}}}));
                Assert.Equal("next+token",items["pageToken"]);
                return Task.FromResult(Json(new{files=new[]{new{id="allowed",name=Revision,size="3"}}}));
            }
            Assert.EndsWith("/files/allowed",path);
            if(req.Method==HttpMethod.Delete){deletes++;return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));}
            if(query=="?alt=media")return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent([7,8,9])});
            return Task.FromResult(Json(new{name=Revision,size="3",spaces=new[]{Folder}}));
        };
        Assert.Equal("1 GiB used of 2 GiB",await api.StorageInfoAsync(default));
        var listed=Assert.Single(await api.ListAsync(default));
        Assert.Equal(2,pages);
        Assert.Equal(Revision,listed.Name);
        await Assert.ThrowsAsync<GoogleDriveException>(()=>api.ReadAsync("other",default));
        await Assert.ThrowsAsync<GoogleDriveException>(()=>api.DeleteAsync("other",default));
        Assert.Equal(new byte[]{7,8,9},await api.ReadAsync(listed.Id,default));
        await api.DeleteAsync(listed.Id,default);
        Assert.Equal(1,deletes);
    }

    [Fact]
    public async Task LostUploadAcknowledgementReusesGeneratedIdAndChecksEarlierBytes()
    {
        using var f=new Fixture();
        using var api=await f.Open();
        byte[] bytes=[1,2,3];
        int reserved=0,uploads=0;
        f.Drive=async req=>
        {
            if(req.RequestUri!.AbsolutePath.EndsWith("/generateIds",StringComparison.Ordinal))
            {
                reserved++;
                Assert.Equal(Folder,Parse(req.RequestUri.Query)["space"]);
                return Json(new{ids=new[]{"stable-id"}});
            }
            if(req.Method==HttpMethod.Post)
            {
                uploads++;
                var body=Assert.IsType<MultipartContent>(req.Content);
                Assert.Equal("multipart/related",body.Headers.ContentType?.MediaType);
                using var meta=JsonDocument.Parse(await body.First().ReadAsStringAsync());
                Assert.Equal(Folder,meta.RootElement.GetProperty("parents")[0].GetString());
                Assert.Equal("stable-id",meta.RootElement.GetProperty("id").GetString());
                Assert.Equal(Revision,meta.RootElement.GetProperty("name").GetString());
                Assert.Equal(bytes,await body.Last().ReadAsByteArrayAsync());
                if(uploads==1)throw new HttpRequestException("sensitive developer detail");
                return Json(new{},HttpStatusCode.Conflict);
            }
            Assert.EndsWith("/files/stable-id",req.RequestUri.AbsolutePath);
            if(req.RequestUri.Query=="?alt=media")
                return new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(bytes)};
            return Json(new{name=Revision,size="3",spaces=new[]{Folder}});
        };
        var error=await Assert.ThrowsAsync<GoogleDriveException>(()=>api.CreateAsync(Revision,bytes,default));
        Assert.DoesNotContain("developer detail",error.ToString());
        await Assert.ThrowsAsync<GoogleDriveException>(()=>api.CreateAsync(Revision,[9],default));
        Assert.Equal("stable-id",await api.CreateAsync(Revision,bytes,default));
        Assert.Equal(1,reserved);
        Assert.Equal(2,uploads);
    }

    [Fact]
    public async Task LargeUploadsNeverSendBearerToAnUnexpectedSessionUrl()
    {
        using var f=new Fixture();
        using var api=await f.Open();
        bool bad=true;
        int chunks=0;
        f.Drive=req=>
        {
            if(req.Method==HttpMethod.Get)return Task.FromResult(Json(new{ids=new[]{"big-id"}}));
            if(req.Method==HttpMethod.Post)
            {
                Assert.Contains("uploadType=resumable",req.RequestUri!.Query);
                var init=new HttpResponseMessage(HttpStatusCode.OK);
                init.Headers.Location=new Uri("https://"+(bad?"unrelated.example":"www.googleapis.com")+"/upload/drive/v3/files?uploadType=resumable&upload_id=abc");
                return Task.FromResult(init);
            }
            Assert.Equal(HttpMethod.Put,req.Method);
            chunks++;
            if(chunks==1)
            {
                Assert.Equal("bytes 0-8388607/9437184",req.Content!.Headers.ContentRange?.ToString());
                var partial=new HttpResponseMessage((HttpStatusCode)308);
                partial.Headers.TryAddWithoutValidation("Range","bytes=0-8388607");
                return Task.FromResult(partial);
            }
            Assert.Equal("bytes 8388608-9437183/9437184",req.Content!.Headers.ContentRange?.ToString());
            return Task.FromResult(Json(new{id="big-id"}));
        };
        byte[] payload=new byte[9*1024*1024];
        await Assert.ThrowsAsync<GoogleDriveException>(()=>api.CreateAsync(Revision,payload,default));
        Assert.Equal(0,chunks);
        bad=false;
        Assert.Equal("big-id",await api.CreateAsync(Revision,payload,default));
        Assert.Equal(2,chunks);
    }

    [Theory]
    [InlineData("storageQuotaExceeded","storage is full")]
    [InlineData("userRateLimitExceeded","quota reached")]
    [InlineData("forbidden","access denied")]
    public async Task DriveErrorsAreActionableAndSanitized(string reason,string summary)
    {
        using var f=new Fixture();
        using var api=await f.Open();
        f.Drive=_=>Task.FromResult(Json(new{error=new{message="private diagnostics",errors=new[]{new{reason}}}},HttpStatusCode.Forbidden));
        var error=await Assert.ThrowsAsync<GoogleDriveException>(()=>api.ListAsync(default));
        Assert.Contains(summary,error.Message);
        Assert.DoesNotContain("private diagnostics",error.ToString());
    }
}
