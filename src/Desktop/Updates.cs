using Microsoft.Win32;
using System.Diagnostics;
using System.Security.Cryptography;

namespace EquityFlow;

public partial class Shell
{
    bool checkingRelease;
    TextBlock? releaseMessage;
    string updateMessage="";

    public void StartUpdateCheck()
    {
        if(Environment.GetCommandLineArgs().Contains("--smoke"))return;
        _=Task.Run(WindowsUpdate.RemoveOldInstallers);
        if(vm.Get("UpdateCheck","on")=="on")CheckVersion(true);
    }

    FrameworkElement UpdateCard()
    {
        var title=H(L("Application updates","යෙදුම් යාවත්කාලීන"));
        var mode=Pick(["On","Off"],vm.Get("UpdateCheck","on")=="on"?"On":"Off",118,
            s=>vm.Set("UpdateCheck",s=="On"?"on":"off"));
        releaseMessage=Txt(updateMessage==""?L("No check yet this session.","මෙවර තවමත් පරීක්ෂා කර නැත."):updateMessage,12,"Soft");
        var check=Btn(L("Check for updates","යාවත්කාලීන සොයන්න"),()=>CheckVersion(false),true);
        return Card(Col(title,Pair(Txt(L("Check GitHub when EquityFlow opens","යෙදුම ආරම්භයේදී GitHub පරීක්ෂා කරන්න")),mode),
            Txt(L("You choose whether to install. No portfolio data or account details are sent to GitHub.",
                "ස්ථාපනය කිරීමට පෙර ඔබේ අවසරය විමසයි. කළඹ හෝ ගිණුම් විස්තර GitHub වෙත යවන්නේ නැත."),12,"Soft").Gap(top:8,bottom:12),
            Pair(releaseMessage,check)));
    }

    void UpdateMessage(string message)
    {
        updateMessage=message;
        if(releaseMessage!=null)releaseMessage.Text=message;
    }

    bool CanUpdate()=>IsVisible && IsEnabled && Application.Current.MainWindow==this &&
        !SessionLocked && !backupRunning && !fetching && !vm.Store.HasPendingChanges &&
        !OwnedWindows.Cast<Window>().Any(w=>w.IsVisible);

    async void CheckVersion(bool startup)
    {
        if(checkingRelease || SessionLocked)return;
        checkingRelease=true;
        try
        {
            var originalStore=vm.Store;
            UpdateMessage(L("Checking GitHub…","GitHub පරීක්ෂා කරමින්…"));
            using var client=new ReleaseClient();
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var newer=await client.Latest(WindowsUpdate.Version,timeout.Token);
            if(!IsVisible || vm.Store!=originalStore)return;
            if(newer==null)
            {
                UpdateMessage(L("No newer stable version available.","නව ස්ථාවර අනුවාදයක් නැත.")+"   •   "+DateTime.Now.ToString("HH:mm"));
                return;
            }
            UpdateMessage(L("Update available","යාවත්කාලීනයක් ඇත")+"   •   "+newer.Version);
            if(!CanUpdate() || startup && vm.Get("UpdateCheck","on")!="on")
            {
                UpdateMessage(updateMessage+"   "+L("Finish syncing, then check again.","සමමුහුර්ත කිරීමෙන් පසු නැවත පරීක්ෂා කරන්න."));
                return;
            }
            var before=book;
            bool installed=WindowsUpdate.Installed;
            var review=new Form(this,L("A new EquityFlow version is available","නව EquityFlow අනුවාදයක් ඇත"),600,503);
            review.Add(Card(Col(Txt($"{WindowsUpdate.Version}   →   {newer.Version}",22,"Ink",true),
                Txt($"Windows x64    •    {newer.Bytes/1048576d:0.0} MB    •    GitHub",13,"Soft").Gap(top:6)),16,"Tint").Gap(bottom:14));
            review.Note(installed
                ?L("After verification, EquityFlow will close, upgrade in your existing folder and reopen.",
                    "පරීක්ෂාවෙන් පසු යෙදුම වසා දැනට ඇති ෆෝල්ඩරයේම යාවත්කාලීන කර නැවත විවෘත කරයි.")
                :L("The setup wizard will open and EquityFlow will close. Use the installed version from Start afterwards. The standalone copy stays unchanged.",
                    "ස්ථාපන කවුළුව විවෘත කර යෙදුම වසයි. ඉන්පසු Start මෙනුවෙන් ස්ථාපිත යෙදුම විවෘත කරන්න. පැරණි ගොනුව වෙනස් නොවේ."));
            review.Note(vm.Store.IsCloud
                ?L("Your Drive save must be confirmed first. No local portfolio copy will be created.",
                    "පළමුව Drive වෙත සුරැකීම තහවුරු කළ යුතුය. පරිගණකයේ කළඹේ පිටපතක් සාදන්නේ නැත.")
                :L("EquityFlow will create and verify an encrypted recovery copy before installation. Your data stays outside setup.",
                    "ස්ථාපනයට පෙර සංකේතනය කළ ප්‍රතිසාධන පිටපතක් සාදා පරීක්ෂා කරයි. ස්ථාපකය ඔබේ දත්ත වෙනස් නොකරයි."));
            review.Note(AppRelease.Repository+"\nSHA-256    "+newer.Sha256);
            review.Note(L("Only proceed if you trust this repository. Windows may report an unknown publisher.",
                "මෙම මූලාශ්‍රය විශ්වාස නම් පමණක් ඉදිරියට යන්න. Windows විසින් ප්‍රකාශකයා නොහඳුනන බව පෙන්විය හැක."));
            if(!review.Run(()=>true,L("Download and install","බාගෙන ස්ථාපනය කරන්න")))return;
            if(!CanUpdate() || book!=before || vm.Store!=originalStore)
                throw new InvalidOperationException("Session changed.");
            InstallRelease(newer,installed);
        }
        catch
        {
            UpdateMessage(L("Could not verify an update. Check your connection and try again.",
                "යාවත්කාලීනය තහවුරු කළ නොහැක. සම්බන්ධතාව පරීක්ෂා කර නැවත උත්සාහ කරන්න."));
            if(!startup && IsVisible && !SessionLocked)Error(updateMessage);
        }
        finally{checkingRelease=false;}
    }

