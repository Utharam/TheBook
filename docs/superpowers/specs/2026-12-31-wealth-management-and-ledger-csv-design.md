# Wealth Management & Ledger CSV Sandbox — Design

**Date:** 2026-12-31  
**Status:** Draft for builder check and human approval  
**Product:** The Book by Utharam

## 1. Intent

Add two connected capabilities:

1. **Wealth Management** — an optional, per-company workspace for manually recording, visualising and reconciling personal/business wealth across cash, deposits, funds, bonds, ETFs, equities, alternatives and credit facilities.
2. **Ledger CSV Sandbox** — a FlowBook-inspired spreadsheet upload workflow that stages a ledger statement in a temporary sandbox, reconciles it strictly, and only then posts balanced vouchers into the core book.

The Book remains an offline, local-first, double-entry ledger. Wealth Management is an optional per-company feature; it never forces postings into the book. Both features inherit book encryption and never bypass immutable-voucher rules.

## 2. Goals

- Enable/disable Wealth Management per company via `F11 Features`; flag is hide-only and never deletes wealth data.
- Manually enter wealth statement snapshots, month-end positions, transaction-based securities activity and daily events for rollover deposits/credit facilities.
- Plot a continuous wealth value timeline and asset-class breakdown across statement dates, with daily schedules refining the curve where inputs exist.
- Calculate daily-rollover-deposit schedules/narrations using the logic proven in the Narration Generator reference; calculate credit-line LTV/available limit and compounding schedules using the reference workbook concepts.
- Reconcile the wealth statement as a whole, optionally against linked bank/ledger accounts; preview explicit postings to individual ledgers or keep as cross-check only.
- Provide a ledger-agnostic CSV statement sandbox:
  - Download a ledger-specific template for a period, with directions and no existing entries.
  - Upload rows into a fresh sandbox.
  - Match potential duplicates to already-posted book entries by date + counter ledger + signed amount (including debit/credit side) and require an explicit Skip/Post decision.
  - Ask the accountant to enter statement opening and closing balances; verify exact reconciliation and projected ledger balance.
  - On any mismatch, disable posting; allow downloading the sandbox CSV for correction and uploading again as a fresh sandbox. No draft history is kept.
  - Post selected rows atomically only after confirmation.

## 3. Non-goals

- No PDF/Excel statement parsing in this phase; manual entry and CSV only.
- No live prices, broker feeds, custodian APIs, trading or execution.
- No automatic ledger creation from CSV or wealth statements. Missing/invalid ledgers reject validation until the user creates them in Chart of Accounts.
- No write/mutation expansion in Agent/MCP v1.
- No tax-lot, statutory capital-gains, GST/TDS, FVOCI/OCI/ECL machinery in this phase.
- No sample workbook data, names, balances or copied templates may enter code, tests, docs or sample data. Reference files are used only to understand calculation concepts.

## 4. Feature flag and placement

- Add an F11 feature flag `wealth_management_enabled` (default false) for each company book.
- Stored in the book's `book_features` table with all other flags and included in encryption/backups.
- Existing `Coming Soon` Dashboard Wealth tab becomes:
  - Feature off: off-state provision with "Enable in F11 Features" hint.
  - Feature on: entry to the Wealth workspace.
- Wealth tables live inside the company `.ledger` file so encryption/backup/portability apply automatically.
- Ledger CSV Sandbox is a core book feature available for any posting ledger (not gated by Wealth Management).

## 5. Wealth Management model

### 5.1 Asset classes

- Cash & cash equivalents
- Short-term deposits
- Daily rollover deposits
- Managed funds (e.g. money-market/asset-manager funds)
- Bonds
- ETFs
- Equities
- Alternative investments / other debt
- Credit facilities (liability/collateral view)

Currencies use the book's currency master. Statement totals roll up to the book base currency; no live FX feed. Entered FX rates are manual.

### 5.2 Instruments and statements

