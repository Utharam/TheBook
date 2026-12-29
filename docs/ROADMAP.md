# The Book — Product Roadmap (Audit-Backed Books, Reports & Scrutiny)

**Date:** 2026-12-26  
**Baseline:** app `main` @ `6b8dcba`; research docs @ `93ce851`  
**Inputs:**
- [TallyPrime report options research](research/tally-reports-options-2026-12-26.md)
- [FlowBook adaptation review](research/flowbook-adaptation-2026-12-26.md)
- [Keyboard-first UI audit](research/ui-audit-keyboard-first-2026-12-25.md)

## 1. Direction

The Book is a personal, offline, native Windows double-entry accounting app (WinUI 3, .NET 10, SQLite, Utharam branding). The next body of work makes the books **audit-backed by default** — every unusual pattern, stopped recurring item, or closed-period decision can be explained without changing the numbers — and brings the reports closer to the practical power of TallyPrime without copying its chrome or turning The Book into an ERP.

**Already shipped (not repeated below):** voucher workspace, keyboard-first navigation and focus restoration, TreeTable keyboard grid, TB/P&L/BS drill-down, SmartDateBox, inline AccountComboPicker, amount arithmetic, Tally XML import/export, Phase 1/2/3 audit items.

### Principles

1. **Ledger integrity first** — posted vouchers stay immutable; audit notes/events are append-only and never touch balances.
2. **Accounting-only scope** — no inventory module; stock is handled as a normal ledger account if needed.
3. **Keyboard-first** — every new action has a discoverable shortcut or is reachable from the keyboard; never shadow global keys (`F4–F7` are new entries, `F5` is New Payment).
4. **Calm Utharam UI** — emerald branding, quiet toolbars, progressive disclosure (`F12` popover, option chips) instead of a wall of toggles.
5. **Adapt, don't copy** — FlowBook is proprietary; use its ideas/patterns only. Tally is interaction inspiration, not visual chrome.
6. **Explain, don't hide** — reports can hide zero rows by default/option, but totals and audit traces remain transparent.

## 2. Inventory decision — accounting-only

**Decision:** The Book does not add an inventory/stock module now. Inventory remains an *accounting option*: a user can create a `Stock-in-Hand` / `Inventory` asset ledger and post opening/closing stock or COGS adjustments through normal journals.

**Why this is justifiable**
- Double-entry accounting, Trial Balance, P&L and Balance Sheet are complete without item quantities or valuation layers.
- TallyPrime itself treats inventory as optional; stock valuation methods, godown-wise stock and stock summaries are only meaningful once inventory masters/vouchers exist.
- An inventory module pulls in item masters, units, batches, godowns, FIFO/weighted-average valuation, COGS posting, returns, negative-stock checks and statutory expectations — a project, not a report toggle.
- Skipping inventory-dependent report options (stock valuation methods, closing-stock overrides) avoids dead UI.

**Boundary**
- No item-level inventory fields or stock registers in The Book.
- Tally import/export stays at the accounting-voucher level; do not promise item-level inventory parity.
- An audit note may record "closing stock verified at …", but it is not a stock register.
- Revisit only if the target user shifts to trading/retail with COGS/GST needs.

## 3. Audit-backed by default (native The Book design)

FlowBook implements non-financial entries as a zero-line journal entry (`is_non_financial = 1`, `ATT-…` number, balance checks bypassed, excluded from balances, reversal blocked, backup-aware). For The Book we adopt the **purpose** but use a cleaner record type so posted vouchers and report aggregates stay simple.

### 3.1 Audit notes / attestations (`ATT-YYYY-####`)

A separate append-only record explaining why something happened or that a balance was verified.

Suggested table `audit_notes`:
- `id`, `number` (`ATT-YYYY-####`, own sequence per book/FY), `date`
- `account_id` (nullable), `voucher_id` (nullable), `flow_run_id` (nullable)
- `reason` — `recurring_stopped`, `pattern_change`, `balance_verified`, `closing_check`, `other`
- `narrative`, `created_at`
- No `journal_lines`, no ledger impact.

