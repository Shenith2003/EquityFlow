# Migrate a portfolio

## Prepare the source

Keep the original workbook. EquityFlow opens Excel packages read-only and uses cached formula results. It does not run macros, evaluate formulas or open links. If the source contains missing or stale caches, recalculate a **separate copy** in Excel and save the copy.

Choose a single real portfolio and broker in the top bar. New users can start with the default pair. Use **Backup & restore** before merging history into a populated ledger. For the clearest comparison, use an empty portfolio and account if the workbook represents the entire account.

## Review and post

1. Open **Import & export** using Ctrl+I, choose **Choose file…**, and select the workbook.
2. Check the destination. For dividends without a destination, select **Bank** if income was paid outside the broker. Select **Broker** if the broker credited the trading balance. The legacy dividend sheet does not identify the destination. The default bank selection reproduces a buying power calculation that excludes dividends. If receipts went to different places, import selected rows in separate passes or use a CSV with a Destination column.
3. Review the detected sheets. Expand **Column mappings** to see how header names were interpreted. Rename unsupported columns in a copy or paste corrected rows. Confirm the order dates, fill dates, fees and amounts against the originals. The net amount shown for buys is a positive cost. The ledger posts it as a debit.
4. Clear any rows you want to exclude. Invalid or matched rows are disabled. Similar trades with a shared price or quantity can be reviewed individually. **Select valid** also checks similar rows, so inspect them first. When the same contract has multiple executions, give each a distinct Reference.
5. Choose **Check balances**. EquityFlow applies the selection in memory and validates the full history. Review the ledger impact and every difference. Comparisons cover today's entire selected account and portfolio. Existing records, withdrawals, payment destinations, pending orders and sales can explain differences. Historical workbook totals can also include the cost of shares already sold.
6. Use **Cancel** to return to selection, or **Confirm import** to write a single database transaction. The migration report lists imported IDs, excluded rows, duplicate matches, errors and reconciliation results. It remains in **Migration history** and can be saved locally.
7. Check **Cash & funds**, **Portfolio**, **Dividends** and **Transactions**. Set the date range to **All** to see earlier activity. Add real, dated market prices separately. Neither purchase prices nor selling targets become current prices.

## Legacy workbook mapping

| Worksheet | Imported values | Comparison and handling |
|---|---|---|
| DEPOSIT | A date, B amount including the original DIPOSIT AMOUNT spelling | D and E supply deposit count, amount, cost, buying power and dividend checks. |
| YYYY RECORDS | A side, B order date, C fill date, D symbol, E company, F and G buy quantity and price, H and I sale quantity and price, K historical commission | J supplies the gross check. Calculated cost and profit cells never create entries. Z1 and Z2 supply a proposed standard and day rate effective 1 January of that sheet year. Deselect the schedule if the date is unsuitable. |
| DIVIDENDS | A symbol, B company, C payment date, D received amount | G2 and H2 supply count and total checks. The source contains no withholding breakdown. |
| SHARES | No trades | C, D and E supply expected remaining, purchased and sold quantities. |
| PROFIT CALCULATOR | G target return as a fraction and K optional intended selling quantity | F supplies a cost check. The engine calculates weighted cost and estimates fees independently. |

Rows without primary trade inputs are ignored, including empty templates with calculated errors. A missing cached fee on a completed trade requires correction. Excel numeric cells are read to 15 significant decimal digits to remove binary storage artifacts. CSV decimal text is parsed directly. Quantities must match exactly. The tolerance for workbook monetary checks is 0.000001, and gross/net validation allows half a cent for rounded statements.

## Statements and quotes

**Import & export → Map columns** reads one CSV, TSV or Excel worksheet at a time. Select the heading row from the first 30 populated rows. Each of up to 128 headings is shown with its first nonempty example. Match the fields, leave extra columns on **Ignore** and check suggested mappings. For example, map a vendor's Instrument to Code and its End of day value to Close. Choose exactly one effective date using Date or Filled. Select Side for trades. Map each field once and import quotes separately from transactions. Reopen the file to pick up later changes. The preview uses the data already read.

