using System.Windows.Threading;

namespace EquityFlow;

public partial class Shell
{
    readonly DispatcherTimer idleTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    long lastUse;
    bool idleQueued;
    public bool SessionLocked { get; private set; }

    public bool Unlock()
    {
        if (vm.Store.HasPin && !AskForPin(null)) return false;
        lastUse = Environment.TickCount64;
        InputManager.Current.PreProcessInput += TrackInput;
        idleTimer.Tick += CheckIdle;
        idleTimer.Start();
        Closed += (_, _) =>
        {
            idleTimer.Stop();
            InputManager.Current.PreProcessInput -= TrackInput;
        };
        return true;
    }

    bool IsIdle()
    {
        int minutes = int.TryParse(vm.Get("LockMinutes"), out var n) && n is >= 1 and <= 120 ? n : 15;
        return Environment.TickCount64 - lastUse >= minutes * 60_000L && vm.Store.HasPin;
    }

    void TrackInput(object sender, PreProcessInputEventArgs e)
    {
        // Global to this WPF dispatcher, including active editor dialogs.
        var input = e.StagingItem.Input;
        if (SessionLocked || !IsVisible || input is not (KeyEventArgs or MouseEventArgs or TouchEventArgs)) return;
        if (!IsIdle()) { lastUse = Environment.TickCount64; return; }
        e.Cancel();
        if (idleQueued) return;
        idleQueued = true;
        Dispatcher.InvokeAsync(() => { idleQueued = false; CheckIdle(null, EventArgs.Empty); }, DispatcherPriority.Send);
    }

    void CheckIdle(object? sender, EventArgs e)
    {
        if (!SessionLocked && IsVisible && IsIdle()) LockNow();
    }

    bool AskForPin(Window? owner)
    {
        var hello = HelloUnlock.ForApp(vm.Store);
        bool quick = WindowsHello.Supported && hello.Enrolled;
        var form = new Form(owner, L("EquityFlow is locked", "EquityFlow අගුළු දමා ඇත"), 450, quick ? 386 : 326);
        form.ShowInTaskbar = owner == null;
        form.Icon = Icon;
        form.ResizeMode = ResizeMode.NoResize;
        if (quick) form.Add(Btn(L("Unlock with Windows Hello", "Windows Hello මඟින් විවෘත කරන්න"), () =>
        {
            if (HelloDialogs.Unlock(form, hello, L("Unlock EquityFlow.", "EquityFlow විවෘත කරන්න.")) == "enabled")
                form.DialogResult = true;
        }).Gap(bottom: 12));
        form.Note(L("Unlock with your local PIN or password.", "ඔබගේ රහස් අංකය හෝ මුරපදය ඇතුළත් කරන්න."));
        var pin = form.Secret(L("PIN or password", "රහස් අංකය හෝ මුරපදය"));
        var message = Txt("", 13, "Bad");
        form.Add(message);
        long retry = 0;
        int mistakes = 0;
        var submit = Btn(L("Unlock", "විවෘත කරන්න"), () =>
        {
            if (Environment.TickCount64 < retry)
            {
                message.Text = L("Wait a moment before trying again.", "මොහොතකින් යළි උත්සාහ කරන්න.");
                return;
            }
            if (vm.Store.CheckPin(pin.Password))
            {
                form.DialogResult = true;
                return;
            }
            retry = Environment.TickCount64 + Math.Min(30_000, 1000 << Math.Min(5, mistakes++));
            pin.Clear();
            message.Text = L("Incorrect PIN or password.", "රහස් අංකය හෝ මුරපදය වැරදියි.");
            pin.Focus();
        }, true);
        submit.IsDefault = true;
        form.Footer.Children.Add(submit);
        form.Footer.Children.Add(Btn(L("Exit app", "ඉවත් වන්න"), form.Close));
        form.Closing += (_, e) =>
        {
            if (form.DialogResult != true && SessionLocked && !CanLeaveDrive(form)) e.Cancel = true;
        };
        form.Loaded += (_, _) => pin.Focus();
        try { return form.ShowDialog() == true; }
        finally { pin.Clear(); }
    }