Rules:
- Excluded from TB/P&L/BS by construction (reports read voucher lines only); included in backup/JSON export.
- Immutable/append-only: corrections are follow-up notes, never silent edits; no reversal needed.
- A note date is subject to the lock-date rule when that exists.
- Shown on the Ledger account timeline, voucher view, Daybook (Notes filter), and an Audit Log view in Settings.

### 3.2 Audit event log (`audit_events`)

Append-only system trail written in the same transaction as the mutation: voucher posted/reversed, audit note added, account edited/deactivated, flow posted, Tally import/export, backup/restore, lock-date change. Read-only viewer under Settings; included in backups.

### 3.3 On-demand Review scan

No background daemon. A local "Review" action (Home or a dedicated review section) scans recent history for prompts:
- **Dormant/dormant-ish account** — no postings in the last N days (default 45), e.g. bank/asset accounts.
- **Recurring item stopped** — an account had regular monthly/periodic postings and the expected one is missing.
- **Sudden change in pattern** — a posting or monthly total deviates significantly from its trailing median.
- **Period close check** — unreconciled/unverified accounts before closing a period.

Each finding offers **Record attestation** (pre-fills account/date/reason, opens the audit-note editor) or **Dismiss**. Nothing posts to the ledger automatically.

### 3.4 Scope notes

- Keep non-financial notes out of the `vouchers` table; they are not zero-value double-entry vouchers.
- If a future API/MCP integration is added, use FlowBook's snapshot-hash approval pattern only as a design reference (not now).

## 4. Familiar Layout (Tally-compatible interaction mode)

**Decision:** offer an optional, **per-user** layout profile:

- **Utharam** (default) — the current calm voucher-sheet / report design.
- **Familiar** — Tally-compatible keyboard rhythm and screen skeleton, rendered entirely in Utharam visual language (emerald, paper/surface tokens, Plus Jakarta Sans / JetBrains Mono, native WinUI controls). **Never** copy Tally chrome, colors, density or visual styling.

Settings live under **Settings → Appearance** ("Familiar layout (Tally-style keyboard)") with a command-palette toggle; switching layout never changes accounting data or reports.

### 4.1 What changes in Familiar mode

- **Gateway-style Home:** grouped command sheet (Transactions / Masters / Reports / Utilities) with visible F-key hints.
- **Voucher entry:** compact single-screen flow with familiar field order and key rhythm, narration at the bottom; existing inline `AccountComboPicker`, `SmartDateBox`, arithmetic amounts and immutable posting stay underneath.
- **Voucher type keys:** F4 Contra, F5 Payment, F6 Receipt, F7 Journal, F8 Sales, F9 Purchase (accounting-only, no inventory).
- **Reports:** `F12` Configure, `Ctrl+F` Find, `Alt+F1` Detailed/Condensed (expand/collapse all), `Alt+F2` period/as-of, `Ctrl+E` export, `[` / `]` stepping, PgUp/PgDn.
- **Shortcut profile:** all bindings resolve through a central layout/shortcut service rather than being hard-coded per page. Non-conflicting extras (`Alt+G`, `Ctrl+K`, `Alt+1–8`, `F1`) remain available and appear in the F1 shortcut sheet.
- **Visual guardrail:** layout familiarity only — Utharam surfaces and typography always win.

### 4.2 Feature normalization required for credibility

