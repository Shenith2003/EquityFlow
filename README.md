<p align="center">
  <img src="docs/images/wordmark.svg" width="100%" alt="EquityFlow • CSE Portfolio Manager">
</p>

<p align="center">
  <strong>A Windows portfolio ledger for investors on the Colombo Stock Exchange</strong><br>
  LKR by default &nbsp;·&nbsp; English and සිංහල &nbsp;·&nbsp; Local storage or encrypted Google Drive
</p>

<p align="center">
  <a href="https://github.com/Shenith2003/EquityFlow/releases/latest/download/EquityFlow-Setup-x64.msi"><b>Download for Windows x64</b></a>
  &nbsp; · &nbsp; <a href="https://github.com/Shenith2003/EquityFlow/releases/latest">Release notes &amp; checksums</a>
  &nbsp; · &nbsp; <a href="docs/UserGuide.md">User guide</a>
  &nbsp; · &nbsp; <a href="docs/GoogleSetup.md">Google setup</a>
</p>
<p align="center">
  <a href="https://shenith2003.github.io/EquityFlow/">Website</a>
  &nbsp; · &nbsp; <a href="https://shenith2003.github.io/EquityFlow/privacy.html">Privacy Policy</a>
  &nbsp; · &nbsp; <a href="https://shenith2003.github.io/EquityFlow/terms.html">Terms of Service</a>
</p>

![Dark dashboard showing portfolio equity, market value, available cash and investment performance](docs/images/dashboard.png)

*All screenshots use synthetic data. EquityFlow records your trades and calculates balances. It cannot place orders.*

## Get started

