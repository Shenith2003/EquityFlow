# EquityFlow and Google Drive

Cloud mode is offered first on a new computer. An existing local installation continues opening its local book until you choose a different mode. The public installer contains no Google OAuth client or developer storage account. Local mode works without Google or an internet connection.

## Set up Google sign-in

Use a dedicated Google Cloud project for EquityFlow. Keep the project and client available for other PCs. MoneyFlow must have its own project. Never use another application's downloaded credentials.

1. In [Google Cloud Console](https://console.cloud.google.com/projectcreate), create or select a dedicated **EquityFlow** project. Leave paid billing disabled. If your organization restricts OAuth, ask its administrator to approve the application.
2. With that project selected, enable the [Google Drive API](https://console.cloud.google.com/apis/library/drive.googleapis.com).
3. Open [Google Auth Platform](https://console.cloud.google.com/auth/overview). On first use choose **Get started**. Set the app name to EquityFlow and provide your own support and developer contact addresses. For personal Gmail accounts use **External**, keep the app in testing and add each authorized Google address under **Audience → Test users**. Use Internal only for permitted users within your Workspace organization. A broader audience can require Google review.
4. Under **Data Access**, select only `openid`, email (`https://www.googleapis.com/auth/userinfo.email`) and `https://www.googleapis.com/auth/drive.appdata`. The app requests no general Drive access. Do not add contacts, profile, or full Drive permissions.
5. Under [Clients](https://console.cloud.google.com/auth/clients), create a **Desktop app** client called EquityFlow Windows. Download its JSON once and store it securely outside the source directory. Do not paste it in chat or commit it. Web clients and service account keys are unsuitable.
6. In EquityFlow choose **Configure Google** in the welcome screen or **Settings → Cloud & account**. Select this JSON. EquityFlow stores the configuration and refresh grant under Windows user protection. Select **Sign in with Google**. Check the project name, requested permissions and Google account in your system browser. Allow the redirect to the temporary local loopback listener. Return to the desktop window.
7. Choose a strong, unique passphrase of 12 to 1,024 characters. Enter it twice and keep an independent recovery copy in a password manager. You need this passphrase every time you unlock the Drive book. Google account recovery alone cannot decrypt it. EquityFlow has no recovery service.
8. Check the displayed email before creating an empty Drive book. If migrating an existing book, use the migration steps below before creating anything. For an independent trial, use a separate authorized test account and synthetic records.

**If Google asks you to sign in again**, check the project's **Audience** page. With this app's Drive scope, Google [expires the test user's authorization after seven days](https://support.google.com/cloud/answer/15549945) in External Testing. Sign in again with the same account and project. Keep the original passphrase. Expiration does not delete your Drive book.

Reference material includes [Google native desktop authorization](https://developers.google.com/identity/protocols/oauth2/native-app) and [Drive private application data](https://developers.google.com/workspace/drive/api/guides/appdata). The browser handles only OAuth. Financial records and the passphrase never go through the browser. Authorization uses PKCE S256, a single-use state and a local port. Each grant is bound to Google's verified subject and email. The desktop client and refresh token use DPAPI for the current Windows profile. Removing a Windows profile can remove those protected credentials.

## Move an existing local book

1. Open the original book in Local mode and unlock the PIN if configured. Create a portable backup first. Stop changing the book during the review. Choose **Settings → Cloud & account → Migrate this book**.
2. Sign in to the intended account, choose the encryption passphrase and verify the displayed email. Check portfolio, account, ledger and price counts, aggregate cash, cost, realized result and checksum. The migration includes real and simulated records, settings, import metadata, audit history and references to external documents. It excludes files behind those references, the PIN, scheduled backup credentials, OAuth tokens and API keys.
3. Check the upload consent box and choose **Encrypt, upload & verify**. This works only with an empty EquityFlow Drive namespace. The app performs a complete test restore and ledger replay, encrypts in memory, uploads an immutable snapshot, downloads it, decrypts and compares the restored bytes, balances and counts. A mismatch blocks confirmation. If the connection is interrupted after upload, reopen the same Drive account to check whether the snapshot arrived.
4. Reopen EquityFlow in Drive mode. Verify the balances before continuing. The original local book and keys remain where they were. Local and cloud books are independent. Editing the old local book will not update Drive. Keep original documents available separately.

## Daily use and recovery

- Every change is sent automatically and confirmed by readback. **Sync now** checks for a newer version or retries a pending save. An active, unlocked window checks for other devices every five minutes when no editor is open. The Drive service must be reachable. Existing offline accounts can continue using the separate Local mode.
- **Pending** means the app cannot confirm the write. Keep it open. Reconnect or free space and retry. No further edits can replace an unconfirmed write. Closing with pending changes can lose an unsent edit. A quota error never enables billing.
- If another computer wrote to Drive, review the displayed versions, balances and checksums. Choosing a complete version may discard an unsent local change. There is no automatic financial merge. Preserve competing versions through export before replacing them. The revision history is bounded.
- **Backup & restore → Review versions** shows the current book and up to 12 prior revisions. The app can retain more temporarily if cleanup fails or versions conflict. Export a selected version to a new encrypted `.efcloud` file. Restore requires the original Google account, the same project and the passphrase. Review before confirming. A restore writes a new revision. The maximum encrypted snapshot is 128 MiB. Each revision contains a complete book, so allow Drive space for multiple copies.
- On a new PC install EquityFlow and configure the same dedicated desktop client. Sign in to the same account and enter the original passphrase. A new empty book prompt where you expect a previous book is a reason to cancel and check the account and OAuth project. If only an encrypted archive remains, create an empty book in that account with the original passphrase, then use **Restore encrypted file**.
- **Switch account** closes the session and lets you sign in to another account. **Sign out** removes the local refresh grant and attempts to revoke Google access. If remote revocation cannot be confirmed, remove the connection in [Google Account](https://myaccount.google.com/connections). This does not delete the Drive book.
- **Clear all portfolio data** in Drive mode starts an empty book after checking the last remote version, PIN if enabled, typed confirmation and final approval. Earlier versions remain until retention expires. It is not secure erasure. Local reset and cloud reset affect separate books.
- The app creates no durable financial database, journal or pending queue in Cloud mode. The active database and its SQLite temporary storage use memory. Windows paging, system crash dumps and external software are outside the application's control. Keep Windows and disk protection enabled. Explicit report exports, printing, locally supplied documents and backups can leave separate copies. Scanned PDFs requiring temporary OCR pages must be handled in Local mode or converted to text separately. Device-specific OAuth tokens, provider credentials, app PIN and mode preference remain on the PC.

## Verification limits

The automated tests use disposable data, loopback callbacks and simulated Google HTTP responses. There is no bundled live authorization.

A separate live check of the 1.2.0 storage library used a dedicated desktop client and an authorized test account on one Windows PC. It verified browser sign-in, reuse of the protected session, Drive storage access and a round trip through an empty `appDataFolder`. A second cloud session decrypted the synthetic payload and matched it byte for byte. The check removed only its own test file and confirmed it was gone.

Cross-device recovery still needs a separate live check. Use a disposable test book, add a synthetic deposit and reopen it on another PC. Compare the amount, try an offline save and retry, inspect the backup history and then sign out. Never use a real portfolio to test failure paths.
