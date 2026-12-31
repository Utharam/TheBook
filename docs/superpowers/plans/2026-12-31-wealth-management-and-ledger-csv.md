# Wealth Management & Ledger CSV Sandbox Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add optional per-company Wealth Management (manual statements, continuous visualiser, rollover/credit calculators, mapped postings) and a fresh-per-upload Ledger CSV sandbox that reconciles strictly before atomic posting.

**Architecture:** Domain models live in `TheBook.Core/Wealth`; pure calculators in `TheBook.Reports/Wealth`; SQLite schema/repositories/import services in `TheBook.Data`; WinUI pages/dialogs in `TheBook.App`. Wealth tables and post-only import audit tables are additive in schema v7. CSV working sandbox is in-memory; only confirmed postings persist vouchers and a read-only import audit batch. Wealth posting uses explicit user-created ledger mappings and never creates ledgers or suspense accounts.

**Tech Stack:** .NET 10, C# 14, WinUI 3, CommunityToolkit.Mvvm, SQLite/Dapper, xUnit, System.Text.Json.

**Spec:** `docs/superpowers/specs/2026-12-31-wealth-management-and-ledger-csv-design.md`

## Global Constraints

- Wealth Management is an optional per-company F11 flag (`wealth_management_enabled`, default false); turning it off hides UI only and never deletes wealth data.
- Posted vouchers remain immutable; all wealth and CSV postings create normal balanced Journal vouchers through the existing posting layer; corrections are reversals/new entries.
- All monetary values are integer minor units; rates/quantities/FX use decimal with documented precision; no floating-point money math.
- Ledger CSV never creates ledgers, never posts from a mismatch, never keeps editable drafts, and requires explicit settlement of every potential duplicate.
- Wealth never auto-creates ledgers or implicit suspense accounts. A posting action requires every mapped ledger for that action to exist and be an active posting ledger; otherwise the item stays reference-only.
- CSV duplicates match by same date + same counter ledger + same signed amount (debit negative, credit positive); one-to-one line matching; explicit Skip/Post required.
- CSV balances: inclusive `[from..to]`; statement check `opening + all rows = closing`; projected book check `ledger balance before from + existing posted period entries + selected new rows = closing`; any mismatch hard-blocks posting with no override.
- Securities buy/sell fees may be multiple lines; purchase fees either capitalise or post to mapped fee ledger; sale fees expense; realization posts to mapped gain/loss ledger.
- Dividends: `gross = net + withholding`; receipt-only or declaration+receipt; withholding ledger user-mapped; zero withholding omits tax line; invalid/unmapped stays reference-only.
- Reference workbook and Narration Generator are formula references only; no real names/amounts/templates copied into code, tests, docs or sample data.
- All UI uses existing Utharam styles/brushes/fonts; keyboard-first; no schema changes outside migration v7; full suite green and Debug+Release App builds clean.

## Review Focus

- CSV re-upload / duplicate boundary: same-day identical rows, split counter-ledger existing vouchers, rows outside period, credit-normal ledger opening/closing signs.
- Rollover date edge cases: weekends/holidays, deleting intermediate rollover date with rate change, leap-year Actual/Actual, rounding minor units, optional additions/withdrawals timing.
- Credit facility boundary: drawdown/repayment same day, weekly/monthly/quarterly capitalisation anchors, month-end clamping, interest payments vs accrued, LTV cap and pledged-collateral double-count prevention.
- Wealth mapping gates: one missing ledger must keep action reference-only; no implicit balancing ledger; revaluation difference vs linked asset balance; dividend withholding > gross.
- Feature-off/encryption boundaries: flag off preserves all wealth data; encrypted `.ledger` carries wealth/import tables; backups/shares include `.ledger.auth`; CSV never writes temp plaintext outside chosen download.

---

### Task 1: Schema v7, wealth feature flag, F11 integration

