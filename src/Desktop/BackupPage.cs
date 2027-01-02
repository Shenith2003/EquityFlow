using System.Text.Json;
using Microsoft.Win32;

namespace EquityFlow;

public partial class Shell
{
    const string BackupFiles = "Encrypted EquityFlow backup|*.efbackup";
    const string ScheduleSecret = "backup.schedule.v1";
    sealed record BackupPlan(string Folder, int Days, string Password, DateTime LastRun);
    bool backupRunning;
    string backupWarning = "";
    DateTime nextCheckUtc;

    BackupPlan Plan()
    {
        var json = vm.Store.GetSecret(ScheduleSecret);
        return json == ""
            ? new BackupPlan(Path.Combine(Path.GetDirectoryName(vm.Store.DatabasePath)!, "Backups"), 0, "", default)
            : JsonSerializer.Deserialize<BackupPlan>(json) ?? throw new InvalidDataException("Reset the backup schedule.");
    }

    void SetPlan(BackupPlan plan) => vm.Store.SetSecret(ScheduleSecret, JsonSerializer.Serialize(plan));
    static string BackupName() => $"EquityFlow-{DateTime.Now:yyyy-MM-dd-HHmmss-fff}.efbackup";

    async void BackupTick()
    {
        if (vm.Store.IsCloud || SessionLocked || backupRunning || DateTime.UtcNow < nextCheckUtc) return;
        nextCheckUtc = DateTime.UtcNow.AddMinutes(1);
        try
        {
            var plan = Plan();
            if (plan.Days == 0 || DateTime.UtcNow < plan.LastRun.AddDays(plan.Days)) return;
            backupRunning = true;
            var path = Path.Combine(plan.Folder, BackupName());
            await Task.Run(() => vm.Store.Backup(path, plan.Password));
            if (Plan() == plan) SetPlan(plan with { LastRun = DateTime.UtcNow });
            backupWarning = "";
        }
        catch (Exception ex)
        {
            nextCheckUtc = DateTime.UtcNow.AddHours(1);
            if (backupWarning == "" && !SessionLocked && IsVisible && IsEnabled)
                Error(L("Automatic backup failed. Review Backup & restore. A retry is scheduled in one hour.",
                    "ස්වයංක්‍රීය උපස්ථය අසාර්ථකයි. පැයකින් යළි උත්සාහ කරනු ඇත."));
            backupWarning = ex.Message;
        }
        finally
        {
            bool finished = backupRunning;
            backupRunning = false;
            if (finished && vm.Page == 18 && !SessionLocked && IsVisible && IsEnabled) Guard(Render);
        }
    }

