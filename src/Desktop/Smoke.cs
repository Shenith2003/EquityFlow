using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace EquityFlow;
public partial class Shell
{
    // Isolated UI regression mode. It never opens the installed user's database.
    internal async void Smoke(string[] args)
    {
        try{
            string root=Path.GetFullPath(Path.Combine("artifacts","smoke"));Directory.CreateDirectory(root);
            string log=Path.Combine(root,"results.txt");
            File.WriteAllText(log,"EquityFlow Windows UI • test data only\n");
            Width=1366;Height=720;
            vm.ChangeRange("All");
            foreach(var mode in new[]{"Light","Dark","සිංහල"})
            {
                if(mode=="Dark"){
                    string p=vm.P!,a=vm.A!;
                    var now=DateTime.Today;
                    vm.Save(new Security("TEST","Test fixture","Test sector"),
                        new Entry{Kind=Kind.Deposit,Date=now.AddDays(-45),PortfolioId=p,AccountId=a,Amount=5000},
                        new Entry{Kind=Kind.Buy,Code="TEST",Date=now.AddDays(-35),PortfolioId=p,AccountId=a,Quantity=100,Price=25,Fee=25},
                        new Entry{Kind=Kind.Sell,Code="TEST",Date=now.AddDays(-13),PortfolioId=p,AccountId=a,Quantity=40,Price=30,Fee=12},
                        new Schedule(a,now.AddDays(-50),.01m,.01m),
                        new Item("Watch","Test",Code:"TEST",Category:"Test"),
                        new Item("Goal","Goal",p,Target:5600,Category:"Equity"),
                        new Item("Journal","Test",p,Code:"TEST",Date:now));
                    vm.Save(Enumerable.Range(0,36).Select(i=>(Entity)new Price("TEST",now.AddDays(-35+i),25m+i%4,"TEST DATA")).ToArray());
                    vm.ChangeRange("3M");
                    if(snap.Realized!=178||snap.Cost!=1515)throw new InvalidOperationException("Unexpected sample ledger.");
                }
                if(mode=="සිංහල")vm.Set("Language",mode);
                Theme(mode);
                foreach(var id in Enumerable.Range(0,pages.Length)){
                    Go(id);
                    await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
                    UpdateLayout();
                    if(id is 0 or 1 or 2 or 8 or 16 or 17 or 19){
                        var bmp=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
                        bmp.Render(this);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
                        using var stream=File.Create(Path.Combine(root,$"{mode}-{id}.png"));png.Save(stream);
                    }
                    File.AppendAllText(log,$"{mode}  {id}   {pages[id]}\n");
                }
            }
            File.AppendAllText(log,"PASS\n");
            Application.Current.Shutdown(0);
        }catch(Exception e){File.WriteAllText("smoke-error.log",e.ToString());Application.Current.Shutdown(2);}
    }
}