Use **Choose file** for the entire Stock Overview workbook. Custom mapping omits workbook-specific checks, targets and fee defaults. The SHARES and PROFIT CALCULATOR summary sheets cannot be selected as transaction tables. Both workflows require review and confirmation.

Use a header row in a UTF-8 CSV, tab-separated text or Excel sheet. Use yyyy-MM-dd dates, optional 24-hour times, and a decimal point. Slash dates are read day first. CSV fields containing commas need double quotes. Accepted examples below are **headers only**.

```csv
Date,Side,Code,Name,Quantity,Price,Fee,OtherFee,Net,Reference,Contract,Ordered,Settlement,Balance
```

Side is BUY or SELL. Fee is mandatory, including an explicit zero when applicable. OtherFee, Net, Reference, Contract, Ordered, Settlement and Balance are optional. Supply the final broker balance in the last relevant row when reconciling cash. An absent settlement date means immediate settlement for ledger purposes. Check this assumption before posting unsettled trades.

```csv
Date,Code,Dividend,Tax,Destination
Date,Deposit
Date,Withdrawal
Date,Code,Close,Open,High,Low,Volume,MarketCap,Source,Name
```

Use each header on its own file or sheet. A price record requires Date, Code and Close. Prices are shared by symbol across portfolios. An existing symbol and timestamp are protected from replacement.

For text PDFs and local OCR, use a labelled note with one field per line, such as `Side: BUY`, or rows in this order separated by whitespace.

```text
Date Side Code Quantity Price Fee Net Reference
```

The text parser accepts a simple layout. Complex broker-specific tables, multi-line cells, OCR mistakes and scans with an unrelated text layer can require manual transcription. Check all original pages, row counts, decimal points and references before confirming. No provider is needed. Optional image OCR requires an installed, trusted **tesseract.exe** selected in Settings. Scanned PDF pages also require **pdftoppm.exe** beside Tesseract. OCR works locally and removes temporary page images on completion. OCR executables are not bundled. Each input may be up to 50 MB. Excel packages are limited to 150 MB expanded and 100,000 nonempty rows per sheet. The PDF limit is 500 pages, or 40 for scans.

## Reconcile and correct

Financial fingerprints cover side, date and time, security, quantity, price, charges, amounts and references. The portfolio and account scope each fingerprint. The key does not depend on the original path or row order. Keep the same destination on repeat imports. Matched records and possible conflicts remain unchanged. If two real transactions are identical, add distinct execution references before importing them.

The statement comparison marks new trades, matched rows, potential fee or quantity conflicts, and ledger trades absent between the earliest and latest recognized statement dates. A partial statement can show legitimate activity as absent. Use **Review existing entry** to open a matched ledger row and inspect or correct it through the audited editor. Reopen the source afterwards. **Cash & funds** supports a separate closing-date broker reconciliation.

## Exports

Choose the report, period, portfolio, account and applicable company or side in **Reports**. Closing balances include earlier history. Activity reports use both selected dates. Sort the table before exporting if needed. PDF and Excel display the scope and method. CSV exports the table with machine-readable headers and quotes all fields. Suspicious spreadsheet formula prefixes in CSV text receive an apostrophe. Excel values exceeding 15 significant digits remain text to preserve precision. Sinhala PDF pages use Windows text shaping and are saved as images. Use Excel or CSV for searchable data.

Choose a new destination name for each Excel export. EquityFlow refuses to replace any existing Excel workbook, including an original that has not been migrated. Store exports privately. They are plain files and do not inherit database or backup encryption. MoneyFlow JSON is an export only.

## Reproduce the read-only verification

The test suite includes synthetic Excel and SQLite fixtures. To additionally exercise a local copy of the original workbook in memory, set this environment variable for the test process and run the exchange tests. The integration check verifies all candidate rows, compares projected totals and holdings, checks for duplicates on a second preview and compares the file hashes.

```powershell
$env:EQUITYFLOW_MIGRATION_TEST = 'C:\path\to\workbook.xlsx'
rtk dotnet test tests --filter FullyQualifiedName~Exchange
```

