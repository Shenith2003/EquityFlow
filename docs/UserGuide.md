# Using EquityFlow

## Start with a real account

1. Open **Broker accounts**. Double-click **Primary account** to enter its nickname, broker and reference. Open **Portfolio** and edit **Personal** or add another portfolio.
2. Select one real portfolio and account in the header. An **All** choice aggregates records. A specific account is required when importing. You can save a default pair in **Settings**.
3. For existing history open **Import & export** and follow the [migration guide](Migration.md). If entering history manually, start with dated deposits or opening balances. Opening shares require their total remaining cost. Avoid entering opening balances for a history you have already imported.
4. Enter a dated fee schedule under **Broker accounts**. Enter percentage points, so a hypothetical 1% charge is entered as 1. The day-trade rate is optional. Check charges against your contract note before confirming each trade.
5. Under **CSE market**, add closing prices with source and timestamp or import price rows. A holding without a valid quote has no market valuation. N/A means the information is unavailable or the calculation is undefined.
6. Review **Cash & funds** and compare the calculated cash with your broker. Create a portable password-protected backup in **Backup & restore**.

If the page you want is below the window, scroll over the left rail or choose **More sections**. The menu icon collapses the rail. **Ctrl K** searches pages, names, references and notes in the current scope. **Ctrl N** creates a trade, **Ctrl I** opens import, **Ctrl D** returns to the dashboard and **Ctrl L** locks the app. Double-click a table row or press Enter to open its detail where indicated. Use the ellipsis to choose columns or save a filter. Clear the filter and save again to reset it.

In **CSE market**, open a company and choose **Add favorite**. The star marks it across sessions. Use **Favorites** to see just those companies and **All securities** to return. To save a table layout, resize and rearrange headers or sort a column, then open the ellipsis and choose Save. **Reset table** clears saved layout and filter choices.

## Trade, cash and settlement

Choose **New trade**, then buy, sell, opening shares or share transfer. Use local dates in `yyyy-MM-dd` with optional `HH:mm:ss`. Check that events on the same day have the right sequence. Set the original order date and actual execution date separately. Enter the actual commission explicitly, including 0 when applicable. **Use fee schedule** populates an estimate that you can edit. A blank settlement date settles immediately for this ledger. There is no assumed exchange holiday calendar.

For a multi-fill order, create one pending order with its full size, limit price and expected fees. Reopen that row in **Transactions** and choose **Add execution** for each fill. Enter each fill's price, date, charges and settlement. The outstanding balance stays reserved. After the last fill, the parent shows fully executed. Keep the parent as an order. Cancelling the remainder releases its reservation. A single completed trade can be entered directly as Filled.

Open an existing row to correct it. Review the effect before saving. Impossible later sales block the entire correction. **Backup & restore → Audit history** shows the previous and revised records. A negative buying-power warning means you should reconcile funding or settlement. The system permits historical deficits for review. It cannot execute trades.

Record deposits, withdrawals, fees, interest, tax, opening cash and corrections in **Cash & funds**. Record a cash or share transfer once from the sending broker. Select the receiving account in the same portfolio. A consolidated portfolio pays or receives no external capital for these transfers. An account marked inactive is still visible for historical data.

## Dividends and company events

- Use the ex date or record date for the historical eligibility lookup. Verify the actual terms and correct the eligible shares as necessary. Gross can be entered directly or calculated from eligible quantity and dividend per share.
- Use **Expected** or **Announced** until payment. **Received** uses the net amount after withholding. **PartiallyReceived** needs an explicit paid amount. For separate receipt dates, enter the paid portions as distinct events and adjust the remaining expected amount to avoid double counting. A single partially paid entry represents one cumulative payment date.
- Bank receipts increase income outside broker cash. A reinvestment is a linked buy. Record any separate transfer from a bank into the brokerage account once.
- In **Corporate actions**, save the announced terms first. Select **Confirmed** only after checking quantities and dates. Enter the ratio as new divided by old, for example 2 for a two-for-one split or 0.5 for the reverse. Enter exact added units for bonus, stock dividends or subscribed rights. A rights payment is calculated from units and price. Enter a fractional disposal separately if cash replaces the fraction.
- A name-change event records the event. Update the company profile separately. A symbol change moves the holding to the successor code. Check the quoted instrument after the event. Complex exchanges and multiple successor issues require manual adjustments.

## Prices, research and performance

Double-click a company in **CSE market** or a holding in **Portfolio**. The detail view links prices, trades, dividends, corporate actions, documents and notes. At least two complete OHLC observations enable candlesticks. Use **Research** to attach a statement by path and enter comparable figures by reporting period. Keep the originals at those paths. Research and price data are shared across portfolios. Use a separate security code for each class.

Use a **Date range** ending in the past to inspect historical holdings and cash. Balances include history through the closing date. Performance reports and charts use the selected interval. **Transactions** defaults to full history and can switch to selected dates or a chosen year. **Analytics** lists historical observation dates. Missing prices prevent complete return calculations. A prior close may be displayed as cached with a warning. Import ASPI or S&P SL20 using the exact index names for a comparison on common observation dates.

**Reports** exports the selected report as CSV, Excel or PDF and supports printing. Read the filters and as-of date before saving. Exports are ordinary files. Protect them separately from the encrypted database. **Calculators** are hypothetical and never post entries.

## Plan and monitor

- Watchlists are grouped by name, sorted by numeric priority and can include securities you do not own. Select a watch row to edit it or open the company. Give a favorite a higher priority or use a tag and save the table filter.
- Goals show actual progress separately from a linear projection based on the monthly increase you enter. Journal entries support tags, entry and exit targets, linked references and review dates.
- Create a **Virtual portfolio** for a separate simulation. Add virtual cash and use the normal controls under the simulation banner. Use **Exit simulation** to return to real accounts. Quotes, market research and account profiles are common to both.
- In **Alerts**, define rules for the selected scope. **Check now** evaluates all scopes. Edit a rule to disable, snooze or remove it. A rule can notify once per day. The notification center shows details. Desktop notifications use the Windows notification area and may be suppressed by Windows.
- App checks, scheduled backups, optional feed updates and notifications require an open, unlocked process. Closing the window ends monitoring. No service runs in the background after exit.

## Privacy and help

Choose English or සිංහල in Settings. Some technical labels remain in English. To protect access set a PIN and lock timeout. Keep a separate backup and its password before changing machines. The [recovery guide](Storage.md) explains the database key, backup preview and safe recovery. [Assistant and document review](Assistant.md) explains consent and local analysis. You can use the ledger entirely offline.
