# Installing EquityFlow

## Windows x64

1. Download `EquityFlow-Setup-x64.msi` and `SHA256SUMS.txt` from the [official release](https://github.com/Shenith2003/EquityFlow/releases/latest). The build is unsigned. Check the source and compare the MSI hash with the release checksum before installing.
2. Run the MSI for your Windows account. Select **Continue**. The default is `%LOCALAPPDATA%\Programs\EquityFlow`. Choose **Browse** or edit the location to select a dedicated writable folder on a local drive. Keep program files separate from the database and backups. Review the path and select **Install**. Launch **EquityFlow** from Start. The standalone EXE in `artifacts/win-x64` uses the same profile and needs no separate .NET runtime installation.
3. Use **Settings** to choose theme, language, format and default accounts. Choose **Backup & restore** to confirm the database location and set a password-protected automatic backup. Backups run during open sessions.
4. Review the [migration guide](Migration.md) before posting imported records. Verify the dividend destination and the broker cash balance. The original workbook remains outside the app.

PowerShell commands for the locally built packages follow.

```powershell
rtk proxy msiexec.exe /i artifacts\EquityFlow-Setup-x64.msi
rtk proxy artifacts\win-x64\EquityFlow.exe
```

Choose one launch method. The program allows one normal instance per Windows session. Close it before upgrading. The installer has no ownership of portfolio databases or backup files. Use Windows Installed apps to remove the program. Do not remove the data folder or its key when updating.

To upgrade from 1.0 through 1.6, make a portable backup first, wait for any Drive save to finish, close EquityFlow and run the 1.7.0 MSI as the same Windows user. Check About and confirm the selected account and ledger totals after reopening. You can also use [application updates](Updates.md). [Windows Hello](GoogleSetup.md#windows-hello-and-google-passkeys) is optional on Windows 11. See [installer tests](InstallerTesting.md) for lifecycle checks and signing.

Version 1.7 adds a previous-close field. Local databases upgrade when opened. Existing Drive books are verified and upgraded in memory, and the next save writes the new format. Update every PC before saving a shared book. Earlier clients cannot read the new format.

Choose [Sign in with Google](GoogleSetup.md) on the welcome screen or select local storage for offline use. Official Windows releases from 1.3.0 include the public desktop app identity. You select your own Google account. Existing local users can migrate from Settings after reviewing the destination and data.

## Recover or move data

On the old machine, open Backup & restore and make a portable encrypted backup in a location outside the program directory. Preserve referenced attachments separately. Install or start the program on the destination account. Use **Restore**, select the encrypted backup, enter its password, inspect the preview, and confirm replacement only after reviewing the current data. Check integrity and reconcile accounts. Set a new PIN, provider keys and automatic backup plan as needed. If the app cannot open its current database, consult the [manual recovery procedure](Storage.md) before renaming or copying any data.
