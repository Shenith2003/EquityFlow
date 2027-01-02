# Market files and optional providers

## Work entirely offline

The first run has no configured price service or model. In **CSE market**, use **Price** to enter a dated observation or **Import prices** for CSV and Excel. **Open JSON snapshot** accepts an authorized local UTF-8 file in the same format as the optional feed. It works without an API key or network. JSON files supply market observations and notices only. They cannot create trades or apply a corporate action.

Review the source, requested timestamps, duplicate count and notice links before selecting **Import market data**. The review includes only additions. A closing price already stored under the same symbol and timestamp is retained. Two different rows with the same symbol and time in a single snapshot cause validation to fail so neither can be silently selected. Cancel to discard the preview. Historical quotes are shared across portfolios, including simulations.

The following example demonstrates structure with a synthetic instrument. Keep test prices outside personal books.

```json
{
  "source": "Synthetic data for testing",
  "status": "Delayed",
  "prices": [
    { "code": "TEST", "date": "2024-01-15T14:30:00", "close": 10.12,
      "open": 10.10, "high": 10.20, "low": 10.00, "volume": 30,
      "marketCap": 100000, "name": "Test company", "sector": "Test", "class": "Voting" }
  ],
  "announcements": []
}
```

Use one currency and local exchange time consistently. An explicit UTC or offset timestamp converts to the computer's local time. The device's time zone therefore affects the trading day shown. Feed submissions require a named source and at least one dated positive price. Missing optional numeric fields remain unavailable. The app rejects future dates, inconsistent price ranges, negative volume and negative capitalization. ASPI and S&P SL20 are recognized benchmark names. A notice uses code, title, date, type, HTTPS url and optional summary.

## Automatic price updates

