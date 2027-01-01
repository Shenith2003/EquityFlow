using System.Text.Json;

namespace EquityFlow.Tests;

public sealed class RecordDeletionTests : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("EquityFlow-records-");
    private readonly Store store;
    private readonly Portfolio portfolio = new("Demo");
    private readonly Account broker = new("Broker");
    private readonly DateTime day = new(2025, 3, 4);
    private Entry Deposit => new() { PortfolioId = portfolio.Id, AccountId = broker.Id, Date = day, Amount = 123.45m };

    public RecordDeletionTests()
    {
        store = new Store(Path.Combine(folder.FullName, "demo.db"));
        store.Save(portfolio, broker);
    }

    [Fact]
    public void PreviewRollsBackAndConfirmationUsesOnlyTheOriginalRecord()
    {
        var deposit = Deposit with { ImportKey = "sample", Attachment = "synthetic.pdf" };
        store.Save(deposit);
        var current = Assert.Single(store.Load().Entries);
        var review = store.PreviewDelete(deposit);
        Assert.Equal(123.45m, Engine.Calculate(review.Before, day).Cash);
        Assert.Equal(0m, Engine.Calculate(review.After, day).Cash);
        Assert.Equal(current, Assert.Single(store.Load().Entries));
        Assert.Equal(3, store.Audit().Count);
        review.After.Entries.Add(Deposit);
        store.ConfirmDelete(review);
        Assert.Empty(store.Load().Entries);
        var audit = store.Audit();
        Assert.Equal(4, audit.Count);
        Assert.Equal("Delete", audit[0].Action);
        Assert.Equal(current, JsonSerializer.Deserialize<Entry>(audit[0].Before));
        Assert.Throws<InvalidOperationException>(() => store.ConfirmDelete(review));
    }

    [Fact]
    public void EditingAnyLedgerRecordInvalidatesThePriorPreview()
    {
        var first = Deposit;
        var second = Deposit;
        store.Save(first, second);
        var review = store.PreviewDelete(first);
        store.Save(second with { Amount = 222.22m });
        Assert.Throws<InvalidOperationException>(() => store.ConfirmDelete(review));
        Assert.Throws<InvalidOperationException>(() => store.PreviewDelete(second));
        Assert.Throws<InvalidOperationException>(() => store.Delete(second));
        Assert.Equal(345.67m, Engine.Calculate(store.Load(), day).Cash);
        Assert.Equal("Edit", store.Audit()[0].Action);
    }

    [Fact]
    public void DependenciesIncludeLinkedOrdersJournalAndSuccessorSymbols()
    {
        var security = new Security("NEXT", "Successor");
        var order = Deposit with { Kind = Kind.Buy, State = State.Pending, Code = "ABC", Amount = 0, Quantity = 5, Price = 8 };
        var fill = order with { Id = Guid.NewGuid().ToString("N"), ParentId = order.Id, State = State.Filled };
        var rename = Deposit with { Kind = Kind.SymbolChange, State = State.Confirmed, Code = "ABC", NewCode = "NEXT", Amount = 0 };
        var note = new Item("Journal", "Note", Link: fill.Id);
        store.Save(security, order, fill, rename, note);
        Assert.Throws<InvalidOperationException>(() => store.PreviewDelete(order));
        Assert.Throws<InvalidOperationException>(() => store.PreviewDelete(security));
        Assert.Throws<InvalidOperationException>(() => store.PreviewDelete(fill));
        Assert.Throws<InvalidOperationException>(() => store.Delete(fill));
        Assert.Equal(7, store.Audit().Count);
        store.CheckIntegrity();
    }

    [Fact]
    public void ReplayPreventsLeavingAFutureSaleWithoutEnoughShares()
    {
        var paper = new Portfolio("Simulation", true);
        var buy = Deposit with { PortfolioId = paper.Id, Kind = Kind.Buy, Code = "ABC", Amount = 0, Quantity = 7, Price = 8 };
        var sale = buy with { Id = Guid.NewGuid().ToString("N"), Kind = Kind.Sell, Date = day.AddYears(20) };
        store.Save(paper, buy, sale);
        Assert.Throws<InvalidOperationException>(() => store.PreviewDelete(buy));
        Assert.Equal(5, store.Audit().Count);
        store.ConfirmDelete(store.PreviewDelete(sale));
        Assert.Equal(7m, Assert.Single(Engine.Calculate(store.Load(), day, simulated: true).Holdings).Quantity);
        Assert.Empty(Engine.Calculate(store.Load(), day).Holdings);
    }

    [Fact]
    public void PreventDanglingProfileLinksAndCleanOnlyTheRemovedPreference()
    {
        var paper = new Portfolio("Simulation", true);
        var other = new Account("Other");
        var schedule = new Schedule(other.Id, day, .01m, .01m);
        store.Save(paper, other, schedule);
        store.Set("Portfolio", portfolio.Id);
        store.Set("Account", other.Id);
        Assert.Throws<InvalidOperationException>(() => store.PreviewDelete(portfolio));
        Assert.Throws<InvalidOperationException>(() => store.PreviewDelete(other));
        store.ConfirmDelete(store.PreviewDelete(schedule));
        var review = store.PreviewDelete(other);
        Assert.False(review.After.Settings.ContainsKey("Account"));
        Assert.Equal(other.Id, store.Load().Settings["Account"]);
        store.ConfirmDelete(review);
        Assert.False(store.Load().Settings.ContainsKey("Account"));
        Assert.Equal(portfolio.Id, store.Load().Settings["Portfolio"]);
        Assert.Equal(store.Audit()[0].Batch, store.Audit()[1].Batch);
        Assert.Throws<InvalidOperationException>(() => store.Delete(broker));
        store.CheckIntegrity();
    }

    [Fact]
    public void IndependentCorrectionsPreserveStableIdsAndHistoricalAudit()
    {
        var security = new Security("ABC", "Example");
        var price = new Price("ABC", day, 1.23m, "Sample");
        var alert = new Item("Alert", "Test");
        var notification = new Item("Notification", "Test", Link: alert.Id);
        store.Save(security, price, alert, notification);
        store.Set("Favorite.ABC", "yes");
        var edited = price with { Close = 2.34m };
        store.Save(edited, notification with { Disabled = true });
        Assert.Equal(edited, Assert.Single(store.Load().Prices));
        Assert.Throws<InvalidOperationException>(() => store.PreviewDelete(security));
        Assert.Throws<InvalidOperationException>(() => store.PreviewDelete(alert));
        store.ConfirmDelete(store.PreviewDelete(edited));
        store.ConfirmDelete(store.PreviewDelete(security));
        Assert.Empty(store.Load().Securities);
        Assert.False(store.Load().Settings.ContainsKey("Favorite.ABC"));
        Assert.Equal(new[] { "Delete", "Edit", "Create" }, store.Audit().Where(x => x.Id == price.Id).Select(x => x.Action));
        Assert.Equal(2, store.Load().Items.Count);
        store.CheckIntegrity();
    }

    public void Dispose()
    {
        store.Dispose();
        folder.Delete(true);
    }
}
