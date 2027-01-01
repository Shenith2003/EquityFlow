# EquityFlow architecture

The Windows client is a .NET 10 WPF executable. The startup composition root constructs Store and injects it into the observable Workspace. A window uses CommunityToolkit relay commands, reusable code-built forms and data grids, a XAML resource dictionary and OxyPlot. Page partials implement view composition and interaction. Shared scope, projected balances, preferences and edit previews live on Workspace. This is a lightweight MVVM approach with imperative WPF views. The ledger, import adapters and database have no UI dependencies.

| Layer | Responsibility |
| --- | --- |
| Core | Typed financial journal, date replay, FIFO lots, calculator scenarios, price coverage, portfolio performance and alert rules |
| Storage | Strict SQLite migrations, precision mapping, DPAPI-protected access, atomic journal validation, audit, recovery and backup |
| Exchange | Workbook and broker import, source reconciliation, market feed adapter, model client and report writers |
| Desktop | Per-user composition, navigation, scope selectors, review dialogs, charts, local preferences and scheduled foreground checks |
| Tests | Synthetic engine scenarios, persistence round trips, reports, adapter validation and an opt-in external workbook test |

## Write paths

The editor creates a candidate event. A projected copy is validated and compared with current balances before confirmation. A migration preview uses the same validation path on the complete selected batch. The store opens an SQLite transaction, writes normalized records and audit history, reloads and revalidates affected financial records, then commits. Invalid edits roll back. Reopening the database recreates projections in memory. A pending order never becomes a second filled trade when its linked fills arrive. Transfers have one ID and two derived legs.

The system retains data sources by symbol, portfolio and account. Securities, quotes and account profiles are shared. Portfolio scopes include only their own ledger and projections. Consolidation excludes all virtual portfolios. Optional external connections require configuration. UI state does not grant an AI model a write interface.

## Extending and deploying

Add migrations as new ordered SQL resources under `src/Storage/Migrations`. Keep existing migration files intact for prior backup checks. Changes to serialized financial fields require mapping, migration and rollback tests. Add transaction semantics in the replay layer, then cover both accounts, portfolio boundaries, a future edit, current performance and export. See [storage](Storage.md), [calculations](Calculations.md), [integration formats](Integrations.md) and [testing](Testing.md).

Changing the version requires updating Directory.Build.props, installer package version and About text. Preserve the MSI upgrade code and database location. The installer owns only program files, a per-user shortcut and installation metadata.
