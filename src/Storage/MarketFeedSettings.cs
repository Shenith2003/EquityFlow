using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EquityFlow;

/// <summary>Device-only feed configuration. No path, endpoint or bearer token belongs in a book.</summary>
public sealed record MarketFeedSettings(string Url = "", string Token = "", string FilePath = "",
    int Seconds = 0, bool Preview = true, bool Cse = false, bool AutoHistory = false)
{
    const string Key = "MarketFeedV2";
    static readonly JsonSerializerOptions Json = new()
    {
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    [JsonIgnore]
    public bool Enabled => Cse || !string.IsNullOrEmpty(Url) || !string.IsNullOrEmpty(FilePath);

    // Records normally print all fields, which would expose the endpoint and token in diagnostics.
    public override string ToString() => $"MarketFeedSettings (Enabled={Enabled}, Seconds={Seconds}, Preview={Preview})";

    public static MarketFeedSettings Read(Store store, string legacyMinutes)
    {
        try
        {
            string json = store.GetSecret(Key);
            MarketFeedSettings settings;
            if (json.Length > 0)
                settings = JsonSerializer.Deserialize<MarketFeedSettings>(json, Json) ?? throw new JsonException();
            else
            {
                string url = store.GetSecret("Feed");
                if (url.Length == 0) return new();
                int seconds = legacyMinutes switch
                {
                    "5" => 300, "15" => 900, "30" => 1800, "60" => 3600, "240" => 14400, _ => 0
                };
                settings = new(url, store.GetSecret("FeedToken"), Seconds: seconds, Preview: false);
            }
            settings.Validate();
            return settings;
        }
        catch (Exception e) when (e is JsonException or ArgumentException or CryptographicException)
        {
            throw new InvalidDataException("The protected price feed settings cannot be read. Disconnect and configure the source again.");
        }
    }

    public void Save(Store store)
    {
        Validate();
        if (Token.Length > 0)
        {
            var previous = Read(store, "Off");
            if (previous.Token == Token && new Uri(previous.Url).AbsoluteUri != new Uri(Url).AbsoluteUri)
                throw new ArgumentException("Remove the saved token or supply a different token for the new feed URL.");
        }
        // One atomic DPAPI write binds the token, source and schedule together. An explicit
        // off setting also shadows legacy values if cleanup is interrupted.
        store.SetSecret(Key, JsonSerializer.Serialize(Enabled ? this : new MarketFeedSettings(), Json));
        store.SetSecret("FeedToken", "");
        store.SetSecret("Feed", "");
    }

    void Validate()
    {
        if (Url == null || Token == null || FilePath == null || (Url.Length > 0 && FilePath.Length > 0))
            throw new ArgumentException("Choose one price source.");
        if (AutoHistory && !Cse)
            throw new ArgumentException("Daily history requires the CSE trade summary.");
        if (Cse && (Url.Length != 0 || Token.Length != 0 || FilePath.Length != 0 || !Preview || Seconds != 60))
            throw new ArgumentException("CSE quotes require the fixed source and a one-minute interval.");
        if (Seconds is not (0 or 5 or 15 or 30 or 60 or 300 or 900 or 1800 or 3600 or 14400) ||
            (!Preview && Seconds is > 0 and < 300))
            throw new ArgumentException("Choose a supported interval. Saved updates require at least five minutes.");
        if (Token.Length > 0 && (Url.Length == 0 || Token.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))))
            throw new ArgumentException("Use a bearer token only with its own feed URL.");
        if (Url.Length > 0 && (!Uri.TryCreate(Url, UriKind.Absolute, out var address) ||
            address.Host.Length == 0 || address.UserInfo.Length != 0 || address.Fragment.Length != 0 ||
            !(address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp && address.IsLoopback)))
            throw new ArgumentException("Use HTTPS or a local loopback feed without embedded credentials or fragments.");
        // File existence, links and device type are checked by the provider on every read.
        if (FilePath.Length > 0 && (!Path.IsPathFullyQualified(FilePath) || FilePath.StartsWith(@"\\") ||
            FilePath.StartsWith("//") || Path.GetExtension(FilePath).ToLowerInvariant() is not (".json" or ".tsv" or ".csv")))
            throw new ArgumentException("Choose a local CSV, TSV or JSON price file.");
    }
}