    void InstallRelease(AppRelease release,bool installed)
    {
        var before=book;
        var store=vm.Store;
        var wait=new Form(this,L("Updating EquityFlow","EquityFlow යාවත්කාලීන කරමින්"),525,280);
        var progress=Txt(L("Downloading and verifying the Windows installer…","ස්ථාපකය බාගෙන පරීක්ෂා කරමින්…"));
        wait.Add(progress.Gap(bottom:15));
        wait.Add(new ProgressBar{IsIndeterminate=true,Height=5});
        using var cancel=new CancellationTokenSource(TimeSpan.FromMinutes(8));
        var stop=Btn(L("Cancel","අවලංගු කරන්න"),()=>wait.Close());
        wait.Footer.Children.Add(stop);
        bool handedOff=false,finished=false,preparing=false;
        void EnsureCurrent()
        {
            cancel.Token.ThrowIfCancellationRequested();
            if(SessionLocked || !wait.IsVisible || !IsVisible || Application.Current.MainWindow!=this ||
               vm.Store!=store || book!=before || store.HasPendingChanges || fetching || backupRunning ||
               WindowsUpdate.Installed!=installed)throw new InvalidOperationException("Update interrupted.");
        }
        wait.Closing+=(_,e)=>{
            if(finished)return;
            e.Cancel=true;
            cancel.Cancel();
            stop.IsEnabled=false;
        };
        wait.Loaded+=async (_,_)=>{
            string? stage=null;
            try
            {
                stage=WindowsUpdate.NewStage();
                string package=Path.Combine(stage,AppRelease.Installer);
                using var client=new ReleaseClient();
                await client.Download(release,package,cancel.Token);
                using var hold=await Task.Run(()=>ReleaseInstaller.HoldVerified(package,release),cancel.Token);
                EnsureCurrent();
                progress.Text=L("Checking your saved data…","සුරැකි දත්ත පරීක්ෂා කරමින්…");
                preparing=true;
                await Dispatcher.InvokeAsync(()=>{},System.Windows.Threading.DispatcherPriority.Background);
                EnsureCurrent();
                store.CreateUpdateBackup();
                EnsureCurrent();
                preparing=false;
                progress.Text=L("Preparing Windows Installer…","ස්ථාපකය සූදානම් කරමින්…");
                await WindowsUpdate.StartAsync(stage,release,installed,vm.IsSi,EnsureCurrent,cancel.Token);
                handedOff=true;
            }
            catch(OperationCanceledException)
            {
                UpdateMessage(L("Update cancelled or timed out.","යාවත්කාලීනය අවලංගු වී හෝ කාලය ඉක්මවා ඇත."));
            }
            catch
            {
                UpdateMessage(preparing
                    ?L("Could not confirm a safe backup or cloud save. Finish syncing and check available storage before retrying.",
                        "උපස්ථය හෝ වලාකුළු සුරැකීම තහවුරු කළ නොහැක. සමමුහුර්ත කිරීම හා ඉඩ පරීක්ෂා කරන්න.")
                    :L("Update stopped. Check your network, free space and installer source, then try again.",
                        "යාවත්කාලීනය නතර විය. ජාලය, ගබඩා ඉඩ සහ මූලාශ්‍රය පරීක්ෂා කරන්න."));
                if(!SessionLocked && wait.IsVisible)Error(updateMessage);
            }
            finally
            {
                if(!handedOff && stage!=null)WindowsUpdate.RemoveStage(stage);
                finished=true;
                if(wait.IsVisible)wait.Close();
            }
        };
        IsEnabled=false;
        try{wait.ShowDialog();}
        finally{IsEnabled=true;}
        if(handedOff)Application.Current.Shutdown();
    }
}

