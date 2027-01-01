# EquityFlow

EquityFlow is a local-first Windows x64 application for tracking Colombo Stock Exchange investments in LKR. It uses a decimal financial journal, an encrypted per-user SQLite database and a WPF interface with English and Sinhala labels. Manual portfolio tracking works offline. No trading credentials or broker execution API are involved.

## Get started

Use the Windows installer in `artifacts/EquityFlow-Setup-x64.msi` or launch `artifacts/win-x64/EquityFlow.exe` directly from the local build. Binary outputs are excluded from source control. The application starts with empty **Personal** and **Primary account** profiles. Before adding records, rename the profiles or create new ones. Use **Import & export** to review existing records, **Cash & funds** for funding, and **New trade** for manual executions. A broker fee schedule is optional when entering historical charges.

[Installation](docs/Installation.md) · [User guide](docs/UserGuide.md) · [Excel migration](docs/Migration.md) · [Backup and recovery](docs/Storage.md)

## What the application does

- Replays dated executions, reservations, settlements, transfers, dividends and confirmed corporate actions. Corrections have audit history.
- Tracks separate broker accounts, portfolios and paper portfolios. Weighted average is the default. A FIFO switch requires an explicit preview.
- Handles dated prices, holdings, portfolio history, returns, concentration, XIRR, TWR, drawdown and 15 calculators. Missing quotations and incomplete results are indicated.
- Provides company profiles and research, watchlists, goals, alerts, a journal, a local summary assistant and optional reviewed model requests.
- Imports source workbooks, CSV, supported contract notes, PDFs and optional OCR. Exports reports to Excel, PDF, CSV, print and a separate MoneyFlow exchange file.

[Architecture](docs/Architecture.md) · [Calculation policy](docs/Calculations.md) · [Provider and MoneyFlow contracts](docs/Integrations.md) · [Assistant and document review](docs/Assistant.md) · [Tests and limitations](docs/Testing.md)

## Build from source

Use Windows 10 or 11 x64 with the .NET 10 SDK, PowerShell, Git and RTK. Run from the repository root. The build uses NuGet for package restore. The packaging script installs a pinned WiX tool into the ignored local .tools directory if absent.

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

The application uses the current Windows profile for data and key protection. Never keep the only copy of the database under the installation folder. Use **Backup & restore** to create an encrypted portable backup, preview it before restore and run integrity checks. [Recovery instructions](docs/Storage.md) cover application startup failures.

## Repository workflow

The private origin is [Shenith2003/EquityFlow](https://github.com/Shenith2003/EquityFlow). A repository-specific post-commit hook is enabled in the original workspace. Each completed commit attempts a normal push to the matching branch. It does not stage files, force-push or store credentials. For another checkout inspect the hook, then run `rtk git config --local core.hooksPath .githooks` to opt in. If offline or blocked by a conflicting remote branch, a commit remains local until a successful push. Verify the remote after changes with `rtk git status -sb` and `rtk git ls-remote origin HEAD`.

Keep personal statements, workbooks, API keys, reports, databases and build output out of Git. The repository includes synthetic fixtures and an optional test that reads a locally specified workbook.