- **Wealth instrument master:** name, asset class, identifier/symbol, currency, institution/provider, optional linked ledger, optional linked bank ledger, valuation policy, active flag.
- **Wealth statement snapshot:** period start/end, statement date, opening value, closing value, notes. Positions are recorded as of statement date.
- **Month-end positions:** instrument, quantity, price, FX rate, value in native/base minor units, cost/value basis, optional ledger link.
- **Securities transactions:** buy/sell records with date, instrument, quantity, price, FX, narration/reference, and zero or more fee/commission lines (description, amount, optional ledger override). Purchase fees may be capitalised into cost or expensed via mapping; sale fees are expensed. Realized gain/loss and cost basis are shown from tracked lots/weighted cost. Month-end valuations remain the statement anchor; transactions explain movements and expenses.
- **Dividends:** gross dividend, withholding tax and net receipt, optional declaration/receivable date, linked instrument and ledgers (dividend income, withholding-tax asset/expense, dividend receivable, bank/cash).
- **Daily-event instruments:** daily rollover deposits and credit facilities store configuration plus date-based events; their schedules are computed deterministically and can feed the visual timeline.
- Posted core-book vouchers remain immutable; wealth records are editable/preview data until an explicit posting action is confirmed.

### 5.3 Visualiser

- Continuous timeline from earliest to latest wealth date across statements/daily schedules.
- Total wealth curve plus per-asset-class lines, toggles and a date/period selector in Utharam styling.
- For daily rollover deposits/credit facilities, daily computed balances refine the curve.
- Securities use statement valuations, carried forward between statement dates with clear markers; no invented market prices.
- Reconciliation/status markers show statement total, linked-ledger cross-check and unresolved differences.
- No new chart package required; implement a focused WinUI chart control using shapes/path geometry and keyboard-accessible data summary.

## 6. Calculators

### 6.1 Daily rollover deposits

Reuse the Narration Generator calculation logic, reimplemented in C# with integer/decimal-safe arithmetic:

- Working-day sequence from start/end excluding weekends and manually marked banking holidays; intermediate rollover days editable/deletable, merging adjacent periods.
- Opening balance, per-period floating annual rate, day-count convention: Actual/360 (default), Actual/365, Actual/Actual with leap-year denominator.
- `interest = openingBalance × rate% × days ÷ denominator`; closing = opening + interest; closing chains into the next period.
- Monetary rounding to book minor units per period, midpoint away from zero; document exact rounding in code/tests.
- Entry A (Interest Capitalization): Dr deposit ledger, Cr interest income ledger every period.
- Entry B (Deposit Rollover): only when the following period's rate changes: Dr new-rate deposit ledger, Cr old-rate deposit ledger.
- Configurable generic ledger names and narration templates with placeholders (bank, old/new rate, opening/interest/closing, days, dates, denominator); defaults authored fresh for The Book, not copied from the reference project.
- Preview schedule, generated entries and narration; optional explicit posting to linked ledgers; otherwise sandbox/reconciliation only.

### 6.2 Credit facilities

- Facility master: institution, currency, approved limit, LTV percentages by eligible collateral class (ETF/equity/other), benchmark rate/spread, compounding frequency (daily/weekly/monthly/quarterly), day-count basis, linked bank/ledger accounts.
- Collateral snapshot: eligible NAV/cash from wealth statements by class; eligible credit = min(approved limit, Σ eligible value × class LTV + eligible cash); utilized and available = eligible credit − utilized.
- Daily drawdown/repayment/interest events; interest accrues on daily outstanding balance, compounds per selected frequency, posted/displayed as schedule; rates manually entered, no external benchmark feed.
- Statement reconciliation compares projected facility balance/interest to entered statement values; explicit post/cross-check only.

## 7. Ledger CSV Sandbox

### 7.1 Template

Ledger-specific, period-specific CSV download containing:

- `#` comment/metadata lines (ignored by uploader, readable in Excel): ledger name/code/ID, period from/to, directions.
- Directions: upload complete statement including rows already entered manually; duplicates are detected by matching and must be settled; CSV never creates ledgers; mismatch means download/fix/re-upload.
- No existing book entries included.
- Header row and sample row. Columns:
  - Date (ISO `yyyy-MM-dd`)
  - Reference (optional)
  - Narration (optional)
  - Debit (optional)
  - Credit (optional)
  - Counter ledger (code/name/ID resolved against existing posting ledgers)
  - Action (`auto` default; `post`/`skip` optional user intent)
