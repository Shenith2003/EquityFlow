using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.VisualBasic.FileIO;
using UglyToad.PdfPig;

namespace EquityFlow;

internal record SourceRow(int Number, Dictionary<int, string> Cells)
{
    public string this[int column] => Cells.GetValueOrDefault(column, "");
}

internal record Table(string Name, List<SourceRow> Rows, bool Excel = false, bool Epoch1904 = false);

public static partial class Importer
{
    const int MaxRows = 100_000;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static void CheckSize(string path)
    {
        if (new FileInfo(path).Length > 50L * 1024 * 1024)
            throw new InvalidDataException("File exceeds 50 MB. Split it into smaller files before review.");
    }

    // Read-only and cached values only. No formula evaluation, external links or macros.
    private static IEnumerable<Table> Workbook(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, true))
            if (zip.Entries.Sum(x => x.Length) > 150L * 1024 * 1024)
                throw new InvalidDataException("Expanded workbook exceeds 150 MB. Split it into smaller files.");
        stream.Position = 0;
        using var file = SpreadsheetDocument.Open(stream, false, new OpenSettings { MaxCharactersInPart = 100_000_000 });
        var wb = file.WorkbookPart ?? throw new InvalidDataException("Missing workbook.");
        var workbook = wb.Workbook ?? throw new InvalidDataException("Missing workbook definition.");
        var epoch = workbook.WorkbookProperties?.Date1904?.Value ?? false;
        string[] strings = wb.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>()
            .Select(x => x.InnerText.Trim()).ToArray() ?? [];
        foreach (var sheet in workbook.Descendants<Sheet>())
        {
            if (sheet.Id?.Value is not string id || wb.GetPartById(id) is not WorksheetPart part) continue;
            var data = new Table(sheet.Name?.Value ?? id, [], true, epoch);
            int rowNumber = 0;
            var worksheet = part.Worksheet ?? throw new InvalidDataException("Missing sheet definition.");
            foreach (var row in worksheet.Descendants<Row>())
            {
                rowNumber = row.RowIndex == null ? rowNumber + 1 : checked((int)row.RowIndex.Value);
                var fields = new Dictionary<int, string>();
                int col = 0;
                foreach (var c in row.Elements<Cell>())
                {
                    if (c.CellReference?.Value is string address)
                    {
                        col = 0;
                        foreach (char ch in address.TakeWhile(char.IsAsciiLetter))
                            col = checked(col * 26 + char.ToUpperInvariant(ch) - 'A' + 1);
                    }
                    else col++;
                    var type = c.DataType?.Value;
                    string v = (c.CellValue?.Text ?? c.InlineString?.InnerText ?? "").Trim();
                    if (type == CellValues.SharedString)
                        v = int.TryParse(v, out var index) && index >= 0 && index < strings.Length ? strings[index] : "#REF!";
                    else if (type == CellValues.Boolean) v = v == "1" ? "TRUE" : "FALSE";
                    else if ((type == null || type == CellValues.Number) &&
                             decimal.TryParse(v, NumberStyles.Float, Invariant, out var numeric))
                        // Excel commits 15 significant decimal digits, OOXML often contains binary tail noise.
                        v = numeric.ToString("G15", Invariant);
                    if (v.Length > 0) fields[col] = v;
                }
                if (fields.Count != 0) data.Rows.Add(new(rowNumber, fields));
                if (data.Rows.Count > MaxRows) throw new InvalidDataException("Import at most 100,000 rows per sheet.");
            }
            yield return data;
        }
    }

    // Count only separators outside quoted fields. Thousands separators in data rows
    // should not outweigh a consistent tab or semicolon in every row, including the header.
    private static string DetectDelimiter(string text)
    {
        const string delimiters=",\t;|";
        var rows=new List<int[]>();
        var counts=new int[delimiters.Length];
        bool quoted=false;
        int limit=Math.Min(text.Length,128*1024);
        for(int i=0;i<limit && rows.Count<40;i++)
        {
            char c=text[i];
            if(c=='"')
            {
                if(quoted && i+1<limit && text[i+1]=='"'){i++;continue;}
                quoted=!quoted;
            }
            if(quoted)continue;
            if(c is '\r' or '\n')
            {
                if(counts.Any(x=>x>0)){rows.Add(counts);counts=new int[delimiters.Length];}
                continue;
            }
            int index=delimiters.IndexOf(c);
            if(index>=0)counts[index]++;
        }
        if(counts.Any(x=>x>0))rows.Add(counts);
        int best=Enumerable.Range(0,delimiters.Length)
            .OrderByDescending(i=>rows.Count(r=>r[i]>0))
            .ThenByDescending(i=>rows.Where(r=>r[i]>0).GroupBy(r=>r[i]).Select(g=>g.Count()).DefaultIfEmpty().Max())
            .ThenByDescending(i=>rows.FirstOrDefault()?[i]??0)
            .First();
        return delimiters[best].ToString();
    }

    private static Table Delimited(string text, string source)
    {
        string delimiter=DetectDelimiter(text);
        using var parser = new TextFieldParser(new StringReader(text.TrimStart('\uFEFF')))
        { TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = true };
        parser.SetDelimiters(delimiter);
        var table = new Table(source, []);
        while (!parser.EndOfData)
        {
            int number = checked((int)parser.LineNumber);
            string[] cells = parser.ReadFields() ?? [];
            Dictionary<int, string> values = [];
            for (int i = 0; i < cells.Length; i++)
                if (cells[i].Trim() is string { Length: > 0 } value) values[i + 1] = value;
            if (values.Count != 0) table.Rows.Add(new(number, values));
            if (table.Rows.Count > MaxRows) throw new InvalidDataException("Import at most 100,000 rows at once.");
        }
        return table;
    }

    /// <summary>Extract locally, without writing a copy or sending a document to a provider.</summary>
    public static string ReadText(string path, string? tesseractPath = null)
    {
        CheckSize(path);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".txt" or ".csv" or ".tsv") return File.ReadAllText(path);
        if (ext is ".png" or ".jpg" or ".jpeg" or ".tif" or ".tiff" or ".bmp")
            return Ocr(tesseractPath, path, null);
        if (ext != ".pdf") throw new NotSupportedException("Choose a PDF, image, CSV or text document.");
        using var pdf = PdfDocument.Open(path);
        if (pdf.NumberOfPages > 500) throw new InvalidDataException("Limit each document to 500 pages.");
        var result = new StringBuilder();
        foreach (var page in pdf.GetPages())
        {
            var words = page.GetWords().OrderByDescending(w => w.BoundingBox.Bottom).ToList();
            if (words.Count == 0)
            {
                if (pdf.NumberOfPages > 40)
                    throw new InvalidDataException("For OCR, split the document into sets of up to 40 pages.");
                result.AppendLine(Ocr(tesseractPath, path, page.Number));
                continue;
            }
            // Tolerate minor baseline differences between cells on the same printed line.
            for (int i = 0; i < words.Count;)
            {
                int j = i + 1;
                while (j < words.Count && words[i].BoundingBox.Bottom - words[j].BoundingBox.Bottom < 2.5) j++;
                result.AppendLine(string.Join(" ", words.GetRange(i, j - i).OrderBy(w => w.BoundingBox.Left).Select(w => w.Text)));
                i = j;
            }
        }
        return result.ToString();
    }

    private static string Ocr(string? executable, string document, int? page)
    {
        if (string.IsNullOrWhiteSpace(executable) || !Path.IsPathFullyQualified(executable)
            || !string.Equals(Path.GetFileName(executable), "tesseract.exe", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(executable))
            throw new InvalidDataException("An image needs local OCR. Select a trusted tesseract.exe or provide a text PDF or CSV.");
        string source = Path.GetFullPath(document);
        if (!page.HasValue) return Run(executable, [source, "stdout", "--psm", "6"]);
        string renderer = Path.Combine(Path.GetDirectoryName(executable)!, "pdftoppm.exe");
        if (!File.Exists(renderer))
            throw new InvalidDataException("Scanning a PDF needs pdftoppm.exe beside Tesseract. Alternatively open individual page images.");
        string directory = Directory.CreateTempSubdirectory("EquityFlow-OCR-").FullName;
        string prefix = Path.Combine(directory, "page");
        string image = prefix + ".png";
        try
        {
            string n = page.Value.ToString(Invariant);
            Run(renderer, ["-f", n, "-l", n, "-scale-to", "3000", "-png", "-singlefile", source, prefix]);
            return Run(executable, [image, "stdout", "--psm", "6"]);
        }
        finally
        {
            File.Delete(image);
            Directory.Delete(directory);
        }
    }

    private static string Run(string executable, string[] args)
    {
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(executable)!,
            RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8
        };
        foreach (string arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new InvalidDataException("Could not launch OCR.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60000))
        {
            process.Kill(true);
            throw new TimeoutException("Local OCR exceeded one minute for this image.");
        }
        Task.WaitAll(output, error);
        if (process.ExitCode != 0) throw new InvalidDataException("OCR failed. Verify the document and local language data.");
        return output.Result;
    }

    // Conservative fixed-column statement fallback. Unrecognized lines mentioning trades are retained for review.
    private static Table ContractRows(string text, string source)
    {
        string[] labels = ["Date", "Side", "Code", "Quantity", "Price", "Fee", "Net", "Reference"];
        var header = new SourceRow(0, labels.Select((x,i) => (x,i)).ToDictionary(t => t.i + 1, t => t.x));
        var table = new Table(source, [header]);
        var labeled = new Dictionary<int, string>();
        int n = 0, first = 0;
        void Flush()
        {
            if (labeled.Count != 0) table.Rows.Add(new(first, labeled));
            labeled = [];
        }
        foreach (string line in text.Split('\n', StringSplitOptions.TrimEntries))
        {
            n++;
            if (line.Length == 0) continue;
            var parts = line.Split(':', 2, StringSplitOptions.TrimEntries);
            if (parts.Length == 2)
            {
                string field = Alias(parts[0]);
                int idx = Array.IndexOf(labels, field) + 1;
                if (field == "Filled") idx = 1;
                if (field == "Contract") idx = 8;
                if (idx != 0)
                {
                    if (labeled.ContainsKey(idx)) Flush();
                    if (labeled.Count == 0) first = n;
                    labeled[idx] = parts[1];
                    continue;
                }
            }
            var columns = Regex.Split(line, @"\s+");
            if (!columns.Any(w => w.ToUpperInvariant() is "BUY" or "SELL")) continue;
            Flush();
            if (columns.Length > labels.Length || columns.Length < 6)
                table.Rows.Add(new(n, new() { [1] = "Unrecognized statement line" }));
            else
                table.Rows.Add(new(n, columns.Select((x,i) => (x,i)).ToDictionary(t => t.i + 1, t => t.x)));
        }
        Flush();
        return table;
    }
}