**Files:**
- Create: `src/TheBook.Data/Migrations/007_wealth_and_import.sql`
- Modify: `src/TheBook.Data/MigrationRunner.cs`, `src/TheBook.Data/TheBook.Data.csproj`
- Modify: `src/TheBook.Core/BookFeatures.cs`, `src/TheBook.Data/Repositories/BookFeaturesRepository.cs`, `src/TheBook.App/Views/Dialogs/FeaturesDialog.xaml(.cs)`
- Tests: `tests/TheBook.Data.Tests/MigrationTests.cs`, `tests/TheBook.Data.Tests/BookFeaturesRepositoryTests.cs`

**Interfaces:**
- Produces `BookFeatures` appended optional property `bool WealthManagementEnabled = false`; DB column `book_features.wealth_management_enabled INTEGER NOT NULL DEFAULT 0`.
- Produces tables: `wealth_instruments`, `wealth_statements`, `wealth_positions`, `wealth_securities_transactions`, `wealth_transaction_fees`, `wealth_dividends`, `wealth_ledger_mappings`, `wealth_rollover_plans`, `wealth_rollover_rates`, `wealth_rollover_holidays`, `wealth_rollover_adjustments`, `wealth_credit_facilities`, `wealth_credit_rate_periods`, `wealth_credit_events`, `wealth_credit_ltv`, `wealth_facility_collateral`, `ledger_import_batches`, `ledger_import_rows`. Use `TEXT` IDs, `INTEGER` minor amounts, `TEXT` decimal/rate/quantity fields with documented fixed precision, ISO dates, FK indexes, `ON DELETE` safe constraints.
- `MigrationRunner.CurrentVersion = 7`.

- [ ] Write v6→v7 migration test opening a v6 fixture, applying, asserting all tables + default flag false and old features preserved; test feature repository save/read.
- [ ] Implement migration and model/repository/F11 toggle; flag off leaves data untouched.
- [ ] Run `dotnet test tests/TheBook.Data.Tests` + App build.
- [ ] Commit `feat(data): add wealth schema and per-book feature flag`.

### Task 2: Wealth domain models and repositories

**Files:**
- Create: `src/TheBook.Core/Wealth/WealthModels.cs`, `WealthAssetClass.cs`, `WealthLedgerRole.cs`
- Create: `src/TheBook.Data/Repositories/WealthRepository.cs`
- Tests: `tests/TheBook.Data.Tests/WealthRepositoryTests.cs`

**Interfaces:**
- Models: `WealthAssetClass { CashEquivalent, ShortTermDeposit, DailyRolloverDeposit, ManagedFund, Bond, Etf, Equity, Alternative, CreditFacility }`; `WealthLedgerRole { Asset, RevaluationGain, RevaluationLoss, DividendIncome, DividendReceivable, WithholdingTax, InterestIncome, InterestReceivable, CreditInterestExpense, CreditInterestPayable, Fees, RealizedGain, RealizedLoss, CashBank }`; records for instrument, statement, position, security transaction/fee line, dividend, mapping, rollover plan/rate/holiday/adjustment, credit facility/rate/event/ltv/collateral.
- `WealthRepository` CRUD methods for each aggregate, all scoped by session/book; mapping upsert by `(ScopeType, ScopeKey, Role)`, duplicate role upsert; list statements by date; snapshots with positions.
- Validation: active posting ledger IDs only for mappings; no ledger creation.

- [ ] Write repository tests (round trips, cascade/list, mapping upsert/reject group/inactive ledger, decimal precision).
- [ ] Implement models/repository; no UI yet.
- [ ] Run focused Data tests; commit `feat(wealth): add wealth models and repositories`.

### Task 3: Daily rollover calculator

**Files:**
- Create: `src/TheBook.Reports/Wealth/DailyRolloverCalculator.cs`
- Tests: `tests/TheBook.Reports.Tests/DailyRolloverCalculatorTests.cs`

**Interfaces:**
- `RolloverPlanInput(string Id, string BankLabel, long OpeningBalanceMinor, string Currency, DateOnly StartDate, DateOnly EndDate, DayCountConvention Convention, IReadOnlyList<DateOnly> Holidays, IReadOnlyList<RolloverRate> Rates, IReadOnlyList<RolloverAdjustment> Adjustments)`
- `DailyRolloverCalculator.GeneratePlan(input)` returns working dates, periods (`FromDate`, `ToDate`, `CalendarDays`, `OpeningMinor`, `RatePercent`, `InterestMinor`, `ClosingMinor`, `RateChanged`, `NextRate`), and preview entries A (interest capitalisation) and B (rate-change rollover). Calendar days = `ToDate.DayNumber - FromDate.DayNumber`; rate keyed by period start date; rounding per period `MidpointRounding.AwayFromZero`; optional adjustments applied after that date’s capitalisation before next period.
- `GenerateNarrations(plan, templateSet, options)` with generic The Book defaults and placeholder substitution.

