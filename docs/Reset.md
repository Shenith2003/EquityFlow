# Start with an empty portfolio

The steps below apply to **Local mode**. In [Cloud mode](GoogleSetup.md) the app checks your current encrypted Drive revision, requires the PIN if set and asks for typed confirmation before saving a new empty book. Export the prior cloud version for long-term recovery.

Use **Settings → Clear all portfolio data** to start over in the current database. This affects **every real and simulated portfolio and every broker account**, even when the dashboard shows only one account or date range.

1. Finish any running backup or price refresh. Review the database path and record counts.
2. Choose a **new** `.efbackup` file in a location you can access later. Keep a separate copy on another drive if possible. Existing files cannot be overwritten.
3. Enter a backup password of at least eight characters twice. Save it separately. The application PIN cannot recover a forgotten backup password.
4. Enter the current application PIN or password if the lock is enabled. Type `CLEAR EQUITYFLOW` exactly and confirm the final prompt. Choose **No** or cancel to keep the current book.

EquityFlow creates an encrypted portable backup, checks its structure and contents, then prepares a fresh encrypted database. It checks the new database before replacing the active contents in a single SQLite transaction. If backup, verification or publication fails, the previous portfolio records stay in place. A completed backup may still be available. Keep it.

## What changes

- The dashboard opens with an empty **Personal** portfolio and **Primary account**. Both have new identifiers.
- The previous transactions, orders, securities, prices, fee schedules, journal, watchlists, alerts, goals, imports and audit history remain in the encrypted archive. The new audit history starts with a reset entry. The new backup history points to the archive.
- Portfolio selections, favorites, saved table filters and automatic price refresh are cleared.
- The database path, application lock, saved credentials, backup folder and schedule, display settings and cost method are retained on this computer.
- Existing backup files, recovery copies, other database locations, original statements, workbooks, exports and linked documents stay untouched. Linked files must be backed up separately. This operation does not securely erase old files or storage media.

## Recover the previous book

Open **Backup & restore**, preview the saved `.efbackup` with its backup password and verify the counts before confirming restore. Restoring replaces the current book, including any entries made after the reset. EquityFlow retains the current database as a local recovery copy. To keep a portable copy of new entries, make a separate encrypted backup first.

The portable archive can be restored to another EquityFlow installation. Application PINs, provider credentials and scheduled backup credentials are stored separately on the original Windows profile and are excluded from the archive.
