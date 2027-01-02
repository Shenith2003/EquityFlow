# Verification and known limitations

## Verified locally

Version 1.6.0 was built on Windows 11 x64, OS build 26300, in Release configuration. The solution built without warnings or errors. The final xUnit run passed 206 tests with 0 failed and 0 skipped. It verified the actual 1.6 MSI. The private workbook check returned early in this run. Earlier opt-in migration runs are described below. The full TRX log stays local because it can contain machine paths.

| Test class | Passed | Examples |
| --- | ---: | --- |
| EngineTests | 22 | Trade accounting, settlements, transfers, reservations, dividends, corporate actions and performance |
| EngineScenarioTests | 6 | Fee-aware calculations, constraints and projections |
| EngineAlertsTests | 11 | Trigger and feed validation scenarios |
| ExchangeTests | 9 | The selected local workbook, parser validation and repeat imports |
| ExchangeWorkbookTests | 2 | Synthetic multi-year Excel history and validation |
| ExchangeOutputTests | 4 | Excel schema, prevention of overwrites, CSV and PDF readback |
| StorageTests | 8 | SQLite persistence, PIN, backup, restore, rollback, location and audit |
| StorageAssistantTests | 11 | Provider restrictions, parsing and local answers |
| LocalMarketFeedTests | 21 | CSV, TSV, JSON, file locking, replacement, validation and exact decimals |
| LivePriceWindowTests | 6 | Ticker matching, CSE scope, rejection of stale quotes, saved history, historical cutoff and valuation |
| MarketFeedSettingsTests | 6 | Windows protection, CSE opt-in, URL binding, old configuration, interval limits and disconnect |
| CseTradeSummaryTests | 15 | Decimal prices, exact share class, trade time, invalid data, partial coverage, bank dividends and net results |
| CsePollingTests | 6 | Weekday and weekend intervals, Colombo time and clock boundaries |
| ProviderRoundTripTests | 9 | Synthetic HTTP clients, retry delays, local market snapshots and model discovery |
| MappingTests | 5 | Reviewed mappings, price separation, repeat imports and numeric delimiters |
| MoneyFlowTests | 10 | Paired statements, validation and prevention of cycles |
| ResetTests | 8 | Backup requirements, PIN, reset failure paths, reopen and restore |
| RecordDeletionTests | 6 | Dependency protection, stale previews and recalculation |
| GoogleDriveTests | 16 | Quick unlock removal on sign out and forget, clean sign-in, custom client upgrades, damaged settings, callback, refresh, revocation, identity, quota and file APIs |
| CloudSessionTests | 6 | Account binding, encryption, conflicting writers, interrupted uploads and retention |
| MemoryBookTests | 6 | Migration readback, offline retry, cancellation, concurrent saves, conflicts and journal precision |
| DriveInterruptionTests | 2 | Empty marker creation, persistence and cleanup |
| HelloUnlockTests | 6 | Opt-in verification, Windows DPAPI, account separation, changed PIN, cancelled and damaged credentials |
| ReleaseTests | 5 | Version, origin, digest, download failure and MSI property checks |

The supplied workbook was opened read-only. The test staged the selected records in an isolated encrypted SQLite store, ran integrity validation, closed it, reopened it and compared the recalculated projection with the workbook's cached checks. Bank was selected as the legacy dividend destination for this test. No differences were reported. A second preview proposed no changes. The source file hash matched before and after. Neither the workbook nor the user's financial records were committed to the repository or loaded into the installed user's portfolio.

The Release desktop build and the published self-contained Windows executable were run in isolated smoke mode. Each visited the 20 sections in English light mode, English dark mode and Sinhala light mode, a total of 60 page renders per run. The test used a blank profile and synthetic trades, checked realized profit and basis, and rendered selected screenshots. The local log ends with PASS. Representative screenshots were inspected. This covers page creation and layout, not every input combination or interactive sequence.

The smoke runs also exercised F11 and Escape, restoration from maximized windows, all 15 report and calculator choices, a paginated Sinhala PDF, custom price imports and record management. They rendered a welcome screen and cloud views using synthetic data. Under a simulated network failure, **Keep open** preserved the pending change. The automatic retry confirmed it without a duplicate. A second offline edit exercised **Back up & close**. Both smoke runs checked the Google passkey guide, Windows Hello opt-in and the app PIN fallback. A hidden window was denied verification. Neither run used a live account or requested a biometric prompt.

