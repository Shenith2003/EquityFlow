using System.Globalization;
using System.Windows.Automation;

namespace EquityFlow;

public partial class Shell
{
    FrameworkElement HoldingPrices(DailyResults daily)
    {
        var holdings=snap.Holdings.Where(h=>h.Quantity>0).OrderBy(h=>h.Code).ThenBy(h=>h.AccountId).ToList();
        int covered=holdings.Count(h=>h.Price.HasValue);
        var source=PriceSource;
        static string Ink(decimal? delta)=>delta>0?"Good":delta<0?"Bad":"Ink";
        // When all observations predate the selected date, replay the last session with
        // its own opening positions, trades and distributions. Never call it today's P/L.
        var lastDate=holdings.Max(h=>h.Quote?.Date.Date);
        bool previous=lastDate.HasValue && lastDate.Value<vm.AsOf;
        var sessionDate=previous?lastDate!.Value:vm.AsOf;
        var session=previous?DailyResults.Calculate(vm.ValuationBook,vm.Scope(sessionDate),vm.P,vm.A,vm.Paper):daily;
        var top=Bar();
        void Summary(string label,decimal? value,decimal? percent=null)
        {
            var amount=Row(Txt(Signed(value),18,Ink(value),true));
            if(percent!=null)amount.Children.Add(Txt(Pct(percent),13,Ink(value),true).Gap(left:8));
            top.Children.Add(Col(Txt(label,12,"Soft",true).Gap(bottom:2),amount).Gap(right:25,bottom:6));
        }
        Summary(vm.AsOf==DateTime.Today?L("Today's P/L","අද ලාභය / අලාභය"):L("Day P/L","දින ලාභය / අලාභය"),daily.Profit);
        if(previous)Summary(L("Last session","අවසන් ගනුදෙනු දිනය")+"  ·  "+vm.Day(sessionDate),session.Profit);
        Summary(L("Unrealized P/L","විකුණා නැති කොටස්"),snap.Unrealized,Calc.Percent(snap.Unrealized,snap.Cost));
        var actions=Bar();
        if(!source.Enabled && vm.Currency=="LKR")
            actions.Children.Add(Btn(L("Connect CSE","CSE සම්බන්ධ කරන්න"),()=>FeedSettings(true),true));
        if(source.Enabled)actions.Children.Add(Btn(L("Refresh","යාවත්කාලීන කරන්න"),()=>_=FetchAsync(true)));
        actions.Children.Add(Btn(L("Price updates","මිල යාවත්කාලීන"),FeedSettings));
        var coverage=Txt($"{covered}/{holdings.Count} "+L("priced","මිල ඇත"),12,covered==holdings.Count?"Accent":"Warning",true);
        marketLabel=Txt(MarketStatus()+(feedError==""?"":"\n"+feedError),12,feedError==""?"Soft":"Warning");
        AutomationProperties.SetAutomationId(marketLabel,"HoldingPriceStatus");
        var panel=Col(Pair(top,actions.Gap(top:5)),Pair(marketLabel,coverage.Gap(left:10)).Gap(top:1,bottom:10));

        var grid=new Grid();
        AutomationProperties.SetName(grid,"Holding prices");
        foreach(double weight in new double[]{1.38,.58,.94,.96,1.04,1.03,1.15,1.19,1.31})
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
            if(detail!=null)box.Children.Add(LabelBlock(detail,11.5,ink is "Good" or "Bad"?ink:"Soft",false));
            box.VerticalAlignment=VerticalAlignment.Center;
            box.ToolTip=title??(detail==null?value:value+"\n"+detail);
            Grid.SetRow(box,grid.RowDefinitions.Count-1);
            Grid.SetColumn(box,column);grid.Children.Add(box);
        }
        Line(true);
        string[] headers=[L("Stock","කොටස"),L("Qty","ගණන"),L("Avg. cost","සාමාන්‍ය මිල"),
            L("Price","මිල"),L("Day change","මිල වෙනස"),previous?L("Last day P/L","එදින ලාභය"):
            vm.AsOf==DateTime.Today?L("Today's P/L","අද ලාභය"):L("Day P/L","දින ලාභය"),
            L("Value","වටිනාකම"),L("Unrealized","නොවිකුණූ ලාභය"),L("Price time","මිල වේලාව")];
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
            var day=session.For(h);
            Cell(4,Signed(day.Change),Ink(day.Change),true,Pct(day.ChangePct),
                vm.Day(sessionDate)+" • "+L("Previous close","පෙර අවසන් මිල")+" "+Number(day.PreviousClose));
            Cell(5,Signed(day.Profit),Ink(day.Profit),true,title:vm.Day(sessionDate)+" • "+Signed(day.Profit));
            Cell(6,M(h.MarketValue));
            Cell(7,Signed(h.Unrealized),Ink(h.Unrealized),true,Pct(h.ReturnPct));
            var quote=h.Quote;
            if(quote==null)Cell(8,L("No price","මිල නැත"),"Warning");
            else{
                bool old=quote.Date.Date<vm.AsOf;
                Cell(8,quote.Date.ToString("HH:mm:ss"),old?"Warning":"Soft",false,
                    old||vm.AsOf!=DateTime.Today?vm.Day(quote.Date):null,
                    quote.Date.ToString("yyyy-MM-dd HH:mm:ss")+"\n"+quote.Source);
            }
        }
        panel.Children.Add(holdings.Count>7?new ScrollViewer{Content=grid,MaxHeight=370,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}:grid);
        string caption=previous?
            L($"No quotes for {vm.Day(vm.AsOf)}. Daily changes and stock P/L are for {vm.Day(sessionDate)}.",
                $"{vm.Day(vm.AsOf)} සඳහා මිල නැහැ. මිල වෙනස සහ දින ලාභය {vm.Day(sessionDate)} දිනටයි."):
            L("Day change uses the previous close. Stock P/L includes trade fees. Net P/L also includes income and expenses.",
              "මිල වෙනස පෙර අවසන් මිලට සාපේක්ෂවයි. ගනුදෙනු ගාස්තු කොටසේ ලාභයටත් ආදායම් හා වියදම් ශුද්ධ ලාභයටත් ඇතුළත්.");
        panel.Children.Add(Pair(Txt(caption,12,"Soft"),Btn(L("Price history","මිල ඉතිහාසය"),()=>HoldingHistory(holdings)).Gap(left:8)).Gap(top:8));
        return Card(panel,16);
    }

    void HoldingHistory(List<Holding> holdings)
    {
        var codes=holdings.Select(h=>h.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var f=new Form(this,L("Price history","මිල ඉතිහාසය"),970,620);
        f.Note(L("Saved observations through ","සුරැකි මිල පෙන්වන අවසන් දිනය ")+vm.Day(vm.AsOf)+
            L(". Each automatic row is the latest saved trade on that date. It may be an intraday price.",
            ". ස්වයංක්‍රීයව සුරැකි මිල දවසේ අවසන් වරට ලබාගත් මිලයි. එය දවස මැද මිලක් විය හැකියි."));
        var rows=book.Prices.Where(q=>codes.Contains(q.Code)&&q.Date.Date<=vm.AsOf)
            .OrderByDescending(q=>q.Date.Date).ThenBy(q=>q.Code).ThenByDescending(q=>q.Date)
            .Select(q=>new {q.Code,AsOf=q.Date.ToString("yyyy-MM-dd HH:mm:ss"),Price=q.Close,q.PreviousClose,
                Change=q.Close-q.PreviousClose,ChangePct=Pct(Calc.Percent(q.Close-q.PreviousClose,q.PreviousClose)),q.Source});
        f.Add(GridList(L("Saved prices","සුරැකි මිල"),rows,height:390,
            empty:L("No saved prices yet. Enable auto-save in Price updates.","මිල යාවත්කාලීන මෙනුවෙන් ස්වයංක්‍රීයව සුරැකීම සක්‍රිය කරන්න.")));
        f.Run();
    }
}
