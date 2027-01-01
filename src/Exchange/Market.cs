using System.Net.Http.Headers;
using System.Text.Json;

namespace EquityFlow;

public record MarketBatch(string Source,string Status,List<Quote> Prices,List<Notice>? Announcements=null);
public record Quote(string Code,DateTime Date,decimal Close,decimal? Open=null,decimal? High=null,decimal? Low=null,decimal? Volume=null,decimal? MarketCap=null,string? Name=null,string? Sector=null,string? Class=null);
public record Notice(string Code,string Title,DateTime Date,string Type,string Url,string? Summary=null);

public interface IMarketProvider
{
    Task<MarketBatch> ReadAsync(CancellationToken token);
}

public sealed class AuthorizedFeed(Uri address,string key):IMarketProvider
{
    static readonly HttpClient client=new(new HttpClientHandler{AllowAutoRedirect=false})
        {Timeout=TimeSpan.FromSeconds(20),MaxResponseContentBufferSize=12_000_000};
    public async Task<MarketBatch> ReadAsync(CancellationToken token)
    {
        if(address.Scheme!=Uri.UriSchemeHttps||address.UserInfo.Length>0)throw new InvalidOperationException("Use the authorized provider's HTTPS URL.");
        using var request=new HttpRequestMessage(HttpMethod.Get,address);
        if(key!="")request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
        using var response=await client.SendAsync(request,token);
        response.EnsureSuccessStatusCode();
        var bytes=await response.Content.ReadAsByteArrayAsync(token);
        return JsonSerializer.Deserialize<MarketBatch>(bytes,new JsonSerializerOptions(JsonSerializerDefaults.Web))??throw new InvalidDataException("No feed data.");
    }

    public static Entity[] Changes(Book book,MarketBatch data)
    {
        if(string.IsNullOrWhiteSpace(data.Source)||data.Prices==null||data.Prices.Count==0)throw new InvalidDataException("A named source and dated price array are required.");
        var result=new List<Entity>();
        var codes=book.Securities.Select(x=>x.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existing=book.Prices.Select(x=>(x.Code,x.Date)).ToHashSet();
        foreach(var q in data.Prices)
        {
            var code=q.Code.Trim().ToUpperInvariant();
            if(q.Date==default||q.Date>DateTime.Now.AddMinutes(5)||code.Length==0||q.Close<=0)throw new InvalidDataException("Invalid symbol, timestamp or close.");
            if(!existing.Add((code,q.Date)))continue;
            if(codes.Add(code))result.Add(new Security(code,q.Name??code,q.Sector??"",q.Class??""));
            result.Add(new Price(code,q.Date,q.Close,"Cached • "+data.Source,q.Open,q.High,q.Low,q.Volume,q.MarketCap));
        }
        var notices=book.Items.Where(x=>x.Type=="Notice").Select(x=>(x.Link,x.Name,x.Date)).ToHashSet();
        foreach(var n in data.Announcements??[])
        {
            if(n.Date==default||string.IsNullOrWhiteSpace(n.Title)||!Uri.TryCreate(n.Url,UriKind.Absolute,out var uri)||uri.Scheme!="https")throw new InvalidDataException("Invalid announcement metadata.");
            if(notices.Add((n.Url,n.Title,n.Date)))result.Add(new Item("Notice",n.Title,Code:n.Code.Trim().ToUpperInvariant(),Date:n.Date,Category:n.Type,Link:n.Url,Notes:n.Summary??""));
        }
        return result.ToArray();
    }
}
