using Microsoft.Win32;

namespace EquityFlow;

public partial class Shell
{
    // Always process the whole book, regardless of the visible portfolio, period or broker filter.
    void ClearAllData()
    {
        if (SessionLocked) return;
        if (backupRunning || fetching)
        {
            Info(L("Wait for the current backup or market refresh to finish, then try again.",
                "දැනට සිදු වන උපස්ථය හෝ මිල යාවත්කාලීන කිරීම අවසන් වූ පසු නැවත උත්සාහ කරන්න."));
            return;
        }

        var title = L("Clear all portfolio data", "සියලු ආයෝජන දත්ත ඉවත් කරන්න");
        var overview = new Form(this,title,615,680);
        overview.Add(Txt(L("This affects every real and simulated portfolio, including accounts hidden by filters.",
            "පෙරහන් මගින් සැඟවුණු ගිණුම් ඇතුළු සියලු සැබෑ සහ අතථ්‍ය ආයෝජන කළඹවලට මෙය බලපායි."),14,"Bad",true).Gap(bottom:10));
        overview.Note(vm.Store.DatabasePath);
        overview.Add(Figures(L("Records to archive and clear","උපස්ථ කර ඉවත් කරන දත්ත"),
            (L("Portfolios","ආයෝජන කළඹ"),book.Portfolios.Count.ToString()),
            (L("Broker accounts","තැරැව් ගිණුම්"),book.Accounts.Count.ToString()),
            (L("Ledger entries","ලෙජර් සටහන්"),book.Entries.Count.ToString()),
            (L("Securities and prices","සුරැකුම්පත් සහ මිල"),(book.Securities.Count + book.Prices.Count).ToString()),
            (L("Fee schedules","ගාස්තු වගු"),book.Schedules.Count.ToString()),
            (L("Other records","වෙනත් වාර්තා"),book.Items.Count.ToString())).Gap(bottom:12));
        overview.Note(L("A new empty portfolio and broker account will replace your current book. Its transactions, journal, research, alerts, goals, import history and audit trail will be recoverable from the encrypted backup you choose.",
            "නව හිස් කළඹක් සහ තැරැව් ගිණුමක් සාදනු ඇත. ගනුදෙනු, සටහන්, පර්යේෂණ, දැනුම්දීම්, ඉලක්ක, ආනයන හා වෙනස්කම් ඉතිහාසය ඔබ තෝරන සංකේතනය කළ උපස්ථයෙන් නැවත ලබාගත හැක."));
        overview.Note(L("The database location, PIN, saved credentials, backup folder and schedule, display preferences and cost method stay in place. Automatic price updates turn off.",
            "දත්ත ගබඩාවේ ස්ථානය, PIN අංකය, සුරැකි යතුරු, උපස්ථ බහාලුම සහ කාලසටහන, පෙනුම සහ පිරිවැය ක්‍රමය වෙනස් නොවේ. ස්වයංක්‍රීය මිල යාවත්කාලීන අක්‍රීය වේ."));
        overview.Note(L("Existing backups, previous database locations, statements, exports, source workbooks and linked files are untouched. Back up linked documents separately.",
            "පවතින උපස්ථ, පෙර දත්ත ගබඩා, ගිණුම් ප්‍රකාශ, අපනයන, Excel ගොනු සහ අමුණා ඇති ගොනු වෙනස් නොවේ. අමුණා ඇති ලේඛන වෙනම උපස්ථ කරන්න."));
        if (!overview.Run(()=>true,L("Choose backup location…","උපස්ථ ස්ථානය තෝරන්න…"))) return;

        var target = new SaveFileDialog
        {
            Title=L("Choose a new encrypted backup","සංකේතනය කළ නව උපස්ථයක් තෝරන්න"),
            Filter=BackupFiles, DefaultExt=".efbackup", AddExtension=true, OverwritePrompt=true,
            FileName=$"EquityFlow-before-reset-{DateTime.Now:yyyyMMdd-HHmmss-fff}.efbackup"
        };
        if (target.ShowDialog(this)!=true || SessionLocked) return;
        if (File.Exists(target.FileName))
            throw new IOException(L("Select a new backup file. Existing files cannot be replaced.",
                "නව උපස්ථ ගොනුවක් තෝරන්න. පවතින ගොනු මත ලිවිය නොහැක."));

        var form = new Form(this,title,575,675);
        form.Note(target.FileName);
        form.Note(L("Choose at least eight characters. Keep this password separately. You will need it to recover the archive.",
            "අවම වශයෙන් අක්ෂර අටක් යොදන්න. මුරපදය වෙනම සුරකින්න. උපස්ථය ප්‍රතිසාධනය කිරීමට එය අවශ්‍ය වේ."));
        var password = form.Secret(L("New backup password","නව උපස්ථ මුරපදය"));
        var repeat = form.Secret(L("Repeat backup password","උපස්ථ මුරපදය නැවත යොදන්න"));
        var pin = vm.Store.HasPin ? form.Secret(L("Current app PIN or password","වත්මන් යෙදුම් PIN අංකය හෝ මුරපදය")) : null;
        var typed = form.Text(L("Type CLEAR EQUITYFLOW exactly","CLEAR EQUITYFLOW ලෙසම ඇතුළත් කරන්න"));
        form.Note(L("Clearing only proceeds after creating and verifying the encrypted backup.",
            "සංකේතනය කළ උපස්ථය සාදා පරීක්ෂා කළ පසු පමණක් දත්ත ඉවත් කරනු ඇත."));
        if (!form.Run(() =>
        {
            if (typed.Text != Store.ClearConfirmation)
                throw new ArgumentException(L("Enter CLEAR EQUITYFLOW exactly.","CLEAR EQUITYFLOW ලෙසම ඇතුළත් කරන්න."));
            if (password.Password.Length < 8 || string.IsNullOrWhiteSpace(password.Password) || password.Password != repeat.Password)
                throw new ArgumentException(L("Enter matching passwords of at least eight characters.",
                    "අවම අක්ෂර අටකින් යුත් එකම මුරපදය දෙවරක් ඇතුළත් කරන්න."));
            if (!Yes(L("After verifying the backup, replace every real and simulated portfolio with an empty book?",
                "උපස්ථය තහවුරු කළ පසු සියලු සැබෑ හා අතථ්‍ය කළඹ වෙනුවට හිස් කළඹක් සාදන්නද?"),title)) return false;
            if (SessionLocked || backupRunning || fetching) return false;
            try
            {
                Mouse.OverrideCursor=Cursors.Wait;
                vm.Store.ClearAllData(typed.Text,target.FileName,password.Password,pin?.Password??"");
                return true;
            }
            finally
            {
                Mouse.OverrideCursor=null;
                pin?.Clear();
                password.Clear();
                repeat.Clear();
                typed.Clear();
            }
        },L("Back up, verify & clear","උපස්ථ කර තහවුරු කර ඉවත් කරන්න"))) return;

        try
        {
            temporary.Clear();
            reportIndex=0;
            reportSide=reportCode="";
            favoritesOnly=false;
            feedVersion++;
            feedError="";
            failedRefreshes=0;
            retry=DateTime.MinValue;
            vm.ChangeRange("3M");
            vm.Load(true);
            Go(0);
        }
        catch
        {
            // Do not leave stale editors available after a successful reset.
            Error(L("The reset completed. Reopen EquityFlow to load the new book. Your backup is here",
                "දත්ත ඉවත් කර ඇත. නව කළඹ විවෘත කිරීමට EquityFlow නැවත ආරම්භ කරන්න. උපස්ථ ස්ථානය")+
                "\n"+target.FileName);
            Close();
            return;
        }
        Info(L("Your new book is ready. Use Backup & restore to recover the previous book from this file.",
            "නව කළඹ සූදානම්. පෙර කළඹ නැවත ලබාගැනීමට උපස්ථ හා ප්‍රතිසාධන පිටුවෙන් මෙම ගොනුව තෝරන්න.")+
            "\n\n"+target.FileName);
    }
}
