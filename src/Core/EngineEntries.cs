namespace EquityFlow;

internal sealed partial class Replay
{
    private void Apply(Entry e)
    {
        if (!Enum.IsDefined(e.Kind) || !Enum.IsDefined(e.State) || e.Date == default)
            throw Engine.Error(e, "Choose a record type, state and date.");
        if (e.State is State.Draft or State.Rejected or State.Cancelled) return;
        if (e.Settlement?.Date < e.Date.Date || e.Ordered > e.Date)
            throw Engine.Error(e, "Check order, execution and settlement dates.");
        if (e.Fee < 0 || e.OtherFee < 0 || e.Tax < 0)
            throw Engine.Error(e, "Fees and withholding cannot be negative.");
        if (e.Kind is Kind.TransferShares or Kind.TransferCash &&
            (string.IsNullOrWhiteSpace(e.ToAccountId) || e.AccountId == e.ToAccountId))
            throw Engine.Error(e, "Choose a different destination account.");

        switch (e.Kind)
        {
            case Kind.Buy:
            case Kind.Sell:
                Trade(e);
                break;
            case Kind.Dividend:
                Dividend(e);
                break;
            case Kind.TransferShares:
                if (e.State is not (State.Filled or State.Confirmed))
                    throw Engine.Error(e, "Confirm the transfer or save it as a draft.");
                var source = Position(e);
                var target = Position(e, e.ToAccountId);
                var basis = source.Remove(e.Quantity, target);
                if (target.QuoteCutoff == null || target.QuoteCutoff < source.QuoteCutoff)
                    target.QuoteCutoff = source.QuoteCutoff;
                Post(e, 0, 0, account is null ? 0 : -basis, allocated: basis);
                Post(e, 0, 0, account is null ? 0 : basis, allocated: basis, to: e.ToAccountId);
                break;
            case Kind.OpeningShares:
                if (e.State is not (State.Filled or State.Confirmed) || e.Basis < 0 || e.Quantity <= 0)
                    throw Engine.Error(e, "Opening shares need a positive quantity and nonnegative cost basis.");
                Position(e).Add(new(e.Date, cursor, e.Quantity, e.Basis));
                if (Included(e.AccountId)) totals.Opening += e.Basis;
                Post(e, 0, e.Basis, e.Basis);
                break;
            case Kind.Deposit:
            case Kind.Withdrawal:
            case Kind.OpeningCash:
            case Kind.TransferCash:
            case Kind.Fee:
            case Kind.Tax:
            case Kind.Interest:
            case Kind.Correction:
                Cash(e);
                break;
            default:
                Action(e);
                break;
        }
    }

    private void Cash(Entry e)
    {
        if (e.State is not (State.Filled or State.Confirmed))
            throw Engine.Error(e, "Complete the cash entry or save it as a draft.");
        if (e.Amount == 0 || (e.Amount < 0 && e.Kind is not (Kind.Correction or Kind.OpeningCash)))
            throw Engine.Error(e, "Enter a positive amount. Use the transaction type for the direction.");
        var signed = e.Kind is Kind.Withdrawal or Kind.TransferCash or Kind.Fee or Kind.Tax ? -e.Amount : e.Amount;
        if (Included(e.AccountId))
        {
            switch (e.Kind)
            {
                case Kind.Deposit: totals.Deposits += e.Amount; break;
                case Kind.Withdrawal: totals.Withdrawals += e.Amount; break;
                case Kind.OpeningCash: totals.Opening += e.Amount; break;
                case Kind.Tax: totals.Taxes += e.Amount; totals.Expenses += e.Amount; break;
                case Kind.Fee: totals.Expenses += e.Amount; break;
                case Kind.Interest: totals.Interest += e.Amount; break;
            }
        }
        bool capital = e.Kind is Kind.Deposit or Kind.Withdrawal or Kind.OpeningCash or Kind.Correction
            || e.Kind == Kind.TransferCash && account != null;
        Post(e, signed, e.Amount, capital ? signed : 0, fees: e.Kind == Kind.Fee ? e.Amount : 0);
        if (e.Kind == Kind.TransferCash)
            Post(e, e.Amount, e.Amount, capital ? e.Amount : 0, to: e.ToAccountId);
    }

