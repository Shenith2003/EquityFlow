# Data, privacy and recovery

This page covers **Local mode**. For Drive sign-in, in-memory storage, device switching, migration and encrypted cloud archives see [Google setup and recovery](GoogleSetup.md). Keep portable backups outside the install folder.

## Where local records live

The default folder is `%LOCALAPPDATA%\EquityFlow`. **Backup & restore** shows the database currently in use. The app creates `equityflow.db` and a companion `.key` file. The database is encrypted by default with [SQLite3 Multiple Ciphers](https://utelle.github.io/SQLite3MultipleCiphers/). Windows [DPAPI](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata) protects a random 32-byte database secret for the current Windows user. The default cipher in the bundled provider is ChaCha20-Poly1305. A PIN is optional. Treat the entire folder, recovery files and any exported reports as private.

- Keep the database and companion files together. Copying the database alone to another machine will not work. Make a portable backup before reinstalling Windows, changing profiles or relocating data.
- To change location, choose **Change location** and select a private folder on a fixed local drive without existing EquityFlow data. The app copies the encrypted database and protected credentials, verifies the copy, then updates the protected pointer `location.dat` in the default profile. The original stays in place as an older snapshot. Check the new path before recording more transactions.
- Keep the active database outside sync clients and shared folders. Never let two programs modify the same database. EquityFlow takes an exclusive lease and disables connection pooling to support safe replacement.
- **Check integrity** runs SQLite integrity and foreign-key checks and replays the financial engine for real and simulated portfolios. **Audit history** shows original and revised entity data, the change date and the common batch ID. It includes method changes. Search by reference, amount or ID, then double-click for details.

## PIN and idle lock

On Windows 11 you can opt into [Windows Hello](GoogleSetup.md#windows-hello-and-google-passkeys). App unlock stores an enrollment marker tied to the current PIN verifier. Drive quick unlock separately stores a DPAPI-protected copy of the passphrase for one account and desktop client. These settings stay in your Windows profile and are excluded from exports and backups.

Open **App lock** to set a PIN or password of at least four characters. A longer password is preferable. Choose the inactivity interval. Use **Ctrl+L** to lock immediately. The PIN prompt also appears at startup. Editing or disabling a PIN requires the current PIN. A PIN verifier uses PBKDF2-SHA256, a random 16-byte salt, 600,000 iterations and Windows user protection.

The lock conceals the WPF window and its open forms while waiting for unlock. A native Windows picker, printer window or another program may still be visible. Use **Win+L** when leaving the machine. Anyone with access to the same Windows account can use its DPAPI credentials. The PIN is a screen lock, and data protection depends on the Windows profile. Protect that account and the disk.

## Back up and restore

1. Choose **Create backup**, choose a new file name ending in `.efbackup`, then enter the same password twice. Use a strong unique passphrase of at least eight characters. Keep it separately. There is no password reset.
2. EquityFlow uses the [SQLite online backup API](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/backup) to take an encrypted snapshot under that passphrase. It reopens and checks the snapshot before publishing the file. Existing files are preserved. Keep at least one verified copy on a different device.
3. **Set schedule** offers manual, daily, weekly and 30-day intervals. A new automatic schedule starts with a backup. Scheduled runs require the app to be open and available. Missed runs resume at the next available check. A failed run retries after one hour. The Windows profile protects the schedule and password. Old files accumulate. Check free space and retain verified recovery points before removing older files in Explorer.
4. Choose **Preview & restore** or double-click a backup in the history. Enter its password, review counts and confirm only if you intend to replace the whole database. Select only backups you trust. A changed file must be previewed again.
5. Restore checks the schema, dependencies, data integrity and replay against an encrypted staging copy. Replacement preserves the former database beside the active file under a name like `equityflow.db.before-restore-20270102-164200-0000000`. This recovery copy uses the local database key. Backups and recovery copies include **every** real and simulated portfolio. The displayed history belongs to the restored snapshot.

Database backups include portfolio settings, audit history and any attachment paths. **Copy linked documents separately**. PIN, API keys, provider configuration, OCR paths and scheduled backup credentials stay with the Windows profile. Check restored settings, links and network preferences before continuing. CSV, Excel and PDF exports are ordinary unencrypted files.

## Recovery if the app cannot open

First close EquityFlow and preserve all original files. Record the custom path if you moved the database. If a drive is disconnected, reconnect it before attempting recovery. Do not rename a live database or discard `.key`, journal or sidecar files.

To recover from a portable backup after database or profile damage, start with a new empty profile. On the original machine the following PowerShell commands preserve the entire default folder under a fresh name. A custom database directory stays untouched. Verify the default folder and have a known backup and its password before proceeding.

```powershell
$profileFolder = Join-Path $env:LOCALAPPDATA 'EquityFlow'
Get-ChildItem -LiteralPath $profileFolder -Force
$preserved = "EquityFlow-preserved-$(Get-Date -Format yyyyMMdd-HHmmss)"
Rename-Item -LiteralPath $profileFolder -NewName $preserved
```

Launch the app, choose **Preview & restore**, open the verified `.efbackup`, review the counts and confirm. Reconfigure local credentials and check integrity. Keep the preserved folder until all balances and attachments have been verified.

For a clean **before-restore** file on the same Windows profile, use this alternative only while the app is closed. Set `$folder` to the actual database directory. Replace the example recovery filename with the exact name shown in history. If a journal or WAL exists, stop and preserve it with the database for specialist recovery.

```powershell
$folder = Join-Path $env:LOCALAPPDATA 'EquityFlow'
$db = Join-Path $folder 'equityflow.db'
$recovery = Join-Path $folder 'equityflow.db.before-restore-20270102-164200-0000000'
if ((Test-Path -LiteralPath "$db-journal") -or (Test-Path -LiteralPath "$db-wal")) { throw 'Pending journal found' }
if (-not (Test-Path -LiteralPath "$db.key")) { throw 'Missing key file' }
Get-Item -LiteralPath $db, $recovery
$staged = Join-Path $folder "verified-copy-$([guid]::NewGuid()).tmp"
Copy-Item -LiteralPath $recovery -Destination $staged -ErrorAction Stop
[System.IO.File]::Replace($staged, $db, "$db.preserved-$([guid]::NewGuid())")
```

Open the app and run **Check integrity**. Preserve the previous database and key. An unusable key or inaccessible Windows profile requires a portable backup and its password.

## Persistence contract

The scripts under [Migrations](../src/Storage/Migrations/) are embedded and run in order inside one transaction. SQLite `application_id` identifies the file and `user_version` tracks the last applied migration. Newer formats are rejected. Restore compares the backup schema with the matching original migrations before copying data. Local live data never depends on MoneyFlow.

| Table | Purpose |
| --- | --- |
| Portfolios, Accounts | Separate portfolio scopes and broker accounts. A real portfolio cannot switch to simulated or vice versa. |
| Symbols, Securities, Prices | Code registry, optional issuer details and unique, sourced price observations by code and timestamp. |
| Schedules | One effective fee schedule per account per calendar date. |
| Entries | One authoritative event journal. Parent and destination links preserve fills and transfers. Import identities are unique within portfolio and account. |
| Items, Settings | Linked research, planning, organization and display preferences. |
| AuditLog, BackupHistory | Change records with before and after JSON, batch IDs and recovery history. |

Monetary values use invariant decimal strings in strict TEXT columns. SQL does not calculate monetary totals. Dates preserve the .NET round-trip format. Audit timestamps are UTC. SQLite assigns a permanent increasing sequence on insert. Corrections preserve that order and the original import key. One transaction wraps the entire edit or import, audit rows and financial validation. Invalid references, duplicate keys or an invalid later sale roll back all changes. The financial engine rebuilds projections from the journal.
