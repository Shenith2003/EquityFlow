using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EquityFlow;

public sealed record AppRelease(Version Version, long Bytes, string Sha256)
{
    public const string Installer="EquityFlow-Setup-x64.msi";
    public const string Repository="https://github.com/Shenith2003/EquityFlow";
    public string Download=>$"{Repository}/releases/download/v{Version}/{Installer}";
}

// Only public stable tags from the project's own release channel are eligible.
public sealed class ReleaseClient : IDisposable
{
    const string Endpoint="https://api.github.com/repos/Shenith2003/EquityFlow/releases/latest";
    const int MaxBytes=240*1024*1024;
    readonly HttpClient http;
    public ReleaseClient(HttpMessageHandler? handler=null)
    {
        http=new HttpClient(handler??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false}){
            Timeout=Timeout.InfiniteTimeSpan
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("EquityFlow-Windows");
    }
    public void Dispose()=>http.Dispose();

    public async Task<AppRelease?> Latest(Version current,CancellationToken ct)
    {
        using var response=await http.GetAsync(Endpoint,HttpCompletionOption.ResponseHeadersRead,ct);
        if(response.StatusCode==HttpStatusCode.NotFound)return null;
        if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("Release service unavailable.");
        await response.Content.LoadIntoBufferAsync(512*1024,ct);
        return Parse(await response.Content.ReadAsStringAsync(ct),current);
    }

    public static AppRelease? Parse(string text,Version current)
    {
        using var payload=JsonDocument.Parse(text);
        var root=payload.RootElement;
        if(root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean())return null;
        string tag=root.GetProperty("tag_name").GetString()??"";
        if(!Regex.IsMatch(tag,@"\Av[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,5}\z") || !Version.TryParse(tag[1..],out var version)
           || version.Major>255 || version.Minor>255 || version.Build>65535 || tag!="v"+version)
            throw new InvalidDataException("Unrecognized release version.");
        if(version<=new Version(current.Major,current.Minor,Math.Max(0,current.Build)))return null;
        var assets=root.GetProperty("assets").EnumerateArray().Where(x=>x.GetProperty("name").GetString()==AppRelease.Installer).ToArray();
        if(assets.Length!=1)throw new InvalidDataException("A unique Windows installer is required.");
        var asset=assets[0];
        long size=asset.GetProperty("size").GetInt64();
        string digest=asset.GetProperty("digest").GetString()??"";
        if(asset.GetProperty("state").GetString()!="uploaded" || size is <=0 or >MaxBytes ||
            !Regex.IsMatch(digest,@"\Asha256:[a-fA-F0-9]{64}\z"))
            throw new InvalidDataException("Missing or invalid installer integrity information.");
        var release=new AppRelease(version,size,digest[7..].ToUpperInvariant());
        if(asset.GetProperty("browser_download_url").GetString()!=release.Download)
            throw new InvalidDataException("Unexpected release download address.");
        return release;
    }

    public async Task Download(AppRelease release,string path,CancellationToken ct)
    {
        if(release.Bytes is <=0 or >MaxBytes)throw new InvalidDataException("Invalid installer size.");
        var uri=new Uri(release.Download);
        for(int hop=0;hop<=3;hop++)
        {
            using var response=await http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,ct);
            if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                var next=response.Headers.Location;
                if(next is not { IsAbsoluteUri:true, Scheme:"https", IsDefaultPort:true,UserInfo:"" } ||
                   next.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github.com"))
                    throw new InvalidDataException("Unexpected release redirect.");
                uri=next;
                continue;
            }
            if(response.StatusCode!=HttpStatusCode.OK ||
                (response.Content.Headers.ContentLength is long bytes && bytes!=release.Bytes))
                throw new InvalidDataException("Incomplete installer response.");
            await using var input=await response.Content.ReadAsStreamAsync(ct);
            bool created=false;
            try
            {
                await using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true))
                {
                    created=true;
                    byte[] buffer=new byte[65536];
                    using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    int n;
                    while((n=await input.ReadAsync(buffer,ct))>0)
                    {
                        if(output.Position+n>release.Bytes)throw new InvalidDataException("Unexpected installer size.");
                        hash.AppendData(buffer,0,n);
                        await output.WriteAsync(buffer.AsMemory(0,n),ct);
                    }
                    if(output.Position!=release.Bytes || Convert.ToHexString(hash.GetHashAndReset())!=release.Sha256)
                        throw new InvalidDataException("Installer integrity check failed.");
                }
                return;
            }
            catch{if(created)File.Delete(path);throw;}
        }
        throw new InvalidDataException("Too many release redirects.");
    }
}

// Inspect the verified Windows Installer database in read-only mode. No package action runs here.
public static class ReleaseInstaller
{
    const string Family="{17ED5814-AB00-463D-B72F-A383D17CB907}";

    // Keep the stream open, denying modification and replacement through the installer handoff.
    public static FileStream HoldVerified(string file,AppRelease release)
    {
        var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
        try
        {
            if(stream.Length!=release.Bytes||Convert.ToHexString(SHA256.HashData(stream))!=release.Sha256)
                throw new InvalidDataException("Installer changed after download.");
            Check(MsiOpenDatabaseW(file,0,out uint db));
            try
            {
                if(Property(db,"UpgradeCode")!=Family||Property(db,"ProductName")!="EquityFlow"||
                   Property(db,"Manufacturer")!="EquityFlow"||Property(db,"ProductVersion")!=release.Version.ToString())
                    throw new InvalidDataException("Wrong installer identity or version.");
            }
            finally{MsiCloseHandle(db);}
            return stream;
        }
        catch{stream.Dispose();throw;}
    }

    static string Property(uint db,string key)
    {
        Check(MsiDatabaseOpenViewW(db,$"SELECT `Value` FROM `Property` WHERE `Property`='{key}'",out uint view));
        try
        {
            Check(MsiViewExecute(view,0));
            Check(MsiViewFetch(view,out uint row));
            try
            {
                var value=new StringBuilder(128);
                uint size=(uint)value.Capacity;
                Check(MsiRecordGetStringW(row,1,value,ref size));
                return value.ToString();
            }
            finally{MsiCloseHandle(row);}
        }
        finally{MsiCloseHandle(view);}
    }

    static void Check(uint result)
    {
        if(result!=0)throw new InvalidDataException($"Invalid Windows Installer package ({result}).");
    }

    [DllImport("msi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern uint MsiOpenDatabaseW(string path,nint mode,out uint database);
    [DllImport("msi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern uint MsiDatabaseOpenViewW(uint database,string sql,out uint view);
    [DllImport("msi.dll")]
    static extern uint MsiViewExecute(uint view,uint parameter);
    [DllImport("msi.dll")]
    static extern uint MsiViewFetch(uint view,out uint row);
    [DllImport("msi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern uint MsiRecordGetStringW(uint row,uint field,StringBuilder buffer,ref uint size);
    [DllImport("msi.dll")]
    static extern uint MsiCloseHandle(uint handle);
}
