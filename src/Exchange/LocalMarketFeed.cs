using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;

namespace EquityFlow;

/// <summary>Poll a single price snapshot from a local exporter. Never open it for writing.</summary>
public sealed class LocalMarketFeed(string path) : IMarketProvider
{
    const int MaxBytes = 12_000_000;
    const int MaxRows = 100_000;
    const string ChooseFile = "Choose an existing local CSV, TSV or JSON price file. Network paths and links are not supported.";
    static readonly UTF8Encoding Utf8 = new(false, true);
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { AllowDuplicateProperties = false };
    static readonly string[] Timestamps = [
        "yyyy-MM-dd", "yyyy-MM-dd'T'HH:mmK", "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"
    ];

    public static string ValidatePath(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
                path.StartsWith("//", StringComparison.Ordinal) || path.StartsWith(@"\\", StringComparison.Ordinal))
                throw new ArgumentException();
            // Reject UNC, NT device namespaces and alternate data streams before touching the file system.
            if (OperatingSystem.IsWindows() && (!char.IsAsciiLetter(path[0]) || path[1] != ':' ||
                path[2] is not ('\\' or '/') || path.AsSpan(2).Contains(':')))
                throw new ArgumentException();
            var full = Path.GetFullPath(path);
            var root = Path.GetPathRoot(full)!;
            if (Path.GetExtension(full).ToLowerInvariant() is not (".csv" or ".tsv" or ".json") ||
                new DriveInfo(root).DriveType is not (DriveType.Fixed or DriveType.Removable or DriveType.Ram))
                throw new ArgumentException();

