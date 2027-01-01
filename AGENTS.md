# EquityFlow working agreement

Read the user's RTK instructions when present. Prefix shell commands with `rtk` on the development machine.

Commit each completed change to this project and push it to its private GitHub origin. Verify the upstream revision after pushing. Report any push failure explicitly. Keep credentials, the source workbook, statements, financial data, user databases, local test output and generated binaries out of commits. Use synthetic fixtures only.

Keep MoneyFlow separate. Verify monetary logic using decimal arithmetic and run the Windows tests for changes to the ledger or persistence.