| Feature | Scope | Notes |
|---|---|---|
| **F8 Sales / F9 Purchase** | Accounting-only vouchers (party + Sales/Purchase ledger; no inventory, no GST); reuse draft editor & posting invariants | Needed for F-key muscle memory; add to manual entry types and report coverage |
| **Forex enable** (`F11 Features`) | Base vs foreign currency/rate per line, conversion to book currency, rounding/FX gain-loss policy, base-currency reports; report translation columns later | `voucher_lines.currency_code` / `fx_rate` columns already exist; Tally import currently drops foreign-currency detail |
| **Cost centres** (`F11 Features`) | Cost centre/category masters, line allocation/splits, cost-centre reports | New tables; optional per-book feature flag |
| **Bill-by-bill** (`F11 Features`) | Bill references (New Ref / Against Ref / On Account), allocations, outstanding/ageing reports | Larger sub-ledger; later phase |
| **F11 Features / F12 Configure** | Per-book feature flags hide/show UI; turning a flag off hides, never deletes; inventory shown as out of scope | Report `F12` options reuse roadmap report configuration |

### 4.3 Familiar Layout phases

- **F1 — Interaction shell:** `LayoutMode` service + setting + shortcut routing + Gateway home + familiar voucher-entry skeleton + report key contract.
- **F2 — Accounting normalization I:** F8/F9 accounting-only Sales/Purchase, Forex enable, Cost Centres, F11/F12 feature/config dialogs.
- **F3 — Accounting normalization II:** Bill-by-bill details + outstanding/ageing; report shaping/comparisons from the main roadmap.
- **F4 — Polish:** saved views, shortcut cheat-sheet parity, optional compact density.

### 4.4 Personalized Reports module (provision only)

No custom report builder in this round — **only reserve the provision**:

- Keep report services returning structured datasets/contracts that a future report-definition engine can query; avoid coupling presentation to a single hard-coded table or export format.
- Reserve a future **"Personalized Reports"** module: user-defined column / filter / group / sort / total definitions over accounts, vouchers, tags, cost centres and audit notes; saved per book; exportable; keyboard-friendly and editable via a future `F12`-style definition sheet.
- Add navigation/roadmap placeholder only; no schema or UI commitment until that module is scoped.

## 5. Item catalogue (audit-backed, reports & scrutiny)

Sources: **T** = TallyPrime report research; **F** = FlowBook review; **B** = both.

### Phase 1 — Audit-backed foundation & quick wins

| ID | Item | Source | Why / acceptance |
|---|---|---|---|
| P1-1 | Audit notes/attestations (`ATT-` + `audit_notes`) | F + user idea | Create/view notes from Ledger, voucher view, Daybook, palette. No ledger effect; reports/summaries unchanged; backup/export includes them. |
| P1-2 | Audit event log + Settings viewer | F B10 | Posting, reversal, note add, account edit, import/export and backup write one event; read-only list. |
| P1-3 | On-demand Review scan | F B7 + T | Dormant account / missing recurring / sudden variance prompts; Record attestation or Dismiss; nothing auto-posts. |
| P1-4 | Hide zero-balance / zero-activity rows | T | Option (persist per book); dramatically trims empty/dormant accounts; totals unchanged. |
| P1-5 | In-report Find (`Ctrl+F`) + sorting | T | Find bar filters visible rows (preserve ancestors), `Esc` clears/closes; sort Default / Name A–Z / Z–A / Amount ↓ / ↑. Closes the `F1` hint gap. |
| P1-6 | Report correctness bundle | T | (a) synthetic BS rows (`Current year earnings`, `Retained earnings (prior years)`) do not open a bogus Ledger — route to P&L or ignore; (b) `Ctrl+E` opens Export flyout on TB/P&L/BS; (c) collapse empty `ErrorText`; (d) dark-mode `Unbalanced` badge uses a proper foreground token; (e) totals row aligned under numeric columns; (f) `Alt+F1` expand/collapse all persisted via `ToggleCommand`/preferences. |
| P1-7 | CSV formula-injection neutralization + UTF-8 BOM | F A1 | Escape cells starting with `= + - @`, tab, CR; BOM for `.csv` exports so Excel opens Indian-formatted amounts/Unicode correctly. |
| P1-8 | Actionable variance message | F A2 | Name magnitude and short side: "Credits are short by 1,000.00 — add to a Credit line or reduce Debit." |
| P1-9 | Compact Posting Context Bar | F A3 | Single-line strip on entry forms with active book, base currency, period/lock status. |
| P1-10 | Empty/error state convention | F A5 | Every empty state has a plain-language hint and one primary action; consistent with Daybook's "Show all time". |
| P1-11 | 3-persona review rubric | F A7 | Accountant / code guardian / first-time-user checklists in `docs/testing/`. |

