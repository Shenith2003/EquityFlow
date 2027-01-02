using System.Windows.Threading;

namespace EquityFlow;

public partial class Shell
{
    readonly DispatcherTimer retryTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    DriveInterruption? interruption;
    volatile bool markerFailed;
    TextBlock? backupDetail;
    bool retryInProgress, showingCloseWarning, refreshDriveView, exitingWithoutBackup;
    DateTime? retryAt;
    int retrySeconds = 5;

    internal static void WarnAboutInterruptedBackup()
    {
        bool si=DriveAccess.Sinhala;
        try
        {
            var flag=DriveInterruption.ForCurrentUser();
            if(!flag.Unconfirmed)return;
            MessageBox.Show(si?
                "පෙර සැසියේ අවසන් උපස්ථය Drive වෙතින් තහවුරු වුණේ නැහැ. අලුත්ම වෙනස්කම් නැති වී තිබිය හැකියි. නැවත ඇතුළත් කිරීමට පෙර අදාළ Google ගිණුමෙන් පිවිසී වාර්තා සහ උපස්ථ ඉතිහාසය පරීක්ෂා කරන්න.":
                "The previous session ended before Drive confirmed the backup. Recent edits may be missing. Open the same Google account and check the book and backup history before entering them again.",
                si?"EquityFlow • උපස්ථය පරීක්ෂා කරන්න":"EquityFlow • Check your last backup",
                MessageBoxButton.OK,MessageBoxImage.Warning);
            flag.Clear();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            Error(si?"පෙර Drive උපස්ථයේ තත්ත්වය පරීක්ෂා කළ නොහැක.":"Could not check the previous Drive backup status.");
        }
    }

    string BackupColor=>vm.Store.IsSaving?"Accent":Pending||vm.Store.SyncError!=""?"Bad":markerFailed?"Warning":"Good";
    string SyncLabel
    {
        get
        {
            if(vm.Store.IsSaving)return L("Checking Drive backup…","Drive උපස්ථය පරීක්ෂා කරමින්…");
            if(vm.Store.BackupConflict)return L("Backup paused • Review Drive versions with Sync now",
                "උපස්ථය නතර වී ඇත • සමමුහුර්ත කර පිටපත් පරීක්ෂා කරන්න");
            if(Pending){
                int delay=Math.Max(0,(int)Math.Ceiling(((retryAt??DateTime.UtcNow)-DateTime.UtcNow).TotalSeconds));
                return L($"Backup unconfirmed • Keep open. Retrying in {delay}s",
                    $"උපස්ථය තහවුරු වී නැහැ • වසන්න එපා. තත්පර {delay}කින් නැවත උත්සාහ කරයි");
            }
            if(vm.Store.SyncError!="")return L("Drive check failed • Sync now","Drive පරීක්ෂාව අසාර්ථකයි • සමමුහුර්ත කරන්න");
            if(markerFailed)return L("Restart warning unavailable • Check Windows storage","නැවත ඇරඹීමේ අනතුරු ඇඟවීම අක්‍රියයි • ගබඩාව බලන්න");
            return L("Auto backup on • Drive verified","ස්වයංක්‍රීය උපස්ථ සක්‍රියයි • Drive තහවුරු කළා")+
                "   "+Vault.LastSyncUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
        }
    }

    void UpdateBackupStatus()
    {
        if(!IsVisible||SessionLocked)return;
        foreach(var line in new[]{cloudStatus,backupDetail}){
            if(line==null)continue;
            line.Text=SyncLabel;
            line.Foreground=B(BackupColor);
            line.ToolTip=vm.Store.SyncError==""?null:vm.Store.SyncError;
        }
    }

    void AttachBackupProtection()
    {
        bool smoke=Environment.GetCommandLineArgs().Contains("--smoke");
        if(!smoke)interruption=DriveInterruption.ForCurrentUser();
        vm.Store.SyncChanged+=BackupChanged;
        retryTimer.Tick+=RetryBackupTick;
        Loaded+=(_,_)=>retryTimer.Start();
        Application.Current.SessionEnding+=WindowsSessionEnding;
        Closing+=(_,e)=>{
            if(!e.Cancel && !CanLeaveDrive(this))e.Cancel=true;
        };
        Closed+=(_,_)=>{
            retryTimer.Stop();
            driveLifetime.Cancel();
            Application.Current.SessionEnding-=WindowsSessionEnding;
            vm.Store.SyncChanged-=BackupChanged;
            vm.Store.WaitForSave=null;
        };
    }

    void BackupChanged()
    {
        // Executed synchronously before the first network operation, including
        // writes made by a worker. The marker contains no book or account data.
        bool pending=Pending, saving=vm.Store.IsSaving;
        if(interruption!=null){
            try{
                if(pending)interruption.Mark();
                else if(!saving)interruption.Clear();
                markerFailed=false;
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException){markerFailed=true;}
        }
        Dispatcher.InvokeAsync(()=>{
            if(driveLifetime.IsCancellationRequested)return;
            if(!Pending){
                retryAt=null;
                retrySeconds=5;
            }else if(!vm.Store.IsSaving && !vm.Store.BackupConflict){
                retryAt??=DateTime.UtcNow.AddSeconds(retrySeconds);
            }
            if(pending && !saving && !retryInProgress){
                // Rebuild commands that captured the old row before another editor can open.
                refreshDriveView=true;
                RefreshPendingView();
            }
            UpdateBackupStatus();
        });
    }

