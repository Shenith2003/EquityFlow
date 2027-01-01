namespace EquityFlow;

internal static class Lots
{
    internal static void Add(this Holding position, Lot lot)
    {
        if (lot.Quantity <= 0 || lot.Cost < 0) throw new InvalidOperationException("Invalid lot quantity or cost.");
        if (position.Method == Method.FIFO)
        {
            var lots = position.Lots;
            int i = lots.Count;
            while (i > 0 && (lots[i - 1].Date, lots[i - 1].Order).CompareTo((lot.Date, lot.Order)) > 0)
                i--;
            lots.Insert(i, lot);
        }
        if (position.FirstPurchase is null || lot.Date < position.FirstPurchase)
            position.FirstPurchase = lot.Date;
        position.Quantity += lot.Quantity;
        position.Cost += lot.Cost;
    }

    // The final disposal consumes the exact residual. Internal transfers pass the original lot dates on.
    internal static decimal Remove(this Holding source, decimal qty, Holding? destination = null)
    {
        if (qty <= 0 || qty > source.Available)
            throw new InvalidOperationException($"{source.Code}: requested {qty:0.########}, only {source.Available:0.########} available after open orders.");
        var amount = Calc.Allocated(source, qty);
        if (source.Method == Method.WeightedAverage)
        {
            destination?.Add(new Lot(source.FirstPurchase!.Value, 0, qty, amount));
        }
        else
        {
            decimal left = qty;
            while (left > 0)
            {
                var lot = source.Lots[0];
                if (left >= lot.Quantity)
                {
                    source.Lots.RemoveAt(0);
                    destination?.Add(lot);
                    left -= lot.Quantity;
                }
                else
                {
                    decimal cost = Calc.Prorate(lot.Cost, left, lot.Quantity);
                    source.Lots[0] = lot with { Quantity = lot.Quantity - left, Cost = lot.Cost - cost };
                    destination?.Add(lot with { Quantity = left, Cost = cost });
                    left = 0;
                }
            }
        }
        source.Quantity -= qty;
        source.Cost -= amount;
        if (source.Quantity == 0) source.FirstPurchase = null;
        else if (source.Method == Method.FIFO) source.FirstPurchase = source.Lots[0].Date;
        return amount;
    }

    // Re-denomination keeps acquisition dates. The last lot absorbs any decimal rounding residual.
    internal static void Resize(this Holding h, decimal quantity, decimal cost)
    {
        if (h.Quantity <= 0 || quantity <= 0 || cost < 0)
            throw new InvalidOperationException("The adjustment must leave shares and a nonnegative basis.");
        decimal unitsLeft = quantity, costLeft = cost;
        for (var i = 0; i < h.Lots.Count; i++)
        {
            var lot = h.Lots[i];
            var last = i == h.Lots.Count - 1;
            var units = last ? unitsLeft : lot.Quantity * quantity / h.Quantity;
            var value = last ? costLeft : cost == h.Cost ? lot.Cost :
                h.Cost == 0 ? lot.Quantity * cost / h.Quantity : lot.Cost * cost / h.Cost;
            if (units <= 0 || value < 0) throw new InvalidOperationException("Adjustment exceeds ledger precision.");
            h.Lots[i] = lot with { Quantity = units, Cost = value };
            unitsLeft -= units;
            costLeft -= value;
        }
        h.Quantity = quantity;
        h.Cost = cost;
    }
}
