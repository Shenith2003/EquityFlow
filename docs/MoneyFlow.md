# MoneyFlow file exchange

EquityFlow can read paired internal transfers from a MoneyFlow report and prepare a bank-side CSV for MoneyFlow's statement importer. These are two explicit, reviewed operations. Each app owns its own database. There is no continuous synchronization, no direct database access and no remote service.

Use **Import & export → MoneyFlow ⇄**. Choose a specific real portfolio and broker account first. All exported files are unencrypted. Keep them outside a shared or synchronized folder unless you intend to share them.

## MoneyFlow to EquityFlow

1. In MoneyFlow, open **Reports → Internal transfers**. Select the correct period, currency and accounts. Include both bank and broker legs. Show amounts, then export CSV or Excel. The expected columns are When, Account, Journal, Change and Balance. English and Sinhala headings are recognized.
2. In EquityFlow choose **Choose MoneyFlow report**. Set a permanent label for this MoneyFlow database and use that same label on repeat imports. If you maintain independent MoneyFlow databases, give each its own unique label. A label and a journal ID jointly identify a transfer.
3. Identify the originating bank and broker mirror account by their exact names. Choose MoneyFlow's actual date format, especially for numeric dates. Inspect each timestamp, amount, direction and destination. The report stores time to the minute. Verify both accounts use the same currency.
4. Select verified rows, check the projected balance, then confirm. A positive broker leg creates a deposit. A negative leg creates a withdrawal. No shares, trades or fees are inferred. No entries are preselected.

Only ordinary balanced two-legged transfers are eligible. An unpaired leg, masked balance change, combined fee, conflicting currency, duplicate journal ID or existing same-day movement with matching direction and value is held for review. Reversals block that report. Inspect the source and use a clean report for the unaffected period. Do not erase reversals from a statement to force an import. If two distinct same-day payments of the same amount exist, manually verify the transactions against the bank before entering any extra item. Reversals or revisions to already imported transfers require manual reconciliation. An absent row never causes a deletion.

## EquityFlow to MoneyFlow

Prepare a separate file for each bank account. Enter your broker cash mirror account's exact name as it appears in MoneyFlow. The mirror should represent a separate liquid account for broker funds. Verify ownership and currency in MoneyFlow. Choose a period and explicitly select the movements for this bank. Save to a new CSV.

| EquityFlow record | MoneyFlow bank statement |
| --- | --- |
| Settled deposit | Negative bank change, transfer out to the broker |
| Settled withdrawal | Positive bank change, transfer in from the broker |
| Direct bank dividend | Positive amount received after withholding, income |
| Broker dividend, trading fees, internal share or cash transfer | Excluded |
| Originated in MoneyFlow | Excluded to prevent re-export |
| Amount requiring more than two decimal places | Held without rounding |

In MoneyFlow open **Transactions → Import**, select the bank account and map Date, Description, Amount and Reference. Use the signed amount, no sign reversal and the supplied ISO date/time. Review the proposed other account for each transfer. Correct the classification manually where MoneyFlow does not recognize the mirror. Use a dividend income category for bank receipts. Skip transactions that already appear in your imported bank history. The CSV's reference is the stable EquityFlow event identifier prefixed by EF-. Always map it to improve duplicate detection.

Stock purchases, disposals, net worth and embedded fees are not separate bank movements. The legacy JSON export is available for reading equity snapshots and analytics. It is not a MoneyFlow bank statement and should never be added to the mirror's balance.

## Interoperability test

The optional project `tools/MoneyFlowCheck` uses compiled MoneyFlow.Domain, MoneyFlow.Application and MoneyFlow.Infrastructure DLLs from the adjacent MoneyFlow Release folder. It does not build or write to that project. It uses fresh synthetic encrypted ledgers in a disposable test directory. With a local build available, run the following.

```powershell
rtk proxy dotnet run --project tools/MoneyFlowCheck -c Release
```

The check invokes the real MoneyFlow statement parser, posting logic, duplicate checks and CSV/XLSX writer, generating transfer rows in the desktop report's format. It exercises EquityFlow review, persistence, both directions and cycle prevention. MoneyFlow's graphical interface and any live financial data are outside this check. No MoneyFlow libraries are distributed with EquityFlow.
