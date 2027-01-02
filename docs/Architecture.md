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

The system retains data sources by symbol, portfolio and account. Securities, quotes and account profiles are shared within one book. Portfolio scopes include only their own ledger and projections. Consolidation excludes all virtual portfolios. The assistant has no direct write interface. Market and AI services require configuration. The optional software update check reads public GitHub release metadata.

## Cloud storage

Google OAuth uses PKCE in the system browser. Each access token is associated with a verified Google subject. The only Drive scope is `drive.appdata`. The application lists its own versioned prefix in appDataFolder. Recovery depends on the same Google identity and Google Cloud project. See [Google setup](GoogleSetup.md).

The Drive book is a private in-memory SQLite connection with memory-backed temporary storage. The app serializes column values in deterministic table order, including decimal strings, journal sequence and audit history. The format `equityflow.drive.book/1` includes a schema version. Restoration uses parameterized inserts into a freshly migrated in-memory schema. It verifies foreign keys, database integrity, ledger calculations and a byte-for-byte reserialization. An unknown format or schema is rejected.

The cloud envelope binds a random salt, application namespace and subject to a user passphrase with PBKDF2-SHA256 at 600,000 rounds and HKDF. Separate keys protect AES-256-GCM payloads and authenticated revision metadata. Random per-revision nonces, parent identifiers, ciphertext checksums and bounded object sizes are checked on read. The passphrase never goes to Google. If the user enables Drive quick unlock, a Windows DPAPI-protected copy is stored locally per Google account and OAuth client. EquityFlow requires a successful Windows Hello verification before using it. Other software running under the same Windows account may still use DPAPI. Each snapshot is a complete book. Existing external file references remain references.

A successful in-memory edit must be uploaded and read back before the UI confirms a save. A pending revision blocks further writes. An ambiguous response reuses the same encrypted revision on retry. The desktop retries a pending edit after five seconds and doubles the delay on failure up to two minutes. An empty local marker supports a restart warning, without persisting the pending financial payload. Conflicting child revisions cause review. Resolution checks the exact set of reviewed heads and retains prior revisions subject to the rolling limit. The protocol detects divergent visible history. Drive listing delays can defer conflict discovery until a later check. It cannot prove completeness if an external actor deletes a whole branch or restores an older valid history. Keep separate encrypted archives.

## Extending and deploying

Add migrations as new ordered SQL resources under `src/Storage/Migrations`. Keep existing migration files intact for prior backup checks. Changes to serialized financial fields require mapping, migration and rollback tests. Add transaction semantics in the replay layer, then cover both accounts, portfolio boundaries, a future edit, current performance and export. See [storage](Storage.md), [calculations](Calculations.md), [integration formats](Integrations.md) and [testing](Testing.md).

Set a three-part release version in `Directory.Build.props`. The executable, About display and MSI derive their versions from this property. Preserve the MSI upgrade code and database location. The installer owns only program files, a per-user shortcut and installation metadata. See [Windows packaging and tests](InstallerTesting.md).
