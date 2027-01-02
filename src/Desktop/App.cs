using System.Windows;
using System.IO;
using System.Globalization;
using System.Threading;

namespace EquityFlow;

public sealed class App : Application
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is ["--check-google-client"]) return GoogleDrive.HasBuiltInClient ? 0 : 3;
        if(args.FirstOrDefault()=="--apply-update")return WindowsUpdate.Run(args);
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        using var mutex=new Mutex(true,args.Contains("--smoke")?"Local\\EquityFlow.Smoke":"Local\\EquityFlow.Desktop",out bool owns);
        if(!owns){MessageBox.Show("EquityFlow is already running in this session.");return 1;}
        try
        {
            var app=new App{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            bool smoke=args.Contains("--smoke");
            if(!smoke)Shell.WarnAboutInterruptedBackup();
            app.DispatcherUnhandledException+=(_,e)=>{if(!smoke){MessageBox.Show(e.Exception.Message,"EquityFlow",MessageBoxButton.OK,MessageBoxImage.Warning);e.Handled=true;}};
            string? test=smoke?Path.Combine(Path.GetTempPath(),"ef-ui-"+Guid.NewGuid().ToString("N"),"test.db"):null;
            if(test!=null)Directory.CreateDirectory(Path.GetDirectoryName(test)!);
            GoogleDrive? drive=null;
            using var store=smoke?new Store(test):DriveAccess.Start(out drive);
            using var account=drive;
            if(store==null)return 0;
            var vm=new Workspace(store);
            vm.Load(true);
            var window=new Shell(vm);
            window.AttachDrive(account);
            app.MainWindow=window;
            if(!window.Unlock())return 0;
            app.ShutdownMode=ShutdownMode.OnMainWindowClose;
            if(smoke)window.Loaded+=(_,_)=>window.Dispatcher.InvokeAsync(()=>window.Smoke(args));
            int exit=app.Run(window);
            if(window.ReopenAfterSwitch && Environment.ProcessPath is { } executable)
            {
                store.Dispose();
                account?.Dispose();
                mutex.ReleaseMutex();
                using var next=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(executable){UseShellExecute=false});
            }
            return exit;
        }
        catch(Exception ex)
        {
            if(args.Contains("--smoke")){File.WriteAllText("smoke-error.log",ex.ToString());return 2;}
            MessageBox.Show(ex.Message,"EquityFlow could not start",MessageBoxButton.OK,MessageBoxImage.Error);
            return 1;
        }
    }
}
