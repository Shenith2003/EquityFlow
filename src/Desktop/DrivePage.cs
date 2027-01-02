using System.Security.Cryptography;
using System.Windows.Threading;

namespace EquityFlow;
public partial class Shell
{
    GoogleDrive? accountDrive;
    TextBlock? cloudStatus;
    string quota="";
    bool driveChecking;
    DateTime nextDriveCheck;
    readonly CancellationTokenSource driveLifetime=new();
    internal bool ReopenAfterSwitch {get;private set;}
    CloudSession Vault=>vm.Store.Cloud??throw new InvalidOperationException("Connect to Drive first.");
    bool Pending=>vm.Store.HasPendingChanges;
    string SyncLabel=>Pending ? L("Pending • changes only in memory. Retry Sync now.","තහවුරු වී නැහැ • නැවත සමමුහුර්ත කරන්න.") :
        vm.Store.SyncError!="" ? L("Sync failed","සමමුහුර්ත කිරීම අසාර්ථකයි") :
        L("Drive verified","Drive තහවුරු කළා")+"   •   "+Vault.LastSyncUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");

    internal void AttachDrive(GoogleDrive? drive)
    {
        accountDrive=drive;
        if(!vm.Store.IsCloud)return;
        nextDriveCheck=DateTime.UtcNow.AddMinutes(5);
        Closed+=(_,_)=>driveLifetime.Cancel();
        timer.Tick+=(_,_)=>CheckOtherDevices();
        vm.Store.WaitForSave=save=>{
            if(!Dispatcher.CheckAccess()){save().GetAwaiter().GetResult();return;}
            Window owner=Application.Current.Windows.OfType<Window>().LastOrDefault(w=>w.IsActive && w.IsVisible)??this;
            DriveAccess.Work(owner,L("Saving and checking your data…","සුරකිමින් හා පරීක්ෂා කරමින්…"),
                async _=>{await save().ConfigureAwait(false);return true;},false);
        };
        vm.Store.SyncChanged+=()=>Dispatcher.InvokeAsync(()=>{
            if(!IsVisible||SessionLocked||cloudStatus==null)return;
            cloudStatus.Text=SyncLabel;
            cloudStatus.Foreground=B(Pending?"Bad":"Accent");
        });
        Closing+=(_,e)=>{
            if(vm.Store.IsSaving){e.Cancel=true;return;}
            if(Pending && !Yes(L("An edit is still unconfirmed. Closing will discard its in-memory copy. Close anyway?",
                "තහවුරු නොකළ වෙනසක් මතකයේ තිබේ. වසා දැමුවොත් එය නැති වේ. තවදුරටත් වසන්නද?")))e.Cancel=true;
        };
    }