    FrameworkElement BackupPage()
    {
        if(vm.Store.IsCloud)return CloudBackups();
        var history = vm.Store.Backups();
        var plan = Plan();
        var last = history.FirstOrDefault(h => h.Action == "Backup");
        var status = last == null ? L("No backup recorded", "උපස්ථයක් වාර්තා වී නැත")
            : last.Date.ToLocalTime().ToString("yyyy-MM-dd   HH:mm");
        var timing = plan.Days switch
        {
            0 => L("Manual", "අතින්"),
            1 => L("Daily", "දිනපතා"),
            7 => L("Weekly", "සතිපතා"),
            _ => L("Every 30 days", "දින 30කට වරක්")
        };
        var actions = Bar(Btn(L("Create backup", "උපස්ථයක් සාදන්න"), ManualBackup, true),
            Btn(L("Preview & restore", "පෙරදසුන හා ප්‍රතිසාධනය"), () => RestoreBackup()),
            Btn(L("Set schedule", "කාලසටහන"), PlanBackups));
        var backup = Card(Col(
            H(L("Encrypted backups", "සංකේතනය කළ උපස්ථ")),
            Split(Col(Txt(L("Last backup", "අවසන් උපස්ථය"), 12, "Soft"), Txt(status, 17, "Ink", true).Gap(top:4)),
                Col(Txt(L("Frequency", "වාර ගණන"), 12, "Soft"), Txt(timing, 17, "Ink", true).Gap(top:4))).Gap(bottom:12),
            Txt(plan.Folder,13,"Soft").Gap(bottom:12), actions,
            Txt(L("Backups cover every portfolio, account, setting and journal entry in this database. Keep linked documents separately. Scheduled backups run while the app is open.",
                "සියලු කළඹ, ගිණුම්, සැකසුම් සහ සටහන් උපස්ථ වේ. අමුණා ඇති ලේඛන වෙනම තබා ගන්න. යෙදුම විවෘත විට පමණක් ස්වයංක්‍රීය උපස්ථ ක්‍රියාත්මක වේ."),12,"Soft").Gap(top:4)));
        var controls = Bar(Btn(L("Check integrity", "දත්ත පරීක්ෂාව"), () =>
        {
            vm.Store.CheckIntegrity();
            Info(L("The database, record links and financial replay passed validation.",
                "දත්ත ගබඩාව, සබැඳි සහ මූල්‍ය ගණනය පරීක්ෂා කර ඇත."));
        }), Btn(L("Audit history", "වෙනස්කම්"), ShowAudit), Btn(L("App lock", "අගුල"), PrivacySettings));
        if (vm.Store.CanRelocate) controls.Children.Add(Btn(L("Change location", "ස්ථානය වෙනස් කරන්න"), MoveDatabase));
        var local = Card(Col(H(L("Local database", "දේශීය දත්ත ගබඩාව")),
            Row(Glyph("\uE72E","Accent"), Txt(L("Encrypted on this Windows profile", "මෙම Windows ගිණුමට සංකේතනය කර ඇත"),13,"Accent",true).Gap(left:8)).Gap(bottom:10),
            Txt(vm.Store.DatabasePath,13,"Soft").Gap(bottom:12), controls,
            Txt(L("Your PIN, API keys and backup schedule stay in this Windows profile. Use a password-protected backup to transfer records to another computer.",
                "රහස් අංකය, API යතුරු සහ උපස්ථ කාලසටහන Windows ගිණුමේ පමණක් පවතී."),12,"Soft").Gap(top:4)));
        var body = Col(Split(backup,local).Gap(bottom:14));
        if (backupWarning != "") body.Children.Add(Card(Txt(backupWarning,13,"Bad")).Gap(bottom:14));
        var files = history.Select(h => new { Time=h.Date.ToLocalTime(), h.Action, File=Path.GetFileName(h.Path),
            Folder=Path.GetDirectoryName(h.Path), _=h }).ToList();
        var list = Col(H(L("Backup history", "උපස්ථ ඉතිහාසය")));
        if (files.Count == 0)
            list.Children.Add(Txt(L("Create a backup before your first import or historical correction.",
                "පළමු ආනයනයට හෝ නිවැරදි කිරීමට පෙර උපස්ථයක් සාදන්න."),13,"Soft"));
        else
        {
            list.Children.Add(Txt(L("Double-click a backup to verify it before restoring. Local recovery copies use your existing database key.",
                "ප්‍රතිසාධනයට පෙර උපස්ථය දෙවරක් ක්ලික් කර පරීක්ෂා කරන්න."),12,"Soft").Gap(bottom:8));
            list.Children.Add(Table(files, Math.Min(330, 54+files.Count*40), row =>
            {
                if (row.Action is "Recovery copy" or "Previous location")
                    Info(L("Local recovery copy. Follow the offline recovery guide to use this file.",
                        "දේශීය ප්‍රතිසාධන පිටපතකි. උපදෙස් අනුව භාවිත කරන්න.") + "\n\n" + row._.Path);
                else RestoreBackup(row._.Path);
            }));
        }
        body.Children.Add(Card(list));
        return body;
    }

