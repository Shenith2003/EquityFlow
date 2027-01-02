using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

[assembly: InternalsVisibleTo("Tests")]
[assembly: InternalsVisibleTo("EquityFlow")]

namespace EquityFlow;

public sealed class GoogleDriveException(string message) : CloudException(message);

public sealed partial class GoogleDrive : ICloudRemote, IDisposable
{
    static readonly GoogleIdentity Desktop = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EquityFlow","Google"),
        builtIn: GoogleIdentity.BundledClient());
    public static bool HasBuiltInClient => Desktop.HasBuiltInClient;
    public static bool UsesBuiltInClient => Desktop.UsesBuiltInClient;
    public static void UseBuiltInClient() => Desktop.UseBuiltInClient();
    public static bool Configured => Desktop.Configured;
    public static bool HasSession => Desktop.HasSession;
    public static void ForgetOnDevice()=>Desktop.ForgetOnDevice();
    public static void Configure(string jsonFilePath) => Desktop.Configure(jsonFilePath);
    public static Task<GoogleDrive> SignInAsync(bool switchAccount, CancellationToken ct) =>
        Desktop.ConnectAsync(switchAccount, ct);

    readonly GoogleIdentity identity;
    readonly GoogleIdentity.Client client;
    readonly HttpClient http;
    readonly SemaphoreSlim operation = new(1);
    GoogleIdentity.Grant? grant;
    string access = "";
    DateTimeOffset expires;
    bool disposed;
    public string AccountId { get; private set; } = "";
    public string Email { get; private set; } = "";
    internal HelloUnlock QuickUnlock => identity.QuickUnlock(client.Id,AccountId);

    internal GoogleDrive(GoogleIdentity identity, GoogleIdentity.Client client, HttpMessageHandler handler)
    {
        this.identity = identity;
        this.client = client;
        http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("EquityFlow-Windows");
        http.DefaultRequestHeaders.CacheControl = new() { NoCache = true, NoStore = true };
    }

    internal async Task AuthenticateAsync(GoogleIdentity.Grant? previous, CancellationToken ct)
    {
        var form = new Dictionary<string,string> { ["client_id"] = client.Id };
        if (client.Secret.Length != 0) form["client_secret"] = client.Secret;
        if (previous == null)
        {
            var flow = await identity.AuthorizeAsync(client.Id,ct).ConfigureAwait(false);
            form["code"] = flow.Code;
            form["code_verifier"] = flow.Verifier;
            form["redirect_uri"] = flow.Redirect;
            form["grant_type"] = "authorization_code";
        }
        else
        {
            form["grant_type"] = "refresh_token";
            form["refresh_token"] = previous.Refresh;
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        using var exchange = new HttpRequestMessage(HttpMethod.Post,"https://oauth2.googleapis.com/token")
            { Content = new FormUrlEncodedContent(form) };
        using var tokens = await SendAsync(exchange,timeout.Token).ConfigureAwait(false);
        if (!tokens.IsSuccessStatusCode)
            throw new GoogleDriveException("Google access expired or was denied. Choose a new sign-in and select the same account.");
        var result = await ParseJsonAsync(tokens,timeout.Token).ConfigureAwait(false);
        string token = result.GetProperty("access_token").GetString() ?? "";
        int seconds = result.GetProperty("expires_in").GetInt32();
        string refresh = result.TryGetProperty("refresh_token", out var r) ? r.GetString() ?? "" : previous?.Refresh ?? "";
        if (token.Length == 0 || seconds <= 0 || refresh.Length == 0 ||
            !string.Equals(result.GetProperty("token_type").GetString(), "Bearer", StringComparison.OrdinalIgnoreCase))
            throw new GoogleDriveException("Google did not grant offline access. Sign in again and allow the requested permissions.");
        if (result.TryGetProperty("scope", out var scopes))
        {
            var granted = (scopes.GetString() ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
            if (!granted.Contains(GoogleIdentity.DriveScope) || !granted.Contains("openid") ||
                !granted.Overlaps(["email","https://www.googleapis.com/auth/userinfo.email"]) ||
                !granted.IsSubsetOf([GoogleIdentity.DriveScope,"openid","email","https://www.googleapis.com/auth/userinfo.email"]))
                throw new GoogleDriveException("Unexpected Google permissions. Use a dedicated EquityFlow desktop client and allow email and private app data.");
        }

        // The access token comes directly from Google's TLS token endpoint. Obtain the verified
        // identity associated with that exact bearer token, never claims from a browser or local JWT.
        using var who = new HttpRequestMessage(HttpMethod.Get,"https://openidconnect.googleapis.com/v1/userinfo");
        who.Headers.Authorization = new("Bearer", token);
        using var profile = await SendAsync(who,timeout.Token).ConfigureAwait(false);
        if (!profile.IsSuccessStatusCode) throw new GoogleDriveException("Google could not confirm this account. Sign in again.");
        var user = await ParseJsonAsync(profile,timeout.Token).ConfigureAwait(false);
        string subject = user.GetProperty("sub").GetString() ?? "";
        string email = user.GetProperty("email").GetString() ?? "";
        if (!Regex.IsMatch(subject, @"\A[A-Za-z0-9._-]{1,255}\z") || !user.GetProperty("email_verified").GetBoolean()
            || !email.Contains('@') || email.Any(char.IsControl) || previous != null && previous.Subject != subject)
            throw new GoogleDriveException("Google account identity was not verified. No data was opened.");
        timeout.Token.ThrowIfCancellationRequested();
        var next = new GoogleIdentity.Grant(client.Id, subject, refresh, previous?.Id ?? Guid.NewGuid().ToString("N"));
        identity.Persist(client, previous, next);
        grant = next;
        AccountId = subject;
        Email = email;
        access = token;
        expires = DateTimeOffset.UtcNow.AddSeconds(Math.Min(seconds,3600) - 90);
    }

    public async Task SignOutAsync(CancellationToken ct)
    {
        // Clear the local refresh token even when the remote revocation is cancelled or offline.
        await operation.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            if (disposed || grant == null) return;
            var old = grant;
            if (!identity.Forget(old)) return;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var revoke = new HttpRequestMessage(HttpMethod.Post,"https://oauth2.googleapis.com/revoke") {
                Content = new FormUrlEncodedContent(new Dictionary<string,string>{{"token",old.Refresh}})
            };
            try
            {
                using var reply = await SendAsync(revoke,timeout.Token).ConfigureAwait(false);
                if (reply.IsSuccessStatusCode) return;
            }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or GoogleDriveException) { }
            throw new GoogleDriveException("Signed out on this PC. Revocation could not be confirmed. Remove EquityFlow from your Google Account connections.");
        }
        finally { Dispose(); operation.Release(); }
    }

    public void Dispose()
    {
        disposed = true;
        grant = null;
        access = Email = "";
        http.Dispose();
    }
}