**Suggested first build slice:** P1-1 → P1-3 → P1-2 (audit core), then P1-4 → P1-6 → P1-7 → P1-8 → P1-9. P1-5, P1-10, P1-11 can follow immediately.

### Phase 2 — Report shaping & scrutiny

| ID | Item | Source | Why / notes |
|---|---|---|---|
| P2-1 | `F12` Configure popover persisted per book | T | One compact options panel with active-option chips; `F12` opens it, `Esc` closes. Store option records in `ReportPreferencesStore` with defaults for old JSON. |
| P2-2 | TB column modes + `Net Transactions` | T | Toggle Opening / Period Dr-Cr / Net / Closing; `TreeTable` must rebuild columns cleanly. |
| P2-3 | Group-wise vs flat Ledger-wise TB | T | `Alt+L` (do not use `F5` — global New Payment). |
| P2-4 | Sorting modes in reports | T | Default, Name A–Z/Z–A, Amount ↓/↑; never reorder BS sections or push synthetic rows above groups unintentionally. |
| P2-5 | Common-size `%` column | T | `% of Revenue` on P&L, `% of Total Assets` on BS (with `—` when denominator is zero). |
| P2-6 | Counter-Ledger column (`+N split`) in Ledger | F A4 | Show opposite account(s) on each statement row, jumpable from keyboard. |
| P2-7 | Related Ledgers strip (navigation-only) | F B2 | User-defined account links (e.g. property ↔ rent ↔ maintenance ↔ deposit), zero balance impact; strongest personal-accounting idea from FlowBook. |
| P2-8 | On-the-fly account creation from picker | F B6 | Zero-match in `AccountComboPicker` offers Create account via `AccountEditorDialog`. |
| P2-9 | Period stepping `[` / `]` + BS date presets | T | End of last month / last FY / today; step active month/FY/custom window. |
| P2-10 | Account scrutiny checklist/notes | F B7 | Fold into audit notes or a small per-account checklist shown on Ledger. |

### Phase 3 — Deeper analysis & reconciliation

| ID | Item | Source | Why / notes |
|---|---|---|---|
| P3-1 | Comparative columns `Current / Prior / Δ / Δ%` | T | P&L, BS, TB; merge rows by account from a master account union; guard divide-by-zero with `—`. |
| P3-2 | Auto-Column (Monthly / Quarterly) | T | Start with P&L; batch single grouped query for 12 monthly columns if performance requires. |
| P3-3 | Closed-period `lock_date` barrier | F B1 | Blocks posting/reversal on or before lock date with clear message; gate audit-note dates too. |
| P3-4 | Bank Reconciliation Statement + cleared flags | F B3 | Per-line cleared/cleared-date, reconciled-date monotonic barrier, unpresented/uncleared tie-out to bank balance. |
| P3-5 | Smart bank CSV importer | F B4 | Validated import with `#` metadata template, date parsing, closing-balance check, atomic posting. |
| P3-6 | `#Tag` dimension on voucher lines | F B5 | Exact tag filtering (`json_each`/join table, never `LIKE` substrings); mini P&L/BS by tag. |
| P3-7 | Saved Views in Go To | T | Named report configuration + period once `F12` options exist. |
| P3-8 | Read-only multi-book comparison | F B9 | Open 2–3 `.ledger` files read-only and compare BS/P&L/TB side by side; never merge databases. |
| P3-9 | Working Capital / Gross Profit / simple ratios | T | Only after optional account classification metadata (`Current/NonCurrent`, `Direct/Indirect`); do not guess from names. |
| P3-10 | Ledger inline voucher peek | F B8 | Quick preview from a statement row without leaving the Ledger; posted vouchers remain immutable (no inline narration edit). |