    bool DriveIdle()=>IsActive && IsEnabled && IsVisible && !SessionLocked && !Pending && !vm.Store.IsSaving &&
        !fetching && !checkingRelease && !OwnedWindows.Cast<Window>().Any(w=>w.IsVisible);
    async void CheckOtherDevices()
    {
        if(driveChecking || DateTime.UtcNow<nextDriveCheck || !DriveIdle())return;
        driveChecking=true;nextDriveCheck=DateTime.UtcNow.AddMinutes(5);
        var previous=Vault.CurrentRevision;
        try
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(driveLifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(40));
            var versions=await Vault.HistoryAsync(timeout.Token);
            if(!DriveIdle()||Vault.CurrentRevision!=previous)return;
            var heads=versions.Where(r=>r.IsHead).ToList();
            if(heads.Count==1 && heads[0].Id!=previous)SyncDrive();
            else if(heads.Count!=1 && cloudStatus!=null){
                cloudStatus.Text=L("Review changes on Drive • Sync now","Drive වෙනස්කම් පරීක්ෂා කරන්න");
                cloudStatus.Foreground=B("Warning");
            }
            else if(cloudStatus!=null){cloudStatus.Text=SyncLabel;cloudStatus.Foreground=B("Accent");}
        }
        catch(Exception e){
            if(DriveIdle() && cloudStatus!=null){cloudStatus.Text=Store.SafeCloudMessage(e);cloudStatus.Foreground=B("Warning");}
        }
        finally{driveChecking=false;}
    }
    FrameworkElement DriveBar()
    {
        cloudStatus=Txt(SyncLabel,12,Pending||vm.Store.SyncError!=""?"Bad":"Accent",true);
        return new Border{Background=B("Tint"),Padding=new(24,5,18,0),
            Child=Pair(cloudStatus,Bar(Btn(L("Sync now","සමමුහුර්ත කරන්න"),SyncDrive),
                Btn(L("Cloud & account","වලාකුළු ගබඩාව හා ගිණුම"),()=>Go(19))))};
    }

    FrameworkElement DriveCard()
    {
        bool connected=vm.Store.IsCloud;
        var body=Col(Row(Glyph("\uE753","Accent",20),Txt(L("Cloud & account","වලාකුළු ගබඩාව හා ගිණුම"),17,"Ink",true).Gap(10)).Gap(bottom:12));
        if(!connected)
        {
            body.Children.Add(Txt(L("Local mode   •   This book stays on this PC. Connecting opens a separate Drive book. Migration needs your approval.",
                "දේශීය ගබඩාව   •   දත්ත මේ පරිගණකයේ පවතී. Drive වෙත මාරු කිරීමට ඔබේ අනුමැතිය අවශ්‍යයි."),13,"Soft").Gap(bottom:12));
            body.Children.Add(Bar(Btn(L("Connect Google Drive","Google Drive සම්බන්ධ කරන්න"),()=>Reopen("Drive"),true),
                Btn(L("Migrate this book…","මෙම කළඹ ගෙන යන්න…"),MigrateBook)));
            body.Children.Add(DriveAccess.ClientOptions(()=>Render()).Gap(top:6,bottom:6));
        }
        else
        {
            body.Children.Add(Txt(accountDrive?.Email??"Drive",15,"Ink",true));
            body.Children.Add(Txt(SyncLabel+"   •   "+L("Encrypted in your Google Drive","ඔබේ Google Drive තුළ සංකේතනය කර ඇත"),13,Pending?"Bad":"Accent").Gap(top:5,bottom:8));
            if(vm.Store.SyncError!="")body.Children.Add(Txt(vm.Store.SyncError,13,"Bad").Gap(bottom:9));
            if(Vault.CleanupDeferred)body.Children.Add(Txt(L("Backup cleanup is pending.","පැරණි උපස්ථ ඉවත් කිරීම පසුව සිදු වේ."),12,"Warning"));
            if(quota!="")body.Children.Add(Txt(quota,13,"Soft").Gap(bottom:8));
            body.Children.Add(Bar(Btn(L("Sync now","සමමුහුර්ත කරන්න"),SyncDrive,true),
                Btn(L("Storage usage","ගබඩා ඉඩ"),()=>{quota=DriveAccess.Work(this,"Google Drive",accountDrive!.StorageInfoAsync);Render();}),
                Btn(L("Backups","උපස්ථ"),()=>Go(18)),Btn(L("Switch account","ගිණුම මාරු කරන්න"),()=>Reopen("Switch")),
                Btn(L("Sign out","ඉවත් වන්න"),()=>Reopen("Disconnect")),
                Btn(L("Local mode","දේශීය ගබඩාව"),()=>Reopen("Local"))));
            body.Children.Add(Txt(L("Every change is checked against Drive. Local mode opens a separate book. It does not download a copy.",
                "සෑම වෙනසක්ම Drive සමඟ සසඳයි. දේශීය ගබඩාව විවෘත කිරීමෙන් Drive දත්ත බාගන්නේ නැහැ."),12,"Soft"));
        }
        body.Children.Add(DriveAccess.PolicyLinks().Gap(top:8));
        return Card(body);
    }

    void Reopen(string mode)
    {
        if(Pending || fetching || backupRunning || vm.Store.IsSaving)throw new InvalidOperationException("Finish syncing or backing up first.");
        if(!Yes(L("Close this session and reopen EquityFlow? Your current book will stay in its original location.",
            "මෙම සැසිය වසා EquityFlow නැවත විවෘත කරන්නද? දැනට ඇති දත්ත එම ස්ථානයේම පවතී.")))return;
        if(mode=="Disconnect" && accountDrive!=null)
        {
            try{DriveAccess.Work(this,L("Signing out…","ඉවත් වෙමින්…"),async ct=>{await accountDrive.SignOutAsync(ct);return true;},false);}
            catch(CloudException e){Error(e.Message);}
        }
        DriveAccess.Mode=mode;
        DriveAccess.Sinhala=vm.IsSi;
        ReopenAfterSwitch=true;
        Close();
    }

    void RefreshCloudView()
    {
        temporary.Clear();reportIndex=0;reportCode=reportSide="";favoritesOnly=false;feedVersion++;
        int page=vm.Page;
        vm.Load(true);vm.Page=page;Theme(vm.Get("Theme","System"));Render();
    }

    void SyncDrive()
    {
        if(fetching||backupRunning||vm.Store.IsSaving)return;
        try{
            DriveAccess.Work(this,L("Checking Google Drive…","Google Drive පරීක්ෂා කරමින්…"),_=>{
                vm.Store.Synchronize();return Task.FromResult(true);
            },false);
            RefreshCloudView();
        }
        catch(CloudException ex)
        {
            if(ex.InnerException is CloudConflictException)
            {
                var bytes=DriveAccess.Resolve(this,Vault);
                if(bytes==null)return;
                try{vm.Store.AcceptResolution(bytes);}finally{CryptographicOperations.ZeroMemory(bytes);}
                RefreshCloudView();
            }
            else{Render();throw;}
        }
    }

    void MigrateBook()
    {
        if(backupRunning||fetching||vm.Store.IsCloud)throw new InvalidOperationException("Wait for the current task to finish.");
        using var drive=DriveAccess.Connect(this);
        using var session=DriveAccess.UnlockDrive(this,drive);
        if(session==null)return;
        string summary=vm.Store.MigrationPreview();
        var review=new Form(this,L("Migrate to Google Drive","Google Drive වෙත ගෙන යන්න"),675,610);
        review.Add(Txt(drive.Email,15,"Accent",true).Gap(bottom:10));
        review.Note(L("All real and virtual portfolios, accounts, prices, settings and audit history will be encrypted and uploaded to this account. Attachments remain local references. Your PIN and service keys stay on this PC.",
            "සියලුම කළඹ, වාර්තා, මිල, සැකසුම් හා ඉතිහාසය සංකේතනය කර මෙම ගිණුමට යවයි. ඇමුණුම් මාර්ග, PIN සහ සේවා යතුරු වෙනම තබා ගන්න."));
        review.Add(Card(Txt(summary),14,"Tint").Gap(bottom:14));
        review.Note(L("An existing Drive book cannot be replaced. The local database will be preserved. The two books are independent after migration.",
            "පවතින Drive දත්ත වෙනස් නොවේ. දේශීය දත්ත සුරැකේ. මාරුවෙන් පසුව ගබඩා දෙක වෙන වෙනම ක්‍රියා කරයි."));
        var check=new CheckBox{Content=L("I approve uploading this encrypted book to the account shown.","සඳහන් ගිණුමට දත්ත සංකේතනය කර යැවීමට මම එකඟ වෙමි."),Foreground=B("Ink")};
        review.Add(check);
        if(!review.Run(()=>check.IsChecked==true,L("Encrypt, upload & verify","සංකේතනය කර යවා තහවුරු කරන්න")))return;
        DriveAccess.Work(this,L("Testing restore from Drive…","Drive පිටපත පරීක්ෂා කරමින්…"),async ct=>{
            await vm.Store.MigrateToEmptyDriveAsync(session,summary,ct);return true;
        },false);
        Info(L("Drive restore verified. Counts, balances and checksum match. The local book is intact.",
            "Drive පිටපත නැවත කියවා පරීක්ෂා කළා. ගණන්, ශේෂ හා පරීක්ෂණ අගය ගැළපේ. මුල් ගබඩාව සුරැකේ."));
        Reopen("Drive");
    }

    FrameworkElement CloudBackups()
    {
        return Col(DriveCard().Gap(bottom:15),Card(Col(H(L("Encrypted version history","සංකේතනය කළ පිටපත්")),
            Txt(L("The current book and up to 12 earlier revisions are kept in Drive. An export requires the same Google account and passphrase. Restore creates a new version after preview.",
                "නවතම පිටපත හා පෙර පිටපත් 12ක් දක්වා Drive තුළ තබයි. අපනයන ගොනුවට එම Google ගිණුම හා මුරවැකිය අවශ්‍යයි."),13,"Soft").Gap(bottom:12),
            Bar(Btn(L("Review versions","පිටපත් බලන්න"),CloudHistory,true),Btn(L("Restore encrypted file","ගොනුවෙන් ප්‍රතිසාධනය"),ImportArchive),
                Btn("Audit history",ShowAudit),Btn("Check integrity",()=>{vm.Store.CheckIntegrity();Info("OK");})))));
    }
    void CloudHistory()
    {
        var list=DriveAccess.Work(this,"Google Drive",Vault.HistoryAsync);
        var f=new Form(this,L("Drive versions","Drive පිටපත්"),780,585);
        var rows=list.Select(r=>new RevisionRow(r.Utc.ToLocalTime(),r.IsHead?"Current":"Backup",r.Size,r.Id[..10],r));
        var table=Table(rows,350);f.Add(table);
        CloudRevision Selected()=>table.SelectedItem is RevisionRow row ? row._ :
            throw new ArgumentException(L("Choose a version.","පිටපතක් තෝරන්න."));
        f.Footer.Children.Add(Btn(L("Export encrypted file","සංකේතනය කළ ගොනුව සුරකින්න"),()=>{
            var revision=Selected();
            string? file=OutFile($"EquityFlow-{revision.Utc:yyyyMMdd-HHmmss}.efcloud","Encrypted EquityFlow cloud archive|*.efcloud");
            if(file==null)return;
            var data=DriveAccess.Work(f,"Google Drive",ct=>Vault.ExportAsync(revision.Id,ct));
            using var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write);
            stream.Write(data);stream.Flush(true);
        }));
        f.Footer.Children.Add(Btn(L("Preview restore","ප්‍රතිසාධන පෙරදසුන"),()=>{
            var revision=Selected();
            var data=DriveAccess.Work(f,"Google Drive",ct=>Vault.ReadRevisionAsync(revision.Id,ct));
            f.Close();ReviewRestore(data);
        }));
        f.Run();
    }

    sealed record RevisionRow(DateTime Date,string Status,long Bytes,string Version,CloudRevision _);
    void ImportArchive()
    {
        var file=OpenFile("Encrypted EquityFlow cloud archive|*.efcloud");
        if(file==null)return;
        if(new FileInfo(file).Length>CloudSession.MaxObjectBytes+1025)throw new InvalidDataException("Archive exceeds the maximum size.");
        var data=DriveAccess.Work(this,"Google Drive",ct=>Vault.ImportBackupAsync(File.ReadAllBytes(file),ct));
        ReviewRestore(data);
    }
    void ReviewRestore(byte[] bytes)
    {
        try{
            var f=new Form(this,L("Review cloud restore","ප්‍රතිසාධනය පරීක්ෂා කරන්න"),640,516);
            f.Note(accountDrive!.Email);
            f.Add(Card(Txt(Store.ReviewImage(bytes)),14,"Tint"));
            f.Note(L("This version will replace all portfolios. Your previous version remains in Drive history temporarily.",
                "සියලුම කළඹ මේ පිටපතෙන් ප්‍රතිස්ථාපනය වේ. පෙර පිටපත තාවකාලිකව ඉතිරි වේ."));
            if(!f.Run(()=>Yes(L("Restore the selected version?","මෙම පිටපත ප්‍රතිසාධනය කරන්නද?")),L("Restore","ප්‍රතිසාධනය")))return;
            vm.Store.RestoreCloudImage(bytes);RefreshCloudView();
        }finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    void ClearCloud()
    {
        var f=new Form(this,L("Clear the cloud book","Drive කළඹ හිස් කරන්න"),580,546);
        f.Note(accountDrive!.Email);
        f.Note(vm.Store.MigrationPreview());
        f.Note(L("This replaces every real and simulated portfolio with an empty book. A verified copy remains in the rolling Drive history until it expires. For longer retention, export a backup first.",
            "සියලුම කළඹ හිස් වේ. පෙර පිටපත සීමිත කාලයකට Drive ඉතිහාසයේ සුරැකේ. දිගටම තබාගැනීමට උපස්ථයක් අපනයනය කරන්න."));
        var typed=f.Text(L("Type CLEAR EQUITYFLOW","CLEAR EQUITYFLOW ලෙස යොදන්න"));
        var pin=vm.Store.HasPin?f.Secret("PIN"):null;
        if(!f.Run(()=>typed.Text==Store.ClearConfirmation && Yes(L("Clear this entire book?","සියලු දත්ත ඉවත් කරන්නද?")),L("Clear book","කළඹ හිස් කරන්න")))return;
        vm.Store.CreateUpdateBackup();
        vm.Store.ClearDriveBook(typed.Text,pin?.Password??"");RefreshCloudView();
    }
}