internal sealed class GoogleIdentity
{
    internal const string DriveScope = "https://www.googleapis.com/auth/drive.appdata";
    internal sealed record Client(string Id, string Secret)
    {
        public override string ToString() => "Google desktop client";
    }
    internal sealed record Grant(string Client, string Subject, string Refresh, string Id)
    {
        public override string ToString() => "Google session";
    }

    readonly string folder;
    readonly Client? builtIn;
    readonly Func<HttpMessageHandler> handler;
    readonly Action<Uri> browser;
    readonly Lock vault = new();
    readonly SemaphoreSlim signIn = new(1);
    const string ClientName = "desktop-v1.dpapi";
    const string SessionName = "session-v1.dpapi";

    internal GoogleIdentity(string folder, Func<HttpMessageHandler>? handler=null, Action<Uri>? browser=null,
        Client? builtIn=null)
    {
        this.folder = folder;
        this.builtIn = builtIn;
        this.handler = handler ?? (() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        this.browser = browser ?? (uri => Process.Start(new ProcessStartInfo(uri.AbsoluteUri){ UseShellExecute=true })?.Dispose());
    }
    // An installed-app identity is public. The resource contains just the two desktop
    // protocol fields. It never supplies a user session, scopes, endpoints or account.
    internal static Client? BundledClient()
    {
        using var resource = typeof(GoogleIdentity).Assembly.GetManifestResourceStream("EquityFlow.GoogleDesktop");
        return resource == null ? null : ParseBuiltIn(resource);
    }
    static bool ValidId(string id) =>
        Regex.IsMatch(id,@"\A[0-9]+-[a-zA-Z0-9_-]+\.apps\.googleusercontent\.com\z");
    internal static Client? ParseBuiltIn(Stream resource)
    {
        if(resource.Length is 0 or > 2048)return null;
        using var reader=new StreamReader(resource,Encoding.UTF8,leaveOpen:true);
        var id=reader.ReadLine();
        var value=reader.ReadLine();
        if(id==null || !ValidId(id) || value==null ||
            !Regex.IsMatch(value,@"\A[a-zA-Z0-9_-]{8,200}\z") || reader.ReadLine()!=null)return null;
        return new Client(id,value);
    }
    internal bool HasBuiltInClient => builtIn != null;
    bool HasOverride => File.Exists(Path.Combine(folder,ClientName));
    internal bool UsesBuiltInClient => HasBuiltInClient && !HasOverride;
    internal bool Configured => HasOverride || HasBuiltInClient;
    // An explicitly imported project must win, including when an old vault is
    // unreadable. Never silently send a user to an empty book in another project.
    Client SelectedClient() => UsesBuiltInClient ? builtIn! : Read<Client>(ClientName);
    internal void UseBuiltInClient()
    {
        lock(vault)
        {
            if(!HasBuiltInClient)throw new GoogleDriveException("This build has no default Google client.");
            if(HasSession)throw new GoogleDriveException("Sign out before changing the Google client.");
            if(HasOverride)File.Delete(Path.Combine(folder,ClientName));
        }
    }
    internal bool HasSession => Configured && File.Exists(Path.Combine(folder,SessionName));
    internal HelloUnlock QuickUnlock(string clientId,string subject) =>
        new(Path.Combine(folder,"Hello"),clientId+"/"+subject);

    internal void ForgetOnDevice()
    {
        lock(vault)
        {
            if(!File.Exists(Path.Combine(folder,SessionName)))return;
            Grant? previous=null;
            try { previous=Read<Grant>(SessionName); }
            catch(GoogleDriveException)
            {
                // A damaged grant can still be forgotten. Never guess which
                // account's quick unlock to remove.
            }
            RemoveGrant(previous);
        }
    }

    void RemoveGrant(Grant? previous)
    {
        if(previous is { Client.Length: > 0, Subject.Length: > 0 } && ValidId(previous.Client) &&
            Regex.IsMatch(previous.Subject,@"\A[A-Za-z0-9._-]{1,255}\z"))
            QuickUnlock(previous.Client,previous.Subject).Remove();
        File.Delete(Path.Combine(folder,SessionName));
    }

    static byte[] Purpose(string name) => Encoding.UTF8.GetBytes("EquityFlow/Google/v1/" + name);
    T Read<T>(string name)
    {
        try
        {
            byte[] data = ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(folder,name)), Purpose(name), DataProtectionScope.CurrentUser);
            try { return JsonSerializer.Deserialize<T>(data) ?? throw new InvalidDataException(); }
            finally { CryptographicOperations.ZeroMemory(data); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException or InvalidDataException)
        {
            throw new GoogleDriveException(name == ClientName ? "Configure a Google desktop client for this Windows user." :
                "This Google session cannot be read. Choose a new Google sign-in.");
        }
    }

