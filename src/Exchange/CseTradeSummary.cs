using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EquityFlow;

/// <summary>Optional whole-market snapshot. No portfolio or account data is sent.</summary>
public sealed class CseTradeSummary : IMarketProvider
{
    const string Endpoint = "https://www.cse.lk/api/tradeSummary";
    const int MaxBytes = 2_000_000;
    static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false
    }) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = MaxBytes };

    // The exchange spells the array name "Summery" in this response.
    sealed record Summary([property: JsonPropertyName("reqTradeSummery")] List<Trade?>? Trades);
    sealed record Trade(string? Symbol, decimal? Price, long? LastTradedTime, decimal? PreviousClose);
    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false
    };

    public async Task<MarketBatch> ReadAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new FormUrlEncodedContent([])
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = await Client.SendAsync(request, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return Parse(bytes);
    }

    public static MarketBatch Parse(ReadOnlySpan<byte> bytes)
    {
        const string Invalid = "The CSE trade summary has an unexpected format.";
        if (bytes.Length > MaxBytes) throw new InvalidDataException(Invalid);
        if (bytes.StartsWith(System.Text.Encoding.UTF8.Preamble)) bytes = bytes[3..];
        Summary? summary;
        try { summary = JsonSerializer.Deserialize<Summary>(bytes, Json); }
        catch (JsonException) { throw new InvalidDataException(Invalid); }
        if (summary?.Trades == null) throw new InvalidDataException(Invalid);

        var prices = new List<Quote>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        foreach (var row in summary.Trades)
        {
            if (row == null || string.IsNullOrWhiteSpace(row.Symbol) || row.Symbol.Length > 50 ||
                row.Symbol.Any(char.IsControl) || row.Price < 0 || row.PreviousClose < 0 || row.LastTradedTime < 0)
                throw new InvalidDataException(Invalid);
            // Keep the complete share class. Never match on a company's root symbol.
            string code = row.Symbol.Trim().ToUpperInvariant();
            if (!seen.Add(code)) throw new InvalidDataException("Repeated symbol in the CSE trade summary.");
            // Untraded instruments may have a prior close but no dated last trade.
            if (row.Price is not decimal close || close == 0 || row.LastTradedTime is not long stamp || stamp == 0)
                continue;
            // Exclude Unix seconds masquerading as milliseconds, and future trades.
            if (stamp < 100_000_000_000L || stamp > now) throw new InvalidDataException(Invalid);
            prices.Add(new Quote(code, DateTimeOffset.FromUnixTimeMilliseconds(stamp).UtcDateTime, close,
                PreviousClose: row.PreviousClose is > 0 ? row.PreviousClose : null));
        }
        if (prices.Count == 0) throw new InvalidDataException("No dated trades in the CSE trade summary.");
        return new MarketBatch("CSE trade summary", "Delay unknown", prices);
    }
}
