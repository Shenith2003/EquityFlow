# Verification and known limitations

## Verified locally

Windows 11 x64, OS build 26300, .NET SDK 10.0.200, Release configuration. The solution built without warnings or errors. The final xUnit run passed 73 tests with 0 failed and 0 skipped. The private workbook verification variable was set. The full TRX log remains local in `tests/TestResults/windows.trx` because test logs can contain paths.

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

The supplied workbook was opened read-only. The test staged the selected records in an isolated encrypted SQLite store, ran integrity validation, closed it, reopened it and compared the recalculated projection with the workbook's cached checks. Bank was selected as the legacy dividend destination for this test. No differences were reported. A second preview proposed no changes. The source file hash matched before and after. Neither the workbook nor the user's financial records were committed to the repository or loaded into the installed user's portfolio.

The Release desktop build and the published self-contained Windows executable were run in isolated smoke mode. Each visited the 20 sections in English light mode, English dark mode and Sinhala light mode, a total of 60 page renders per run. The test used a blank profile and synthetic trades, checked realized profit and basis, and rendered selected screenshots. The local log ends with PASS. Representative screenshots were inspected. This covers page creation and layout, not every input combination or interactive sequence.

WiX produced the unsigned x64 MSI. Windows Installer administrative extraction passed. The embedded application, license notices and user guide matched the source payload by SHA-256. This did not install the program or test registration, an in-place upgrade, Start menu creation or uninstall. Release hashes are in the local `artifacts/SHA256SUMS.txt`.

## Repeat the checks

```powershell
rtk dotnet build EquityFlow.slnx -c Release
$env:EQUITYFLOW_MIGRATION_TEST = 'C:\path\to\your-workbook.xlsx'
rtk dotnet test tests/Tests.csproj -c Release --logger "trx;LogFileName=windows.trx"
rtk proxy artifacts/win-x64/EquityFlow.exe --smoke
rtk proxy powershell -NoProfile -ExecutionPolicy Bypass -File tools/VerifyPackage.ps1
```

When the workbook variable is absent, the corresponding opt-in test returns immediately. Synthetic tests still run. The UI smoke mode creates a separate temporary directory and uses only synthetic data. The checks for the setup package create an administrative image under artifacts. Do not run tests with personal data in shared CI.

## Outstanding acceptance work

- Windows 10, other screen scaling settings, screen readers, long-term memory use, high-volume histories and full installer lifecycle need validation. The application is unsigned. No independent security or accounting certification has been performed.
- There is no bundled live CSE entitlement, announcement stream or corporate calendar. Market, fundamental and corporate data must come from the user or an authorized feed. No live feed, AI provider, Tesseract or scanned-document workflow was tested end to end. Platform notification delivery depends on Windows settings. No monitoring runs after exit.
- The Sinhala interface covers main navigation and many common labels. Some secondary dialogs, choices, validation messages, help, technical labels and reports remain in English. PDF output has limited complex-script support. English documentation is bundled.
- The program has a single currency per book. Changing its label does not convert amounts. Historical correctness depends on actual fee, settlement and quote inputs. Intraday flows use daily performance conventions. No automatic tax filing, entitlement certification or trade execution is provided.
- The importer uses recognized headers and known layouts. Column mappings are displayed for review. Arbitrary drag-and-drop remapping, general broker-specific extraction and automatic AI booking are unavailable. Manual transcription and verification can be necessary.
- Attachments remain local file references. Back them up separately. Research ratios are calculated from manually entered values. Multi-date partial dividends need separate receipt events. Forecasting is limited to recorded expected payments and user-entered scenarios. Complex reorganizations require reviewed manual entries.
- Use the table preferences button to explicitly save a filter, layout and sort selection. A company can be marked as a favorite across sessions. This feature is limited to companies. Some dashboard views use selectors instead of displaying all charts at once.
- Cost basis and historical financial results are rebuilt in memory. The window uses imperative page composition alongside a shared observable workspace. Large imports, report generation and some recalculations may temporarily block the UI. The audit trail is local. No remote diagnostic service is used.
- MoneyFlow has a documented outbound JSON contract only. Bidirectional sync and verification against the actual MoneyFlow app remain future work.