    void ManualBackup()
    {
        var plan = Plan();
        var target = new SaveFileDialog
        {
            Filter = BackupFiles, DefaultExt = ".efbackup", AddExtension = true, FileName = BackupName(),
            InitialDirectory = Directory.Exists(plan.Folder) ? plan.Folder : Path.GetDirectoryName(vm.Store.DatabasePath)!
        };
        if (target.ShowDialog(this) != true) return;
        var form = new Form(this,L("Create encrypted backup","උපස්ථයක් සාදන්න"),515,440);
        form.Note(target.FileName);
        form.Note(L("Use at least 8 characters. Save the password separately. A forgotten password cannot be reset.",
            "අවම අක්ෂර 8ක් භාවිත කරන්න. මුරපදය වෙනම තබා ගන්න. එය යළි පිහිටුවිය නොහැක."));
        var pass = form.Secret(L("Backup password", "උපස්ථ මුරපදය"));
        var again = form.Secret(L("Repeat password", "නැවත ඇතුළත් කරන්න"));
        if (form.Run(() =>
        {
            if (pass.Password != again.Password) throw new ArgumentException(L("Passwords differ.", "මුරපද දෙක සමාන නැත."));
            vm.Store.Backup(target.FileName, pass.Password);
            return true;
        },L("Create & verify","සාදා පරීක්ෂා කරන්න"))) Render();
    }

    void RestoreBackup(string? selected = null)
    {
        var path = selected ?? OpenFile(BackupFiles);
        if (path == null) return;
        var form = new Form(this,L("Preview backup","උපස්ථ පෙරදසුන"),540,365);
        form.Note(path);
        var pass = form.Secret(L("Backup password","උපස්ථ මුරපදය"));
        form.Note(L("Verification checks the file, relationships and financial records before confirmation.",
            "තහවුරු කිරීමට පෙර ගොනුව සහ මූල්‍ය වාර්තා පරීක්ෂා කෙරේ."));
        if (!form.Run(() =>
        {
            var preview = vm.Store.Preview(path, pass.Password);
            if (!Yes(preview + "\n\n" + L("Replace all current records and settings with this backup?",
                "දැනට ඇති සියලු වාර්තා සහ සැකසුම් වෙනුවට මෙම උපස්ථය භාවිත කරන්නේද?"),
                L("Confirm full restore","ප්‍රතිසාධනය තහවුරු කරන්න"))) return false;
            vm.Store.Restore(path, pass.Password);
            return true;
        },L("Verify & preview","පරීක්ෂා කරන්න"))) return;
        temporary.Clear();
        vm.ChangeRange("3M");
        ResetMarket();
        vm.Load(true);
        Theme(vm.Get("Theme","System"));
        compact = vm.Get("Compact") == "yes";
        Go(18);
        Info(L("Restore completed. Review your settings and connected services.", "ප්‍රතිසාධනය සම්පූර්ණයි. සැකසුම් පරීක්ෂා කරන්න."));
    }

