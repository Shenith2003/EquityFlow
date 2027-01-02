# EquityFlow and Google Drive

The official Windows installer from version 1.3.0 includes the EquityFlow public desktop client. You can use your own Google account without a Cloud Console project or a JSON file. Local mode works without Google or an internet connection.

## Sign in on a new PC

1. Install the [official Windows release](https://github.com/Shenith2003/EquityFlow/releases/latest). Choose **Sign in with Google** in the welcome window. If you already use Local mode, choose **Settings → Cloud & account → Connect Google Drive** to open a separate book. To transfer your local records, use [migration](#move-an-existing-local-book) instead.
2. Pick your Google account in your browser. Review the email and private app data permissions. Return to EquityFlow and check the account before proceeding. See the [Privacy Policy](https://shenith2003.github.io/EquityFlow/privacy.html) and [Terms of Service](https://shenith2003.github.io/EquityFlow/terms.html).
3. Create a separate encryption passphrase of at least 12 characters or enter your existing one. Keep a safe copy. The developer cannot recover a lost passphrase. Confirm a new book only when you expect an empty Drive.

Each Windows user signs in independently. The public app identity identifies the program to Google. It grants no access by itself. Your Google authorization and encryption passphrase remain separate. EquityFlow uses the system browser, a one-time local callback and PKCE. Each person stores their book in their own private Drive app folder.

## Existing custom clients and source builds

Upgrades preserve an imported desktop client, saved sign-in, local book and cloud history. A book created in another Google project needs that project's client on subsequent PCs. Under **Advanced Google settings**, use **Configure Google** for that client. Sign out first to change clients. **Use EquityFlow defaults** removes the local override on official builds. Changing projects does not transfer data. Cancel if an expected book is missing.

The following setup is only for a developer building from source without the official configuration or a user intentionally choosing a separate project.

Use a dedicated Google Cloud project for EquityFlow. Keep the project and client available for other PCs. MoneyFlow must have its own project. Never use another application's downloaded credentials.

1. In [Google Cloud Console](https://console.cloud.google.com/projectcreate), create or select a dedicated **EquityFlow** project. Leave paid billing disabled. If your organization restricts OAuth, ask its administrator to approve the application.
2. With that project selected, enable the [Google Drive API](https://console.cloud.google.com/apis/library/drive.googleapis.com).
3. Open [Google Auth Platform](https://console.cloud.google.com/auth/overview). On first use choose **Get started**. Set the app name to EquityFlow and provide your own support and developer contact addresses. For an app shared across personal Gmail accounts, use **External**. During testing, add each authorized Google address under **Audience → Test users**. Use Internal only for permitted users within your Workspace organization.
4. Under **Data Access**, select only `openid`, email (`https://www.googleapis.com/auth/userinfo.email`) and `https://www.googleapis.com/auth/drive.appdata`. The app requests no general Drive access. Do not add contacts, profile, or full Drive permissions.
5. Under [Clients](https://console.cloud.google.com/auth/clients), create a **Desktop app** client called EquityFlow Windows. Download its JSON once and store it securely outside the source directory. Do not paste it in chat or commit it. Web clients and service account keys are unsuitable.
6. In EquityFlow choose **Configure Google** in the welcome screen or **Settings → Cloud & account**. Select this JSON. EquityFlow stores the configuration and refresh grant under Windows user protection. Select **Sign in with Google**. Check the project name, requested permissions and Google account in your system browser. Allow the redirect to the temporary local loopback listener. Return to the desktop window.
7. Choose a strong, unique passphrase of 12 to 1,024 characters. Enter it twice and keep an independent recovery copy in a password manager. You need this passphrase every time you unlock the Drive book. Google account recovery alone cannot decrypt it. EquityFlow has no recovery service.
8. Check the displayed email before creating an empty Drive book. If migrating an existing book, use the migration steps below before creating anything. For an independent trial, use a separate authorized test account and synthetic records.

## Move an existing External project to Production

With EquityFlow's Drive scope, [Google limits test authorizations to seven days](https://support.google.com/cloud/answer/15549945). Production removes that specific limit for new authorizations. Other Google accounts can then authorize the client beyond the test list. Each person still signs in to their own Drive. Review the support address that users may see before publishing.

1. In the original Google Cloud project, complete **Branding** with an authorized domain you control, a public homepage, a privacy policy and terms of service. Verify site ownership when required. Review [Google's production requirements](https://developers.google.com/identity/protocols/oauth2/policies). Open [Google Auth Platform → Audience](https://console.cloud.google.com/auth/audience), choose **Publish app**, confirm and check that the status reads **In production**. Google may separately require verification for branding or additional scopes.
2. Keep the same project, desktop client and encryption passphrase. To replace an authorization issued during testing, finish any pending saves, then select **Use another account** on the EquityFlow sign-in screen and choose the **same Google account**. If a Drive book is open, use **Cloud & account → Switch account** to reach the account chooser. Grant the requested permissions in the browser.
3. If Google later asks you to sign in again, reconnect to the same account. [Access can still expire or be revoked](https://developers.google.com/identity/protocols/oauth2#expiration). Expiration does not delete your Drive book. Unlocking the book with its passphrase remains a separate step.

Reference material includes [Google native desktop authorization](https://developers.google.com/identity/protocols/oauth2/native-app) and [Drive private application data](https://developers.google.com/workspace/drive/api/guides/appdata). The browser handles only OAuth. Financial records and the passphrase never go through the browser. Each grant is bound to Google's verified subject and email. Imported clients and refresh tokens use DPAPI for the current Windows profile. Removing a Windows profile can remove those protected credentials.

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
- On a new PC install the official release. If you used a custom project, configure its original client first. Sign in to the same account and enter the original passphrase. A new empty book prompt where you expect a previous book is a reason to cancel and check the account and OAuth project. If only an encrypted archive remains, create an empty book in that account with the original passphrase, then use **Restore encrypted file**.
- **Switch account** closes the session and lets you sign in to another account. **Sign out** removes the local refresh grant and attempts to revoke Google access. If remote revocation cannot be confirmed, remove the connection in [Google Account](https://myaccount.google.com/connections). This does not delete the Drive book.
- **Clear all portfolio data** in Drive mode starts an empty book after checking the last remote version, PIN if enabled, typed confirmation and final approval. Earlier versions remain until retention expires. It is not secure erasure. Local reset and cloud reset affect separate books.
- The app creates no durable financial database, journal or pending queue in Cloud mode. The active database and its SQLite temporary storage use memory. Windows paging, system crash dumps and external software are outside the application's control. Keep Windows and disk protection enabled. Explicit report exports, printing, locally supplied documents and backups can leave separate copies. Scanned PDFs requiring temporary OCR pages must be handled in Local mode or converted to text separately. Device-specific OAuth tokens, provider credentials, app PIN and mode preference remain on the PC.

## Verification limits

The automated tests use disposable data, loopback callbacks and simulated Google HTTP responses. There is no bundled live authorization.

For 1.3.0, the release storage component was also checked with the new public desktop client and a temporary, empty sign-in profile on Windows. An authorized Google account completed the system browser sign-in without importing a JSON file. A second session refreshed the grant and queried Drive storage successfully. This test opened no portfolio, used no saved login from the installed app and discarded the temporary local session. Access on other accounts can still depend on their Google or Workspace policies.

A separate live check of the 1.2.0 storage library used a dedicated desktop client and an authorized test account on one Windows PC. It verified browser sign-in, reuse of the protected session, Drive storage access and a round trip through an empty `appDataFolder`. A second cloud session decrypted the synthetic payload and matched it byte for byte. The check removed only its own test file and confirmed it was gone.

Cross-device recovery still needs a separate live check. Use a disposable test book, add a synthetic deposit and reopen it on another PC. Compare the amount, try an offline save and retry, inspect the backup history and then sign out. Never use a real portfolio to test failure paths.
