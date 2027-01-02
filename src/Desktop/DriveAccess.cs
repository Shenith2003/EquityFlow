using System.Diagnostics;
using System.Security.Cryptography;
using System.Windows.Documents;
using Microsoft.Win32;

namespace EquityFlow;

internal static class DriveAccess
{
    const string Key=@"HKEY_CURRENT_USER\Software\EquityFlow\Preferences";
    internal static string Mode
    {
        get=>Registry.GetValue(Key,"Storage",null) as string ?? (Store.HasLocalProfile?"Local":"Drive");
        set=>Registry.SetValue(Key,"Storage",value);
    }
    internal static bool Sinhala
    {
        get=>(Registry.GetValue(Key,"Welcome","English") as string)=="සිංහල";
        set=>Registry.SetValue(Key,"Welcome",value?"සිංහල":"English");
    }
    static string T(string en,string si)=>UI.Sinhala?si:en;

    // The dialog is modal so a second editor cannot race a pending write. Cancel waits for
    // the network task to actually stop before returning to the existing record editor.
    internal static TData Work<TData>(Window? owner,string title,Func<CancellationToken,Task<TData>> task,bool cancellable=true)
    {
        using var cancel=new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var form=new Form(owner,title,510,236);
        form.Note(T("Google Drive   /   Private application storage","Google Drive   /   පුද්ගලික යෙදුම් ගබඩාව"));
        form.Add(new ProgressBar{IsIndeterminate=true,Height=5});
        bool finished=false;Exception? failure=null;TData result=default!;
        if(cancellable)form.Footer.Children.Add(Btn("Cancel",()=>cancel.Cancel()));
        var closingNote=Txt(T("Still working. Leave EquityFlow open until Drive confirms the operation.",
            "තවම අවසන් නැහැ. Drive තහවුරු කරන තුරු යෙදුම විවෘතව තබන්න."),12,"Warning",true);
        closingNote.Visibility=Visibility.Collapsed;
        form.Add(closingNote.Gap(top:8));
        form.Closing+=(_,e)=>{
            if(finished)return;
            e.Cancel=true;
            if(cancellable)cancel.Cancel();
            else closingNote.Visibility=Visibility.Visible;
        };
        form.Loaded+=async (_,_)=>{
            try{result=await Task.Run(()=>task(cancel.Token));}
            catch(Exception e){failure=e;}
            finally{finished=true;form.Close();}
        };
        form.ShowDialog();
        if(failure is CloudException cloud)throw cloud;
        if(failure!=null)throw new CloudException(Store.SafeCloudMessage(failure));
        if(!finished)throw new CloudException("Sync was interrupted.");
        return result;
    }

    static void Configure()
    {
        var path=OpenFile("EquityFlow • Google OAuth Desktop|*.json");
        if(path!=null)GoogleDrive.Configure(path);
    }

