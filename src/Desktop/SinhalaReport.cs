using System.Globalization;
using System.Windows.Documents;
using System.Windows.Media.Imaging;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace EquityFlow;

/// WPF shapes Sinhala and mixed-script strings with the system fonts before PDF embedding.
/// Page bitmaps preserve glyph placement. Excel and CSV remain available as structured text.
public static class SinhalaReport
{
    public static bool ContainsSinhala(string subtitle,object?[][] rows)
    {
        static bool HasScript(string text)=>text.Any(c=>c is >= '\u0D80' and <= '\u0DFF');
        return HasScript(subtitle)||rows.Any(row=>row.OfType<string>().Any(HasScript));
    }

    public static DocumentPaginator Paginate(string title,string subtitle,string[] headings,object?[][] rows,double width,double height)
    {
        var document=new FlowDocument
        {
            PagePadding=new Thickness(32,30,32,50), PageHeight=height, PageWidth=width, ColumnWidth=width,
            FontFamily=new("Segoe UI, Nirmala UI, Iskoola Pota"), FontSize=13, Foreground=new SolidColorBrush(Color.FromRgb(15,23,42)),
            Background=Brushes.White
        };
        document.Blocks.Add(new Paragraph(new Run("EquityFlow    /    "+title))
            { Background=new SolidColorBrush(Color.FromRgb(15,23,42)),Foreground=Brushes.White,Padding=new(13),
                FontWeight=FontWeights.Bold,FontSize=18,KeepWithNext=true });
        document.Blocks.Add(new Paragraph(new Run(subtitle)){Foreground=Brushes.DarkSlateGray,Margin=new(0,8,0,12)});
        foreach(var row in rows)
        {
            if(row.Length!=headings.Length)throw new InvalidDataException("Invalid report row.");
            var paragraph=new Paragraph{BorderBrush=Brushes.LightSteelBlue,BorderThickness=new(0,1,0,0),Padding=new(0,8,0,8),Margin=new(0)};
            for(int i=0;i<row.Length;i++)
            {
                string value=row[i] switch
                {
                    DateTime d=>d.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture),
                    null=>"—", _=>Convert.ToString(row[i],CultureInfo.InvariantCulture)??""
                };
                paragraph.Inlines.Add(new Bold(new Run(headings[i]+"  ")){Foreground=new SolidColorBrush(Color.FromRgb(32,77,159))});
                paragraph.Inlines.Add(new Run(value+"        "));
            }
            document.Blocks.Add(paragraph);
        }
        var paginator=((IDocumentPaginatorSource)document).DocumentPaginator;
        if(paginator is DynamicDocumentPaginator pages)pages.IsBackgroundPaginationEnabled=false;
        paginator.PageSize=new Size(width,height);
        return paginator;
    }

    public static void WritePdf(string path,string title,string subtitle,string[] headings,object?[][] rows)
    {
        if(!string.Equals(Path.GetExtension(path),".pdf",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a PDF destination.");
        string destination=Path.GetFullPath(path);
        string temp=Path.Combine(Path.GetDirectoryName(destination)!,Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            using var pdf=new PdfDocument();
            pdf.Info.Title=title;
            pdf.Info.Author="EquityFlow";
            const int width=794,height=1123,density=2;
            var pager=Paginate(title,subtitle,headings,rows,width,height);
            pager.ComputePageCount();
            for(int i=0;i<pager.PageCount;i++)
            {
                using var page=pager.GetPage(i);
                var visual=new DrawingVisual();
                using(var graphics=visual.RenderOpen())
                {
                    var rect=new Rect(0,0,width,height);
                    graphics.DrawRectangle(Brushes.White,null,rect);
                    graphics.DrawRectangle(new VisualBrush(page.Visual){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=rect,Stretch=Stretch.Fill},null,rect);
                    string caption=$"EquityFlow      •      {DateTime.Today:yyyy-MM-dd}      •      {i+1} / {pager.PageCount}";
                    graphics.DrawText(new FormattedText(caption,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                        new Typeface("Segoe UI"),11,Brushes.SlateGray,density),new Point(32,height-34));
                }
                var bitmap=new RenderTargetBitmap(width*density,height*density,96*density,96*density,PixelFormats.Pbgra32);
                bitmap.Render(visual);
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var png=new MemoryStream();
                encoder.Save(png);
                png.Position=0;
                var output=pdf.AddPage();output.Size=PdfSharp.PageSize.A4;
                using var image=XImage.FromStream(png);
                using var painter=XGraphics.FromPdfPage(output);
                painter.DrawImage(image,0,0,output.Width.Point,output.Height.Point);
            }
            pdf.Save(temp);
            File.Move(temp,destination,true);
        }
        finally { File.Delete(temp); }
    }
}