    void LockNow()
    {
        if (SessionLocked) return;
        if (!vm.Store.HasPin)
        {
            PrivacySettings();
            if (!vm.Store.HasPin) return;
        }
        SessionLocked = true;
        var windows = Application.Current.Windows.Cast<Window>().Where(x => x.IsVisible).ToArray();
        var roots = windows.Select(w => w.Content).OfType<UIElement>().Where(c => c.Visibility == Visibility.Visible).ToArray();
        // Hiding a modal Window would close its message loop and lose edits. Conceal the content instead.
        foreach (var root in roots) root.SetCurrentValue(VisibilityProperty, Visibility.Hidden);
        Prompt();
        void Prompt()
        {
            try
            {
                // Background work can close its progress window at any time.
                // Only the stable shell may own the lock prompt.
                if (AskForPin(this))
                {
                    SessionLocked = false;
                    lastUse = Environment.TickCount64;
                    foreach (var root in roots) root.SetCurrentValue(VisibilityProperty, Visibility.Visible);
                    if (vm.Store.IsCloud) UpdateBackupStatus();
                    return;
                }
            }
            catch
            {
                // Fail closed. The normal backup check must still run before shutdown.
            }
            if (!CanLeaveDrive(this))
            {
                Dispatcher.InvokeAsync(Prompt, DispatcherPriority.Background);
                return;
            }
            Application.Current.Shutdown();
        }
    }