            // Check each parent first so a junction or symbolic link never becomes a network read.
            string current = root;
            foreach (var part in full[root.Length..].Split(Path.DirectorySeparatorChar))
            {
                if (OperatingSystem.IsWindows() && (part.EndsWith(' ') || part.EndsWith('.') ||
                    Regex.IsMatch(part, @"\A(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[0-9¹²³]) *(?:\.|\z)",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)))
                    throw new ArgumentException();
                current = Path.Combine(current, part);
                var attributes = File.GetAttributes(current);
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Device | FileAttributes.Offline)) != 0 ||
                    (attributes.HasFlag(FileAttributes.Directory) == (current == full)))
                    throw new ArgumentException();
            }
            return full;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new ArgumentException(ChooseFile);
        }
    }

    public async Task<MarketBatch> ReadAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var file = ValidatePath(path);
        var before = new FileInfo(file);
        long length = before.Length;
        if (length is <= 0 or > MaxBytes) throw new InvalidDataException("Choose a non-empty price file up to 12 MB.");
        // Give an exporter time to finish. FileShare.Read excludes open writers and replacement
        // during the read on Windows. A changed file is retried by the next poll.
        await Task.Delay(150, token).ConfigureAwait(false);
        ValidatePath(file);
        byte[] data;
        await using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true))
        {
            if (stream.Length != length || File.GetLastWriteTimeUtc(file) != before.LastWriteTimeUtc)
                throw new InvalidDataException("The price file changed. Wait for the next refresh.");
            data = new byte[(int)length];
            await stream.ReadExactlyAsync(data, token).ConfigureAwait(false);
            if (stream.Length != length || File.GetLastWriteTimeUtc(file) != before.LastWriteTimeUtc)
                throw new InvalidDataException("The price file changed. Wait for the next refresh.");
        }
        token.ThrowIfCancellationRequested();
        var bytes = data.AsSpan();
        if (bytes.StartsWith(Encoding.UTF8.Preamble)) bytes = bytes[3..];
        var extension = Path.GetExtension(file).ToLowerInvariant();
        MarketBatch batch;
        try
        {
            batch = extension == ".json"
                ? JsonSerializer.Deserialize<MarketBatch>(bytes, Json) ?? throw new InvalidDataException("Missing market snapshot.")
                : Delimited(Utf8.GetString(bytes), extension == ".csv" ? "," : "\t", token);
        }
        catch (Exception ex) when (ex is MalformedLineException or DecoderFallbackException or JsonException)
        {
            throw new InvalidDataException("Invalid UTF-8 market snapshot. Check the completed export and its format.");
        }
        if (batch.Prices?.Count > MaxRows || batch.Announcements?.Count > MaxRows)
            throw new InvalidDataException("Use at most 100,000 prices or notices per file.");
        // Apply the same source, duplicate, timestamp and price-range rules as the online adapter.
        // The caller will compare the resulting snapshot against its own book.
        _ = AuthorizedFeed.Changes(new Book(), batch, true);
        token.ThrowIfCancellationRequested();
        return batch;
    }

    static string Column(string header) => header.Trim().ToUpperInvariant().Replace(" ", "").Replace("_", "") switch
    {
        "CODE" or "SYMBOL" or "TICKER" or "SECURITYCODE" => "Code",
        "DATE" or "TIMESTAMP" or "DATETIME" or "TRADEDATE" => "Date",
        "TIME" or "TRADETIME" => "Time",
        "CLOSE" or "PRICE" or "LAST" or "CLOSINGPRICE" or "LASTPRICE" or "TRADEPRICE" or "LASTTRADEDPRICE" or "LTP" => "Close",
        "OPEN" => "Open", "HIGH" => "High", "LOW" => "Low", "VOLUME" => "Volume",
        "MARKETCAP" or "MARKETCAPITALIZATION" => "MarketCap",
        "PREVIOUSCLOSE" or "PREVCLOSE" => "PreviousClose",
        "SOURCE" or "PROVIDER" => "Source", "NAME" or "COMPANYNAME" => "Name", "CLASS" => "Class", "SECTOR" => "Sector",
        _ => throw new InvalidDataException("Use a price-only snapshot. Unknown or blank column in the header.")
    };

    static MarketBatch Delimited(string text, string delimiter, CancellationToken token)
    {
        using var reader = new TextFieldParser(new StringReader(text))
            { TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = true };
        reader.SetDelimiters(delimiter);
        var columns = new Dictionary<string, int>();
        foreach (var header in reader.ReadFields() ?? [])
            if (!columns.TryAdd(Column(header), columns.Count))
                throw new InvalidDataException("Each price column must appear only once.");
        if (!columns.ContainsKey("Code") || !columns.ContainsKey("Date") || !columns.ContainsKey("Close"))
            throw new InvalidDataException("Include Code, Date and Close in the header.");
        var quotes = new List<Quote>();
        string? source = null;
        while (!reader.EndOfData)
        {
            token.ThrowIfCancellationRequested();
            long row = reader.LineNumber;
            var values = reader.ReadFields() ?? [];
            if (values.Length != columns.Count || values.Any(s => s.Any(char.IsControl)))
                throw new InvalidDataException($"Invalid fields on price row {row}.");
            if (quotes.Count >= MaxRows) throw new InvalidDataException("Use at most 100,000 prices per file.");
            string? Get(string name) => columns.TryGetValue(name, out int i) && values[i].Trim() is { Length: > 0 } s ? s : null;
            decimal? Number(string name)
            {
                if (Get(name) is not { } s) return null;
                // Reject values that decimal.TryParse would silently round.
                if (s.Length > 60 || !Regex.IsMatch(s, @"\A[0-9]+(?:\.[0-9]+)?\z") ||
                    !decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var result) ||
                    result.ToString(CultureInfo.InvariantCulture).TrimStart('0') != s.TrimStart('0'))
                    throw new InvalidDataException($"Invalid decimal in {name} on price row {row}.");
                return result;
            }
            string code = Get("Code")?.ToUpperInvariant() ?? "";
            if (!Regex.IsMatch(code, @"\A[A-Z0-9][A-Z0-9._& /-]{0,49}\z"))
                throw new InvalidDataException($"Invalid security code on price row {row}.");
            string stamp = Get("Date") ?? "";
            if (columns.ContainsKey("Time"))
            {
                if (stamp.Length != 10 || Get("Time") is not { } time)
                    throw new InvalidDataException($"Use a date and a separate time on price row {row}.");
                stamp += "T" + time;
            }
            if (stamp.EndsWith('.') || !DateTime.TryParseExact(stamp.Replace(' ', 'T'), Timestamps, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var date))
                throw new InvalidDataException($"Use an ISO date or timestamp on price row {row}.");
            string rowSource = Get("Source") ?? "Local file";
            source ??= rowSource;
            if (source != rowSource) throw new InvalidDataException("Use one source per price snapshot.");
            quotes.Add(new Quote(code, date, Number("Close") ?? throw new InvalidDataException($"Missing close on price row {row}."),
                Number("Open"), Number("High"), Number("Low"), Number("Volume"), Number("MarketCap"),
                Get("Name"), Get("Sector"), Get("Class"), Number("PreviousClose")));
        }
        return new MarketBatch(source ?? "Local file", "Local snapshot", quotes);
    }
}