- [ ] Write failing tests: weekend/holiday working dates, Fri→Mon 3 days, Actual/360/365/Actual leap, rate keyed to start date, deleting middle date merges/uses preceding rate, rate-change Entry A/B shape, adjustment timing, rounding, narration placeholders.
- [ ] Implement pure calculator.
- [ ] Run Reports tests; commit `feat(wealth): add daily rollover calculator`.

### Task 4: Credit facility calculator

**Files:**
- Create: `src/TheBook.Reports/Wealth/CreditFacilityCalculator.cs`
- Tests: `tests/TheBook.Reports.Tests/CreditFacilityCalculatorTests.cs`

**Interfaces:**
- `CreditFacilityInput(...)` approved limit, currency, compounding `Daily|Weekly|Monthly|Quarterly`, anchor date/weekday, day count, effective-dated rate periods, events (`Drawdown`, `Repayment`, `InterestPayment`, `Fee`), LTV map and pledged collateral values.
- `EvaluateCollateral(...)` returns eligible NAV by class, eligible credit = min(limit, Σ value × LTV) (cash 100% if eligible), utilised = principal + accrued interest, available = eligible − utilised.
- `BuildSchedule(from,to)` returns daily rows (`Date`, `OpeningPrincipalMinor`, `AccruedInterestMinor`, `RatePercent`, `InterestMinor`, `CapitalisedMinor`, `PaymentMinor`, `ClosingPrincipalMinor`, `OutstandingMinor`) and annual/biweekly/etc summaries; weekly anchor configurable (default loan start), monthly same day-of-month clamp, quarterly every three months.

- [ ] Write failing tests for LTV cap, pledged collateral double-count rejection, daily accrual, compounding frequencies/anchors/month-end, payments/fees, outstanding incl. accrued.
- [ ] Implement pure calculator + validation.
- [ ] Run Reports tests; commit `feat(wealth): add credit facility calculator`.

### Task 5: Ledger CSV template, parser, matcher and reconciliation engine

**Files:**
- Create: `src/TheBook.Core/LedgerImport/LedgerCsvModels.cs`, `LedgerCsvTemplate.cs`, `LedgerCsvMatcher.cs`, `LedgerCsvReconciler.cs`
- Tests: `tests/TheBook.Core.Tests/LedgerCsvTests.cs` (or Data tests for parser if using existing `CsvParser`; keep pure logic in Core)

**Interfaces:**
- Template metadata: ledger code/name/id, period from/to, `#` instruction lines, columns `Date,Reference,Narration,Debit,Credit,CounterLedger,Action` (`auto|post|skip`), no existing book rows. `LedgerCsvTemplate.Render(...)` and parser ignoring `#`/blank lines; rejects rows outside `[from..to]`, both/neither debit/credit, zero/negative, invalid date/amount, unknown action, missing counter ledger.
- Matcher: existing posted voucher lines projection `(voucherId,number,date,targetLedgerId,signedAmountMinor,counterLedgerIds[])`; potential duplicate when same date, target line signed amount equal, counter ledger present; one-to-one line consumption in row order; identical file rows counted separately (warning).
- Reconciler: signed convention debit negative/credit positive; `CheckStatement(openingSigned, rowsSigned, closingSigned)` and `CheckProjectedBook(bookOpeningSigned, existingPeriodEntriesSigned, selectedNewRowsSigned, closingSigned)` exact; returns list of discrepancies and blocks when unresolved duplicates/invalid rows.