    void Write<T>(string name,T value)
    {
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(value);
        try
        {
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder,name);
            string temp = Path.Combine(folder,Guid.NewGuid().ToString("N") + ".dpapi");
            try
            {
                var encrypted = ProtectedData.Protect(data, Purpose(name), DataProtectionScope.CurrentUser);
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(encrypted);
                    stream.Flush(true);
                }
                File.Move(temp,file,true);
            }
            finally { File.Delete(temp); }
        }
        catch (Exception e) when (e is IOException or CryptographicException or UnauthorizedAccessException)
        {
            throw new GoogleDriveException("Windows could not protect this Google login. Check your profile and free disk space.");
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }

    internal void Configure(string path)
    {
        try
        {
            using var input = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            if (input.Length is 0 or > 65536) throw new InvalidDataException();
            using var json = JsonDocument.Parse(input);
            var installed = json.RootElement.GetProperty("installed");
            string id = installed.GetProperty("client_id").GetString() ?? "";
            string secret = installed.TryGetProperty("client_secret", out var s) ? s.GetString() ?? "" : "";
            if (!ValidId(id) ||
                secret.Length > 1024 || secret.Any(char.IsControl) ||
                !installed.GetProperty("redirect_uris").EnumerateArray().Any(r =>
                    Uri.TryCreate(r.GetString(), UriKind.Absolute, out var uri) && uri.IsLoopback && uri.Scheme == "http"))
                throw new InvalidDataException();
            // Endpoint URLs from a downloaded file are deliberately never used.
            lock (vault)
            {
                if (HasSession && SelectedClient().Id != id)
                    throw new GoogleDriveException("Sign out before changing the desktop client. Use the same EquityFlow project on every PC.");
                Write(ClientName,new Client(id,secret));
            }
        }
        catch (GoogleDriveException) { throw; }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or ArgumentException or KeyNotFoundException or InvalidOperationException or UnauthorizedAccessException)
        {
            throw new GoogleDriveException("Select the downloaded JSON for an EquityFlow Google OAuth Desktop app with a loopback redirect.");
        }
    }

    internal async Task<GoogleDrive> ConnectAsync(bool switchAccount,CancellationToken ct)
    {
        await signIn.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var client = SelectedClient();
            Grant? previous = switchAccount || !HasSession ? null : Read<Grant>(SessionName);
            if (previous != null && previous.Client != client.Id)
                throw new GoogleDriveException("This session belongs to a different desktop client. Sign in again.");
            var api = new GoogleDrive(this,client,handler());
            try
            {
                await api.AuthenticateAsync(previous, ct).ConfigureAwait(false);
                return api;
            }
            catch (Exception e)
            {
                api.Dispose();
                if (e is GoogleDriveException || e is OperationCanceledException && ct.IsCancellationRequested) throw;
                throw new GoogleDriveException(e is HttpRequestException or IOException or OperationCanceledException ?
                    "Google is unreachable. Check your network connection and try again." :
                    "Could not complete Google sign-in. Check the desktop client and browser permissions.");
            }
        }
        finally { signIn.Release(); }
    }

    internal void Persist(Client client,Grant? before,Grant after)
    {
        lock (vault)
        {
            if (SelectedClient() != client || before != null && (!HasSession || Read<Grant>(SessionName) != before))
                throw new GoogleDriveException("Google account changed. Reconnect to continue.");
            if (after != before) Write(SessionName,after);
        }
    }
    internal bool IsActive(Grant current)
    {
        lock (vault) return HasSession && Read<Grant>(SessionName) == current;
    }
    internal bool Forget(Grant current)
    {
        lock (vault)
        {
            if (!IsActive(current)) return false;
            try { RemoveGrant(current); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new GoogleDriveException("Windows could not remove this login. Remove EquityFlow from your Google Account connections.");
            }
            return true;
        }
    }

    static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
    internal async Task<(string Code,string Redirect,string Verifier)> AuthorizeAsync(string id,CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        using var server = new TcpListener(IPAddress.Loopback,0) { ExclusiveAddressUse=true };
        server.Start(4);
        string host = server.LocalEndpoint.ToString()!;
        string redirect = "http://" + host + "/";
        string state = Base64Url(RandomNumberGenerator.GetBytes(32));
        string verifier = Base64Url(RandomNumberGenerator.GetBytes(48));
        string challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        using var parameters = new FormUrlEncodedContent(new Dictionary<string,string> {
            ["client_id"]=id, ["redirect_uri"]=redirect, ["response_type"]="code",
            ["scope"]="openid email " + DriveScope, ["state"]=state, ["access_type"]="offline",
            ["prompt"]="select_account consent", ["code_challenge"]=challenge, ["code_challenge_method"]="S256"
        });
        timeout.Token.ThrowIfCancellationRequested();
        browser(new Uri("https://accounts.google.com/o/oauth2/v2/auth?" + await parameters.ReadAsStringAsync(ct).ConfigureAwait(false)));
        while (!timeout.IsCancellationRequested)
        {
            using var connection = await server.AcceptTcpClientAsync(timeout.Token).ConfigureAwait(false);
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
            attempt.CancelAfter(TimeSpan.FromSeconds(4));
            using var stream = connection.GetStream();
            try
            {
                byte[] request = new byte[16384];
                int length=0;
                while (length<request.Length && request.AsSpan(0,length).IndexOf("\r\n\r\n"u8)<0)
                {
                    int n=await stream.ReadAsync(request.AsMemory(length),attempt.Token).ConfigureAwait(false);
                    if(n==0)break;
                    length+=n;
                }
                var reply = ParseCallback(Encoding.ASCII.GetString(request,0,length),host,state);
                string body = reply == null ? "Invalid request." : "Return to EquityFlow to finish signing in. You can close this tab.";
                string response = "HTTP/1.1 " + (reply == null ? "400 Bad Request" : "200 OK") +
                    "\r\nContent-Type: text/plain; charset=utf-8\r\nReferrer-Policy: no-referrer\r\nCache-Control: no-store\r\n" +
                    "Content-Security-Policy: default-src 'none'\r\nConnection: close\r\nContent-Length: " + body.Length + "\r\n\r\n" + body;
                await stream.WriteAsync(Encoding.ASCII.GetBytes(response),attempt.Token).ConfigureAwait(false);
                if (reply == "") throw new GoogleDriveException("Google sign-in was cancelled or denied. No data was opened.");
                if (reply != null) return (reply,redirect,verifier);
            }
            catch (OperationCanceledException) when (!timeout.IsCancellationRequested) { }
            catch (IOException) { }
        }
        throw new GoogleDriveException("Google sign-in timed out. Please try again.");
    }

    internal static string? ParseCallback(string request,string host,string state)
    {
        int end=request.IndexOf("\r\n\r\n",StringComparison.Ordinal);
        if(end<0)return null;
        var headers=request[..end].Split("\r\n");
        var first=headers[0].Split(' ');
        if(first.Length!=3 || first[0]!="GET" || !first[1].StartsWith("/?",StringComparison.Ordinal)
            || first[2]!="HTTP/1.1" || headers.Count(x=>x.StartsWith("Host:",StringComparison.OrdinalIgnoreCase))!=1 ||
            !headers.Any(x=>x.Equals("Host: "+host,StringComparison.OrdinalIgnoreCase)))return null;
        var fields=new Dictionary<string,string>();
        foreach (var pair in first[1][2..].Split('&'))
        {
            string[] parts=pair.Split('=',2);
            if(parts.Length!=2 || !fields.TryAdd(WebUtility.UrlDecode(parts[0]),WebUtility.UrlDecode(parts[1])))return null;
        }
        if(fields.GetValueOrDefault("state")!=state)return null;
        if(fields.ContainsKey("error"))return "";
        return fields.TryGetValue("code",out var code) && !string.IsNullOrWhiteSpace(code)?code:null;
    }
}