### Phase 4 — Report backlog (later / optional)

- Horizontal T-format statements for wide screens.
- Scale factor (Thousands / Lakhs / Millions).
- `#Tag` mini-financials dashboards and saved tag filters.
- JSON exports for P&L/BS (TB already has JSON).
- Optional approval/token flow if a local MCP/assistant integration is ever added.

### Phase 5 — Wealth Management (provision only; later phase)

**Current provision:** a **Wealth management — Coming soon** tab on the Dashboard. It is informational only; no schema, ledger postings or portfolio data are collected yet.

**Scope when built:** offline portfolio subledger and statement reconciler for a personal book, not a trading platform:
- **Asset classes:** short-term deposits, daily rollover deposits, managed funds (BlackRock-style), bonds, ETFs, equities.
- **Asset register:** identifier, class, currency, quantity, cost basis, custodian/provider, linked investment and income ledgers, valuation policy.
- **Manual period-end valuations:** quantity, price and FX snapshot; preview a valuation run and post one controlled, reversible revaluation journal per run.
- **Accounting policy:** default **FVTPL** — unrealised fair-value changes through P&L (Indirect Income/Expense). An optional **FVOCI** election needs a separate OCI / Revaluation Reserve presentation; it must not be mixed into Owner's Capital. **FX revaluation** applies only to monetary items (foreign cash, bank balances, deposits, receivables/payables), never on top of fair-valued non-monetary investments, to avoid double counting.
- **Dividend workflow:** gross dividend, withholding tax and net receipt, with optional dividend receivable.
- **Statement reconciler:** compare custodian statement snapshots (positions and values) with the book by asset, class and currency; adjustments post only after explicit confirmation. Snapshots are append-only.
- **Dashboard panel:** total wealth, allocation by asset class, unrealised/realised gains, dividends YTD and currency exposure.
- **Boundaries:** no live market prices, broker feeds, brokerage execution, inventory module or statutory tax engine. Feature hidden behind a per-book F11 flag like other optional modules.

## 6. Skip / do not build (now or at all)

- **Inventory/stock module** (item masters, godowns, batches, FIFO/LIFO/weighted-average valuation, stock summary, COGS automation) — accounting-only option instead.
- GST/TDS/TCS/PAN/statutory/exchange menus, branches/divisions, report FX translation/revaluation columns, cross-company Tally-style comparison. (Base-currency Forex entry and Cost Centres are in Familiar Layout §4.2; bill-by-bill is deferred to F3.)
- Post-dated / memorandum / optional / scenario vouchers; "Profit or Loss both as Liability"; Tally blue/yellow chrome and print-setup labyrinth.
- FlowBook's floating-point money, auth/RBAC/web stack, single multi-company SQLite DB, materialized account `path`, governance/cap table, invoicing/tax engine, intercompany mirroring, inline editing of posted narrations, `window.alert/confirm`.

## 7. Keyboard budget (no conflicts)

