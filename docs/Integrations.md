# Data exchange contracts

## Market data

The offline options are dated observations and bulk CSV or Excel files. There is no hardcoded CSE endpoint and no claim of a live entitlement. An authorized supplier can expose the following JSON shape or a developer can implement `IMarketProvider`. This is a synthetic schema illustration. The example is not a CSE quote.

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

**Settings → Price feed** takes an HTTPS URL and optional bearer token stored separately under Windows user protection. Select a refresh interval or leave polling off. The request fetches a full feed without watchlist or portfolio arguments. Use local exchange timestamps and consistent symbol casing. The adapter requires a named source and at least one dated positive closing price. Other numeric fields are optional. Indices use the symbols ASPI and S&P SL20. Announcement records use code, title, date, type, a secure URL and optional summary. A disclosure is a notice and cannot create a transaction. The feed is capped at 12 MB with a 20-second timeout, and redirects are disabled. Existing timestamps are retained. Failed requests leave cached data intact. Retry waits for the next check after the five-minute holdoff. Automatic updates run only during an unlocked session.

## MoneyFlow version 1

Use **Import & export → MoneyFlow JSON** to create a private UTF-8 file. EquityFlow does not open MoneyFlow's project, read its database or automatically relay the export. The root contains schema `equityflow.moneyflow/1`, currency, asOf, portfolio, account, equity and events. Null portfolio or account means aggregate. Equity can be null with incomplete prices. Activity begins on the current range start and ends on asOf.

| Event field | Meaning |
| --- | --- |
| id, origin | Stable event ID and source EquityFlow. Use their pair as the idempotency key. |
| PortfolioId, AccountId, date, kind | Journal scope, local effective time and event kind. |
| transferReference | User-entered reference. Populate this with the corresponding bank record ID for a linked transfer. |
| brokerCash | Positive external deposit or negative external withdrawal. |
| dividend, ToBank | Received income and destination. Count income once, matching a bank receipt when present. |
| embeddedFee | Charge for analysis. A trade's fee is already in the investment result. |

An importer must check references, treat bank and broker movements as two legs of one transfer, and avoid re-exporting imported events. Apply changed revisions only after preview. Cursor-free exports are snapshots of a selected range. Absence from a later file is not a deletion. Consolidated and individual snapshots overlap and must never be added. Use equity once as a net-worth balance. Do not mix that balance with another copy of its broker cash. Reconciliation, deletion propagation and bidirectional synchronization with the actual MoneyFlow application remain unimplemented.

See [assistant configuration](Assistant.md) for model privacy and the document review workflow.
