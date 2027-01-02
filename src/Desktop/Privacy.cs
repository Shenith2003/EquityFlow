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
        var form = new Form(owner, L("EquityFlow is locked", "EquityFlow අගුළු දමා ඇත"), 420, 326);
        form.ShowInTaskbar = owner == null;
        form.Icon = Icon;
        form.ResizeMode = ResizeMode.NoResize;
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
        var active = windows.LastOrDefault(x => x.IsActive) ?? windows.LastOrDefault() ?? this;
        var roots = windows.Select(w => w.Content).OfType<UIElement>().Where(c => c.Visibility == Visibility.Visible).ToArray();
        // Hiding a modal Window would close its message loop and lose edits. Conceal the content instead.
        foreach (var root in roots) root.SetCurrentValue(VisibilityProperty, Visibility.Hidden);
        Prompt();
        void Prompt()
        {
            try
            {
                if (AskForPin(active))
                {
                    SessionLocked = false;
                    lastUse = Environment.TickCount64;
                    foreach (var root in roots) root.SetCurrentValue(VisibilityProperty, Visibility.Visible);
                    return;
                }
            }
            catch
            {
                // Stay masked while the automatic retry timer finishes a pending write.
                if (!CanLeaveDrive(active))
                {
                    Dispatcher.InvokeAsync(Prompt, DispatcherPriority.Background);
                    return;
                }
            }
            Application.Current.Shutdown();
        }
    }

    void PrivacySettings()
    {
        bool enabled = vm.Store.HasPin;
        var form = new Form(this, L("Application lock", "යෙදුමේ අගුල"), 490, enabled ? 618 : 555);
        form.Note(L("The lock protects your screen on startup and after inactivity. Keep your Windows account private.",
            "යෙදුම ආරම්භයේදී සහ භාවිතා නොකළ විට තිරය අගුළු දමයි."));
        var current = enabled ? form.Secret(L("Current PIN or password", "දැනට ඇති රහස් අංකය හෝ මුරපදය")) : null;
        var next = form.Secret(L("New PIN or password · at least 4 characters", "නව රහස් අංකය හෝ මුරපදය · අවම අක්ෂර 4"));
        var confirm = form.Secret(L("Repeat new PIN or password", "නැවත ඇතුළත් කරන්න"));
        if (enabled)
            form.Note(L("Leave both new fields empty to keep your existing PIN.", "පවතින රහස් අංකය තබා ගැනීමට නව කොටු දෙක හිස්ව තබන්න."));
        var delay = form.Choice(L("Lock after inactivity (minutes)", "ස්වයංක්‍රීය අගුල (මිනිත්තු)"),
            ["1", "2", "5", "10", "15", "30", "60", "120"], vm.Get("LockMinutes", "15"));
        if (enabled) form.Footer.Children.Add(Btn(L("Disable lock", "අගුල ඉවත් කරන්න"), () =>
        {
            if (!Yes(L("Remove the PIN and stop automatic locking?", "රහස් අංකය සහ ස්වයංක්‍රීය අගුල ඉවත් කරන්නේද?"))) return;
            vm.Store.SetPin(current!.Password, "");
            form.DialogResult = true;
        }));
        if (form.Run(() =>
        {
            if (next.Password != confirm.Password) throw new ArgumentException(L("The two new values differ.", "නව අගයන් දෙක සමාන නැත."));
            if (!enabled && next.Password.Length == 0) throw new ArgumentException(L("Enter a PIN or password.", "රහස් අංකයක් හෝ මුරපදයක් ඇතුළත් කරන්න."));
            if (enabled && next.Password.Length == 0)
            {
                if (!vm.Store.CheckPin(current!.Password)) throw new UnauthorizedAccessException(L("Incorrect current PIN.", "දැනට ඇති රහස් අංකය වැරදියි."));
            }
            else vm.Store.SetPin(current?.Password ?? "", next.Password);
            vm.Set("LockMinutes", (string)delay.SelectedItem);
            return true;
        }, L("Save", "සුරකින්න"))) Render();
    }
}