- Template reflects the target ledger and period; target ledger is implied by template metadata and validated again on upload.

### 7.2 Sandbox lifecycle

- Every upload creates a **fresh sandbox in memory**; no drafts are saved, and previous sandbox rows are discarded. Closing the sandbox loses it (warn user; offer CSV download).
- Sandbox can be downloaded back as a corrected CSV at any time; re-upload starts a fresh sandbox and revalidates everything.
- CSV parsing: reject malformed rows, bad dates, both/neither debit-credit, non-positive/zero amounts, unparseable values; support normal decimal strings; store amounts as integer minor units.
- Ledger validation: target ledger and every counter ledger must exist, be active posting ledgers (not groups). Never create ledgers from CSV; missing/invalid ledger rejects validation with clear row error.

### 7.3 Duplicate detection

- Potential duplicate when a CSV row matches an existing posted voucher line on the target ledger with:
  - same date,
  - same counter ledger,
  - same signed amount (debit/credit side against target ledger included).
- Reference/narration differences do not suppress a potential duplicate; show the matched existing voucher details.
- Matching is one-to-one; identical rows consume existing matches in order; extra rows remain new.
- Every potential duplicate requires an explicit choice: **Skip — use existing entry** or **Post anyway — separate transaction**. Default unresolved; posting blocked until settled.
- Within-file identical rows are shown as warnings and counted separately; they do not silently collapse.
- Only explicit `skip`/`post` actions are honored as user intent; automatic matching status is recalculated on every upload.

### 7.4 Reconciliation and posting gate

Accountant enters statement opening and closing balances. The sandbox shows:

- `statementOpening + allStatementRows = computedStatementClosing` vs entered statement closing (exact minor units).
- Projected target ledger balance = book opening balance at period start + existing posted entries in/near period + selected new rows; must equal entered closing.
- Unresolved duplicates or invalid rows block confirmation.
- Any mismatch keeps Post disabled; no override. User downloads corrected CSV and uploads again.
- On confirmation, selected new rows post atomically as balanced vouchers (Debit target ledger/Credit counter ledger, or reverse), in one SQLite transaction; skipped existing rows untouched.
- Retain a read-only posted import batch audit record (batch header + posted/skipped rows + voucher IDs + fingerprints) only after successful posting; no editable draft storage.
- Write audit event in same transaction.

## 8. Persistence and migrations

- One additive migration for wealth tables and ledger-import audit batch tables; schema version increments; existing books migrate safely.
- Wealth tables: instruments, statements, positions, securities transactions, daily rollover plans/rates/holidays, credit facilities/collateral/events; exact column/type design settled in implementation plan.
- Ledger import audit: posted import batches and rows only; working sandbox is memory-only.
- All money integer minor units; FX/quantity/rates decimal stored as text or fixed-scale integers with documented precision.
- Encryption, backup/share include new tables automatically; `.ledger.auth` remains unchanged.

## 9. UI and keyboard

- F11 Features dialog gains Wealth Management toggle with explanation.
- Dashboard Wealth tab enabled state shows workspace; off state explains F11 enablement.
- New Wealth workspace page(s): statements list, snapshot editor, instruments, daily rollover calculator, credit facility calculator, timeline chart; keyboard-first consistent with The Book, Esc back, F1 hints.
- Ledger CSV sandbox accessible from Ledger/Book Settings as "Import statement CSV…"; template download, upload, sandbox table, reconciliation panel, download corrected CSV, confirm/post button disabled until gate passes.
- Utharam visuals only; no Tally chrome; accessible names for rows and chart summary.

## 10. Testing expectations

- Pure calculator tests for daily rollover (holidays, working-day merging, all day-count conventions, leap year, chained balances, rate-change A/B entries, rounding, narration placeholders).
- Credit facility tests for LTV caps, available credit, daily balances, each compounding frequency, events and statement variance.
- Wealth repository/migration tests, snapshot/timeline math, encryption/backup inclusion.
- CSV parser/template round-trip tests; duplicate matching by date/counter/amount, one-to-one counts, skip/post, missing/invalid ledgers, balance mismatch hard block, fresh sandbox, atomic post/rollback, audit batch retention.
- No real reference names/values in tests; synthetic fixtures only.
- Live WinUI smoke for F11 toggle, wealth entry/timeline, CSV template/download/upload/sandbox/post path.

