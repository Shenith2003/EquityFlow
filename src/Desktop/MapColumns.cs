namespace EquityFlow;
public partial class Shell
{
    void ChooseMap()
    {
        if(vm.Paper||vm.P==null||vm.A==null)throw new InvalidOperationException(L("Choose a real portfolio and broker account.","සැබෑ කළඹක් සහ තැරැව් ගිණුමක් තෝරන්න."));
        var p=vm.P;var a=vm.A;
        var file=OpenFile("Excel / CSV / TSV|*.xlsx;*.csv;*.tsv");
        if(file==null)return;
        string filename=Path.GetFileName(file);
        var sheets=ReadDocument(this,filename,()=>Importer.MappingSheets(file));
        if(sheets==null)return;
        if(sheets.Length==0)throw new ArgumentException(L("No readable table found.","වගුවක් සොයාගත නොහැකිය."));
        var setup=new Form(this,L("Select an input table","දත්ත වගුව තෝරන්න"),568,508);
        setup.Note(L("Map one price list or broker statement. Use Choose file for full Stock Overview migration including preferences and reconciliation.",
            "මිල ලැයිස්තුවක් හෝ තැරැව් වාර්තාවක් තෝරන්න. Stock Overview හි සියලු පිටු සඳහා ගොනුව තෝරන්න භාවිත කරන්න."));
        var sheet=setup.Field(L("Sheet","පත්‍රය"),Pick(sheets.Select(t=>t.Name),localize:false));
        var head=setup.Field(L("Heading row","ශීර්ෂ පේළිය"),new ComboBox());
        void Populate(){
            var s=sheets[sheet.SelectedIndex];head.ItemsSource=s.HeaderRows.Select(i=>i+"    "+string.Join("   •   ",s.DataPreview(i))).ToArray();head.SelectedIndex=0;
        }
        sheet.SelectionChanged+=(_,_)=>Populate();Populate();
        var bank=setup.Choice(L("Missing dividend destination","ලාභාංශ ගිණුම නොමැති විට"),["Bank","Broker"]);
        if(!setup.Run(()=>true,L("Map columns","තීරු ගළපන්න")))return;
        var data=sheets[sheet.SelectedIndex];
        var number=data.HeaderRows[head.SelectedIndex];
        var f=new Form(this,L("Map columns","තීරු ගළපන්න"),790,704);
        f.Note(L("Select a destination for each header. Leave unused columns on Ignore. The first nonempty value appears below each header.",
            "එක් එක් තීරුව ගළපන්න. අවශ්‍ය නොවන තීරු නොසලකා හරින්න. ශීර්ෂය යටතේ පළමු අගය පෙන්වයි."));
        var choices=new Dictionary<int,ComboBox>();
        foreach(var col in data.Columns(number)){
            var c=Pick(Importer.MappingFields,col.Suggested,220,localize:false);choices[col.Index]=c;
            if(vm.IsSi)SinhalaCell.Bind(c,"Mapping");
            System.Windows.Automation.AutomationProperties.SetName(c,col.Header);
            var ht=Txt("",13,"Ink",true);ht.Text=col.Header;
            var sample=Txt("",12,"Soft");sample.Text=col.Example;
            sample.TextWrapping=TextWrapping.NoWrap;sample.TextTrimming=TextTrimming.CharacterEllipsis;
            f.Add(Pair(Col(ht,sample),c).Gap(bottom:13));
        }
        ImportPlan? plan=null;
        var original=book;
        if(f.Run(()=>{
            var mapping=choices.ToDictionary(x=>x.Key,x=>(string)x.Value.SelectedItem);
            bool toBank=bank.SelectedIndex==0;
            plan=ReadDocument(f,filename,()=>Importer.PreviewMapping(data,number,mapping,file,original,p,a,toBank));
            return plan!=null;
        },L("Preview and validate","පරීක්ෂා කරන්න")))
            ReviewPlan(plan!,original,p,a,$"{vm.Port(p)}    /    {vm.Broker(a)}    /    {vm.Currency}",filename);
    }
}