    internal static TextBlock PolicyLinks()
    {
        static Hyperlink Link(string title,string page)
        {
            var url="https://shenith2003.github.io/EquityFlow/"+page;
            var link=new Hyperlink(new Run(title)){Foreground=B("Accent"),ToolTip=url};
            link.Click+=(_,_)=>Guard(()=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true})?.Dispose());
            return link;
        }
        var links=Txt("",13,"Soft");
        links.Inlines.Add(Link(T("Privacy Policy","පෞද්ගලිකත්ව ප්‍රතිපත්තිය"),"privacy.html"));
        links.Inlines.Add(new Run("    •    "));
        links.Inlines.Add(Link(T("Terms of Service","සේවා කොන්දේසි"),"terms.html"));
        links.Inlines.Add(new Run("    •    "));
        var help=new Hyperlink(new Run(T("Google passkey help","Google passkey උපදෙස්"))){Foreground=B("Accent")};
        help.Click+=(_,_)=>Guard(()=>PasskeyHelp(Window.GetWindow(links)));
        links.Inlines.Add(help);
        return links;
    }

    internal static Form PasskeyGuide(Window? owner)
    {
        var form=new Form(owner,T("Sign in with a Google passkey","Google passkey මඟින් පිවිසෙන්න"),545,365);
        form.Note(T("1. On a device you trust, open your Google Account and create a passkey if you have not set one up.",
            "1. විශ්වාසදායක උපාංගයකින් ඔබේ Google ගිණුම විවෘත කර තවමත් passkey එකක් නැත්නම් එකක් සාදන්න."));
        form.Note(T("2. Choose Sign in with Google in EquityFlow. In your browser, choose your account and follow Google's prompt. If offered, choose Try another way → Use a passkey.",
            "2. EquityFlow හි Google සමඟ පිවිසෙන්න තෝරන්න. බ්‍රවුසරයෙන් ඔබේ ගිණුම තෝරා Google උපදෙස් පිළිපදින්න. තිබේ නම් Try another way → Use a passkey තෝරන්න."));
        form.Note(T("Google decides which methods are available and may reuse a signed-in session. Your Drive book still needs its own passphrase or Windows Hello.",
            "පිවිසුම් ක්‍රම තීරණය කරන්නේ Google විසිනි. පෙර පිවිසුමක් භාවිත විය හැකියි. Drive කළඹට එහි මුරවැකිය හෝ Windows Hello තවමත් අවශ්‍යයි."));
        form.Add(Btn(T("Manage Google passkeys ↗","Google passkey සකසන්න ↗"),()=>
            Process.Start(new ProcessStartInfo("https://myaccount.google.com/signinoptions/passkeys"){UseShellExecute=true})?.Dispose(),true));
        return form;
    }

    static void PasskeyHelp(Window? owner)=>PasskeyGuide(owner).Run();

    internal static FrameworkElement ClientOptions(Action refresh,bool preview=false)
    {
        var import=Btn(T("Configure Google…","Google සකසන්න…"),()=>{Configure();refresh();});
        if(!(preview?GoogleDrive.HasBuiltInClient:GoogleDrive.Configured))return Bar(import);
        var actions=Bar(import);
        bool bundled=preview?GoogleDrive.HasBuiltInClient:GoogleDrive.UsesBuiltInClient;
        if(!bundled&&GoogleDrive.HasBuiltInClient)
            actions.Children.Add(Btn(T("Use EquityFlow defaults","EquityFlow පෙරනිමි සැකසුම්"),()=>{
                if(!Yes(T("Remove the custom client setting from this PC? To open a book created with a different project, you will need its original client again.",
                    "මේ පරිගණකයෙන් ඔබ යෙදූ සැකසුම් ඉවත් කරන්නද? වෙනත් ව්‍යාපෘතියක කළඹක් විවෘත කිරීමට එහි මුල් සැකසුම් නැවත අවශ්‍යයි.")))return;
                GoogleDrive.UseBuiltInClient();refresh();
            }));
        return new Expander{
            Header=T("Advanced Google settings","උසස් Google සැකසුම්"),Foreground=B("Ink"),
            Content=Col(Txt(bundled?T("Only import a desktop client if your book uses another Google Cloud project.",
                "වෙනත් Google Cloud ව්‍යාපෘතියක කළඹක් විවෘත කිරීමට පමණක් එහි සැකසුම් ගොනුව තෝරන්න."):
                T("A custom desktop client is active. To find an existing book, use its original project.",
                "ඔබ යෙදූ සැකසුම් සක්‍රියයි. පෙර කළඹක් විවෘත කිරීමට මුල් ව්‍යාපෘතියම භාවිත කරන්න."),13,"Soft").Gap(top:8,bottom:8),actions)
        };
    }

    internal static GoogleDrive Connect(Window? owner,bool switchAccount=false)
    {
        if(!GoogleDrive.Configured)Configure();
        if(!GoogleDrive.Configured)throw new CloudException(T("Configure a Google desktop client for this build first.",
            "මෙම අනුවාදය සඳහා පළමුව Google Desktop සැකසුම් ගොනුව තෝරන්න."));
        return Work(owner,T("Signing in with Google…","Google ගිණුමට පිවිසෙමින්…"),ct=>GoogleDrive.SignInAsync(switchAccount,ct));
    }

    internal static CloudSession? UnlockDrive(Window? owner,GoogleDrive drive)
    {
        var hello=HelloUnlock.ForDrive(drive);
        var form=new Form(owner,T("Unlock encrypted storage","සංකේතනය කළ ගබඩාව විවෘත කරන්න"),540,585);
        form.Add(Txt(drive.Email,16,"Accent",true).Gap(bottom:10));
        CloudSession? session=null;
        if(WindowsHello.Supported && hello.Enrolled)
            form.Add(Btn(T("Unlock with Windows Hello","Windows Hello මඟින් විවෘත කරන්න"),()=>{
                var value=HelloDialogs.Unlock(form,hello,T("Unlock this EquityFlow Drive book.","EquityFlow Drive කළඹ විවෘත කරන්න."));
                if(value==null)return;
                session=new CloudSession(drive,value);
                form.DialogResult=true;
            },true).Gap(bottom:12));
        else if(WindowsHello.Supported)
            form.Note(T("After opening this book, enable Windows Hello in Settings → Cloud & account for faster access on this PC.",
                "කළඹ විවෘත කළ පසු සැකසුම් → වලාකුළු ගබඩාව හා ගිණුම වෙතින් Windows Hello සක්‍රිය කළ හැකියි."));
        form.Note(T("Enter your EquityFlow passphrase. For a new account choose at least 12 characters. Use a password manager and keep a separate recovery copy. This is the only key to your data.",
            "EquityFlow මුරවැකිය ඇතුළත් කරන්න. නව ගිණුමකට අවම අක්ෂර 12ක් යොදන්න. මුරවැකිය වෙනම සුරකින්න. එය නොමැතිව දත්ත ආපසු ලබාගත නොහැක."));
        form.Note(T("Never enter your Google password here.","Google ගිණුමේ මුරපදය මෙහි යොදන්න එපා."));
        var password=form.Secret(T("Cloud passphrase","වලාකුළු ගබඩාවේ මුරවැකිය"));
        var repeat=form.Secret(T("Repeat passphrase","මුරවැකිය නැවත යොදන්න"));
        try{
            if(!form.Run(()=>{
                if(password.Password!=repeat.Password)throw new CloudException(T("Passphrases do not match.","මුරවැකි නොගැළපේ."));
                session=new CloudSession(drive,password.Password);return true;
            },T("Continue","ඉදිරියට")))return null;
            return session;
        }finally{password.Clear();repeat.Clear();}
    }

    internal static Store? Start(out GoogleDrive? connected,Action<Form>? preview=null)
    {
        connected=null;
        if(preview==null && Mode=="Local")return new Store();
        Theme(preview==null?"System":"Light");UI.Sinhala=preview==null&&Sinhala;
        bool again;
        do{
            again=false;
            Store? selected=null;GoogleDrive? active=null;
            var f=new Form(null,T("Welcome to EquityFlow","EquityFlow වෙත සාදරයෙන් පිළිගනිමු"),628,685);
            f.Icon=new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/EquityFlow.ico"));
            f.Add(Card(Col(Row(new Image{Source=f.Icon,Width=40,Height=40},Txt("EquityFlow",22,"Ink",true).Gap(12)),
                Txt(T("Your portfolio on Google Drive","ඔබේ ආයෝජන කළඹ Google Drive තුළ"),18,"Ink",true).Gap(top:16,bottom:8),
                Txt(T("Keep your book in your own Google account. Financial records stay in memory while you work. Drive must confirm each save.",
                    "ඔබේම Google ගිණුමේ දත්ත සුරකින්න. වැඩ කරන විට වාර්තා පවතින්නේ මතකයේයි. සෑම සුරැකීමක්ම Drive මගින් තහවුරු කළ යුතුයි."),13,"Soft")),18,"Tint").Gap(bottom:16));
            void Open(bool change)
            {
                using var handle=new DriveHolder(Connect(f,change));
                var drive=handle.Drive;
                var session=UnlockDrive(f,drive);if(session==null)return;
                byte[]? data=null;
                try
                {
                    try{data=Work(f,T("Checking your encrypted book…","දත්ත පරීක්ෂා කරමින්…"),session.OpenAsync);}
                    catch(CloudConflictException){data=Resolve(f,session);if(data==null)return;}
                    if(data==null && !Yes(T("No EquityFlow book was found for ","මෙම ගිණුමේ කළඹක් නැහැ. ")+drive.Email+
                        T("\nCreate an empty book? To migrate existing records instead, cancel and open the local book first.",
                        "\nහිස් කළඹක් සාදන්නද? දැනට පවතින දත්ත රැගෙන යාමට අවලංගු කර දේශීය කළඹ විවෘත කරන්න.")))return;
                    selected=data==null ? Work(f,T("Creating encrypted book…","සංකේතනය කළ කළඹ සාදමින්…"),
                        _=>Task.FromResult(Store.NewDrive(session)),false) : Store.FromDrive(session,data);
                    active=handle.Keep();
                    Mode="Drive";f.DialogResult=true;
                }
                finally{if(data!=null)CryptographicOperations.ZeroMemory(data);if(selected==null)session.Dispose();}
            }
            bool switching=preview==null&&Mode=="Switch";
            bool signedIn=preview==null&&GoogleDrive.HasSession;
            bool configured=preview==null?GoogleDrive.Configured:GoogleDrive.HasBuiltInClient;
            var primary=Btn(switching?T("Select Google account","Google ගිණුම තෝරන්න"):signedIn?T("Continue with Google","Google සමඟ ඉදිරියට"):T("Sign in with Google","Google සමඟ පිවිසෙන්න"),()=>Open(switching),true);
            primary.IsDefault=true;
            var options=Bar(primary);
            if(signedIn&&!switching)options.Children.Add(Btn(T("Use another account","වෙනත් ගිණුමක්"),()=>Open(true)));
            options.Children.Add(Btn(UI.Sinhala?"English":"සිංහල",()=>{UI.Sinhala=Sinhala=!UI.Sinhala;again=true;f.Close();}));
            if(signedIn)options.Children.Add(Btn(T("Forget login","පිවිසුම ඉවත් කරන්න"),()=>{
                if(!Yes(T("Forget this PC's saved Google login and its Drive quick unlock? To revoke access as well, remove EquityFlow in Google Account connections.",
                    "මෙම පරිගණකයේ Google පිවිසුම සහ එහි Drive ඉක්මන් පිවිසුම ඉවත් කරන්නද? Google ගිණුමේ අවසර වෙනම ඉවත් කළ හැකියි.")))return;
                GoogleDrive.ForgetOnDevice();again=true;f.Close();
            }));
            if(!configured)f.Note(T("This build requires the Google OAuth desktop JSON for your EquityFlow project. Choose Configure Google to import it.",
                "මෙම අනුවාදයට ඔබේ EquityFlow ව්‍යාපෘතියේ Google OAuth Desktop JSON ගොනුව අවශ්‍යයි. එය තේරීමට Google සකසන්න යොදාගන්න."));
            else if(!signedIn||switching)f.Note(T("Choose your Google account in your browser. EquityFlow uses your email to identify the account and accesses only its own files in Drive.",
                "බ්‍රවුසරයෙන් ඔබේ Google ගිණුම තෝරන්න. ගිණුම හඳුනාගැනීමට ඊමේල් ලිපිනය භාවිත කරන අතර Drive හි EquityFlow ගොනුවලට පමණක් පිවිසෙයි."));
            f.Add(options.Gap(bottom:4));
            f.Add(PolicyLinks().Gap(bottom:15));
            f.Add(ClientOptions(()=>{again=true;f.Close();},preview!=null).Gap(bottom:16));
            f.Note(T("Offline mode keeps a separate encrypted database on this PC. Existing users can open it and migrate from Settings.",
                "අන්තර්ජාලය නැතිව භාවිතයට වෙනම සංකේතනය කළ දත්ත ගබඩාවක් මෙම පරිගණකයේ තබයි. සැකසුම් හරහා එය Drive වෙත ගෙන යා හැකියි."));
            f.Add(Btn(preview==null&&Store.HasLocalProfile?T("Open existing local book","දේශීය කළඹ විවෘත කරන්න"):T("Use local mode on this PC","මෙම පරිගණකයේ දේශීයව භාවිත කරන්න"),()=>{
                selected=new Store();Mode="Local";f.DialogResult=true;
            }));
            if(preview!=null){
                f.ContentPanel.IsHitTestVisible=false;f.PreviewKeyDown+=(_,e)=>e.Handled=true;
                f.ContentRendered+=(_,_)=>{try{preview(f);}finally{f.Close();}};
            }
            f.Run();
            if(selected!=null){connected=active;return selected;}
        }while(again);
        return null;
    }

    sealed class DriveHolder(GoogleDrive drive):IDisposable
    {
        public GoogleDrive Drive=>drive;
        bool keep;
        public GoogleDrive Keep(){keep=true;return drive;}
        public void Dispose(){if(!keep)drive.Dispose();}
    }

    internal static byte[]? Resolve(Window owner,CloudSession session)
    {
        var heads=Work(owner,"Review Drive versions",session.HistoryAsync).Where(h=>h.IsHead).ToArray();
        if(heads.Length==0)throw new CloudException("No current Drive version is available.");
        var form=new Form(owner,T("Choose the version to keep","තබාගත යුතු පිටපත තෝරන්න"),745,670);
        form.Note(T("Review every copy. Selecting a Drive copy discards any unconfirmed edit on this PC. Other cloud copies remain in the limited backup history.",
            "සෑම පිටපතක්ම පරීක්ෂා කරන්න. Drive පිටපතක් තේරූ විට මෙම පරිගණකයේ තහවුරු නොකළ වෙනස්කම් ඉවත් වේ. අනෙකුත් පිටපත් සීමිත උපස්ථ ඉතිහාසයේ තබයි."));
        var names=heads.Select(h=>h.Utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")+"   •   "+h.Id[..10]).ToArray();
        foreach(var (h,i) in heads.Select((h,i)=>(h,i))){
            var bytes=Work(owner,"Verifying revision…",ct=>session.ReadRevisionAsync(h.Id,ct));
            try{form.Add(H(names[i]));form.Note(Store.ReviewImage(bytes));}
            finally{CryptographicOperations.ZeroMemory(bytes);}
        }
        var choice=form.Field(T("Keep","තබාගන්න"),Pick(names,localize:false));choice.SelectedIndex=-1;
        if(!form.Run(()=>choice.SelectedIndex>=0 && Yes(T("Keep this entire version and discard any unsaved edits?","තෝරාගත් පිටපත තබා වෙනත් නොසුරැකි වෙනස්කම් ඉවත් කරන්නද?")),
            T("Confirm selection","තේරීම තහවුරු කරන්න")))return null;
        string id=heads[choice.SelectedIndex].Id;
        return Work(owner,"Verifying your selection…",ct=>session.ResolveAsync(id,heads.Select(h=>h.Id).ToArray(),ct),false);
    }
}
