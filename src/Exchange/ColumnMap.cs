namespace EquityFlow;

public sealed record InputColumn(int Index,string Header,string Example,string Suggested);
public sealed class MappingSheet
{
    internal Table Data { get; }
    internal MappingSheet(Table data)=>Data=data;
    public string Name=>Data.Name;
    public int[] HeaderRows=>Data.Rows.Take(30).Select(r=>r.Number).ToArray();
    public IEnumerable<string> DataPreview(int number)=>Data.Rows.First(x=>x.Number==number).Cells.Values.Take(4).Select(s=>s[..Math.Min(21,s.Length)]);
    public InputColumn[] Columns(int headerNumber)
    {
        var header=Data.Rows.First(r=>r.Number==headerNumber);
        if(header.Cells.Count>128)throw new InvalidDataException("Choose a table with at most 128 columns.");
        return header.Cells.OrderBy(x=>x.Key).Select(x=>new InputColumn(x.Key,x.Value,
            Data.Rows.FirstOrDefault(r=>r.Number>headerNumber&&r[x.Key]!="")?[x.Key]??"",Importer.Suggestion(x.Value))).ToArray();
    }
}

public static partial class Importer
{
    public static readonly string[] MappingFields=["Ignore","Date","Code","Name","Side","Ordered","Filled","Settlement","Quantity",
        "Price","Fee","Other","Reference","Contract","Net","Amount","Deposit","Withdrawal","Dividend","Tax","Destination","State",
        "Close","Open","High","Low","Volume","Market cap","Source","Notes","Balance","Buy quantity","Buy price","Sell quantity","Sell price"];
    internal static string Suggestion(string label)=>Alias(label) is {Length:>0} value&&MappingFields.Contains(value)?value:"Ignore";

    public static MappingSheet[] MappingSheets(string path)
    {
        CheckSize(path);
        IEnumerable<Table> data=Path.GetExtension(path).ToLowerInvariant() switch{
            ".csv" or ".tsv"=>[Delimited(ReadText(path),"Statement")],
            ".xlsx"=>Workbook(path),
            _=>throw new InvalidDataException("Choose a CSV, TSV or Excel file.")
        };
        return data.Where(t=>t.Rows.Count>1 && t.Name.Trim().ToUpperInvariant() is not ("SHARES" or "PROFIT CALCULATOR"))
            .Select(t=>new MappingSheet(t)).ToArray();
    }

    public static ImportPlan PreviewMapping(MappingSheet sheet,int headerRow,IReadOnlyDictionary<int,string> choices,
        string file, Book book,string p,string a,bool toBank=true)
    {
        // Use the same in-memory cells the user reviewed. File changes cannot race the preview.
        var table=sheet.Data;
        if(!sheet.HeaderRows.Contains(headerRow))throw new ArgumentException("Choose a row containing headings.");
        var header=table.Rows.First(x=>x.Number==headerRow);
        var map=choices.Where(x=>x.Value!="Ignore").ToDictionary();
        if(map.Any(kv=>!header.Cells.ContainsKey(kv.Key)||!MappingFields.Contains(kv.Value)))
            throw new ArgumentException("Unknown source or destination column.");
        if(map.Values.Distinct().Count()!=map.Count)throw new ArgumentException("Map each destination only once.");
        var fields=map.Values.ToHashSet();
        if(fields.Contains("Date")==fields.Contains("Filled"))
            throw new ArgumentException("Select one effective date column, either Date or Filled.");
        if(!fields.Overlaps(["Close","Price","Side","Dividend","Deposit","Withdrawal"]))
            throw new ArgumentException("Select a closing price, side, dividend or cash amount column.");
        var quotes=fields.Contains("Close")||fields.Contains("Price")&&!fields.Contains("Side");
        if(quotes && !IsPriceList(fields))
            throw new ArgumentException("Import prices and financial events separately. Use Side for trades and choose only one closing price for quotes.");
        if(!quotes && fields.Overlaps(["Open","High","Low","Volume","Market cap","Source"]))
            throw new ArgumentException("Ignore market data columns when importing financial events.");
        if(!fields.Contains("Side") && fields.Contains("Dividend") && fields.Overlaps(["Deposit","Withdrawal"]))
            throw new ArgumentException("Choose a Side column or import dividends separately from cash transfers.");
        if(!fields.Contains("Code") && fields.Overlaps(["Close","Price","Dividend"]))
            throw new ArgumentException("Choose the security code column.");
        // Canonical names going back through the same field parser must round trip unambiguously.
        var labels=map.ToDictionary(k=>k.Key,k=>k.Value switch{
            "Other"=>"Other fees","Ordered"=>"Order date","State"=>"Status",_=>k.Value});
        if(labels.Any(kv=>Alias(kv.Value)!=map[kv.Key]))throw new ArgumentException("Unsupported column mapping.");
        var replacement=new SourceRow(headerRow,labels);
        // A custom mapping deliberately treats one sheet as a generic statement, without workbook-derived settings.
        var selected=table with{Name="Mapped • "+table.Name,Rows=[replacement,..table.Rows.Where(r=>r.Number>headerRow)]};
        var parser=new Parser(book,p,a,toBank,file);
        parser.Parse(selected);
        var plan=parser.Finish();
        plan.Mappings.Clear();
        plan.Mappings.AddRange(map.Select(kv=>$"{header[kv.Key]} → {kv.Value}"));
        return plan;
    }

    private static bool IsPriceList(HashSet<string> fields)=>
        fields.Contains("Close")!=fields.Contains("Price") &&
        fields.IsSubsetOf(["Date","Filled","Code","Name","Close","Price","Open","High","Low","Volume","Market cap","Source"]);
}