    void PlanBackups()
    {
        var plan = Plan();
        var form = new Form(this,L("Automatic backups","ස්වයංක්‍රීය උපස්ථ"),535,650);
        string[] choices = [L("Manual only","අතින් පමණි"),L("Daily","දිනපතා"),L("Weekly","සතිපතා"),L("Every 30 days","දින 30කට වරක්")];
        int[] days = [0,1,7,30];
        var frequency = form.Choice(L("Frequency","කාලසටහන"),choices,choices[Array.IndexOf(days,plan.Days)]);
        var folder = form.Text(L("Backup folder","උපස්ථ බහාලුම"),plan.Folder);
        form.Add(Btn(L("Choose folder","බහාලුම තෝරන්න"),() =>
        {
            var picker = new OpenFolderDialog();
            if (picker.ShowDialog(form) == true) folder.Text = picker.FolderName;
        }));
        form.Note(L("While enabled, the password is saved using Windows data protection. Leave both password fields blank to reuse your scheduled password. Backups accumulate until you remove them.",
            "සක්‍රීය විට Windows ආරක්ෂාව යටතේ මුරපදය සුරකියි. පවතින මුරපදය භාවිතයට කොටු දෙකම හිස්ව තබන්න."));
        var pass = form.Secret(L("Scheduled backup password","ස්වයංක්‍රීය උපස්ථ මුරපදය"));
        var repeat = form.Secret(L("Repeat password","නැවත ඇතුළත් කරන්න"));
        if (form.Run(() =>
        {
            int interval = days[frequency.SelectedIndex];
            if (!Path.IsPathFullyQualified(folder.Text)) throw new ArgumentException("Choose a full folder path.");
            string password = pass.Password.Length == 0 ? plan.Password : pass.Password;
            if (interval > 0 && (string.IsNullOrWhiteSpace(password) || password.Length < 8 || pass.Password != repeat.Password))
                throw new ArgumentException(L("Use a matching password with at least 8 characters.", "අවම අක්ෂර 8ක සමාන මුරපද දෙකක් ඇතුළත් කරන්න."));
            SetPlan(new BackupPlan(Path.GetFullPath(folder.Text),interval,interval == 0 ? "" : password,default));
            backupWarning = "";
            nextCheckUtc = default;
            return true;
        },L("Save","සුරකින්න"))) { Render(); BackupTick(); }
    }

    void MoveDatabase()
    {
        var folder = new OpenFolderDialog { Title = L("Choose a local data folder","දේශීය බහාලුම තෝරන්න") };
        if (folder.ShowDialog(this) != true) return;
        if (!Yes(L("Copy the encrypted database and its local credentials here and use this location from now on? A copy will remain in the original folder. Avoid shared and cloud-synced folders.",
            "සංකේතනය කළ දත්ත මෙහි පිටපත් කර මෙම ස්ථානය භාවිත කරන්නේද? මුල් පිටපත පෙර ස්ථානයේ තිබේ.") + "\n\n" + folder.FolderName)) return;
        vm.Store.Relocate(folder.FolderName);
        Reload();
    }

    void ShowAudit()
    {
        var form = new Form(this,L("Audit history","වෙනස්කම් ඉතිහාසය"),940,670);
        var rows = vm.Store.Audit();
        var search = form.Text(L("Search changes","වෙනස්කම් සොයන්න"));
        var results = Col();
        form.Add(results);
        void RefreshAudit()
        {
            var hits = rows.Where(r => string.Join(" ",r.Action,r.Type,r.Id,r.Batch,r.Before,r.After)
                .Contains(search.Text,StringComparison.OrdinalIgnoreCase))
                .Select(r => new { Time=r.Date.ToLocalTime(), r.Action,r.Type,Record=r.Id,r.Batch,_=r });
            results.Children.Clear();
            results.Children.Add(Table(hits,380,r =>
            {
                var detail = new Form(form,L("Record history","වාර්තා විස්තර"),850,645);
                string FormatJson(string data)
                {
                    if (data == "") return "—";
                    if (!data.StartsWith('{')) return data;
                    return JsonSerializer.Serialize(JsonSerializer.Deserialize<JsonElement>(data),new JsonSerializerOptions { WriteIndented=true });
                }
                detail.Note($"{r.Time:yyyy-MM-dd HH:mm:ss}    {r.Action}   ·   {r.Type}    {r.Record}");
                detail.Text(L("Before","පෙර"), FormatJson(r._.Before), true).IsReadOnly = true;
                detail.Text(L("After","පසු"), FormatJson(r._.After), true).IsReadOnly = true;
                detail.Run();
            }));
        }
        search.TextChanged += (_,_) => RefreshAudit();
        RefreshAudit();
        form.Note(L("Double-click for original and revised values. Changes in one operation share a batch ID.",
            "පෙර හා පසු අගයන් සඳහා දෙවරක් ක්ලික් කරන්න."));
        form.Run();
    }
}