// A temporary copy of the published application waits for the original process to
// release its database and program files. This entry point never opens a Store.
internal static class WindowsUpdate
{
    internal static Version Version=>new(typeof(Shell).Assembly.GetName().Version!.ToString(3));
    static string Root=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EquityFlow-Updates");
    const string Exe="EquityFlow.exe";
    static string? RegisteredProgram()
    {
        if(Registry.GetValue(@"HKEY_CURRENT_USER\Software\EquityFlow\Installation","Directory",null) is not string path ||
           !Path.IsPathFullyQualified(path) || new Uri(path).IsUnc)return null;
        return Path.GetFullPath(Path.Combine(path,Exe));
    }
    static bool Same(string? a,string? b)=>a!=null && string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    internal static bool Installed=>Same(Environment.ProcessPath,RegisteredProgram());

    internal static string NewStage()
    {
        var folder=Directory.CreateDirectory(Path.Combine(Root,Guid.NewGuid().ToString("N")));
        if((folder.Attributes&FileAttributes.ReparsePoint)!=0 || (folder.Parent!.Attributes&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Invalid temporary directory.");
        return folder.FullName;
    }

    internal static void RemoveOldInstallers()
    {
        try
        {
            foreach(var folder in new DirectoryInfo(Root).EnumerateDirectories())
                if(folder.CreationTimeUtc<DateTime.UtcNow.AddDays(-1))RemoveStage(folder.FullName);
        }
        catch{/* Cleanup is optional. */}
    }

    internal static void RemoveStage(string directory)
    {
        try
        {
            var folder=new DirectoryInfo(directory);
            if(!Same(folder.Parent?.FullName,Root) || !Guid.TryParseExact(folder.Name,"N",out _) ||
                (folder.Attributes&FileAttributes.ReparsePoint)!=0 || (folder.Parent!.Attributes&FileAttributes.ReparsePoint)!=0)return;
            foreach(string name in new[]{AppRelease.Installer,Exe})File.Delete(Path.Combine(folder.FullName,name));
            folder.Delete(false);
        }
        catch{/* A running helper can only be removed on a later launch. */}
    }

    static Process Install(string package,bool passive)
    {
        var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe"))
            {UseShellExecute=false,WorkingDirectory=Environment.SystemDirectory,CreateNoWindow=true};
        start.ArgumentList.Add("/i");
        start.ArgumentList.Add(package);
        start.ArgumentList.Add("/norestart");
        if(passive)start.ArgumentList.Add("/passive");
        return Process.Start(start)??throw new IOException("Could not start Windows Installer.");
    }

    static string Signal(string id,string name)=>@"Local\EquityFlow.Upgrade."+id+"."+name;

    internal static async Task StartAsync(string stage,AppRelease release,bool installed,bool sinhala,Action guard,CancellationToken token)
    {
        guard();
        if(!installed)
        {
            // A standalone EXE has no MSI identity. Let the user choose the location in the wizard.
            using var wizard=Install(Path.Combine(stage,AppRelease.Installer),false);
            return;
        }
        string id=Path.GetFileName(stage);
        string copy=Path.Combine(stage,Exe);
        File.Copy(Environment.ProcessPath!,copy,false);
        using var ready=new EventWaitHandle(false,EventResetMode.ManualReset,Signal(id,"Ready"));
        using var apply=new EventWaitHandle(false,EventResetMode.ManualReset,Signal(id,"Apply"));
        var start=new ProcessStartInfo(copy){WorkingDirectory=stage,UseShellExecute=false,CreateNoWindow=true};
        foreach(string arg in new[]{"--apply-update",Environment.ProcessId.ToString(),release.Version.ToString(),
                    release.Sha256,sinhala?"si":"en"})start.ArgumentList.Add(arg);
        using var child=Process.Start(start)??throw new IOException("Could not start update helper.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        while(!ready.WaitOne(0))
        {
            if(child.HasExited)throw new IOException("Could not confirm the update.");
            await Task.Delay(120,timeout.Token);
        }
        guard();
        apply.Set();
    }

    internal static int Run(string[] args)
    {
        bool approved=false;
        bool si=args.LastOrDefault()=="si";
        try
        {
            string? self=Environment.ProcessPath;
            var folder=new DirectoryInfo(Path.GetDirectoryName(self)!);
            if(args.Length!=5 || !int.TryParse(args[1],out int pid) || !Guid.TryParseExact(folder.Name,"N",out _) ||
               !Same(folder.Parent?.FullName,Root) || !Same(Path.GetFileName(self),Exe))return 1;
            using var ready=EventWaitHandle.OpenExisting(Signal(folder.Name,"Ready"));
            using var apply=EventWaitHandle.OpenExisting(Signal(folder.Name,"Apply"));
            using var parent=Process.GetProcessById(pid);
            var program=RegisteredProgram();
            if(program==null || !Same(parent.MainModule?.FileName,program))return 1;
            using(var previous=File.OpenRead(program))
            using(var copy=File.OpenRead(self!))
                if(!SHA256.HashData(previous).SequenceEqual(SHA256.HashData(copy)))return 1;

            // Never trust package paths or digests from the command line. Resolve
            // the current release again and fail closed if it has changed or vanished.
            using var client=new ReleaseClient();
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var release=client.Latest(Version,timeout.Token).GetAwaiter().GetResult();
            if(release==null || release.Version.ToString()!=args[2] || release.Sha256!=args[3])return 1;
            string package=Path.Combine(folder.FullName,AppRelease.Installer);
            using var hold=ReleaseInstaller.HoldVerified(package,release);
            ready.Set();
            if(!apply.WaitOne(TimeSpan.FromSeconds(10)))return 1;
            approved=true;
            if(!parent.WaitForExit(60000) || !Same(RegisteredProgram(),program))throw new IOException();
            using var installer=Install(package,true);
            installer.WaitForExit();
            if(installer.ExitCode==3010)
            {
                MessageBox.Show(si?"යාවත්කාලීනය අවසන් කිරීමට Windows නැවත ආරම්භ කරන්න.":"Restart Windows to finish updating.","EquityFlow");
                return 0;
            }
            if(installer.ExitCode!=0 || !Same(RegisteredProgram(),program) || !File.Exists(program) ||
                FileVersionInfo.GetVersionInfo(program).ProductVersion?.Split('+')[0]!=release.Version.ToString())
                throw new IOException();
            using var reopened=Process.Start(new ProcessStartInfo(program)
                {WorkingDirectory=Path.GetDirectoryName(program)!,UseShellExecute=false});
            if(reopened==null)throw new IOException();
            return 0;
        }
        catch
        {
            if(approved)MessageBox.Show(si?"යාවත්කාලීනය හෝ නැවත විවෘත කිරීම අසාර්ථකයි. Start මෙනුවෙන් යෙදුම පරීක්ෂා කරන්න.":
                "Could not finish updating or reopen EquityFlow. Check the installed version from Start.",
                "EquityFlow",MessageBoxButton.OK,MessageBoxImage.Warning);
            return 2;
        }
    }
}