    void RefreshPendingView()
    {
        if(!refreshDriveView || SessionLocked || vm.Store.IsSaving || !IsVisible)return;
        refreshDriveView=false;
        Guard(()=>{vm.Load();Render();});
    }

    async void RetryBackupTick(object? sender,EventArgs e)
    {
        if(driveLifetime.IsCancellationRequested || showingCloseWarning || retryInProgress)return;
        RefreshPendingView();
        if(!Pending || vm.Store.IsSaving || vm.Store.BackupConflict || driveChecking)return;
        retryAt??=DateTime.UtcNow.AddSeconds(retrySeconds);
        UpdateBackupStatus();
        if(DateTime.UtcNow<retryAt)return;
        await RetryBackup();
    }

    async Task RetryBackup()
    {
        if(retryInProgress || showingCloseWarning || !Pending || vm.Store.BackupConflict || vm.Store.IsSaving)return;
        retryInProgress=true;
        try{
            using var limit=CancellationTokenSource.CreateLinkedTokenSource(driveLifetime.Token);
            limit.CancelAfter(TimeSpan.FromSeconds(45));
            if(await vm.Store.RetryPendingBackupAsync(limit.Token)){
                retryAt=null;retrySeconds=5;
                refreshDriveView=true;
                RefreshPendingView();
            }
        }
        catch(CloudException){
            retrySeconds=Math.Min(120,retrySeconds*2);
            retryAt=DateTime.UtcNow.AddSeconds(retrySeconds);
        }
        finally{
            retryInProgress=false;
            if(!driveLifetime.IsCancellationRequested)UpdateBackupStatus();
        }
    }

    void WindowsSessionEnding(object? sender,SessionEndingCancelEventArgs e)
    {
        if(!exitingWithoutBackup && (vm.Store.IsSaving || Pending || retryInProgress)){
            e.Cancel=true;
            Error(L("Windows sign-out stopped. Drive has not confirmed the backup. Keep EquityFlow open and check Sync now.",
                "Drive උපස්ථය තහවුරු වී නැති නිසා Windows සැසිය අවසන් කිරීම නැවැත්වුවා. යෙදුම විවෘතව තබා සමමුහුර්ත කරන්න."));
        }
    }

    bool CanLeaveDrive(Window owner)
    {
        if(!vm.Store.IsCloud||exitingWithoutBackup)return true;
        if(showingCloseWarning)return false;
        if(!Pending && !vm.Store.IsSaving && !retryInProgress)return true;
        showingCloseWarning=true;
        try{
            if(vm.Store.IsSaving || retryInProgress || SessionLocked){
                Error(SessionLocked?
                    L("Backup not confirmed. Unlock EquityFlow and check the Drive status before exiting.",
                        "උපස්ථය තහවුරු වී නැහැ. පිටවීමට පෙර අගුල විවෘත කර Drive තත්ත්වය බලන්න."):
                    L("Backup in progress. Wait for Drive confirmation before closing.",
                        "උපස්ථය සුරකිමින් පවතී. වසා දැමීමට පෙර Drive තහවුරු කිරීම තෙක් රැඳෙන්න."));
                return false;
            }
            var form=new Form(owner,L("Drive backup not confirmed","Drive උපස්ථය තහවුරු වී නැහැ"),580,365);
            form.Add(Card(Txt(L("Closing now may lose your latest changes.","දැන් වසා දැමුවොත් අලුත්ම වෙනස්කම් නැති විය හැකියි."),15,"Bad",true),15,"Tint").Gap(bottom:12));
            form.Note(vm.Store.BackupConflict?
                L("Another device changed this book. Keep it open and select Sync now to review the versions.",
                  "වෙනත් උපාංගයකින් කළඹ වෙනස් කර ඇත. යෙදුම විවෘතව තබා සමමුහුර්ත කර පිටපත් බලන්න."):
                L("The edit is still in memory. Keep the app open to retry automatically, or back up now and close only after Drive confirms the save.",
                  "වෙනස මතකයේ පමණයි. ස්වයංක්‍රීයව නැවත උත්සාහ කිරීමට විවෘතව තබන්න. නැත්නම් දැන්ම උපස්ථ කර තහවුරු වූ පසු වසන්න."));
            bool retry=false,discard=false;
            var stay=Btn(L("Keep open","විවෘතව තබන්න"),form.Close,true);
            stay.IsDefault=true;stay.IsCancel=true;
            form.Footer.Children.Add(stay);
            if(!vm.Store.BackupConflict)form.Footer.Children.Add(Btn(L("Back up & close","උපස්ථ කර වසන්න"),()=>{retry=true;form.Close();}));
            form.Footer.Children.Add(Btn(L("Close without backup","උපස්ථ නොකර වසන්න"),()=>{
                if(!Yes(L("Discard the unconfirmed edit on this PC? It cannot be recovered here.",
                    "තහවුරු නොවූ වෙනස ඉවත් කරන්නද? මෙම පරිගණකයෙන් එය නැවත ලබාගත නොහැක.")))return;
                discard=true;form.Close();
            }));
            form.ShowDialog();
            if(discard)return exitingWithoutBackup=true;
            if(!retry)return false;
            try{SyncDrive();}
            catch(Exception ex){Error(Store.SafeCloudMessage(ex));return false;}
            return !Pending && !vm.Store.IsSaving && vm.Store.SyncError=="";
        }
        finally{showingCloseWarning=false;}
    }
}