A five-second refresh test replaced a synthetic local price export and checked the recalculated portfolio value and the dashboard's signed results using decimal arithmetic. The session quotes stayed out of persisted history. An invalid export retained the previous quote, a corrected file recovered, and a late response after disconnect could not change the book. Both smoke runs checked the CSE selection dialog, cancellation, one missing quote and a complete five-holding dashboard. Automated tests use no exchange network calls. A separate manual check verified the format and timestamps of the public CSE summary outside trading hours.

WiX produced the unsigned x64 MSI. Administrative extraction passed. The embedded application, license notices and user guide matched the source payload by SHA-256. An [isolated installation](InstallerTesting.md) used the actual 1.5.0 and 1.6.0 executable payloads under distinct test product codes. Custom installation, unattended upgrade without repeating the location, shortcut registration, repair and uninstall passed. A synthetic data marker survived all steps. The isolated lifecycle test used only the separate fixture installation.

The [MoneyFlow interoperability check](MoneyFlow.md) passed using compiled MoneyFlow libraries and isolated synthetic ledgers. It exercised posting, duplicate checks, paired CSV and Excel files and cycle prevention. The MoneyFlow desktop UI and personal database were outside this test.

## Repeat the checks

```powershell
rtk dotnet build EquityFlow.slnx -c Release
$env:EQUITYFLOW_MSI_TEST = (Resolve-Path 'artifacts/EquityFlow-Setup-x64.msi').Path
$env:EQUITYFLOW_MSI_VERSION = '1.6.0'
rtk dotnet test tests/Tests.csproj -c Release --logger "trx;LogFileName=windows.trx"
rtk proxy artifacts/win-x64/EquityFlow.exe --smoke
rtk proxy powershell -NoProfile -ExecutionPolicy Bypass -File tools/VerifyPackage.ps1
```

When the workbook variable is absent, the corresponding opt-in test returns immediately. Synthetic tests still run. The UI smoke mode creates a separate temporary directory and uses only synthetic data. The checks for the setup package create an administrative image under artifacts. Do not run tests with personal data in shared CI.

## Outstanding acceptance work

- Windows Hello vault tests use simulated verification decisions and real Windows profile protection. Check live verification with your own enrolled face, fingerprint or Windows PIN. Test cancellation and the app PIN or Drive passphrase fallback before relying on quick unlock. Google controls passkey availability in the browser. Automated testing does not exercise a live passkey prompt.
- Windows 10, other screen scaling settings, screen readers, long-term memory use and high-volume histories need validation. The application is unsigned. No independent security or accounting certification has been performed. The installer test does not exercise every interactive wizard choice or upgrading a production user through a live update prompt.
- [Live sign-in checks](GoogleSetup.md#verification-limits) cover an authorized account on one PC. Other users, managed accounts, full storage and cross-device restoration still need independent testing. Do not rely on the first cloud transfer as your only recovery copy.
- No CSE entitlement, announcement stream or corporate calendar is bundled. The opt-in public summary can be delayed, interrupted or changed. Its intraday latency has not been measured. External AI, Tesseract and scanned-document workflows still need end-to-end testing. Platform notification delivery depends on Windows settings. No monitoring runs after exit.
- Sinhala covers navigation, controls, validation and report headings. Some dialogs, messages and technical labels remain in English. Sinhala PDF pages are rendered as images. Use Excel or CSV for searchable values. The bundled guide includes Sinhala startup instructions.
- The program has a single currency per book. Changing its label does not convert amounts. Historical correctness depends on actual fee, settlement and quote inputs. Intraday flows use daily performance conventions. No automatic tax filing, entitlement certification or trade execution is provided.
- Custom mappings handle one Excel, CSV or TSV table. General broker-specific extraction can require manual transcription. Scanned PDF rasterization is disabled in Cloud mode to avoid temporary page files.
- Attachments remain local file references. Back them up separately. Research ratios are calculated from manually entered values. Multi-date partial dividends need separate receipt events. Forecasting is limited to recorded expected payments and user-entered scenarios. Complex reorganizations require reviewed manual entries.
- Use the table preferences button to explicitly save a filter, layout and sort selection. A company can be marked as a favorite across sessions. This feature is limited to companies. Some dashboard views use selectors instead of displaying all charts at once.
- Cost basis and historical financial results are rebuilt in memory. The window uses imperative page composition alongside a shared observable workspace. Large imports, report generation and some recalculations may temporarily block the UI. The audit trail is local. No remote diagnostic service is used.
- MoneyFlow exchange requires explicit file import and export in each direction. There is no automatic synchronization or deletion propagation.
