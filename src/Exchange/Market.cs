using System.Net.Http.Headers;
using System.Text.Json;

namespace EquityFlow;

public record MarketBatch(string Source,string Status,List<Quote> Prices,List<Notice>? Announcements=null);
public record Quote(string Code,DateTime Date,decimal Close,decimal? Open=null,decimal? High=null,decimal? Low=null,decimal? Volume=null,decimal? MarketCap=null,string? Name=null,string? Sector=null,string? Class=null,decimal? PreviousClose=null);
public record Notice(string Code,string Title,DateTime Date,string Type,string Url,string? Summary=null);

public interface IMarketProvider
{
    Task<MarketBatch> ReadAsync(CancellationToken token);
}

public sealed class AuthorizedFeed(Uri address,string key):IMarketProvider
{
    const int MaxBytes = 12_000_000;
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    static readonly HttpClient remote = Client(true);
    static readonly HttpClient loopback = Client(false);
    static HttpClient Client(bool proxy) => new(new HttpClientHandler
    {
        AllowAutoRedirect=false, UseCookies=false, UseProxy=proxy
    }) { Timeout=TimeSpan.FromSeconds(20), MaxResponseContentBufferSize=MaxBytes };

    public static Uri Address(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.UserInfo.Length!=0 ||
            uri.Fragment.Length!=0 || uri.Host.Length==0 ||
            !(uri.Scheme==Uri.UriSchemeHttps || uri.Scheme==Uri.UriSchemeHttp && uri.IsLoopback))
            throw new ArgumentException("Use the complete HTTPS feed URL without credentials or fragments. HTTP requires a loopback address.");
        return uri;
    }

    public async Task<MarketBatch> ReadAsync(CancellationToken token)
    {
        var endpoint=Address(address.OriginalString);
        using var request=new HttpRequestMessage(HttpMethod.Get,endpoint);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if(key!="")request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
        var client=endpoint.IsLoopback?loopback:remote;
        using var response=await client.SendAsync(request,token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException("Feed request rejected.", null, response.StatusCode);
        var bytes=await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
        return Parse(bytes);
    }

    // Local price snapshots and online data share the same schema and validation path.
    public static async Task<MarketBatch> ReadFileAsync(string path,CancellationToken token)
    {
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
        if(stream.Length > MaxBytes)throw new InvalidDataException("The price file exceeds the 12 MB limit.");
        var bytes=new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(bytes,token).ConfigureAwait(false);
        return Parse(bytes);
    }

    static MarketBatch Parse(ReadOnlySpan<byte> bytes)
    {
        if(bytes.StartsWith(System.Text.Encoding.UTF8.Preamble))bytes=bytes[3..];
        try
        {
            return JsonSerializer.Deserialize<MarketBatch>(bytes,Json)??throw new InvalidDataException("No feed data.");
        }
        catch(JsonException){throw new InvalidDataException("Expected an EquityFlow market snapshot with a named source and dated prices.");}
    }

    public static Entity[] Changes(Book book,MarketBatch data,bool fromFile=false)
    {
        if(string.IsNullOrWhiteSpace(data.Source)||data.Prices==null||data.Prices.Count==0)throw new InvalidDataException("A named source and dated price array are required.");
        var result=new List<Entity>();
        var codes=book.Securities.Select(x=>x.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existing=book.Prices.Select(x=>(x.Code.ToUpperInvariant(),x.Date)).ToHashSet();
        var incoming=new Dictionary<(string,DateTime),Quote>();
        string source=(fromFile?"Imported":"Cached")+" • "+data.Source.Trim();
        var now=DateTime.Now;
        foreach(var q in data.Prices)
        {
            if(q==null || string.IsNullOrWhiteSpace(q.Code))throw new InvalidDataException("Each quote must identify a security or index.");
            var code=q.Code.Trim().ToUpperInvariant();
            var at=q.Date.Kind==DateTimeKind.Utc?q.Date.ToLocalTime():q.Date;
            if(q.Date==default || at>now || q.Close<=0 || q.PreviousClose<=0 || q.Volume<0 || q.MarketCap<0 || q.Open<=0 ||
               q.High<q.Open || q.High<q.Close || q.Low>q.Open || q.Low>q.Close || q.Low<=0)
                throw new InvalidDataException("Check the quote timestamp, positive close, price range, volume and market capitalization.");
            var normalized=q with { Code=code,Date=at };
            if(!incoming.TryAdd((code,at),normalized) && incoming[(code,at)]!=normalized)
                throw new InvalidDataException("Two quotes in this snapshot conflict for the same symbol and time.");
            if(!existing.Add((code,at)))continue;
            if(codes.Add(code))result.Add(new Security(code,q.Name??code,q.Sector??"",q.Class??""));
            result.Add(new Price(code,at,q.Close,source,q.Open,q.High,q.Low,q.Volume,q.MarketCap,q.PreviousClose));
        }
        var notices=book.Items.Where(x=>x.Type=="Notice").Select(x=>(x.Code,x.Link,x.Name,x.Date)).ToHashSet();
        foreach(var n in data.Announcements??[])
        {
            if(n==null||n.Date==default||string.IsNullOrWhiteSpace(n.Title)||string.IsNullOrWhiteSpace(n.Type)||
               !Uri.TryCreate(n.Url,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.UserInfo.Length!=0)
                throw new InvalidDataException("Invalid announcement metadata.");
            var code=n.Code?.Trim().ToUpperInvariant()??"";
            var at=n.Date.Kind==DateTimeKind.Utc?n.Date.ToLocalTime():n.Date;
            if(notices.Add((code,n.Url,n.Title,at)))result.Add(new Item("Notice",n.Title,Code:code,Date:at,Category:n.Type,Link:n.Url,Notes:n.Summary??""));
        }
        return result.ToArray();
    }

    public static DateTime NextRetry(DateTime now,int failures) =>
        now.AddMinutes(failures switch { <=1=>5, 2=>10, 3=>20, 4=>40, _=>60 });
}
