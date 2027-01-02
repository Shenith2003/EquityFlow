# Calculation policy

## Authoritative numbers

All posted amounts, rates, allocations, valuation totals and return calculations use .NET decimal arithmetic. Monetary values are stored as culture-independent text in strict SQLite columns. Dates use local civil time for portfolio reporting. Enter timestamps consistently in the account's time zone. History is ordered by effective time and a durable insertion sequence, including after corrections. Replaying the same journal and method gives the same projections.

`Calc.Prorate` rounds partial lot allocations to 12 decimal places with midpoint ties to even and caps the result at the original basis. A final sale consumes the exact remainder. FIFO split adjustments give the last lot any residual. Ordinary gross amounts and fees retain decimal precision until formatting. The calculator rounds a target up to the user's price increment. Excel numeric cells are read using workbook precision, including their cached commission. Displaying two or four decimals never changes posting precision. The chart renderer uses doubles for screen coordinates only. A zero or missing denominator gives an unavailable percentage.

## Purchases and disposals

For quantity q, price p, commission c and additional fee f, gross is q × p. Acquisition basis increases by gross + c + f. A sale credits gross − c − f. Weighted average allocates current basis × sold shares ÷ held shares, separately for each portfolio, broker account and code. FIFO consumes the earliest remaining lots instead. Realized gain is net proceeds less allocated basis. Unrealized gain is quoted market value less remaining basis, before hypothetical disposition fees. Deposits and withdrawals do not create investment gains.

The regression fixture buys 100 at 25 with a hypothetical 1% fee. Cost is 2,525. Selling 40 at 30 with the same rate yields 1,188 after fees. The sold shares carry 1,010 of basis. Gain is 178, leaving 60 shares with 1,515 of basis. The automated tests also vary prices and fees, including fixed and minimum charges.

The applicable schedule is the most recent one effective on the chosen date. For a nonzero trade the estimate is fixed + max(minimum, gross × rate). Rates are fractions internally. To achieve a desired net amount D, required gross is the larger of D + fixed + minimum and (D + fixed) ÷ (1 − sale rate). Divide by shares sold. D includes allocated acquisition basis and the requested profit. Break-even uses zero requested profit. Without a configured schedule, holdings have no calculated break-even price. The fee used at posting is the recorded amount. Schedule changes leave executed trades intact.

## Cash and income

Settled cash is the sum of settled cash legs. Unsettled cash includes positive receivables and negative payables. Total broker cash includes both. Buying power is settled cash less unsettled outgoing payments and remaining buy-order reservations. Order reservations prorate the entered estimated charge by unfilled quantity. Sell orders reserve shares. Cancelled orders release residual reservations, leaving linked executions posted. Immediate settlement is used when no date was recorded.

Paid dividend income uses net receipts. A bank payment does not credit broker cash. An announced or expected dividend contributes no receipts. Standalone charges and taxes reduce profit. Trade charges enter basis or net proceeds, so subtracting them again would double count them. Total profit includes realized, unrealized, net dividends and interest, less standalone expenses. Equity is marked holdings plus broker cash. A split changes shares and unit cost while preserving basis. An internal transfer carries basis across accounts and posts balanced legs, with no consolidated contribution.

## Daily movement

The position's price change is the day's quote minus the previous close, with the percentage measured against that close. The feed supplies the comparison price even across weekends. When it is missing, a dated, midnight close from the exact prior day can serve as a fallback. A saved CSE intraday observation never substitutes for that reference.

Position day P/L equals closing units times the day's quote, minus opening units times the previous close, plus net proceeds of sales and minus the cost of purchases that day. The ledger includes execution fees in both cash amounts. Zero opening or closing units require no corresponding quote. Day net profit includes positions sold in full, received dividends including payments to a bank, and interest, less fees and taxes booked separately. Capital movements are excluded.

If a required reference, trade date or adjustment is missing, the affected amount is unavailable. A transfer, opening share balance or change to share units can require a separate adjustment. The dashboard replays a displayed earlier session using that date's holdings and activity. All-time unrealized profit continues to use remaining cost.

## Return conventions

The dashboard's simple lifetime percentage divides cumulative profit by opening capital plus gross deposits. It does not annualize or adjust for timing. Yield on remaining cost divides cumulative received income by current remaining basis. These ratios can be uninformative after large sales or transfers. Use the period performance report to evaluate different cash-flow timing.

Period performance starts at the close before the selected interval. It samples dates with trades or observations plus interval boundaries. External cash and in-kind capital flows are separated from internal trading. A bank dividend is a distribution. In a single-account report, a share transfer crossing that scope uses a same-day mark for performance. Opening shares enter with their recorded basis. Period profit is closing equity less opening equity and net external capital. Missing required boundary valuations or unpriced transfers suppress the period result. Earlier observed prices may appear on marked snapshots with a stale warning. Later prices are never backfilled. The application has no automatic CSE session or holiday calendar.

Time-weighted return chains (closing equity + outflows) ÷ (previous equity + inflows) for each observation. Inflows are treated as beginning-of-period and withdrawals and distributions as end-of-period. Maximum drawdown measures decline from the peak of this linked index. Incomplete valuation coverage disables linked returns and drawdown. XIRR uses signed investor cash flows, opening and terminal equity, ACT/365 and a decimal bisection search over a bounded daily growth factor. The annualized percentage is rounded to ten decimal places. Invalid or ambiguous observed root brackets return N/A. The search cannot guarantee uniqueness for all non-conventional cash flows. Benchmark spreads compare cumulative TWR and index change on matching dates. They exclude index dividends unless present in the index series.