## 11. Phasing

1. Foundation: F11 flag, migration, wealth instruments/statements/positions/transactions, snapshot timeline, CSV ledger sandbox core (template, parsing, validation, posting, audit).
2. Calculators: daily rollover engine + UI; credit facility LTV and compounding + UI.
3. Integration: wealth reconciliation against linked ledgers, chart polish, backup/encryption verification, full smoke.

## 12. Builder-check resolutions (decided)

1. **Statement totals and timeline composition.** Statement closing value is **derived** from its positions/items (quantity × price × manual FX where relevant). The accountant-entered statement closing total is an expected/checksum value; a difference blocks confirmation/reconciliation and is shown explicitly. Total net wealth = asset values − credit-facility outstanding (principal + accrued interest); display gross assets, liabilities and net separately. Between statement dates: daily rollover/credit schedules supply their daily values; securities and other snapshot-only items carry forward the latest statement value; fees/receipts are transaction annotations that adjust cash/realized proceeds, not a separate value line unless they affect a balance.
2. **Ledger CSV equations.** All amounts are signed integer minor units in the book's convention: debit negative, credit positive. The UI accepts side + absolute amount (Dr/Cr) to avoid sign ambiguity. Period is inclusive `[from..to]`; rows outside the period are rejected.
   - Statement check: `enteredOpeningSigned + Σ(allStatementRowsSigned) = enteredClosingSigned`.
   - Projected book check: `bookOpeningSigned (ledger balance as of day before fromDate) + existingPostedEntriesInPeriodSigned + selectedNewRowsSigned = enteredClosingSigned`.
   - Existing entries are exactly posted lines on the target ledger dated within `[from..to]`.
3. **Wealth-to-book reconciliation.** Each instrument has one optional linked ledger (bank, deposit, investment or facility ledger as appropriate). Cross-check compares that ledger's signed balance at the statement date against the instrument's expected balance (normal side derived from class). No automatic valuation/revaluation posting and no implicit suspense/counterpart ledger. Explicit postings are limited to calculator-generated journals whose ledger mappings the user chooses (see open question 1).
4. **CSV voucher shape and duplicate matching.** Posting creates **one Journal voucher per posted CSV row** (target ledger line + counter ledger line), carrying date, reference and narration. A potential duplicate matches an existing voucher when the existing voucher has a line on the target ledger dated the same day with the same signed amount and at least one line on the chosen counter ledger. Matching is line-level and one-to-one; split/multi-line existing vouchers can match when these conditions hold, and the accountant can Skip or Post anyway. Skipped rows do not modify the existing voucher.
5. **References.** Narration Generator logic: `D:\Projects\Narration Generator` (`src/components/DailyRollover.vue`, `src/utils/helpers.js`). Workbook reference: `docs/Sample Data/Summary of Investments and Bank Bal 28.02.2026-BHJ.xlsx` — formula reference only; no names/values enter code, tests, docs or sample data. For daily rollover mechanics, the reference implementation is normative unless this spec explicitly differs; for credit facilities, the workbook's concepts (LTV, total O/S = principal + accrued interest) are reference, and this spec governs where it is more explicit.
6. **Daily rollover algorithm.** Rollover dates are working days (weekends + manually marked banking holidays excluded). A period runs from one working day to the next working day; `days` is the calendar-day difference between those dates (weekend/holiday days accrue interest). Rates are keyed to the period's start working day. Deleting an intermediate rollover day merges the span and uses the rate keyed to the preceding working day. `rateChanged` compares the current period rate with the following period's rate; Entry B posts only when they differ. Opening balance plus chained interest is the base case; optional principal additions/withdrawals dated on rollover dates are applied after that date's interest capitalization and before the next period (default none).
7. **Credit facility schedule.** Annual rate = benchmark + spread, effective-dated manually; no live benchmark feed. Day-count bases: Actual/360 (default), Actual/365, Actual/Actual. Interest accrues daily on outstanding principal + accrued interest after any prior capitalization; capitalization frequency is Daily, Weekly (anchor weekday configurable, default loan start weekday), Monthly (same day-of-month as anchor, month-end clamped) or Quarterly (every three months from anchor). Interest payments reduce accrued interest first; fees are separate events. Outstanding/utilised = principal + accrued interest. Drawdowns/repayments/interest payments/fees are dated events.
8. **Collateral.** Collateral is **explicitly pledged per facility** through facility-collateral rows referencing wealth positions/instruments; one position cannot be pledged beyond 100% across facilities, preventing double-counting. Facility LTV map defaults: ETF, Equity, Other (bonds/managed funds/alternatives default 0 unless configured), Cash 100% when eligible; credit available = min(approved limit, Σ eligible value × class LTV) − utilised. Each calculation uses the latest statement snapshot on or before the selected valuation date and displays the snapshot date; no silent stale-value assumption.