| Key | Action | Scope |
|---|---|---|
| `F4` | New Contra | Global (Utharam + Familiar) |
| `F5` | New Payment | Global (Utharam + Familiar) |
| `F6` | New Receipt | Global (Utharam + Familiar) |
| `F7` | New Journal | Global (Utharam + Familiar) |
| `F8` / `F9` | New Sales / Purchase (accounting-only) | Familiar layout (F2 phase) |
| `F11` | Features (per-book feature flags) | Familiar layout |
| `F12` | Configure (report options / features popover) | TB / P&L / BS; Familiar F11/F12 dialogs |
| `Alt+L` | Toggle Group-wise / Ledger-wise | Trial Balance (avoid `F5`) |
| `Ctrl+F` | Toggle/focus Find bar | TB / P&L / BS (matches `F1` sheet) |
| `Alt+F1` | Detailed / Condensed (Expand All / Collapse All, persisted) | Reports / TreeTable |
| `Alt+F2` | Period / as-of date | Reports |
| `[` / `]` | Step period backward / forward | Reports when focus is not in a text input |
| `Ctrl+E` | Open Export flyout | TB / P&L / BS |
| `Ctrl+L` | Save View (Phase 3) | Reports |
| `Enter` | Drill leaf → Ledger; synthetic earnings → P&L; never synthetic GUID ledger | Reports |
| `Esc` | Clear/close Find before leaving page; otherwise back | Reports |
| `F1` | Shortcut sheet | Global |
| `Alt+G` / `Ctrl+K` | Go To / command palette | Global |
| `Alt+1–8` | Jump to left-rail destination | Global |

## 8. Open decisions to confirm while building

1. Audit note prefix: `ATT-YYYY-####` (FlowBook) vs `AN-YYYY-####`. Default: `ATT-` for attestation/audit trail.
2. Should zero-balance hiding default to on for imported/legacy books or remain an opt-in toggle? Default suggestion: visible option, remembered per book.
3. Review scan thresholds: dormancy 45 days, recurring window 3 months, variance threshold (e.g. ±40% from trailing median) — make constants/configurable later.
4. Whether audit notes appear on voucher print/PDF exports or only in the app/JSON backup initially. Default: in-app and backup first.

## 9. Verification expectations

- Unit tests for every new pure helper (CSV escaping/BOM, variance copy, sort/filter/column shaping, audit-note numbering, review-scan heuristics, lock-date guard, comparative math).
- Live WinUI smoke for keyboard paths and focus restoration on TB/P&L/BS, audit-note creation from Ledger/Daybook/palette, `F12` popover, `Ctrl+E`, `Ctrl+F`, and backup round-trip including audit notes/events.
- No test mutations left in `Venkateshwara Traders.ledger`; restore theme and report preferences after runs.

## 10. Next phase — beta queue (not yet built)

**Shipped beta foundation:** optional per-book encryption + admin login (`BookSecurityStore`, SQLCipher 4 via SQLite3 Multiple Ciphers, `.ledger.auth` envelope, protected login, encrypted backups/copies, in-memory profile), **About The Book** on the Dashboard and Go To palette, and PolyForm Noncommercial 1.0.0 licence. Wealth Management remains a Dashboard provision only.

**Next step (in user priority order):**
1. **Reports** — comparative columns (`Current / Prior / Δ / Δ%`), Auto-Column monthly/quarterly, horizontal T-format, scale factor, JSON P&L/BS exports; finish the existing report backlog.
2. **Tags** — `#Tag` dimension on voucher lines, exact tag filtering, mini P&L/BS by tag, tag dashboards/saved filters. User has high hopes; design tags carefully before building.
3. **Banking + smart CSV import** — bank reconciliation with cleared flags and a validated smart bank CSV importer with closing-balance check and atomic posting.

**Deferred after these / post-beta:**
- Detailed **UI/UX and codebase audit** (agreed to wait until after the beta feature set).
- Full **multi-profile management** UI (additional profiles, roles/permissions, password change) on the existing envelope architecture.
- **Wealth Management** full module (asset register, manual valuations, revaluation runs, dividends, statement reconciler, F11 flag, Dashboard panel); no live prices or brokerage.
- **Personalized Reports** builder (provision only today).
- Closed-period `lock_date`, read-only multi-book comparison, ledger inline voucher peek, related ledgers, on-the-fly account creation.
- Tally XML mapping gaps (FX, cost-centre and bill-allocation detail).
- Decide whether the first public build is versioned/labelled **beta** once the next-step features are in.