    private void Dividend(Entry e)
    {
        if (e.Amount < 0 || e.Tax > e.Amount || e.Eligible < 0)
            throw Engine.Error(e, "Check gross dividend, withholding and eligibility.");
        if (e.State is State.Announced or State.Expected)
        {
            if (e.Received is > 0 or < 0)
                throw Engine.Error(e, "Use received or partially received to record a payment.");
            return;
        }
        if (e.State is not (State.Received or State.PartiallyReceived))
            throw Engine.Error(e, "Choose a dividend payment state.");
        decimal net = e.Amount - e.Tax;
        decimal paid = e.Received ?? (e.State == State.Received ? net : 0);
        if (paid <= 0 || (e.State == State.Received ? paid != net : paid >= net))
            throw Engine.Error(e, "Received must match the net amount. Use a partial receipt for a smaller payment.");
        var position = Position(e);
        position.Dividends += paid;
        if (Included(e.AccountId))
        {
            if (e.ToBank) totals.BankDividends += paid;
            totals.Taxes += e.Tax * paid / net;
        }
        Post(e, e.ToBank ? 0 : paid, e.Amount, e.ToBank ? -paid : 0, dividend: paid);
    }

    private void Trade(Entry e)
    {
        if (e.Quantity <= 0 || e.Price <= 0 || string.IsNullOrWhiteSpace(e.Code))
            throw Engine.Error(e, "Enter a security, positive quantity and price.");
        bool buy = e.Kind == Kind.Buy;
        if (e.State is State.Pending or State.PartiallyFilled)
        {
            if (e.ParentId.Length != 0) throw Engine.Error(e, "An open order cannot be a fill.");
            remaining.Add(e.Id, e.Quantity);
            if (!buy)
            {
                var held = Position(e);
                if (held.Available < e.Quantity) throw Engine.Error(e, "Open order exceeds available shares.");
                held.Reserved += e.Quantity;
            }
            return;
        }
        if (e.State != State.Filled) throw Engine.Error(e, "Select a valid order status.");
        var position = Position(e);
        if (e.ParentId.Length > 0)
        {
            if (!seen.TryGetValue(e.ParentId, out var parent) || parent.PortfolioId != e.PortfolioId ||
                parent.AccountId != e.AccountId)
                throw Engine.Error(e, "The source order or dividend must already exist in the same account.");
            if (parent.Kind == Kind.Dividend)
            {
                if (!buy || parent.State is not (State.Received or State.PartiallyReceived))
                    throw Engine.Error(e, "Reinvestments require a received dividend and a purchase.");
            }
            else
            {
                if (parent.Kind != e.Kind || parent.State is not (State.Pending or State.PartiallyFilled or State.Cancelled)
                    || !string.Equals(parent.Code, e.Code, StringComparison.OrdinalIgnoreCase))
                    throw Engine.Error(e, "Fill must match its parent order. Never book the order as another execution.");
                decimal units = remaining.GetValueOrDefault(parent.Id, parent.Quantity) - e.Quantity;
                if (units < 0) throw Engine.Error(e, "Executions exceed the order quantity.");
                remaining[parent.Id] = units;
                if (!buy && parent.State != State.Cancelled) position.Reserved -= e.Quantity;
            }
        }

        var gross = e.Quantity * e.Price;
        var fees = e.Fee + e.OtherFee;
        if (buy)
        {
            position.Bought += e.Quantity;
            position.Purchases++;
            position.Add(new(e.Date, cursor, e.Quantity, gross + fees));
            Post(e, -(gross + fees), gross, fees: fees);
        }
        else
        {
            var allocated = position.Remove(e.Quantity);
            position.Sold += e.Quantity;
            position.Sales++;
            var realized = gross - fees - allocated;
            position.Realized += realized;
            Post(e, gross - fees, gross, allocated: allocated, realized: realized, fees: fees);
        }
    }
}
