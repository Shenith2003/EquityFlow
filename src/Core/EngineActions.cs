namespace EquityFlow;

internal sealed partial class Replay
{
    private void Action(Entry e)
    {
        if (e.State is State.Announced or State.Expected or State.Pending) return;
        if (e.State != State.Confirmed)
            throw Engine.Error(e, "Review and explicitly confirm the corporate action.");
        if (e.Eligible < 0) throw Engine.Error(e, "Eligible quantity cannot be negative.");
        var h = Position(e);
        if (h.Reserved > 0 || remaining.Any(x => x.Value > 0 && seen[x.Key] is { State: State.Pending or State.PartiallyFilled } order &&
            order.PortfolioId == e.PortfolioId && order.AccountId == e.AccountId &&
            string.Equals(order.Code, e.Code, StringComparison.OrdinalIgnoreCase)))
            throw Engine.Error(e, "Reconcile any open orders in the original units first.");

        var fees = e.Fee + e.OtherFee;
        decimal gross = e.Amount;
        decimal allocated = 0;
        decimal realized = e.Amount - fees;
        decimal external = 0;
        switch (e.Kind)
        {
            case Kind.Split:
            case Kind.ReverseSplit:
            case Kind.Consolidation:
                if (e.Kind == Kind.Split ? e.Ratio <= 1 : e.Ratio is <= 0 or >= 1)
                    throw Engine.Error(e, "Use new shares divided by old shares. Splits require a ratio above one and consolidations below one.");
                h.Resize(h.Quantity * e.Ratio, h.Cost);
                h.QuoteCutoff = e.Date.Date;
                break;
            case Kind.Bonus:
            case Kind.StockDividend:
                if (e.Quantity <= 0) throw Engine.Error(e, "Enter the exact new shares granted.");
                if (h.Quantity > 0) h.Resize(h.Quantity + e.Quantity, h.Cost);
                else h.Add(new(e.Date, cursor, e.Quantity, 0));
                h.QuoteCutoff = e.Date.Date;
                break;
            case Kind.Rights:
                if (e.Price <= 0 || e.Quantity <= 0 || e.Amount != 0)
                    throw Engine.Error(e, "Use subscribed quantity and price. The cash payment is calculated automatically.");
                gross = -(e.Price * e.Quantity);
                h.Add(new(e.Date, cursor, e.Quantity, -gross + fees));
                realized = 0;
                h.QuoteCutoff = e.Date.Date;
                break;
            case Kind.SymbolChange:
            case Kind.Merger:
            case Kind.Acquisition:
                if (string.IsNullOrWhiteSpace(e.NewCode) ||
                    string.Equals(e.Code.Trim(), e.NewCode.Trim(), StringComparison.OrdinalIgnoreCase))
                    throw Engine.Error(e, "Enter a different successor code.");
                if (e.Ratio < 0 || (e.Kind == Kind.SymbolChange && e.Ratio is not (0 or 1)))
                    throw Engine.Error(e, "Check the successor exchange ratio.");
                var next = Position(e, symbol: e.NewCode);
                if (e.Ratio is not (0 or 1)) h.Resize(h.Quantity * e.Ratio, h.Cost);
                h.Remove(h.Quantity, next);
                next.QuoteCutoff = e.Date.Date;
                break;
            case Kind.NameChange:
                if (gross != 0 || fees != 0) throw Engine.Error(e, "A name change has no cash impact.");
                break;
            case Kind.Delisting:
                allocated = h.Remove(h.Quantity);
                realized -= allocated;
                break;
            case Kind.Adjustment:
                if (h.Quantity == 0) h.Add(new(e.Date, cursor, e.Quantity, e.Basis));
                else h.Resize(h.Quantity + e.Quantity, h.Cost + e.Basis);
                // A basis correction is an external adjustment, not an investment gain.
                external = e.Basis;
                if (e.Quantity != 0) h.QuoteCutoff = e.Date.Date;
                break;
            default:
                throw Engine.Error(e, "Unsupported corporate action.");
        }
        h.Realized += realized;
        Post(e, gross - fees, Math.Abs(gross), external, allocated, realized, fees);
    }
}
