# EquityFlow delivery plan

1. Inspect Windows, SDK and the supplied workbook read-only. Confirm sheet meanings against stored formulas and identify ambiguities. Keep source data outside the repository.
2. Establish a .NET 10 solution with independent ledger, persistence, exchange adapters, WPF client and xUnit projects. Define the common financial event model.
3. Build and regression-test the decimal ledger, dates, cash and cost allocations, reservations, portfolio isolation and reversible corrections. Validate the encrypted store, backup and restore independently.
4. Connect the application shell, profiles, commands and forms. Add workbook preview, duplicate checks, reconciliation and calculators. Test against a disposable database.
5. Add market history, dashboard, performance, watchlists, dividends, actions, journal, targets, notifications, paper trading, reports, external interfaces and privacy controls.
6. Exercise the built Windows UI, review critical calculations, run integration tests, publish x64 binaries and create a per-user installer. Document supported paths, risks and outstanding acceptance work.