- [ ] Write failing tests covering template render/parse round trip, comments/blank lines, period/amount validation, duplicate exact/date/counter/amount/split counter line/one-to-one counts, signed balances, exact mismatch, unresolved duplicate block.
- [ ] Implement pure components.
- [ ] Run Core tests; commit `feat(import): add ledger CSV template and reconciliation engine`.

### Task 6: Ledger CSV import service and posting/audit

**Files:**
- Create: `src/TheBook.Data/ImportExport/LedgerCsv/LedgerCsvImportService.cs`
- Modify: `src/TheBook.Data/PostingService.cs` only if a helper is needed for in-transaction Journal posting (prefer reuse existing `PostImportedInTransactionAsync` or equivalent verified signature)
- Tests: `tests/TheBook.Data.Tests/LedgerCsvImportServiceTests.cs`

**Interfaces:**
- `BuildTemplateAsync(session, ledgerId, from, to)`; `CreateSandboxAsync(session, ledgerId, from, to, csvText)` loads existing ledgers (active posting only; reject unknown/group/inactive), existing posted entries in period, matching statuses, current ledger balance as of day before from; never creates ledgers.
- `DownloadSandboxCsv(sandbox)` returns corrected CSV with metadata/actions.
- `PostAsync(session, sandbox, openingSigned, closingSigned)` revalidates fresh, checks both equations and duplicate settlement, posts one Journal voucher per selected row atomically in one transaction, writes `ledger_import_batches`/`ledger_import_rows` + audit event, returns posted/skipped counts/voucher IDs; any failure rolls back all.
- No draft tables; sandbox not persisted before posting.

- [ ] Write integration tests: missing ledger rejects, no ledger auto-created, duplicate skip/post-anyway, mismatch blocks and writes no voucher/batch, fresh sandbox on new upload discards previous, atomic rollback when one row fails, successful batch persisted read-only with voucher IDs/audit event, ledger-specific template round trip.
- [ ] Implement service; reuse existing CSV/amount parsing conventions and posting layer.
- [ ] Run Data tests; commit `feat(import): add ledger CSV sandbox posting service`.

### Task 7: Ledger CSV sandbox UI

**Files:**
- Create: `src/TheBook.App/Views/Dialogs/LedgerCsvImportPage.xaml(.cs)` or `LedgerCsvImportDialog.xaml(.cs)` + `src/TheBook.App/ViewModels/LedgerCsvImportViewModel.cs`
- Modify: `src/TheBook.App/Views/BookSettingsPage.xaml(.cs)` and/or Ledger page action; `AppHost.cs`; `LayoutProfile`/command catalog for shortcut hints if needed
- Tests: build/UI smoke checklist in `docs/testing/ledger-csv-sandbox-checklist.md`

**Interfaces:**
- UI flow: choose ledger + period → Download template → open/upload CSV → sandbox grid showing row status/action/existing match → settle potential duplicates → enter opening/closing (Dr/Cr side + amount) → reconciliation panel with statement/projected checks and discrepancy messages → Download corrected CSV → Confirm/Post enabled only when gate passes; closing warns unsaved sandbox discarded.
- Utharam visual language; accessible names; keyboard-friendly.

- [ ] Build ViewModel/service wiring; add page/action entry points and warnings.
- [ ] Write manual checklist covering template, fresh upload, mismatch download/re-upload, duplicate settle, missing ledger reject, post/audit.
- [ ] Build App; live smoke template/upload flow if possible; commit `feat(app): add ledger CSV sandbox UI`.

### Task 8: Wealth mapping and posting preview service

**Files:**
- Create: `src/TheBook.Data/Wealth/WealthPostingService.cs`
- Tests: `tests/TheBook.Data.Tests/WealthPostingServiceTests.cs`

**Interfaces:**
- `BuildPreview(session, action)` for:
  - Snapshot revaluation difference: asset ledger Dr/Cr vs mapped revaluation gain/loss ledger; only when asset ledger + relevant revaluation ledger mapped/active; no suspense.
  - Securities purchase: asset ledger Dr (gross plus capitalised fees or gross), expensed fee lines Dr mapped fee ledger, bank/cash Cr total; optional capitalise flag per fee line.
  - Securities sale: bank/cash Dr net (proceeds − fees), fee ledgers Dr, asset ledger Cr removed cost/value, realized gain/loss Cr/Dr mapped ledger; cost basis from tracked lots/weighted cost.
  - Dividend receipt-only / declaration+receipt with withholding (`Dr bank/cash net + Dr withholding tax = Cr dividend income gross`; declaration path uses dividend receivable); invalid/withholding>gross blocks.
  - Rollover Entry A/B and credit facility interest/payment/fee entries using mapped ledgers.