    void PrivacySettings()
    {
        bool enabled = vm.Store.HasPin;
        var hello = HelloUnlock.ForApp(vm.Store);
        bool enrolled = enabled && hello.Enrolled;
        var form = new Form(this, L("Application lock", "යෙදුමේ අගුල"), 565, enabled ? 741 : 640);
        var lockState = enabled ? L("App lock is on", "යෙදුමේ අගුල සක්‍රියයි") : L("App lock is off", "යෙදුමේ අගුල අක්‍රියයි");
        var helloState = enrolled ? L("Windows Hello for the app is on", "යෙදුම සඳහා Windows Hello සක්‍රියයි")
            : L("Windows Hello for the app is off", "යෙදුම සඳහා Windows Hello අක්‍රියයි");
        var result = Txt(L("You can test Windows Hello without changing any settings.",
            "සැකසුම් වෙනස් නොකර Windows Hello පරීක්ෂා කළ හැකියි."), 12, "Soft").Gap(top: 8);
        var test = Btn(L("Test Windows Hello", "Windows Hello පරීක්ෂා කරන්න"), () =>
        {
            try
            {
                bool verified = HelloDialogs.Test(form);
                result.Foreground = B(verified ? "Good" : "Warning");
                result.Text = verified
                    ? L("Windows Hello verified you. Settings unchanged.", "Windows Hello තහවුරු කිරීම සාර්ථකයි. සැකසුම් වෙනස් වුණේ නැහැ.")
                    : L("Windows Hello test cancelled. Settings unchanged.", "Windows Hello පරීක්ෂාව අවලංගු වුණා. සැකසුම් වෙනස් වුණේ නැහැ.");
            }
            catch (InvalidOperationException ex)
            {
                result.Foreground = B("Bad");
                result.Text = L("Windows Hello test unavailable. ", "Windows Hello පරීක්ෂා කළ නොහැක. ") + ex.Message;
            }
        });
        form.Add(Card(Col(Pair(Col(Txt(lockState, 14, "Ink", true), Txt(helloState, 13, "Soft").Gap(top: 3)),
            test.Gap(left: 8)), result), 14, "Tint").Gap(bottom: 12));
        form.Note(L("Set an app PIN to lock at startup, after inactivity or with Ctrl+L. Drive quick unlock is a separate setting under Cloud & account.",
            "ආරම්භයේදී, නිෂ්ක්‍රීය වූ විට හෝ Ctrl+L මඟින් අගුළු දැමීමට යෙදුමේ PIN සකසන්න. Drive ඉක්මන් පිවිසුම වලාකුළු ගබඩාව හා ගිණුම යටතේ වෙනම සකසන්න."));
        var current = enabled ? form.Secret(L("Current PIN or password", "දැනට ඇති රහස් අංකය හෝ මුරපදය")) : null;
        var next = form.Secret(L("New PIN or password · at least 4 characters", "නව රහස් අංකය හෝ මුරපදය · අවම අක්ෂර 4"));
        var confirm = form.Secret(L("Repeat new PIN or password", "නැවත ඇතුළත් කරන්න"));
        if (enabled)
            form.Note(L("Leave both new fields empty to keep your existing PIN.", "පවතින රහස් අංකය තබා ගැනීමට නව කොටු දෙක හිස්ව තබන්න."));
        var delay = form.Choice(L("Lock after inactivity (minutes)", "ස්වයංක්‍රීය අගුල (මිනිත්තු)"),
            ["1", "2", "5", "10", "15", "30", "60", "120"], vm.Get("LockMinutes", "15"));
        var useHello = new CheckBox {
            Content = L("Unlock this app with Windows Hello", "Windows Hello මඟින් යෙදුම විවෘත කරන්න"),
            Foreground = B("Ink"), IsChecked = enrolled, IsEnabled = WindowsHello.Supported || enrolled
        };
        form.Add(useHello.Gap(bottom: 6));
        form.Note(L("On Windows 11, use your face, fingerprint or Windows PIN. Keep your app PIN as a fallback.",
            "Windows 11 හි මුහුණ, ඇඟිලි සලකුණ හෝ Windows PIN භාවිත කළ හැකියි. යෙදුමේ PIN අංකයත් තබාගන්න."));
        if (enabled) form.Footer.Children.Add(Btn(L("Disable lock", "අගුල ඉවත් කරන්න"), () =>
        {
            if (!Yes(L("Remove the PIN and stop automatic locking?", "රහස් අංකය සහ ස්වයංක්‍රීය අගුල ඉවත් කරන්නේද?"))) return;
            vm.Store.SetPin(current!.Password, "");
            hello.Remove();
            form.DialogResult = true;
        }));
        try
        {
            if (form.Run(() =>
            {
                if (next.Password != confirm.Password) throw new ArgumentException(L("The two new values differ.", "නව අගයන් දෙක සමාන නැත."));
                if (!enabled && next.Password.Length == 0) throw new ArgumentException(L("Enter a PIN or password.", "රහස් අංකයක් හෝ මුරපදයක් ඇතුළත් කරන්න."));
                if (enabled && next.Password.Length == 0)
                {
                    if (!vm.Store.CheckPin(current!.Password)) throw new UnauthorizedAccessException(L("Incorrect current PIN.", "දැනට ඇති රහස් අංකය වැරදියි."));
                }
                else vm.Store.SetPin(current?.Password ?? "", next.Password);
                if (useHello.IsChecked == true && !hello.Enrolled)
                {
                    try
                    {
                        if (!HelloDialogs.Enable(form, hello, "enabled", L("Enable Windows Hello for the EquityFlow app lock.",
                            "EquityFlow යෙදුමේ අගුලට Windows Hello සක්‍රිය කරන්න.")))
                            Info(L("Windows Hello was cancelled. Your app PIN is active.",
                                "Windows Hello අවලංගු වුණා. යෙදුමේ PIN සක්‍රියයි."));
                    }
                    catch (Exception ex)
                    {
                        Error(ex.Message + "\n" + L("Your app PIN is active.", "යෙදුමේ PIN සක්‍රියයි."));
                    }
                }
                else if (useHello.IsChecked != true) hello.Remove();
                if (vm.Get("LockMinutes", "15") != (string)delay.SelectedItem)
                    vm.Set("LockMinutes", (string)delay.SelectedItem);
                return true;
            }, L("Save", "සුරකින්න"))) Render();
        }
        finally { current?.Clear(); next.Clear(); confirm.Clear(); }
    }
}