9. **Wealth ledger mappings and posting.** The user creates all required ledgers in Chart of Accounts first — Wealth never auto-creates ledgers. Each wealth instrument/class can map optional ledgers:
   - Asset/investment ledger (balance-sheet value/cross-check)
   - Revaluation gain ledger and revaluation loss ledger (P&L or reserve ledger chosen by the user)
   - Dividend/income ledger; dividend receivable and withholding-tax ledgers where used
   - Interest income ledger and accrued-interest receivable ledger
   - Credit-line interest expense/finance-cost ledger, accrued-interest payable ledger, fee/charge ledger
   - Securities fees/expense ledger and realized gain/loss ledgers where used

   A posting action is enabled only when every ledger required for that action is mapped and active. If required mappings are absent, the entry remains reference-only (visualised/reconciled, never posted) with a clear "Not mapped" hint linking to Chart of Accounts. Snapshot revaluation posting compares the latest confirmed statement value with the linked asset ledger balance/prior confirmed value and posts only the mapped difference; no imbalance/suspense account is ever inferred. All wealth postings are explicitly previewed and confirmed, atomic, immutable and audited; unmapped wealth data stays usable as a cross-check reference.

10. **Securities buy/sell postings.** The same mapping rule applies: user-created mapping ledgers, reference-only when unmapped, explicit preview/confirm, atomic immutable posting, no auto-created or suspense ledgers.
   - **Purchase:** gross purchase value + fee lines; each fee can be capitalised into the investment ledger value or posted to its mapped fee/expense ledger. Cash/bank ledger is credited for total paid. Required mappings: investment/asset ledger, cash/bank ledger, and a fee ledger for any expensed fee line. If fees are capitalised, cost basis includes them.
   - **Sale:** gross sale proceeds less fee lines; cash/bank ledger debited for net proceeds, fee lines debited to mapped fee/expense ledgers, investment/asset ledger credited for the cost/value removed, and realized gain or loss posted to the mapped realized gain/loss ledger. Required mappings: asset ledger, cash/bank ledger, fee ledger when fees exist, realized gain/loss ledger(s). No gain/loss plug or suspense account is inferred.
   - Multiple fee/commission lines are supported per transaction; each line can use the default mapped securities-fee ledger or an explicit ledger override.
11. **Dividend withholding tax.** Dividends record `gross = net receipt + withholding tax`. Posting requires mapped dividend income ledger, withholding-tax ledger (user chooses asset/receivable or expense according to recoverability) and bank/cash ledger; optional dividend receivable ledger for declaration then receipt.
   - **Receipt-only:** Dr bank/cash (net) + Dr withholding-tax ledger (tax) = Cr dividend income (gross). Zero withholding omits the tax line.
   - **With declaration + receipt:** declaration Dr dividend receivable / Cr dividend income (gross); receipt Dr bank/cash (net) + Dr withholding-tax ledger (tax) / Cr dividend receivable (gross).
   - If required ledgers are unmapped or withholding exceeds gross, the dividend remains reference-only and cannot post.

## 13. Open items left to implementation planning

- Exact table schemas and rounding/precision storage for quantities/rates.
- Whether wealth postings reuse the ledger CSV sandbox posting pipeline or a wealth-specific preview/post service.
- Chart control implementation details and responsive layout.
- Exact first-version scope split between wealth sandbox postings and ledger CSV import postings.