1. Download the installer from [Releases](https://github.com/Shenith2003/EquityFlow/releases). Check the SHA-256 value and select the program folder in Setup. The current Windows build is unsigned.
2. Open EquityFlow and choose **Sign in with Google** on the welcome screen. Select your account in the browser. Official Windows releases from 1.3.0 need no Google Cloud setup or JSON file. Protect the book with your own passphrase. **Local mode** works offline. Existing books and [custom clients](docs/GoogleSetup.md) stay in place until you choose to change them.
3. Select a portfolio and broker. Press **Ctrl I** to review Stock Overview, a broker statement or a price file. You can also start with a deposit under **Cash & funds** and record trades with **Ctrl N**.
4. Check holdings against your broker, add dated prices and create a backup before making historical corrections.

**සිංහලෙන් ආරම්භ කරන්න** &nbsp; [පරිශීලක මාර්ගෝපදේශය](docs/UserGuide.md) · [Excel ගොනු ආනයනය](docs/Migration.md) · [උපස්ථ හා ප්‍රතිසාධනය](docs/Storage.md)

## Inside the app

**Automatic Drive backup** starts when you save a change. Wait for **Drive verified** and its timestamp. If you lose your connection, keep the app open. It retries in the background. Closing with an unconfirmed edit shows a warning and offers **Back up & close**. [Recovery and conflict handling](docs/GoogleSetup.md#daily-use-and-recovery)

**Windows Hello** on Windows 11 can unlock the app and your encrypted Drive book independently. Enable each option under **Settings**. Your Google account can also use a passkey through the browser. [Set up quick unlock and Google passkeys](docs/GoogleSetup.md#windows-hello-and-google-passkeys)

| Review a statement in Sinhala | Explore a sale before posting |
|:---:|:---:|
| [![Sinhala import and export screen](docs/images/import-sinhala.png)](docs/images/import-sinhala.png) | [![Profit target calculator with a hypothetical holding](docs/images/calculators.png)](docs/images/calculators.png) |
| Map columns, check duplicate rows and reconcile cash. | Choose from 15 calculators and enter actual fees. |

| Workflow | What you can do |
| --- | --- |
| Track positions | Replay fills, settlements, transfers, dividends and corporate actions using weighted average or FIFO. Keep paper portfolios separate. |
| Check performance | Review historical equity, realized and unrealized results, cash, concentration, returns and drawdown. Missing quotations remain visible. |
| Track daily gains and losses | **Dashboard → Connect CSE → Save** enables optional [CSE trade summaries](docs/Providers.md#cse-trade-summary) for LKR holdings. Compare each stock with its previous close, see the day's P/L alongside your unrealized result and check each quote's time. Quotes can be delayed. |
| Build a price history | Enable **Auto-save daily price history** in **Price updates**. **Dashboard → Price history** shows saved prices, previous closes and daily changes. Upgrade all devices to 1.7 or later before saving a shared book. |
| Follow other price sources | [Price updates](docs/Providers.md) reads an authorized HTTPS snapshot or local broker export at intervals from five seconds. Review prices before saving or enable scheduled imports. |
| Update prices offline | Enter a price and timestamp, map an Excel, CSV or TSV file or review a [JSON market snapshot](docs/Providers.md). No exchange subscription is bundled. |
| Manage records | **Ctrl M** opens search, creation, editing and deletion with validation. Review the effect of a correction or [start an empty book](docs/Reset.md) after verification. |
| Research and plan | Organize watchlists, alerts, goals and journal entries. Use the [local assistant or optional reviewed model requests](docs/Assistant.md). |
| Report and reconcile | Export 15 reports to Excel, CSV or PDF. Review transfers and bank dividends through [MoneyFlow files](docs/MoneyFlow.md). |

## Your data

| | Local mode | Google Drive |
| --- | --- | --- |
| Active book | Encrypted per-user SQLite | In-memory SQLite with encrypted revisions in your Drive |
| Offline editing | Available | One unconfirmed edit can wait in memory. Keep the app open while it retries. |
| Recovery | Password-protected portable backups | Review previous revisions or export an encrypted archive. Preserve your passphrase. |
| Getting help | [Local recovery](docs/Storage.md) | [Migration, conflicts and recovery](docs/GoogleSetup.md) |

**Cloud verification** includes automated tests with simulated Google responses and [live checks with an authorized test account](docs/GoogleSetup.md#verification-limits). The 1.3.0 public client completed browser sign-in, session refresh and Drive access with an empty sign-in profile. Linked documents stay separate. No paid backend is required.

**F11** toggles full screen. **Esc** restores the previous window. **Ctrl K** searches and **Ctrl L** locks the app. Check for [updates](docs/Updates.md) under Settings. The app asks before installing.

## Project guides

[Installation](docs/Installation.md) · [Architecture](docs/Architecture.md) · [Calculations](docs/Calculations.md) · [Integrations](docs/Integrations.md) · [Windows packaging](docs/InstallerTesting.md) · [Tests and limitations](docs/Testing.md)

## Build from source

Use Windows 10 or 11 x64 with the .NET 10 SDK, PowerShell, Git and RTK. Run from the repository root. The build uses NuGet for package restore. The packaging script installs a pinned WiX tool into the ignored local .tools directory if absent. Source builds use manual [Google configuration](docs/GoogleSetup.md#existing-custom-clients-and-source-builds) by default. See [packaging](docs/InstallerTesting.md) for distribution builds.

```powershell
rtk dotnet restore EquityFlow.slnx
rtk dotnet build EquityFlow.slnx --no-restore -c Release
rtk dotnet test tests/Tests.csproj --no-restore -c Release
rtk dotnet run --project src/Desktop/EquityFlow.csproj -c Release
rtk proxy powershell -NoProfile -ExecutionPolicy Bypass -File tools/Publish.ps1
```

For just the standalone application, publish without building the MSI.

```powershell
rtk dotnet publish src/Desktop/EquityFlow.csproj -c Release -r win-x64 --self-contained true -p:RuntimeFrameworkVersion=10.0.16 -p:PublishSingleFile=true -p:DebugType=None -o artifacts/win-x64
rtk proxy powershell -NoProfile -ExecutionPolicy Bypass -File tools/Notices.ps1
```

Local mode uses the current Windows profile for data and key protection. Never keep the only copy of the database under the installation folder. Use **Backup & restore** to create an encrypted portable backup, preview it before restore and run integrity checks. [Recovery instructions](docs/Storage.md) cover application startup failures.

## Repository workflow

The public origin is [Shenith2003/EquityFlow](https://github.com/Shenith2003/EquityFlow). A repository-specific post-commit hook is enabled in the original workspace. Each completed commit attempts a normal push to the matching branch. It does not stage files, force-push or store credentials. For another checkout inspect the hook, then run `rtk git config --local core.hooksPath .githooks` to opt in. If offline or blocked by a conflicting remote branch, a commit remains local until a successful push. Verify the remote after changes with `rtk git status -sb` and `rtk git ls-remote origin HEAD`.

Keep personal statements, workbooks, API keys, reports, databases and build output out of Git. The repository includes synthetic fixtures and an optional test that reads a locally specified workbook.
