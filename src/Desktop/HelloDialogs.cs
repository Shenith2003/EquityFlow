namespace EquityFlow;

internal static class HelloDialogs
{
    static string T(string en,string si)=>UI.Sinhala?si:en;

    // Windows owns the credential UI. Keep its parent alive and on the same dispatcher
    // until the single verification attempt has completed.
    static TData Verify<TData>(Window owner,string message,Func<Func<Task<bool>>,Task<TData>> operation)
    {
        var form=new Form(owner,"Windows Hello",480,220);
        form.Note(message);
        form.Note(T("Follow the Windows security prompt. You can cancel there.",
            "Windows ආරක්ෂක කවුළුවෙන් තහවුරු කරන්න. එහිදී අවලංගු කළ හැකියි."));
        form.Add(new ProgressBar{IsIndeterminate=true,Height=4});
        bool started=false,finished=false;
        TData result=default!;
        Exception? failure=null;
        async Task<bool> Check()
        {
            try{return await WindowsHello.VerifyAsync(form,message);}
            catch(InvalidOperationException ex){failure=ex;return false;}
        }
        form.Closing+=(_,e)=>e.Cancel=!finished;
        form.ContentRendered+=async (_,_)=>{
            if(started)return;
            started=true;
            try{result=await operation(Check);}
            catch(Exception ex){failure=ex;}
            finally{finished=true;form.Close();}
        };
        form.ShowDialog();
        if(failure!=null)throw failure;
        if(!finished)throw new InvalidOperationException(T("Verification interrupted.","තහවුරු කිරීම නැවතුණි."));
        return result;
    }

    // A one-off verification only. Never consult an enrollment or persist the result.
    internal static bool Test(Window owner)=>
        Verify(owner,T("Test Windows Hello for EquityFlow. Your settings will stay the same.",
            "EquityFlow සඳහා Windows Hello පරීක්ෂා කරන්න. සැකසුම් වෙනස් නොවේ."),verify=>verify());

    internal static bool Enable(Window owner,HelloUnlock credential,string value,string message)=>
        Verify(owner,message,verify=>credential.EnrollAsync(value,verify));

    internal static string? Unlock(Window owner,HelloUnlock credential,string message)=>
        Verify(owner,message,credential.UnlockAsync);
}

public partial class Shell
{
    FrameworkElement DriveHelloOptions(GoogleDrive drive)
    {
        var credential=HelloUnlock.ForDrive(drive);
        bool enabled=credential.Enrolled;
        if(!enabled && !WindowsHello.Supported)
            return Txt(L("Windows Hello quick unlock requires Windows 11.","Windows Hello මඟින් විවෘත කිරීමට Windows 11 අවශ්‍යයි."),12,"Soft");
        var button=Btn(enabled?L("Turn off Windows Hello for Drive","Drive සඳහා Windows Hello අක්‍රිය කරන්න"):
            L("Enable Windows Hello for Drive","Drive සඳහා Windows Hello සක්‍රිය කරන්න"),()=>{
                if(enabled){
                    if(!Yes(L("Remove the protected copy on this PC? You will need your Drive passphrase next time.",
                        "මෙම පරිගණකයේ ආරක්ෂිත පිටපත ඉවත් කරන්නද? මීළඟ වතාවේ Drive මුරවැකිය අවශ්‍යයි.")))return;
                    credential.Remove();
                }
                else{
                    var form=new Form(this,"Windows Hello  •  Google Drive",545,465);
                    form.Add(Txt(drive.Email,15,"Accent",true).Gap(bottom:12));
                    form.Note(L("To unlock this book with Windows Hello, EquityFlow will store a copy of your Drive passphrase protected by your Windows account (DPAPI) on this PC.",
                        "Windows Hello මඟින් මෙම කළඹ විවෘත කිරීමට Drive මුරවැකියේ පිටපතක් මෙම පරිගණකයේ ඔබේ Windows ගිණුම යටතේ ආරක්ෂිතව (DPAPI) තබයි."));
                    form.Note(L("Use only on a private Windows profile. Keep the original passphrase for recovery. Google sign-in is still required.",
                        "ඔබේම පුද්ගලික Windows ගිණුමක පමණක් භාවිත කරන්න. මුල් මුරවැකිය වෙනම සුරකින්න. Google පිවිසුම තවමත් අවශ්‍යයි."));
                    var secret=form.Secret(L("Current Drive passphrase","දැනට ඇති Drive මුරවැකිය"));
                    try{
                        if(!form.Run(()=>{
                            string value=secret.Password;
                            secret.Clear();
                            if(!Vault.MatchesPassphrase(value))throw new ArgumentException(L("Incorrect Drive passphrase.","Drive මුරවැකිය වැරදියි."));
                            return HelloDialogs.Enable(form,credential,value,L("Enable quick unlock for this EquityFlow Drive book.",
                                "මෙම EquityFlow Drive කළඹ සඳහා ඉක්මන් පිවිසුම සක්‍රිය කරන්න."));
                        },L("Verify & enable","තහවුරු කර සක්‍රිය කරන්න")))return;
                    }finally{secret.Clear();}
                }
                Render();
            });
        return Col(Txt(enabled?L("Windows Hello is on for this Drive book on this PC.","මෙම පරිගණකයේ මෙම Drive කළඹට Windows Hello සක්‍රියයි."):
            L("Quick unlock on this PC is optional.","මෙම පරිගණකයේ ඉක්මන් පිවිසුම කැමති නම් සක්‍රිය කළ හැකියි."),12,"Soft").Gap(bottom:6),Bar(button));
    }
}
