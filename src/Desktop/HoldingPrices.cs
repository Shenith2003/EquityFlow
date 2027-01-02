using System.Globalization;
using System.Windows.Automation;

namespace EquityFlow;

public partial class Shell
{
    FrameworkElement HoldingPrices()
    {
        var holdings=snap.Holdings.Where(h=>h.Quantity>0).OrderBy(h=>h.Code).ThenBy(h=>h.AccountId).ToList();
        int covered=holdings.Count(h=>h.Price.HasValue);
        var source=PriceSource;
        static string Ink(decimal? delta)=>delta>0?"Good":delta<0?"Bad":"Ink";
        var top=Bar(Txt(L("Unrealized P/L","විකුණා නැති කොටස්වල ලාභය / අලාභය"),16,"Ink",true).Gap(right:14),
            Txt(Signed(snap.Unrealized),18,Ink(snap.Unrealized),true).Gap(right:9),
            Txt(Pct(Calc.Percent(snap.Unrealized,snap.Cost)),14,Ink(snap.Unrealized),true));
        var actions=Bar();
        if(!source.Enabled && vm.Currency=="LKR")
            actions.Children.Add(Btn(L("Connect CSE","CSE සම්බන්ධ කරන්න"),()=>FeedSettings(true),true));
        if(source.Enabled)actions.Children.Add(Btn(L("Refresh","යාවත්කාලීන කරන්න"),()=>_=FetchAsync(true)));
        actions.Children.Add(Btn(L("Price updates","මිල යාවත්කාලීන"),FeedSettings));
        var coverage=Txt($"{covered}/{holdings.Count} "+L("priced","මිල ඇත"),12,covered==holdings.Count?"Accent":"Warning",true);
        marketLabel=Txt(MarketStatus()+(feedError==""?"":"\n"+feedError),12,feedError==""?"Soft":"Warning");
        AutomationProperties.SetAutomationId(marketLabel,"HoldingPriceStatus");
        var panel=Col(Pair(top,actions),Pair(marketLabel,coverage.Gap(left:10)).Gap(top:1,bottom:12));

        var grid=new Grid();
        AutomationProperties.SetName(grid,"Holding prices");
        foreach(double weight in new double[]{1.42,.65,1,1,1.15,1.08,.92,1.42})
            grid.ColumnDefinitions.Add(new(){Width=new GridLength(weight,GridUnitType.Star)});
        void Line(bool header=false){
            grid.RowDefinitions.Add(new(){Height=GridLength.Auto});
            var stripe=new Border{Background=B(header?"Tint":"Card"),BorderBrush=B("Edge"),BorderThickness=new(0,0,0,1)};
            Grid.SetRow(stripe,grid.RowDefinitions.Count-1);Grid.SetColumnSpan(stripe,grid.ColumnDefinitions.Count);grid.Children.Add(stripe);
        }
        void Cell(int column,string value,string ink="Ink",bool bold=false,string? detail=null,string? title=null)
        {
            bool header=grid.RowDefinitions.Count==1;
            TextBlock LabelBlock(string text,double size,string color,bool strong)
            {
                var block=Txt(text,size,color,strong);
                block.TextAlignment=column==0?TextAlignment.Left:TextAlignment.Right;
                if(!header){block.TextWrapping=TextWrapping.NoWrap;block.TextTrimming=TextTrimming.CharacterEllipsis;}
                return block;
            }
            var box=Col(LabelBlock(value,header?12:13,ink,bold)).Gap(5,header?7:8,5,header?7:8);
            if(detail!=null)box.Children.Add(LabelBlock(detail,11.5,"Soft",false));
            box.VerticalAlignment=VerticalAlignment.Center;
            box.ToolTip=title??(detail==null?value:value+"\n"+detail);
            Grid.SetRow(box,grid.RowDefinitions.Count-1);
            Grid.SetColumn(box,column);grid.Children.Add(box);
        }
        Line(true);
        string[] headers=[L("Stock","කොටස"),L("Qty","ගණන"),L("Avg. cost","සාමාන්‍ය මිල"),
            L("Price","මිල"),L("Value","වටිනාකම"),L("P/L","ලාභය"),L("P/L %","ලාභය %"),L("Price time","මිල වේලාව")];
        for(int i=0;i<headers.Length;i++)Cell(i,headers[i],"Soft",true);
        bool multi=holdings.Select(h=>(h.PortfolioId,h.AccountId)).Distinct().Skip(1).Any();
        foreach(var h in holdings)
        {
            Line();
            string owner=vm.Port(h.PortfolioId)+" • "+vm.Broker(h.AccountId);
            Cell(0,h.Code,"Ink",true,multi?owner:null,vm.Name(h.Code)+"\n"+owner);
            Cell(1,Number(h.Quantity));
            Cell(2,M(h.Average),"Soft",title:Number(h.Average));
            Cell(3,h.Price?.ToString("#,##0.00########",CultureInfo.InvariantCulture)??"N/A","Ink",true);
            Cell(4,M(h.MarketValue));
            Cell(5,Signed(h.Unrealized),Ink(h.Unrealized),true);
            Cell(6,Pct(h.ReturnPct),Ink(h.Unrealized),true);
            var quote=h.Quote;
            if(quote==null)Cell(7,L("No price","මිල නැත"),"Warning");
            else{
                bool old=quote.Date.Date<vm.AsOf;
                Cell(7,quote.Date.ToString("HH:mm:ss"),old?"Warning":"Soft",false,
                    old||vm.AsOf!=DateTime.Today?vm.Day(quote.Date):null,
                    quote.Date.ToString("yyyy-MM-dd HH:mm:ss")+"\n"+quote.Source);
            }
        }
        panel.Children.Add(holdings.Count>7?new ScrollViewer{Content=grid,MaxHeight=370,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}:grid);
        panel.Children.Add(Txt(L("P/L uses remaining cost including fees. Total net profit also includes realized gains and dividends.",
            "ලාභය ගණනයට ගාස්තු සහිත ඉතිරි පිරිවැය භාවිත වේ. මුළු ශුද්ධ ලාභයට විකිණීම්වල ප්‍රතිඵල සහ ලාභාංශ ද ඇතුළත්."),12,"Soft").Gap(top:10));
        return Card(panel,16);
    }
}
