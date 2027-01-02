using System.Windows;
using System.Windows.Interop;
using Windows.Security.Credentials.UI;
using WinRT.Interop;

namespace EquityFlow;

internal static class WindowsHello
{
    public static bool Supported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    // Always use the handle of the open app dialog. A closed dialog cannot grant
    // access to a later attempt, even if its Windows prompt reports success.
    public static async Task<bool> VerifyAsync(Window owner, string message)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            throw Unavailable("Windows Hello in EquityFlow requires Windows 11.",
                "EquityFlow හි Windows Hello භාවිතයට Windows 11 අවශ්‍යයි.");
        owner.Dispatcher.VerifyAccess();
        var window = new WindowInteropHelper(owner);
        var handle = window.Handle;
        bool StillOpen() => handle != IntPtr.Zero && owner.IsVisible && window.Handle == handle;
        if (!StillOpen()) return false;

        UserConsentVerifierAvailability availability;
        UserConsentVerificationResult result;
        try
        {
            availability = await UserConsentVerifier.CheckAvailabilityAsync();
            if (!StillOpen()) return false;
            if (availability == UserConsentVerifierAvailability.Available)
            {
                result = await UserConsentVerifierInterop.RequestVerificationForWindowAsync(handle, message);
                if (!StillOpen() || result == UserConsentVerificationResult.Canceled) return false;
                if (result == UserConsentVerificationResult.Verified) return true;
            }
            else
            {
                result = availability switch
                {
                    UserConsentVerifierAvailability.DeviceBusy => UserConsentVerificationResult.DeviceBusy,
                    UserConsentVerifierAvailability.DisabledByPolicy => UserConsentVerificationResult.DisabledByPolicy,
                    UserConsentVerifierAvailability.NotConfiguredForUser => UserConsentVerificationResult.NotConfiguredForUser,
                    _ => UserConsentVerificationResult.DeviceNotPresent
                };
            }
        }
        catch (OperationCanceledException) { return false; }
        catch (Exception)
        {
            throw Unavailable("Windows Hello could not verify you. Use your PIN or passphrase.",
                "Windows Hello තහවුරු කිරීම අසාර්ථකයි. PIN අංකය හෝ මුරවැකිය භාවිත කරන්න.");
        }

        throw result switch
        {
            UserConsentVerificationResult.DeviceBusy => Unavailable(
                "Windows Hello is busy. Try again shortly.", "Windows Hello කාර්යබහුලයි. මඳ වේලාවකින් යළි උත්සාහ කරන්න."),
            UserConsentVerificationResult.NotConfiguredForUser => Unavailable(
                "Set up Windows Hello in Windows Settings → Accounts → Sign-in options.",
                "Windows Settings → Accounts → Sign-in options මගින් Windows Hello සකසන්න."),
            UserConsentVerificationResult.DisabledByPolicy => Unavailable(
                "Windows Hello is disabled by device policy.", "උපාංග ප්‍රතිපත්තිය මගින් Windows Hello අක්‍රිය කර ඇත."),
            UserConsentVerificationResult.RetriesExhausted => Unavailable(
                "Windows Hello attempts exhausted. Use your PIN or passphrase.",
                "Windows Hello උත්සාහ සීමාව අවසන්. PIN අංකය හෝ මුරවැකිය භාවිත කරන්න."),
            _ => Unavailable("Windows Hello is unavailable. Use your PIN or passphrase.",
                "Windows Hello ලබාගත නොහැක. PIN අංකය හෝ මුරවැකිය භාවිත කරන්න.")
        };
    }

    static InvalidOperationException Unavailable(string en, string si) => new(UI.Sinhala ? si : en);
}
