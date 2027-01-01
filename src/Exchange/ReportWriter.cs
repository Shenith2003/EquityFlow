using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace EquityFlow;

/// <summary>Export a snapshot. The destination is replaced only after the entire new file is closed.</summary>
public static class ReportWriter
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    public static void Write(string path, string title, string subtitle, IEnumerable<string> headers, IEnumerable<IEnumerable<object?>> rows)
    {
        var columns = headers.ToArray();
        var body = rows.Select(x => x.ToArray()).ToList();
        if (columns.Length == 0 || columns.Length > 16384 || body.Any(x => x.Length != columns.Length))
            throw new ArgumentException("The report needs a header for each field.");
        string full = Path.GetFullPath(path);
        string tmp = Path.Combine(Path.GetDirectoryName(full)!, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".pdf": Pdf(tmp, title, subtitle, columns, body); break;
                case ".xlsx": Excel(tmp, title, subtitle, columns, body); break;
                case ".csv": Csv(tmp, columns, body); break;
                default: throw new NotSupportedException("Choose .xlsx, .pdf or .csv.");
            }
            // A workbook may be the original data source even before the first migration.
            // Create-only is enforced at the filesystem boundary to close the dialog/write race.
            File.Move(tmp, full, !Path.GetExtension(full).Equals(".xlsx", StringComparison.OrdinalIgnoreCase));
        }
        finally { File.Delete(tmp); }
    }

    private static string Format(object? x) => x switch
    {
        DateTime d => d.ToString(d.TimeOfDay == TimeSpan.Zero ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm:ss", Invariant),
        DateOnly d => d.ToString("yyyy-MM-dd", Invariant),
        decimal n => n.ToString("0.############################", Invariant),
        null => "",
        _ => Convert.ToString(x, Invariant) ?? ""
    };

    private static void Csv(string path, string[] headers, List<object?[]> rows)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
        static string Field(object? x)
        {
            string s = Format(x);
            if (x is string && s.TrimStart() is [var first,..] && first is '=' or '+' or '-' or '@' &&
                !decimal.TryParse(s, NumberStyles.Number, Invariant, out _)) s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
        writer.WriteLine(string.Join(",", headers.Select(Field)));
        foreach (var row in rows) writer.WriteLine(string.Join(",", row.Select(Field)));
    }

    private static Stylesheet Styles()
    {
        static Font Face(string rgb, int size, bool bold = false)
        {
            var f = new Font();
            if (bold) f.Append(new Bold());
            f.Append(new FontSize { Val = size }, new Color { Rgb = rgb }, new FontName { Val = "Calibri" });
            return f;
        }
        static Fill Solid(string color) => new(new PatternFill(new ForegroundColor { Rgb = color },
            new BackgroundColor { Indexed = 64U }) { PatternType = PatternValues.Solid });
        static CellFormat Style(uint font, uint fill, bool number = false) =>
            new(new Alignment { Vertical = VerticalAlignmentValues.Center, WrapText = true })
            {
                FontId = font, FillId = fill, BorderId = 0, FormatId = 0, ApplyFont = true, ApplyFill = true,
                NumberFormatId = number ? 164U : 0U, ApplyNumberFormat = number, ApplyAlignment = true
            };
        return new Stylesheet(
            new NumberingFormats(new NumberingFormat { NumberFormatId = 164U, FormatCode = "#,##0.00##########;[Red](#,##0.00##########);0.00" }) { Count = 1U },
            new Fonts(Face("FF0F172A", 11), Face("FFFFFFFF", 16, true), Face("FF475569", 11), Face("FFFFFFFF", 11, true)) { Count = 4U },
            new Fills(new Fill(new PatternFill { PatternType = PatternValues.None }), new Fill(new PatternFill { PatternType = PatternValues.Gray125 }),
                Solid("FF0F172A"), Solid("FF2563EB"), Solid("FFF1F5F9")) { Count = 5U },
            new Borders(new Border()) { Count = 1U },
            new CellStyleFormats(new CellFormat()) { Count = 1U },
            new CellFormats(Style(0, 0), Style(1, 2), Style(2, 4), Style(3, 3), Style(0, 0, true), Style(0, 4), Style(0, 4, true)) { Count = 7U },
            new CellStyles(new CellStyle { Name = "Normal", FormatId = 0U, BuiltinId = 0U }) { Count = 1U });
    }

    private static void Excel(string path, string title, string subtitle, string[] headers, List<object?[]> rows)
    {
        if (rows.Count > 1048573) throw new ArgumentException("Too many rows. Narrow the report interval.");
        using var doc = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook);
        var wb = doc.AddWorkbookPart();
        var part = wb.AddNewPart<WorksheetPart>();
        wb.AddNewPart<WorkbookStylesPart>().Stylesheet = Styles();
        wb.Workbook = new Workbook(new Sheets(new Sheet { SheetId = 1U, Id = wb.GetIdOfPart(part), Name = "EquityFlow" }));
        var cols = new Columns();
        var body = new SheetData();
        var view = new SheetView(new Pane { VerticalSplit = 3, TopLeftCell = "A4", ActivePane = PaneValues.BottomLeft,
            State = PaneStateValues.Frozen }) { WorkbookViewId = 0, ShowGridLines = false };
        part.Worksheet = new Worksheet(new SheetViews(view), cols, body);
        static string Letter(int n) => n <= 0 ? "" : Letter((n-1)/26) + (char)('A' + (n-1)%26);
        static Cell TextCell(string s, uint style)
        {
            if (s.Length > 32767) throw new ArgumentException("One field exceeds Excel's cell limit. Use CSV.");
            return new Cell(new InlineString(new Text(s) { Space = SpaceProcessingModeValues.Preserve }))
                { DataType = CellValues.InlineString, StyleIndex = style };
        }
        var heading = new Row { RowIndex = 3U, Height = 26, CustomHeight = true };
        double totalWidth = 0;
        for (int i = 0; i < headers.Length; i++)
        {
            uint n = (uint)i + 1;
            double width = Math.Clamp(Math.Max(headers[i].Length + 6, rows.Select(r => Format(r[i]).Length + 4).DefaultIfEmpty(12).Max()), 15, 60);
            if (i == 0 && headers.Length <= 2) width = Math.Max(width, 42);
            cols.Append(new Column { Min = n, Max = n, Width = width, CustomWidth = true });
            totalWidth += width;
            heading.Append(TextCell(headers[i], 3U));
        }
        body.Append(new Row(TextCell("EquityFlow    /    " + title, 1)) { RowIndex = 1, Height = 38, CustomHeight = true },
            new Row(TextCell(subtitle, 2)) { RowIndex = 2, Height = 12 + 17 * Math.Max(1, Math.Ceiling(subtitle.Length / totalWidth)), CustomHeight = true },
            heading);
        uint idx = 3;
        foreach (var row in rows)
        {
            var r = new Row { RowIndex = ++idx };
            foreach (var value in row)
            {
                string text = Format(value);
                bool numeric = value is decimal or int or long or uint or short;
                // Preserve strings literally, including codes, IDs and long-precision decimal values.
                if (numeric && text.Replace(".", "").TrimStart('-', '0').Length <= 15)
                    r.Append(new Cell { DataType = CellValues.Number, CellValue = new CellValue(text), StyleIndex = idx % 2 == 0 ? 4U : 6U });
                else r.Append(TextCell(text, idx % 2 == 0 ? 0U : 5U));
            }
            body.Append(r);
        }
        string last = Letter(headers.Length);
        part.Worksheet.Append(new AutoFilter { Reference = $"A3:{last}{idx}" });
        if (headers.Length > 1) part.Worksheet.Append(new MergeCells(
            new MergeCell { Reference = "A1:" + last + "1" }, new MergeCell { Reference = "A2:" + last + "2" }));
        part.Worksheet.Append(new PageMargins { Left = .35, Right = .35, Top = .5, Bottom = .5, Header = .25, Footer = .25 },
            new PageSetup { Orientation = OrientationValues.Landscape, FitToHeight = 0U, FitToWidth = 1U });
    }

    private static readonly Lazy<bool> PdfFonts = new(() => GlobalFontSettings.UseWindowsFontsUnderWindows = true);

    private static void Pdf(string path, string title, string subtitle, string[] headers, List<object?[]> rows)
    {
        _ = PdfFonts.Value;
        using var doc = new PdfDocument();
        doc.Info.Author = "EquityFlow";
        doc.Info.Title = title;
        var font = new XFont("Arial", 9);
        var heading = new XFont("Arial", 9, XFontStyleEx.Bold);
        var name = new XFont("Arial", 17, XFontStyleEx.Bold);
        var ink = new XSolidBrush(XColor.FromArgb(15, 23, 42));
        var accent = new XSolidBrush(XColor.FromArgb(37, 99, 235));
        var muted = new XSolidBrush(XColor.FromArgb(71, 85, 105));
        var tint = new XSolidBrush(XColor.FromArgb(241, 245, 249));
        // Repeat the first field on wider tables so each column group can be cross-referenced.
        var groups = headers.Length <= 8 ? [Enumerable.Range(0, headers.Length).ToArray()] :
            Enumerable.Range(1, headers.Length - 1).Chunk(7).Select(xs => xs.Prepend(0).ToArray()).ToArray();
        const int left = 28, width = 785, line = 12, bottom = 554;
        for (int band = 0; band < groups.Length; band++)
        {
            var indices = groups[band];
            double colWidth = (double)width / indices.Length;
            XGraphics gfx = null!;
            int y = 0;
            List<string> Wrap(string s, XFont f, double max)
            {
                var result = new List<string>();
                foreach (string paragraph in s.Replace("\r", "").Split('\n'))
                {
                    string current = "";
                    foreach (var ch in paragraph.EnumerateRunes())
                    {
                        if (current.Length != 0 && gfx.MeasureString(current + ch, f).Width > max)
                        { result.Add(current); current = ""; }
                        current += ch;
                    }
                    result.Add(current);
                }
                return result;
            }
            void NewPage()
            {
                gfx?.Dispose();
                var page = doc.AddPage();
                page.Size = PageSize.A4;
                page.Orientation = PageOrientation.Landscape;
                gfx = XGraphics.FromPdfPage(page);
                gfx.DrawRectangle(accent, left, 25, 5, 21);
                gfx.DrawString("EquityFlow    /    " + title, name, ink, left+13, 42);
                y = 62;
                foreach (var part in Wrap(subtitle, font, width))
                { gfx.DrawString(part, font, muted, left, y); y += line; }
                y += 4;
                var captions = indices.Select(i => Wrap(headers[i], heading, colWidth - 12)).ToArray();
                int h = captions.Max(c => c.Count) * line + 10;
                gfx.DrawRectangle(ink, left, y, width, h);
                for (int c = 0; c < indices.Length; c++)
                    for (int k = 0; k < captions[c].Count; k++)
                        gfx.DrawString(captions[c][k], heading, XBrushes.White, left + colWidth * c + 6, y + 14 + k * line);
                y += h;
                if (y > bottom - 30) throw new ArgumentException("Shorten the report filters or column names.");
                gfx.DrawString($"EquityFlow    /    {DateTime.Today:yyyy-MM-dd}    •    {rows.Count:N0} rows", font, muted, left, 576);
                gfx.DrawString($"Column group {band+1}/{groups.Length}    •    Page {doc.PageCount}", font, muted, 680, 576);
            }
            NewPage();
            int rowNo = 0;
            foreach (var r in rows)
            {
                var cells = indices.Select(i => Wrap(Format(r[i]), font, colWidth - 12)).ToArray();
                int lines = cells.Max(x => x.Count);
                if (y + lines * line + 10 > bottom && lines <= 28) NewPage();
                for (int offset = 0; offset < lines;)
                {
                    if (y + line + 10 > bottom) NewPage();
                    int n = Math.Min(lines - offset, (bottom - y - 10) / line);
                    if (rowNo % 2 == 0) gfx.DrawRectangle(tint, left, y, width, line * n + 10);
                    for (int c = 0; c < cells.Length; c++)
                        for (int k = 0; k < n && k + offset < cells[c].Count; k++)
                        {
                            var text = cells[c][k + offset];
                            bool right = r[indices[c]] is decimal or int or long;
                            double x = left + c * colWidth + (right ? colWidth - 6 - gfx.MeasureString(text, font).Width : 6);
                            gfx.DrawString(text, font, ink, x, y + 14 + k * line);
                        }
                    offset += n;
                    y += n * line + 10;
                }
                rowNo++;
            }
            gfx.Dispose();
        }
        doc.Save(path);
    }
}