- Preview includes lines, mapping status (`Ready` / `ReferenceOnly` with missing roles); `PostAsync(session, preview)` only when Ready, atomic via posting layer, audit event; no ledgers auto-created.
- Tests synthetic only, no real reference names/values.

- [ ] Write tests for each action mapping success/missing mapping reference-only/no auto ledger, fees capitalize/expense, realized gain/loss, dividend withholding paths, rollover/credit entries, atomic failure rollback, immutable voucher.
- [ ] Implement service; commit `feat(wealth): add mapped posting preview service`.

### Task 9: Wealth workspace UI and timeline

**Files:**
- Create: `src/TheBook.App/Views/WealthPage.xaml(.cs)`, `src/TheBook.App/ViewModels/WealthViewModel.cs`, `src/TheBook.App/Controls/WealthTimelineChart.xaml(.cs)` (WinUI shapes/Canvas, no new chart package)
- Modify: `DashboardPage.xaml(.cs)` wealth tab state/entry; `ShellPage.xaml.cs`/`CommandDispatcher`/`CommandCatalog` navigation `Wealth`; `FeaturesDialog` already task 1
- Tests: `docs/testing/wealth-workspace-checklist.md` + any pure formatting tests

**Interfaces:**
- Workspace tabs/sections: Statements (snapshot editor positions by asset class, expected closing checksum), Instruments & mappings (create/edit instrument, map asset/revaluation/dividend/withholding/interest/fees/cash/realized ledgers), Transactions (buy/sell with fee lines, dividends with withholding), Daily rollover planner/calculator preview, Credit facility planner/collateral/schedule, Timeline chart + reconciliation status.
- F11 off: Dashboard Wealth tab shows off-state/F11 hint; on: opens Wealth workspace. All data preserved on off.
- Timeline: total net wealth (assets − credit facility outstanding) + per-class series; daily schedule values refine rollover/credit; securities carry forward last statement; statement checksum mismatch marked; chart accessible summary text.
- Preview/Post actions from Task 8; unmapped shows Reference only.

- [ ] Build ViewModel/pages/controls with existing Utharam styles and keyboard hooks.
- [ ] Add live checklist for feature toggle, snapshot, transactions, dividends, calculators, mappings, timeline, reference-only vs posted, encrypted book/backup.
- [ ] Build App Debug/Release; commit `feat(app): add Wealth Management workspace and timeline`.

### Task 10: Integration, backup/export, documentation and final verification

**Files:**
- Modify: `src/TheBook.Data/ImportExport/JsonExporter.cs` (wealth data export, SchemaVersion increment as appropriate), backup/encryption coverage if needed; `README.md`, `docs/ROADMAP.md`, `docs/agent-mcp.md` if read-only tool scope untouched; add `docs/testing/...` checklists
- Tests: encryption/backup round-trip with wealth + posted import audit rows; feature-off preservation; regression suite.

- [ ] Verify encrypted `.ledger` with wealth records and import batches opens only with password, backup/share sidecar works, JSON export includes wealth tables without leaking plaintext beyond requested export.
- [ ] Ensure Agent/MCP v1 remains read-only and no mutation tools added.
- [ ] Update README/ROADMAP for shipped Wealth Management + Ledger CSV Sandbox and remaining backlog.
- [ ] Run full `dotnet test TheBook.sln`, App Debug + Release builds, live keyboard smoke; commit `docs(wealth): record verification and docs`.

## Recommended order & dependencies

1 → 2 → 3/4 (parallel-safe after 2) → 5 → 6 → 7; 8 after 2/3/4; 9 after 1/2/3/4/8; 10 last. Tasks 3, 4, 5 are pure and can run in parallel; Tasks 6 and 8 both depend on Task 2/5.