Open **CSE market → Price updates** or **Settings → Price feed**. Price polling is off until you configure a source. The app includes no exchange subscription. The [CSE data product list](https://cdn.cse.lk/pdf/CSE_DATAPRODUCTDESCRIPTION.pdf) covers portfolio valuation, real-time and delayed data. Use a source you have permission to use for your purpose. The [Sri Lankan stock board](https://www.tradingview.com/markets/stocks-sri-lanka/market-movers-all-stocks/) opens in your browser when you choose **Delayed CSE prices**. [TradingView lists Colombo data as delayed](https://www.tradingview.com/widget-docs/markets/asia-pacific/). The link sends no holdings and imports no data.

### CSE trade summary

Choose **Dashboard → Connect CSE → Save** for an LKR book with holdings. Alternatively choose **CSE market → Price updates → CSE • public trade summary (LKR)**. The service is off by default. Enable it only if permitted for your personal use. Review the [CSE data product descriptions](https://cdn.cse.lk/pdf/CSE_DATAPRODUCTDESCRIPTION.pdf) for uses such as valuation. EquityFlow supplies no market data licence or guarantee of real-time access.

The app requests the [CSE website](https://www.cse.lk/) trade summary with one empty HTTPS POST. The endpoint can change or become unavailable. No portfolio identifiers, tickers, holdings, cookies or Google credentials go into that request. EquityFlow matches full CSE symbols on the device and uses the reported price and last trade time. It checks on opening and about once a minute from 09:00 to 16:00 on weekdays in Sri Lanka, otherwise about once an hour, while open and unlocked. This schedule also covers some holidays. **Refresh** requests a check now.

**Checked** is the last successful read. **Price time** comes from the quote, in the PC's local time. A date under the time marks an earlier observation or a historical view. An older quote can still value an open position. Check the timestamp and hover for its source. The count includes holdings with usable older or saved prices. Missing prices leave the affected rows and aggregate valuation unavailable. A failed read retains the previous view with a warning.

The dashboard shows market value less remaining cost, including acquisition fees, and the percentage of that cost. **Total net profit** also accounts for realized results, dividends, interest and expenses. A dividend paid to the bank contributes once to net profit and stays outside broker cash. **Day P/L** requires suitable history.

### Daily change and price history

Day change compares the quoted price to the previous closing price supplied by CSE. The dashboard uses the observation date in local PC time. The day's position P/L also accounts for filled buys and sells, including fees. Portfolio day P/L includes net dividends, interest and expenses, and excludes deposits and withdrawals. A missing reference or unsupported change in units can make the result unavailable. When every displayed quote predates the selected day, a dated last-session result appears separately. This preserves the distinction between movement on the last trading day and a day without quotes.

To keep history, select **Price updates → Auto-save daily price history → Save**. It is off by default, including for users upgrading from 1.6. An enabled PC updates one automatic price per observed trade date and full ticker across real LKR portfolios. New prices are displayed on every check. The first successful check, periodic checks about 15 minutes apart and **Refresh** save changed observations together. A new observation can replace that day's earlier automatic row. Manual and imported observations remain separate. Watchlist-only and simulation-only companies are excluded. Open **Dashboard → Price history** for the current holdings or **CSE market** for a company's full history.

Keep the app open and unlocked to collect prices. Observations are the latest saved trades and can be intraday. An exit between saves can leave an earlier price in history. There is no backfill for missed sessions. Each changed batch creates an encrypted backup in Drive mode. Upgrade every device to 1.7 or later before the first save because older versions cannot read the new price column. Turning off automatic history preserves earlier observations. **CSE market → Save prices** can still save session observations explicitly. To disconnect, choose **Price updates → Use offline mode → Save**.

### Other sources

- **Local file** reads an existing UTF-8 CSV, TSV or JSON snapshot. An authorized broker export or other program must update this file. Use a local disk, a complete timestamp for each change and the exact ticker including share class. Replace complete snapshots atomically. A partial export containing valid rows could look complete. Network shares and file links are rejected.
- **Authorized feed** accepts an HTTPS URL returning the JSON schema above. HTTP is limited to a loopback adapter on this computer. Put the optional bearer key in its own field. No holdings or trades are included in the request. A saved key cannot silently follow an edited URL. Requests have a 20-second timeout, a 12 MB limit and no redirects.

Example CSV with a synthetic ticker and decimal price

```csv
Code,Date,Close,Source
TEST.N0000,2026-01-15T10:45:10,23.125,Synthetic only
```

Choose **Test without saving** to validate a snapshot, then select an update mode and refresh interval. Checks run when the app is open, unlocked and free of blocking dialogs or pending Drive saves. The displayed check time describes the last successful read in this session. The quote time and provider status describe the source, which may be delayed or closed. A five-second refresh cannot make delayed data real-time. Respect the provider's request limits.

### Choose how prices enter the book

- **Session prices** keeps one newer quote per matching security in memory and recalculates valuations without changing the durable book. Select an interval from five seconds to four hours. Missing or invalid snapshots keep the prior values. A subsequent observation must have a newer source timestamp. Select **Save prices** to review and keep the quotes for alerts, price history and backups. Unsaved quotes can appear in reports, but vanish on disconnect or exit.
- **Save snapshots** imports new companies, dated observations and notices to the active book. Automatic saving requires an interval of five minutes or longer. Unchanged snapshots cause no price write. Each changed snapshot can trigger a Drive revision. The price service cannot create trades.
- **Manual refresh** keeps the source for the Refresh button. **Use offline mode → Save** disconnects the source and removes the stored token. Local price configuration is protected with Windows DPAPI and stays outside the book. Previously configured automatic feeds retain their interval and saved mode.

On failure the app keeps prices, shows the error and slows automatic retries. Use **Refresh** to try again. The time shown for the newest source quote can refer to a different ticker. Check each row before using its price.

## Local and optional external AI

Portfolio summaries, cash explanations, concentration, price checks, monthly activity and dividend questions work in **AI assistant** without a configured model. **Review locally** stages supported statement text for human review. No questions or documents are sent automatically.

For an already installed Ollama model, start your local instance separately. Choose **Settings → AI provider → Find local Ollama models**. Confirm a single query to `http://127.0.0.1:11434/api/tags`. It sends no key or portfolio data. A stopped server and a running server with no models produce different messages. Choosing a model fills the loopback Chat Completions URL and clears the prior key in the form. No model is installed or downloaded. Known remote model entries are filtered, but you should independently verify the service and model run locally and keep cloud features disabled if required.

For a different compatible service, enter its exact model and endpoint. **Test connection** opens the same approval screen as ordinary requests. It uses only fixed test text and the selected provider configuration. Test traffic may incur charges at a paid service. A reply of READY confirms the basic request/response path. A different reply or missing-model response requires review. Testing does not save the candidate configuration. **Disconnect** removes the existing connection and stored key. See [assistant privacy and document review](Assistant.md) before sending any financial information.

## Verification scope

Automated tests use synthetic identifiers, a loopback server, file fixtures and simulated CSE responses. They cover share classes, pricing precision, stale and missing quotes, duplicate symbols, retry timing, transport rules, model listing and key-free test prompts. A separate read of the public CSE summary checked format and dated prices outside trading hours. Intraday latency remains unverified.
