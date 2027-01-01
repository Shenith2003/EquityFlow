using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EquityFlow;

public sealed partial class GoogleDrive
{
    const string DriveApi = "https://www.googleapis.com/drive/v3/";
    const string UploadApi = "https://www.googleapis.com/upload/drive/v3/files";
    const string Namespace = "equityflow-v1-";
    const string Binary = "application/octet-stream";
    const int MaxSize = 128 * 1024 * 1024;
    Dictionary<string,RemoteObject> listed = new(StringComparer.Ordinal);
    // Keep a generated ID across ambiguous retries. The sync layer independently verifies
    // revision identity, authenticated metadata, decrypted bytes and the complete head set.
    (string Name,string Hash,string Id)? attempt;

    async Task<T> WithAccount<T>(Func<CancellationToken,Task<T>> work, CancellationToken ct)
    {
        await operation.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (disposed || grant == null || !identity.IsActive(grant))
                throw new GoogleDriveException("Google account changed. Sign in again before syncing.");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromMinutes(5));
            if (DateTimeOffset.UtcNow >= expires)
                await AuthenticateAsync(grant,deadline.Token).ConfigureAwait(false);
            T result = await work(deadline.Token).ConfigureAwait(false);
            if (grant == null || !identity.IsActive(grant))
                throw new GoogleDriveException("Account changed while syncing. Reopen your Drive ledger to verify the saved revision.");
            return result;
        }
        catch (GoogleDriveException) { throw; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e)
        {
            if (e is HttpRequestException or IOException or OperationCanceledException)
                throw new GoogleDriveException("Google Drive is unreachable. Check your connection and retry Sync Now.");
            throw new GoogleDriveException("Unexpected Google Drive response. Sync could not be confirmed.");
        }
        finally { operation.Release(); }
    }

    Task<HttpResponseMessage> SendAsync(HttpRequestMessage msg,CancellationToken ct) =>
        http.SendAsync(msg,HttpCompletionOption.ResponseHeadersRead,ct);

    static async Task<JsonElement> ParseJsonAsync(HttpResponseMessage response,CancellationToken ct)
    {
        await response.Content.LoadIntoBufferAsync(2*1024*1024,ct).ConfigureAwait(false);
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false));
        return json.RootElement.Clone();
    }

    async Task<HttpResponseMessage> DriveRequest(HttpMethod method,string url,CancellationToken ct,HttpContent? content=null,
        long? initiateLength=null,bool allowConflict=false,bool allowMissing=false)
    {
        using var req = new HttpRequestMessage(method,url) { Content=content };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer",access);
        if (initiateLength.HasValue)
        {
            req.Headers.Add("X-Upload-Content-Type",Binary);
            req.Headers.Add("X-Upload-Content-Length",initiateLength.Value.ToString(CultureInfo.InvariantCulture));
        }
        using var requestTime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        requestTime.CancelAfter(TimeSpan.FromSeconds(60));
        var res = await SendAsync(req,requestTime.Token).ConfigureAwait(false);
        if (res.IsSuccessStatusCode || allowConflict && res.StatusCode==HttpStatusCode.Conflict ||
            allowMissing && res.StatusCode==HttpStatusCode.NotFound ||
            method==HttpMethod.Put && (int)res.StatusCode==308) return res;
        using (res)
        {
            if (res.StatusCode==HttpStatusCode.Unauthorized)
            {
                expires=default;
                throw new GoogleDriveException("Google authorization has expired. Retry Sync Now or sign in again.");
            }
            if (res.StatusCode==HttpStatusCode.TooManyRequests)
                throw new GoogleDriveException("Drive request limit reached. Wait before retrying Sync Now.");
            if (res.StatusCode==HttpStatusCode.Forbidden)
            {
                string reason="";
                try
                {
                    var error=(await ParseJsonAsync(res,ct).ConfigureAwait(false)).GetProperty("error");
                    if (error.TryGetProperty("errors",out var details) && details.GetArrayLength()>0)
                        reason=details[0].GetProperty("reason").GetString() ?? "";
                }
                catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { }
                throw new GoogleDriveException(reason switch
                {
                    "storageQuotaExceeded" => "Google Drive storage is full. Free space in this account and retry Sync Now.",
                    "dailyLimitExceeded" or "userRateLimitExceeded" or "rateLimitExceeded" =>
                        "Drive API quota reached. Wait before retrying Sync Now.",
                    _ => "Google Drive access denied. Check the Drive API, test user and app data permission."
                });
            }
            if (res.StatusCode==HttpStatusCode.NotFound)
                throw new GoogleDriveException("The requested Drive revision was not found. Refresh before editing.");
            throw new GoogleDriveException("Google Drive did not confirm this request. Retry Sync Now.");
        }
    }

    async Task<JsonElement> QueryAsync(string path,CancellationToken ct)
    {
        using var res = await DriveRequest(HttpMethod.Get,DriveApi+path,ct).ConfigureAwait(false);
        return await ParseJsonAsync(res,ct).ConfigureAwait(false);
    }

    public Task<string> StorageInfoAsync(CancellationToken ct) => WithAccount(async token =>
    {
        var about = await QueryAsync("about?fields=storageQuota(limit,usage)",token).ConfigureAwait(false);
        var quota = about.GetProperty("storageQuota");
        static string Format(JsonElement bytes) =>
            (long.Parse(bytes.GetString()!,CultureInfo.InvariantCulture)/(1024m*1024m*1024m)).ToString("0.##",CultureInfo.InvariantCulture)+" GiB";
        string usage = Format(quota.GetProperty("usage"));
        return quota.TryGetProperty("limit",out var limit)?$"{usage} used of {Format(limit)}":$"{usage} used";
    },ct);

    static bool ValidName(string name) => name.StartsWith(Namespace,StringComparison.Ordinal)
        && name.Length is > 13 and <= 4096 && name.All(c=>char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');
    static bool ValidId(string id) => Regex.IsMatch(id,@"\A[A-Za-z0-9_-]{1,256}\z");

    public Task<IReadOnlyList<RemoteObject>> ListAsync(CancellationToken ct) =>
        WithAccount<IReadOnlyList<RemoteObject>>(async token =>
    {
        var files = new Dictionary<string,RemoteObject>(StringComparer.Ordinal);
        var pages = new HashSet<string>();
        string query="files?spaces=appDataFolder&fields=nextPageToken,incompleteSearch,files(id,name,size)&pageSize=100&q="+
            Uri.EscapeDataString($"trashed = false and name contains '{Namespace}'");
        string? next=null;
        do
        {
            var page=await QueryAsync(query+(next==null?"":"&pageToken="+Uri.EscapeDataString(next)),token).ConfigureAwait(false);
            if (page.TryGetProperty("incompleteSearch",out var incomplete) && incomplete.GetBoolean())
                throw new GoogleDriveException("Google Drive returned an incomplete listing. Retry Sync Now.");
            foreach (var item in page.GetProperty("files").EnumerateArray())
            {
                string name=item.GetProperty("name").GetString() ?? "";
                if (!name.StartsWith(Namespace,StringComparison.Ordinal)) continue;
                string id=item.GetProperty("id").GetString() ?? "";
                long length=long.Parse(item.GetProperty("size").GetString()!,CultureInfo.InvariantCulture);
                if (!ValidId(id) || !ValidName(name) || length is <=0 or >MaxSize)
                    throw new GoogleDriveException("Unexpected or oversized EquityFlow object in Drive. No revision selected.");
                var entry = new RemoteObject(id,name,length);
                if (files.TryGetValue(id,out var found) && found!=entry)
                    throw new GoogleDriveException("Drive contents changed during listing. Retry Sync Now.");
                files[id]=entry;
            }
            next = page.TryGetProperty("nextPageToken",out var value)?value.GetString():null;
            if (next!=null && (pages.Count>=100 || !pages.Add(next)))
                throw new GoogleDriveException("Drive listing could not be completed safely.");
        } while (next!=null);
        listed=files;
        return files.Values.ToArray();
    },ct);

    public Task<byte[]> ReadAsync(string id,CancellationToken ct) => WithAccount(async token =>
    {
        if (!listed.TryGetValue(id,out var entry))
            throw new GoogleDriveException("Refresh the EquityFlow folder before reading this revision.");
        return await DownloadAsync(entry,token).ConfigureAwait(false);
    },ct);

    async Task<byte[]> DownloadAsync(RemoteObject file,CancellationToken ct)
    {
        using var res = await DriveRequest(HttpMethod.Get,DriveApi+"files/"+file.Id+"?alt=media",ct).ConfigureAwait(false);
        if (res.StatusCode!=HttpStatusCode.OK || res.Content.Headers.ContentLength is long length && length!=file.Size)
            throw new GoogleDriveException("The Drive snapshot changed or is incomplete.");
        await using var stream=await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        byte[] data=new byte[checked((int)file.Size)];
        await stream.ReadExactlyAsync(data,ct).ConfigureAwait(false);
        if (await stream.ReadAsync(new byte[1],ct).ConfigureAwait(false)!=0)
            throw new GoogleDriveException("Unexpected Drive snapshot length.");
        return data;
    }

    public Task<string> CreateAsync(string name,byte[] data,CancellationToken ct) => WithAccount(async token =>
    {
        if (!ValidName(name) || data.Length is 0 or >MaxSize)
            throw new GoogleDriveException("Invalid snapshot name or size. The maximum is 128 MiB.");
        string hash=Convert.ToHexString(SHA256.HashData(data));
        string id;
        if (attempt is { } pending && pending.Name==name)
        {
            if (pending.Hash!=hash) throw new GoogleDriveException("A retry changed this revision's contents. Refresh before continuing.");
            id=pending.Id;
        }
        else
        {
            var ids=await QueryAsync("files/generateIds?count=1&space=appDataFolder&type=files",token).ConfigureAwait(false);
            id=ids.GetProperty("ids")[0].GetString() ?? "";
            if (!ValidId(id)) throw new GoogleDriveException("Drive did not reserve a valid revision ID.");
            attempt=(name,hash,id);
        }
        var meta=new StringContent(JsonSerializer.Serialize(new { id,name,parents=new[]{"appDataFolder"},mimeType=Binary }),
            Encoding.UTF8,"application/json");
        using var response = data.Length <= 5*1024*1024
            ? await MultipartAsync(meta,data,token).ConfigureAwait(false)
            : await ResumableAsync(meta,data,token).ConfigureAwait(false);
        var file=new RemoteObject(id,name,data.Length);
        if (response.StatusCode==HttpStatusCode.Conflict)
        {
            // A preceding upload may have committed even when its acknowledgement never arrived.
            var uploaded=await QueryAsync("files/"+id+"?fields=name,size,spaces",token).ConfigureAwait(false);
            if (!Matches(file,uploaded) ||
                Convert.ToHexString(SHA256.HashData(await DownloadAsync(file,token).ConfigureAwait(false)))!=hash)
                throw new GoogleDriveException("A conflicting Drive upload was found. Refresh before editing.");
        }
        else
        {
            var created=await ParseJsonAsync(response,token).ConfigureAwait(false);
            if (created.GetProperty("id").GetString()!=id)
                throw new GoogleDriveException("Drive did not confirm the reserved revision ID.");
        }
        listed[id]=file;
        return id;
    },ct);

    static ByteArrayContent EncryptedBytes(byte[] data,int offset,int length)
    {
        var binary=new ByteArrayContent(data,offset,length);
        binary.Headers.ContentType=new MediaTypeHeaderValue(Binary);
        return binary;
    }

    Task<HttpResponseMessage> MultipartAsync(HttpContent meta,byte[] data,CancellationToken ct)
    {
        var body=new MultipartContent("related"){meta,EncryptedBytes(data,0,data.Length)};
        return DriveRequest(HttpMethod.Post,UploadApi+"?uploadType=multipart&fields=id",ct,body,allowConflict:true);
    }

    async Task<HttpResponseMessage> ResumableAsync(HttpContent meta,byte[] data,CancellationToken ct)
    {
        var init=await DriveRequest(HttpMethod.Post,UploadApi+"?uploadType=resumable&fields=id",ct,meta,data.Length,true).ConfigureAwait(false);
        if (init.StatusCode==HttpStatusCode.Conflict) return init;
        var session=init.Headers.Location;
        init.Dispose();
        if (session is not {IsAbsoluteUri:true, Scheme:"https", Host:"www.googleapis.com", IsDefaultPort:true, UserInfo:"",
            AbsolutePath:"/upload/drive/v3/files", Fragment:""} || !session.Query.Contains("upload_id=",StringComparison.Ordinal))
            throw new GoogleDriveException("Unexpected Google Drive upload address. No snapshot sent.");
        int sent=0;
        while (sent<data.Length)
        {
            int length=Math.Min(8*1024*1024,data.Length-sent);
            var chunk=EncryptedBytes(data,sent,length);
            chunk.Headers.ContentRange=new ContentRangeHeaderValue(sent,sent+length-1,data.Length);
            var result=await DriveRequest(HttpMethod.Put,session.AbsoluteUri,ct,chunk,allowConflict:true).ConfigureAwait(false);
            if (result.StatusCode==HttpStatusCode.Conflict || result.IsSuccessStatusCode && sent+length==data.Length) return result;
            using (result)
            {
                sent+=length;
                if ((int)result.StatusCode!=308 || !result.Headers.TryGetValues("Range",out var ranges) ||
                    ranges.SingleOrDefault()!=$"bytes=0-{sent-1}") break;
            }
        }
        throw new GoogleDriveException("Drive did not confirm every upload chunk. Retry Sync Now.");
    }

    static bool Matches(RemoteObject file,JsonElement meta) =>
        meta.GetProperty("name").GetString()==file.Name &&
        meta.GetProperty("size").GetString()==file.Size.ToString(CultureInfo.InvariantCulture) &&
        meta.GetProperty("spaces").EnumerateArray().Any(space=>space.GetString()=="appDataFolder");

    public Task DeleteAsync(string id,CancellationToken ct) => WithAccount(async token =>
    {
        if (!listed.TryGetValue(id,out var entry))
            throw new GoogleDriveException("Only a listed EquityFlow backup can be removed.");
        var meta=await QueryAsync("files/"+id+"?fields=name,size,spaces",token).ConfigureAwait(false);
        if (!Matches(entry, meta)) throw new GoogleDriveException("The backup changed. Retention cleanup stopped.");
        using var result=await DriveRequest(HttpMethod.Delete,DriveApi+"files/"+id,token,allowMissing:true).ConfigureAwait(false);
        listed.Remove(id);
        return true;
    },ct);
}
