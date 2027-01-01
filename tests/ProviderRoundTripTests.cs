using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace EquityFlow.Tests;

public sealed class ProviderRoundTripTests
{
    // A one-shot server on an ephemeral loopback port exercises the real HTTP clients.
    // Its only data is the synthetic fixture passed by the test.
    sealed record Request(string Start,Dictionary<string,string> Headers,string Body);
    static async Task<Request> RoundTrip(string response,Func<Uri,CancellationToken,Task> send,int status=200)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token=timeout.Token;
        using var server=new TcpListener(IPAddress.Loopback,0);
        server.Start();
        var address=new Uri($"http://127.0.0.1:{((IPEndPoint)server.LocalEndpoint).Port}/fixture");
        async Task<Request> Handle()
        {
            using var socket=await server.AcceptTcpClientAsync(token);
            await using var stream=socket.GetStream();
            // Content-Length counts bytes, including UTF-8 text in a Sinhala request.
            using var reader=new StreamReader(stream,Encoding.Latin1,false,4096,true);
            var start=await reader.ReadLineAsync(token)??"";
            var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            while(await reader.ReadLineAsync(token) is {Length:>0} header)
            {
                var pair=header.Split(':',2);
                headers[pair[0]]=pair[1].Trim();
            }
            var chars=new char[int.Parse(headers.GetValueOrDefault("Content-Length","0"))];
            if(chars.Length>0)Assert.Equal(chars.Length,await reader.ReadBlockAsync(chars.AsMemory(),token));
            var body=Encoding.UTF8.GetBytes(response);
            var redirect=status==302?"Location: /refused\r\n":"";
            var line=$"HTTP/1.1 {status} Test\r\n{redirect}Content-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(line),token);
            await stream.WriteAsync(body,token);
            return new Request(start,headers,Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(chars)));
        }
        var handler=Handle();
        await send(address,token);
        return await handler;
    }

    const string Snapshot = """
        {"source":"Synthetic fixture","status":"Delayed",
         "prices":[{"code":"TEST","date":"2024-02-03T12:00:00","close":10.12345678,"volume":30}]}
        """;

    [Fact]
    public async Task AuthorizedLocalAdapterSendsOnlyGetAndPreservesPricePrecision()
    {
        var received=await RoundTrip(Snapshot,async (uri,ct)=>{
            var feed=new AuthorizedFeed(uri,"fixture");
            var result=await feed.ReadAsync(ct);
            Assert.Equal(10.12345678m,Assert.Single(result.Prices).Close);
            var quote=Assert.Single(AuthorizedFeed.Changes(new Book(),result).OfType<Price>());
            Assert.Equal("Cached • Synthetic fixture",quote.Source);
        });
        Assert.StartsWith("GET /fixture ",received.Start);
        Assert.Equal("Bearer fixture",received.Headers["Authorization"]);
        Assert.False(received.Headers.ContainsKey("Cookie"));
        Assert.Empty(received.Body);
    }

    [Fact]
    public async Task OfflineSnapshotIsReadOnlyAndReimportSkipsExistingTimestamps()
    {
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        try
        {
            await File.WriteAllTextAsync(file,Snapshot,new UTF8Encoding(true));
            var input=await AuthorizedFeed.ReadFileAsync(file,default);
            var book=new Book();
            var rows=AuthorizedFeed.Changes(book,input,true);
            Assert.Empty(book.Prices);
            var price=Assert.Single(rows.OfType<Price>());
            Assert.StartsWith("Imported",price.Source);
            book.Prices.Add(price);
            Assert.Empty(AuthorizedFeed.Changes(book,input,true));
            Assert.Equal(Snapshot,await File.ReadAllTextAsync(file));
        }
        finally{File.Delete(file);}
    }

    [Fact]
    public async Task NoRedirectsOrFailedResponsesBecomePriceData()
    {
        foreach(int status in new[]{302,401,429,503})
        {
            await RoundTrip(Snapshot,async (uri,ct)=>{
                var e=await Assert.ThrowsAsync<HttpRequestException>(()=>new AuthorizedFeed(uri,"").ReadAsync(ct));
                Assert.Equal(status,(int)e.StatusCode!);
            },status);
        }
        await RoundTrip("invalid-json",async (uri,ct)=>{
            await Assert.ThrowsAsync<InvalidDataException>(()=>new AuthorizedFeed(uri,"").ReadAsync(ct));
        });
    }

    [Fact]
    public async Task ConnectionProbeUsesKnownContentAndNoPrivateContext()
    {
        var received=await RoundTrip("""{"choices":[{"message":{"content":"READY"},"finish_reason":"stop"}]}""",
            async (uri,ct)=>Assert.Equal("READY",await AssistantClient.SendAsync(uri,"fixture-model","",
                AssistantClient.CheckInstructions,AssistantClient.CheckMessage,ct)));
        Assert.StartsWith("POST /fixture ",received.Start);
        Assert.False(received.Headers.ContainsKey("Authorization"));
        using var body=JsonDocument.Parse(received.Body);
        var messages=body.RootElement.GetProperty("messages");
        Assert.Equal(2,messages.GetArrayLength());
        Assert.Equal(AssistantClient.CheckInstructions,messages[0].GetProperty("content").GetString());
        Assert.Equal(AssistantClient.CheckMessage,messages[1].GetProperty("content").GetString());
    }

    [Fact]
    public async Task DiscoveryListsOnlyLocalCandidatesWithoutAuthOrUserData()
    {
        var received=await RoundTrip("""
            {"models":[{"name":"sample"},{"name":"sample"},{"name":"other-cloud"},
            {"name":"fake","remote_model":"example"},{"name":"fake2","remote_host":"example"}]}
            """,async(uri,ct)=>Assert.Equal(["sample"],await AssistantClient.LocalModelsAsync(uri,ct)));
        Assert.StartsWith("GET /api/tags ",received.Start);
        Assert.False(received.Headers.ContainsKey("Authorization"));
        Assert.Empty(received.Body);
        await Assert.ThrowsAsync<ArgumentException>(()=>AssistantClient.LocalModelsAsync(new Uri("https://example.invalid"),default));
    }

    [Fact]
    public async Task EmptyModelListAndMissingModelAreDifferentFromUnavailableServer()
    {
        await RoundTrip("""{"models":[]}""",async (uri,ct)=>Assert.Empty(await AssistantClient.LocalModelsAsync(uri,ct)));
        await RoundTrip("""{"error":{"message":"synthetic model not found"}}""",async (uri,ct)=>{
            var ex=await Assert.ThrowsAsync<InvalidOperationException>(()=>AssistantClient.SendAsync(uri,"fixture","",
                AssistantClient.CheckInstructions,AssistantClient.CheckMessage,ct));
            Assert.Contains("404",ex.Message);
        },404);
    }

    [Fact]
    public void SecurityValidationPrecedesAnyNetworkAccess()
    {
        foreach(var url in new[]{"file:///test.json","http://example.invalid/quotes","https://user:pass@example.invalid","https://example.invalid/path#fragment"})
            Assert.Throws<ArgumentException>(()=>AuthorizedFeed.Address(url));
        Assert.Equal("https",AuthorizedFeed.Address("https://example.invalid/feed").Scheme);
        Assert.True(AuthorizedFeed.Address("http://127.0.0.1:8800/feed").IsLoopback);
    }

    [Fact]
    public void ConflictOrImpossibleOhlcRejectsEntireSnapshot()
    {
        var q=new Quote("FIXTURE",new DateTime(2023,3,2),4);
        foreach(var bad in new[]{q with { Close=5 },q with { Volume=-1 },q with { High=3 },q with { Low=5 },q with { Open=0 }})
            Assert.Throws<InvalidDataException>(()=>AuthorizedFeed.Changes(new Book(),new MarketBatch("Test","Manual",[q,bad])));
    }

    [Fact]
    public void RepeatedFailuresBackOffAndStopAtOneHour()
    {
        var now=DateTime.Now;
        Assert.Equal([5,10,20,40,60,60],Enumerable.Range(1,6).Select(n=>(int)(AuthorizedFeed.NextRetry(now,n)-now).TotalMinutes).ToArray());
    }
}
