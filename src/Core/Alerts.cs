namespace EquityFlow;

public static class Alerts
{
    public static readonly string[] Conditions=["Price at or below","Price at or above","Stop loss","Profit %","Increase %","Decrease %","Dividend announcement","Dividend payment","Rights deadline","Corporate action","Concentration %","Goal progress %","Unreconciled balance","Failed refresh","Stale price (days)","Backup due (days)"];

    // Every rule carries its own portfolio/account scope, independent of the visible workspace.
    public static IEnumerable<Item> Evaluate(Book book,DateTime now,Method method,bool failed,DateTime? lastBackup)
    {
        var snapshots=new Dictionary<(string,string),Snapshot>();
        Snapshot At(Item rule)
        {
            var key=(rule.PortfolioId,rule.AccountId);
            if(!snapshots.TryGetValue(key,out var s))
                snapshots[key]=s=Engine.Calculate(book,now,rule.PortfolioId,rule.AccountId,method,book.Portfolios.Any(p=>p.Id==rule.PortfolioId&&p.Virtual));
            return s;
        }
        foreach(var rule in book.Items.Where(x=>x.Type=="Alert"&&!x.Disabled&&!(x.Due>now)))
        {
            if(book.Items.Any(x=>x.Type=="Notification"&&x.Link==rule.Id&&x.Date?.Date==now.Date))continue;
            var quotes=book.Prices.Where(x=>x.Code==rule.Code&&x.Date<=now).OrderByDescending(x=>x.Date).ToArray();
            var q=quotes.FirstOrDefault();
            var prev=quotes.FirstOrDefault(x=>x.Date.Date<q?.Date.Date);
            var diff=Calc.Percent(q?.Close-prev?.Close,prev?.Close);
            var holdings=At(rule).Holdings.Where(x=>rule.Code.Length==0||x.Code==rule.Code);
            bool Scope(string port,string account)=>(rule.PortfolioId==port||rule.PortfolioId==""&&book.Portfolios.Any(p=>p.Id==port&&!p.Virtual))&&(rule.AccountId==""||rule.AccountId==account);
            var entries=book.Entries.Where(x=>Scope(x.PortfolioId,x.AccountId)&&(rule.Code==""||x.Code==rule.Code)&&x.State!=State.Cancelled);
            decimal n=rule.Target??0;
            var hit=rule.Category switch{
                "Price at or below" or "Stop loss"=>q?.Close<=n,
                "Price at or above"=>q?.Close>=n,
                "Profit %"=>holdings.Any(h=>h.ReturnPct>=n),
                "Increase %"=>diff>=n,
                "Decrease %"=>diff<=-n,
                "Dividend announcement"=>entries.Any(x=>x.Kind==Kind.Dividend&&x.Announcement?.Date==now.Date),
                "Dividend payment"=>entries.Any(x=>x.Kind==Kind.Dividend&&(x.Due??x.Date).Date==now.Date),
                "Rights deadline"=>entries.Any(x=>x.Kind==Kind.Rights&&x.Due?.Date==now.Date),
                "Corporate action"=>entries.Any(x=>x.Kind>=Kind.Split&&x.Date.Date==now.Date),
                "Concentration %"=>holdings.GroupBy(x=>x.Code).Any(g=>Calc.Percent(g.Sum(x=>x.MarketValue),At(rule).MarketValue)>=n),
                "Goal progress %"=>book.Items.Where(x=>x.Type=="Goal"&&(rule.PortfolioId==x.PortfolioId||rule.PortfolioId==""&&book.Portfolios.Any(p=>p.Id==x.PortfolioId&&!p.Virtual))).Any(x=>{
                    var s=At(x);
                    var actual=x.Category switch{
                    "Contributions"=>s.NetCapital,"Manual"=>x.Value,
                    "Monthly deposits"=>s.Ledger.Where(r=>r.Entry.Kind==Kind.Deposit&&r.Entry.Date.Year==now.Year&&r.Entry.Date.Month==now.Month&&r.Entry.Date>=(x.Date??DateTime.MinValue)).Sum(r=>r.Amount),
                    "Annual dividends"=>s.Ledger.Where(r=>r.Entry.Date.Year==now.Year&&r.Entry.Date>=(x.Date??DateTime.MinValue)).Sum(r=>r.Dividend),
                    _=>s.Equity};
                    return Calc.Percent(actual,x.Target)>=n;}),
                "Unreconciled balance"=>book.Items.Where(x=>x.Type=="Reconcile"&&Scope(x.PortfolioId,x.AccountId)).GroupBy(x=>(x.PortfolioId,x.AccountId)).Any(g=>g.MaxBy(x=>x.Date) is Item last&&last.Value!=last.Target),
                "Failed refresh"=>failed,
                "Stale price (days)"=>q==null||(now.Date-q.Date.Date).Days>=n,
                "Backup due (days)"=>lastBackup==null||(now.Date-lastBackup.Value.Date).Days>=n,
                _=>false};
            if(hit)yield return new Item("Notification",rule.Name,rule.PortfolioId,rule.AccountId,rule.Code,now,Value:q?.Close,Target:rule.Target,Category:rule.Category,
                Notes:q==null?"No market price used":$"{q.Source} • {q.Date:yyyy-MM-dd HH:mm}",Link:rule.Id);
        }
    }
}
