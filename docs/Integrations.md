# Data exchange contracts

## Market data

Use dated manual observations, CSV, TSV, Excel or **CSE market → Open JSON snapshot** for offline valuations. There is no preconfigured live CSE service. A local file and an optional authorized feed use the same shape. Developers can implement `IMarketProvider`. The sample data below is synthetic.

```json
{
  "source": "Test fixture",
  "status": "Delayed",
  "prices": [
    {"code": "TEST", "date": "2025-01-01T12:00:00", "close": 10.2, "open": 10, "high": 11, "low": 9, "volume": 100, "marketCap": 1020, "name": "Example", "sector": "Test", "class": "Ordinary"}
  ],
  "announcements": []
}
```

Use local exchange timestamps and consistent symbol casing. The adapter requires a named source and at least one dated positive closing price. Other numeric fields are optional. Indices use the symbols ASPI and S&P SL20. Announcement records use code, title, date, type, a secure URL and optional summary. A notice cannot create a transaction. Existing timestamps are retained. For optional feed configuration, previews, token protection, size limits and retry intervals see [Market files and optional providers](Providers.md).

## Reviewed MoneyFlow files

**Import & export → MoneyFlow ⇄** accepts paired internal transfers from a CSV or Excel report and prepares bank statements for MoneyFlow's CSV importer. The [exchange guide](MoneyFlow.md) explains how to select the two accounts, maintain stable references, prevent circular imports and reproduce the check against the MoneyFlow libraries. The user confirms each direction independently.

## MoneyFlow JSON snapshot version 1

Use **Import & export → MoneyFlow JSON** to create a private UTF-8 file. EquityFlow does not open MoneyFlow's project, read its database or automatically relay the export. The root contains schema `equityflow.moneyflow/1`, currency, asOf, portfolio, account, equity and events. Null portfolio or account means aggregate. Equity can be null with incomplete prices. Activity begins on the current range start and ends on asOf. Movements imported from MoneyFlow affect equity but are excluded from the event list to prevent re-export.

| Event field | Meaning |
| --- | --- |
| id, origin | Stable event ID and source EquityFlow. Use their pair as the idempotency key. |
| PortfolioId, AccountId, date, kind | Journal scope, local effective time and event kind. |
| transferReference | User-entered reference. Populate this with the corresponding bank record ID for a linked transfer. |
| brokerCash | Positive external deposit or negative external withdrawal. |
| dividend, ToBank | Received income and destination. Count income once, matching a bank receipt when present. |
| embeddedFee | Charge for analysis. A trade's fee is already in the investment result. |

An importer must check references, treat bank and broker movements as two legs of one transfer, and avoid re-exporting imported events. Apply changed revisions only after preview. Cursor-free exports are snapshots of a selected range. Absence from a later file does not imply deletion. Consolidated and individual snapshots overlap and must never be added. Use equity once as a net-worth balance. Do not mix that balance with another copy of its broker cash. Automatic synchronization, deletion propagation and automatic net-worth updates are outside the file workflow.

See [assistant configuration](Assistant.md) for model privacy and the document review workflow.
