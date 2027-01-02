using OxyPlot;
using OxyPlot.Axes;
using OxyPlot.Series;
using System.Windows.Controls.Primitives;

namespace EquityFlow;
public partial class Shell
{
    FrameworkElement Metrics(params (string Label,string Value,string Detail,string Icon)[] rows)
    {
        var layout=new UniformGrid{Rows=1,Columns=rows.Length,Margin=new(-6,0,-6,15)};
        foreach(var (label,value,detail,icon) in rows)
        {
            var top=Pair(Txt(label,12.5,"Soft",true),Glyph(icon,"Accent"));
            var ink=value.StartsWith('-')?"Bad":value.StartsWith('+')?"Good":"Ink";
            var amount=Txt(value,value.Length>14?17:22,ink,true).Gap(top:9,bottom:5);
            var fit=new Viewbox{Child=amount,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=System.Windows.HorizontalAlignment.Left};
            layout.Children.Add(Card(Col(top,fit,Txt(detail,12,"Soft")),16).Gap(6,0,6));
        }
        return layout;
    }
    FrameworkElement Figures(string label,params (string Label,string Value)[] pairs)
    {
        var c=Col(H(label));
        foreach(var (k,v) in pairs)c.Children.Add(Pair(Txt(k,13,"Soft"),Txt(v,13,v.StartsWith('-')?"Bad":v.StartsWith('+')?"Good":"Ink",true)).Gap(top:7,bottom:7));
        return Card(c);
    }
    string Signed(decimal? x)=>x>0?"+"+M(x):M(x);
    static OxyColor ColorOf(string key)=>OxyColor.Parse(B(key).Color.ToString());
    FrameworkElement Plot(IEnumerable<(DateTime Date,decimal? Value)> source,string caption,double height=185,IEnumerable<Price>? candles=null)
    {
        var points=source.OrderBy(x=>x.Date).ToList();
        if(!points.Any(x=>x.Value.HasValue))return Txt("No dated values in this period. Add historical prices or select a longer range.",13,"Soft").Gap(top:15,bottom:26);
        var model=new PlotModel{PlotAreaBorderThickness=new OxyThickness(0),TextColor=ColorOf("Soft"),DefaultFont="Segoe UI",DefaultFontSize=11};
        model.Axes.Add(new DateTimeAxis{Position=AxisPosition.Bottom,StringFormat=(points.Last().Date-points.First().Date).Days>300?"MMM yy":"dd MMM",TickStyle=TickStyle.None,IntervalLength=80,AxislineStyle=LineStyle.None,IsZoomEnabled=false,IsPanEnabled=false});
        model.Axes.Add(new LinearAxis{Position=AxisPosition.Left,StringFormat="#,##0.##",TickStyle=TickStyle.None,MajorGridlineColor=ColorOf("Edge"),MajorGridlineStyle=LineStyle.Solid,IsZoomEnabled=false,IsPanEnabled=false});
        if(candles!=null)
        {
            var series=new CandleStickSeries{IncreasingColor=ColorOf("Good"),DecreasingColor=ColorOf("Bad"),TrackerFormatString="{1}: {2:yyyy-MM-dd}\nHigh {3:0.####} • Low {4:0.####}\nOpen {5:0.####} • Close {6:0.####}"};
            foreach(var q in candles.Where(p=>p.High.HasValue && p.Low.HasValue && p.Open.HasValue))
                series.Items.Add(new HighLowItem(DateTimeAxis.ToDouble(q.Date),(double)q.High!.Value,(double)q.Low!.Value,(double)q.Open!.Value,(double)q.Close));
            if(series.Items.Count>=2)model.Series.Add(series);
        }
        if(model.Series.Count==0){
            var series=new LineSeries{Color=ColorOf("Accent"),StrokeThickness=2.4,MarkerType=points.Count<=20?MarkerType.Circle:MarkerType.None,MarkerSize=3,MarkerFill=ColorOf("Accent"),TrackerFormatString=Label(caption)+"\n{2:dd MMM yyyy}   {4:#,##0.00####}"};
            foreach(var p in points)series.Points.Add(new(DateTimeAxis.ToDouble(p.Date),p.Value is decimal n?(double)n:double.NaN));
            model.Series.Add(series);
        }
        return new OxyPlot.Wpf.PlotView{Model=model,Height=height,Background=B("Card")};
    }
    FrameworkElement Allocation(string group)
    {
        var panel=Col(H(group+" allocation"));
        if(snap.MarketValue is null or 0)panel.Children.Add(Txt("Market values are needed to calculate allocation.",13,"Soft"));
        else foreach(var part in snap.Holdings.Where(x=>x.Quantity>0).GroupBy(x=>group switch{"Broker"=>vm.Broker(x.AccountId),"Sector"=>vm.Company(x.Code)?.Sector,"Strategy"=>book.Portfolios.First(p=>p.Id==x.PortfolioId).Strategy,_=>x.Code}).Select(g=>(g.Key,Percent:Calc.Percent(g.Sum(x=>x.MarketValue),snap.MarketValue)??0)).OrderByDescending(x=>x.Percent))
        {
            panel.Children.Add(Pair(Txt(string.IsNullOrEmpty(part.Key)?"Unclassified":part.Key),Txt($"{part.Percent:N1}%",12,"Soft",true)).Gap(bottom:5));
            var g=new Grid{Height=6,Background=B("Tint")};g.ColumnDefinitions.Add(new(){Width=new((double)part.Percent,GridUnitType.Star)});g.ColumnDefinitions.Add(new(){Width=new((double)Math.Max(0,100-part.Percent),GridUnitType.Star)});
            g.Children.Add(new Border{CornerRadius=new(3),Background=B("#2563EB")});panel.Children.Add(g.Gap(bottom:13));
        }
        return Card(panel);
    }
    FrameworkElement Timeline(Performance perf)
    {
        string kind=vm.Get("Chart","Equity");
        var pane=Col();
        var choice=Pick(["Equity","Profit / loss","Dividends","Contributions","ASPI","S&P SL20"],kind,150,s=>{vm.Set("Chart",s);Render();});
        pane.Children.Add(Pair(H(L("Portfolio history","ආයෝජන ඉතිහාසය")).Gap(),choice).Gap(bottom:13));
        if(kind is "ASPI" or "S&P SL20")
        {
            var index=vm.Prices(kind).Where(p=>p.Date>=vm.From).ToList();
            var paired=perf.History.Join(index,h=>h.Date.Date,i=>i.Date.Date,(h,i)=>(h,i)).Where(x=>x.h.Complete).ToList();
            var rates=paired.Select(x=>(x.h.Date,Portfolio:vm.History(paired.First().h.Date.AddDays(1)<=x.h.Date?paired.First().h.Date.AddDays(1):x.h.Date,x.h.Date).TwrPct,
                Index:Calc.Percent(x.i.Close-paired.First().i.Close,paired.First().i.Close))).Skip(1).ToList();
            pane.Children.Add(Txt("Cumulative TWR minus index change in percentage points on matched dates.",12,"Soft"));
            pane.Children.Add(Plot(rates.Select(x=>(x.Date,x.Portfolio-x.Index)),kind+" spread"));
        }else{
            pane.Children.Add(Plot(perf.History.Select(h=>(h.Date,kind switch{"Profit / loss"=>h.Profit,"Dividends"=>h.Dividends,"Contributions"=>h.NetCapital,_=>h.Equity})),kind));
        }
        pane.Children.Add(Txt($"{vm.Day(vm.From)}   –   {vm.Day(vm.AsOf)}    •    "+Label(perf.Complete?"Dated observations":"Incomplete price coverage"),12,perf.Complete?"Soft":"Warning").Gap(top:8));
        return Card(pane);
    }
    bool ShowWidget(string key)=>vm.Get("Widget."+key)!="off";
    FrameworkElement Dashboard()
    {
        int active=snap.Holdings.Count(x=>x.Quantity>0);
        var area=Col(Metrics(
            (L("Portfolio equity","මුළු වත්කම"),M(snap.Equity),vm.Currency+"   ·   "+active+" "+L("active holdings","ආයෝජන"),"\uE80F"),
            (L("Market value","වෙළෙඳ වටිනාකම"),M(snap.MarketValue),L("Cost","පිරිවැය")+"   "+M(snap.Cost),"\uE9D2"),
            (L("Buying power","මිලදී ගැනීමේ ශක්තිය"),M(snap.BuyingPower),L("Reserved","වෙන් කළ")+"   "+M(snap.Reserved),"\uE8C7"),
            (L("Total net profit","ශුද්ධ ලාභය"),Signed(snap.Profit),Pct(snap.ReturnPct)+"   ·   "+L("return","ප්‍රතිලාභ"),"\uE9D9")));
        if(!vm.Entries.Any()){
            var intro=Col(Txt(vm.Paper?"Set up your simulation":L("Start your portfolio","ඔබේ ආයෝජන ඇරඹීම"),20,"Ink",true),
                Txt(vm.Paper?"Choose an opening balance for paper trading. The virtual balance stays separate from your real accounts.":
                    L("Bring in your stock workbook or record your first deposit. Review changes before they reach your ledger.","ඔබේ දත්ත ආනයනය කරන්න හෝ පළමු තැන්පතුව ඇතුළත් කරන්න."),14,"Soft").Gap(top:8,bottom:18),
                vm.Paper?Bar(Btn("Add virtual cash",()=>Edit(New(Kind.OpeningCash)),true)):Bar(Btn(L("Import workbook","ගොනුව ආනයනය"),()=>Go(17),true),Btn(L("Record deposit","තැන්පතුවක්"),()=>Edit(New(Kind.Deposit)))));
            var setup=Col(Txt(L("Current portfolio","වත්මන් කළඹ"),12,"Soft",true),Txt(vm.Port(vm.P),18,"Ink",true).Gap(top:6,bottom:6),
                Row(Glyph("\uE825","Accent"),Txt(vm.Broker(vm.A),13,"Soft").Gap(left:9)));
            area.Children.Add(Card(Split(intro,Card(setup,16),2.1),24,"Tint").Gap(bottom:20));
            area.Children.Add(H(L("Portfolio setup","කළඹ සැකසීම")));
            FrameworkElement Step(string icon,string title,string help,string button,Action action) =>
                Card(Col(Row(Glyph(icon,"Accent",18),Txt(title,15,"Ink",true).Gap(left:10)),Txt(help,13,"Soft").Gap(top:11,bottom:15),Bar(Btn(button,action))));
            area.Children.Add(Split(
                Step("\uE825",L("Broker details","තැරැව්කරුගේ විස්තර"),L("Name your account and record the charges your broker applies.","ගිණුමේ නම සහ ගාස්තු ඇතුළත් කරන්න."),PageName(3),()=>Go(3)),
                Step("\uE9D2",L("Market prices","වෙළෙඳපොළ මිල"),L("Add dated prices for the companies you own or follow.","සමාගම් සඳහා දින සහිත මිල ගණන් එක් කරන්න."),PageName(6),()=>Go(6))));
            return area;
        }
        var daily=DailyResults.Calculate(vm.ValuationBook,snap,vm.P,vm.A,vm.Paper);
        if(active>0 && ShowWidget("Holdings"))area.Children.Add(HoldingPrices(daily).Gap(bottom:15));
        if(snap.Warnings.Count>0)area.Children.Add(Card(Pair(Col(Txt(L("Check your balances and prices","ශේෂ සහ මිල පරීක්ෂා කරන්න"),14,"Warning",true),Txt(string.Join("\n",snap.Warnings.Take(3).Select(Message)),12,"Soft").Gap(top:5)),Btn("Review market",()=>Go(6))),13).Gap(bottom:15));
        var history=vm.History();
        if(ShowWidget("History"))area.Children.Add(Split(Timeline(history),Figures(L("Cash overview","මුදල් සාරාංශය"),
            (L("Deposits","තැන්පතු"),M(snap.Deposits)),(L("Withdrawals","ආපසු ගැනීම්"),M(snap.Withdrawals)),
            ("Net contributions",M(snap.NetCapital)),("Settled",M(snap.Settled)),("Unsettled",M(snap.Unsettled)),("Total cash",M(snap.Cash))),1.9).Gap(bottom:15));
        if(ShowWidget("Returns"))area.Children.Add(Split(Figures(L("Investment return","ආයෝජන ප්‍රතිලාභ"),("Realized",Signed(snap.Realized)),("Unrealized",Signed(snap.Unrealized)),("Dividends",M(snap.Dividends)),("Yield on remaining cost",Pct(snap.YieldPct)),("Transaction fees",M(snap.Fees))),
          Figures(L("Performance","කාර්ය සාධනය"),("Day P/L",Signed(daily.Profit)),("Month to date",Signed(vm.History(new(vm.AsOf.Year,vm.AsOf.Month,1)).Profit)),("Year to date",Signed(vm.History(new(vm.AsOf.Year,1,1)).Profit)),
          ("Best",Rank(false)),("Lowest",Rank(true)))).Gap(bottom:15));
        if(ShowWidget("Allocation"))area.Children.Add(Split(Allocation("Company"),Allocation("Sector")).Gap(bottom:15));
        if(ShowWidget("Activity"))area.Children.Add(Activity(vm.Entries.Take(6),"Recent activity").Gap(bottom:15));
        if(ShowWidget("Planning")){
            area.Children.Add(Split(GridList("Upcoming dividends",vm.Entries.Where(e=>e.Kind==Kind.Dividend&&e.State is State.Expected or State.Announced or State.PartiallyReceived).Select(e=>new{e.Code,e.Due,Pending=e.Amount-e.Tax-(e.Received??0)}),height:215,filter:false),
                GridList("Goals",vm.Items("Goal").Select(x=>new{x.Name,Progress=Pct(Calc.Percent(vm.Goal(x),x.Target))}),height:215,filter:false)).Gap(bottom:15));
            area.Children.Add(GridList("Active alerts",vm.Items("Alert").Where(x=>!x.Disabled).Select(x=>new{x.Name,x.Code,Category=Label(x.Category),x.Target}),height:210,filter:false));
        }
        return area;
        string Rank(bool low){var ranked=snap.Holdings.Where(h=>h.Quantity>0&&h.ReturnPct!=null).OrderBy(h=>h.ReturnPct);var h=low?ranked.FirstOrDefault():ranked.LastOrDefault();return h==null?"N/A":h.Code+"   "+Pct(h.ReturnPct);}
    }
    FrameworkElement AnalyticsPage()
    {
        var p=vm.History();var sells=snap.Ledger.Where(x=>x.Entry.Date>=vm.From&&x.Entry.Kind==Kind.Sell).ToArray();
        return Col(Metrics(("Profit / loss",Signed(p.Profit),"Selected period","\uE9D2"),("Money-weighted",Pct(p.XirrPct),"Annualized XIRR","\uE9D9"),
            ("Time-weighted",Pct(p.TwrPct),"Flow-adjusted","\uE8AB"),("Drawdown",Pct(p.DrawdownPct),"Maximum","\uE74B")),
            Txt(p.Complete?"Valuations available across observation dates.":"Incomplete price coverage. Add dated quotes to calculate returns.",13,p.Complete?"Soft":"Warning").Gap(bottom:14),
            Timeline(p).Gap(bottom:14),Split(Allocation("Broker"),Allocation("Strategy")).Gap(bottom:14),
            Split(Allocation("Sector"),Figures("Trading activity",("Sales",sells.Length.ToString()),("Profitable sales",Pct(Calc.Percent(sells.Count(x=>x.Realized>0),sells.Length))),
            ("Dividends",M(snap.Ledger.Where(x=>x.Entry.Date>=vm.From).Sum(x=>x.Dividend))),("Fees",M(snap.Ledger.Where(x=>x.Entry.Date>=vm.From).Sum(x=>x.Fees))),("Largest position",Pct(snap.Holdings.Max(x=>x.AllocationPct))))).Gap(bottom:14),
            GridList("Historical snapshots",p.History.OrderByDescending(x=>x.Date),v=>{vm.From=vm.AsOf=v.Date;vm.Range="Custom";vm.Refresh();Go(1);}));
    }
}
