# Familiar F2 Essentials, F12 Report Options & Audit Foundation — Implementation Plan

**Goal:** close the visible Familiar-layout gaps (F8/F9 Sales/Purchase, Select Ledger + Enter) and F12 Configure with real persisted report options, while landing incremental migrations and the audit-backed data foundation for the next UI wave.

**Global constraints:** Utharam visuals only; posted vouchers immutable; no feature/option removal; existing tests stay green; additive schema with migration support; no dead accelerator keys; commit per worktree and report SHA.

## Workstreams

- **A (Muse Ember 1.1, App UI):** F8/F9 accounting-only Sales/Purchase entry + shortcuts/commands; Tally-style Select Ledger list from Gateway `D→A→L` with arrows/Enter; Enter on Ledger account tree; shortcut sheet/footer updates. Owns ManualJournal*, Shell*, LayoutProfile, CommandCatalog/Dispatcher + tests, FamiliarGateway*, Ledger*, new Select Ledger page/VM.
- **B (DeepSeek V4.1 Flash, reports):** F12 Configure popover on TB/P&L/BS persisted per book; hide zero rows; TB column toggles including Net; TB Group-wise/Ledger-wise with `Alt+L`; common-size % on P&L/BS; pure tests + ReportPreferences backward compatibility. Owns ReportPreferencesStore, report ViewModels/pages, TreeTable, report helper files/tests.
- **C (DeepSeek V4.1 Flash, Data):** Incremental migration runner v1→v2 (`BookSession.OpenAsync` upgrades old books), `audit_notes` + `audit_events` schema, audit note/event services (ATT numbering, validation, no ledger impact), events written in posting/reversal/note transactions, Review scan data service using Core helpers, tests. Owns MigrationRunner/BookSession/migrations/new Audit files/tests.
- **D (Gemini Helium, design):** UX + implementation design for Audit UI (Ledger/Voucher/Daybook/palette/Settings log/Review scan) and F2/F3 normalization (Forex, cost centres, bill-by-bill, F11 Features) grounded in current code.

## Verification

- Full `dotnet test TheBook.sln`; Debug + Release builds of App; live smoke for F8/F9, Select Ledger/Enter, F12 popover/options, and legacy-book open migration.
