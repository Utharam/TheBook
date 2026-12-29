# Audit-Backed UI, F2/F3 Normalization & Report Keys — Implementation Design

**Date:** 2026-12-30  
**Baseline:** `main` @ `31fb8c4` (worktree `t3/design-audit-backed-ui-f2-f3`)  
**Plan:** [`docs/superpowers/plans/2026-12-30-familiar-f2-reports-audit-backend.md`](../superpowers/plans/2026-12-30-familiar-f2-reports-audit-backend.md) (Workstream D)  
**Predecessors:** [`docs/ROADMAP.md`](../ROADMAP.md), [`docs/design/familiar-layout-2026-12-29.md`](familiar-layout-2026-12-29.md), [`docs/design/familiar-gateway-2026-12-29.md`](familiar-gateway-2026-12-29.md)  
**Scope:** Docs only — no source, tests, or `docs/ROADMAP.md` modified.

> **Notation:** Existing types, columns, and lines are cited verbatim from `31fb8c4`. Items owned by Workstream C are marked **`[WS-C]`**; new items proposed here are marked **`[PROPOSED]`**.

## Grounding & Guardrails (Current Code @ `31fb8c4`)

- **Utharam tokens only:** `TheBook.PaperBrush`, `TheBook.SurfaceBrush`, `TheBook.SurfaceAltBrush`, `TheBook.LineBrush`, `TheBook.InkBrush`, `TheBook.InkSecondaryBrush`, `TheBook.AccentFillBrush`, `TheBook.AccentInkBrush`, `TheBook.AccentSoftBrush`, `TheBook.DangerBrush`, `TheBook.WarningBrush`, `TheBook.SuccessBrush`, `TheBook.DisplayFontFamily`, `TheBook.MonoFontFamily`, `TheBook.IndexRowButtonStyle`, `TheBook.AccentButtonStyle`, `TheBook.KickerTextBlockStyle`. Never copy Tally visuals.
- **Immutability:** Posted vouchers stay immutable; audit notes/events are append-only with **zero ledger impact**. Never remove existing user options.
- **What already exists vs what changed since `familiar-layout-2026-12-29.md`:**
  - `src/TheBook.Core/Audit/*` is **already implemented**: `AuditNote`, `AuditNoteNumber` (`ATT-YYYY-####`, max `9999`/year), `AuditNoteValidator` (2000-char trimmed narrative, year must match date, `Guid.Empty` rejected), `AuditReason` / `AuditReasonCodes`, `ReviewFinding`, `ReviewFindingKind`, `ReviewScan`, `ReviewScanOptions` (defaults: 45d dormancy, 3m lookback / 2 min occurrences, ±40% variance over 3–6 trailing months), `AccountPosting`.
  - `GatewayPage`, `DashboardPage`, `RatioAnalysisPage`, `BookSettingsPage`, `BookSession.OpenReadOnlyAsync`, `TheBook.Agent`, `TheBook.Mcp` already exist.
  - `TrialBalancePage`, `ProfitAndLossPage`, `BalanceSheetPage` already wire `Alt+F1` (`ToggleExpandAll`) and `Ctrl+E` (export flyout). `LedgerPage` and `DaybookPage` already wire `Ctrl+F`.
  - `MigrationRunner.CurrentVersion` is still `1` (`001_initial.sql`); `BookSession.OpenAsync` still throws on `version < CurrentVersion` (`BookSession.cs:97-101`).
  - `BookSettingsPage.xaml.cs:37-39` has an inverted visibility check (`EmptyState.Visibility = _viewModel.IsBookOpen ? Visibility.Visible : Visibility.Collapsed;`) — fix while touching `BookSettingsPage` for Audit Log.
- **Migration version sequence (supersedes `familiar-layout-2026-12-29.md` §3.0):**
  - `v1` — `001_initial.sql` (existing, immutable)
  - `v2` — `002_audit_notes_and_events.sql` **`[WS-C]`** (`audit_notes`, `audit_events`)
  - `v3` — `003_book_features_fx_cost_centres.sql` **`[PROPOSED]`** (F2: `book_features`, `voucher_lines.fx_amount_minor`, `fx_scale`, `cost_categories`, `cost_centres`, `voucher_line_cost_allocations`)
  - `v4` — `004_bill_by_bill.sql` **`[PROPOSED]`** (F3: `accounts.is_bill_wise`, `bills`, `bill_allocations`)

---

## 1. Audit-Backed UI

### 1.1 Workstream C Backend Contract Assumed

Schema **`[WS-C]`** (`002_audit_notes_and_events.sql`, migration v2):
- `audit_notes`: `id TEXT PK`, `number TEXT UNIQUE` (`ATT-YYYY-####`), `date TEXT` (`yyyy-MM-dd`), `account_id TEXT NULL REFERENCES accounts(id)`, `voucher_id TEXT NULL REFERENCES vouchers(id)`, `flow_run_id TEXT NULL REFERENCES flow_runs(id)`, `reason TEXT` (snake_case from `AuditReasonCodes`), `narrative TEXT`, `created_at TEXT` (ISO 8601 `"O"`). No `voucher_lines`; excluded from TB/P&L/BS by construction.
- `audit_events`: `id TEXT PK`, `event_type TEXT`, `entity_type TEXT`, `entity_id TEXT NULL`, `summary TEXT`, `payload_json TEXT NULL`, `created_at TEXT`. Written inside the same transaction as posting, reversal, audit-note insert, account edit/deactivate, flow post, Tally import/export, backup, and later `F11` feature toggle / lock-date change.

Expected **`[WS-C]`** repository/service API consumed by the UI (align exact names when WS-C merges):
- `AuditNoteService.RecordAsync(AuditNoteDraft draft, CancellationToken ct)` — allocates `ATT-YYYY-####` via `AuditNoteNumber.Next(...)` inside `BEGIN IMMEDIATE`, validates via `AuditNoteValidator.Validate`, verifies optional `account_id`/`voucher_id`/`flow_run_id` exist, inserts `audit_notes` + `audit_events` (`audit_note_added`), returns `AuditNoteResult(bool Success, AuditNote? Note, IReadOnlyList<string> Errors)`.
- `AuditNoteRepository`: `GetByAccountAsync(Guid accountId, DateOnly? from, DateOnly? to)`, `GetByVoucherAsync(Guid voucherId)`, `GetInRangeAsync(DateOnly from, DateOnly to, AuditReason? reason, string? search)`, `GetAllAsync()`.
- `AuditEventRepository`: `QueryAsync(DateOnly? from, DateOnly? to, string? eventType, string? search, int limit = 200, int offset = 0)`.
- `ReviewScanService.ScanAsync(BookSession session, DateOnly asOf, ReviewScanOptions? options = null)` — loads active/all account IDs and `AccountPosting` rows from `voucher_lines`/`vouchers`, delegates to pure `TheBook.Core.Audit.ReviewScan.Scan(...)`.

> **Do not duplicate Core types:** UI uses existing `AuditNote`, `AuditReason`, `AuditReasonCodes.DisplayLabel`, `AuditNoteValidator.MaxNarrativeLength`, `ReviewFinding`, `ReviewFindingKind`, `ReviewScanOptions` directly.

### 1.2 Shared Dialog: `AuditNoteDialog` `[PROPOSED]`

Single reusable `ContentDialog` (`src/TheBook.App/Views/Dialogs/AuditNoteDialog.xaml` & `.cs`) invoked from every entry point:
- **Inputs:**
  - `Date` (`SmartDateBox`, defaults to prefill or today; respects future P3-3 `lock_date` when present).
  - `Reason` (`ComboBox` bound to all 5 `AuditReason` values using `AuditReasonCodes.DisplayLabel`).
  - `Account` (optional `AccountComboPicker`, prefilled when launched from Ledger or Review scan; clearable for general notes).
  - `Voucher` (optional selector / read-only badge when launched from Voucher Detail; when launched from Review scan it starts **blank** because `ReviewFinding` carries no `VoucherId` — user may optionally pick a recent voucher touching that account).
  - `Narrative` (multi-line `TextBox`, `MaxLength = AuditNoteValidator.MaxNarrativeLength`, live character counter, trimmed before submit).
- **Immutability notice (subtle `TheBook.HintTextBlockStyle`):** *"Audit notes are append-only (`ATT-YYYY-####`) and never affect balances. Corrections require a follow-up note."*
- **Keys:** `Ctrl+Enter` saves (if valid), `Esc` cancels (prompts discard only if narrative non-empty).
- **Result:** Returns saved `AuditNote` so caller refreshes its list immediately and shows confirmation `InfoBar` with the assigned `ATT-YYYY-####` number.

### 1.3 Entry Points & Flows

| Surface | View / ViewModel changes | Add flow | View flow |
|---|---|---|---|
| **Ledger account timeline** | `LedgerPage.xaml/.cs`, `LedgerViewModel.cs` | Toolbar button **`+ Audit note`** (enabled when `HasStatementAccount`; shortcut `Alt+N`). Prefills `AccountId = SelectedAccountItem.Account.Id`, `Date = today` (clamped inside custom window if appropriate). | Interleave `AuditNote` rows into `StatementTable` sorted by `Date` (after voucher rows on the same date) with `Type = "Note"`, `Number = ATT-YYYY-####`, `Narration = "[Reason] Narrative"`, muted `Debit`/`Credit`/`Balance` cells showing `"—"`, subtle `TheBook.InkSecondaryBrush` styling. Show filter toggle **`Show notes`** (default on, persisted later in `ReportPreferencesStore`). Selecting a note row opens read-only detail popover/dialog (never routes to `VoucherDetailPage`). |
| **Voucher detail** | `VoucherDetailPage.xaml/.cs`, `VoucherDetailViewModel.cs` | Sticky footer button **`Add note…`** (shortcut `Alt+N`). Prefills `VoucherId = Voucher.Id`, `AccountId = SelectedLine?.AccountId`, `Date = Voucher.Date`. | New **`AUDIT NOTES`** card beneath `NARRATION` (collapsed when empty or shows quiet *"No audit notes recorded."* with inline **`Add note…`** action). Each row shows `ATT-YYYY-####`, date, reason pill (`TheBook.AccentSoftBrush`), narrative, and timestamp. Zero edit/delete buttons. |
| **Daybook** | `DaybookPage.xaml/.cs`, `DaybookViewModel.cs` | Command button **`+ Note`** in filter bar (`Alt+N`, unprefilled general note or currently selected voucher's id if user chooses). | Extend `TypeLabels` with **`"Notes"`** (appended after `"Purchase"` at index `8`, keeping `0..7` intact for saved `DaybookType` prefs and `DaybookNavigationRequest`!). When `All types` or `Notes` is selected and `ShowNotes` is on, merge `AuditNote` rows via new `DaybookAuditNoteRow` template in `DaybookRowTemplateSelector` (same column widths `44/120/90/*/130/110/110`, `"—"` in Debit/Credit, no chevron, click opens read-only note dialog). |
| **Command palette (`Alt+G`)** | `CommandCatalog.cs`, `CommandDispatcher.cs`, `ShellPage.xaml.cs` | Add `audit.new-note` (`"Add audit note"`, `RequiresBook: true`), `audit.review` (`"Review scan"`, `RequiresBook: true`), `audit.log` (`"Audit log"`, `RequiresBook: true`). Selecting `audit.new-note` opens `AuditNoteDialog` directly over the active page without navigating away. | `audit.review` navigates to `ReviewScanPage`; `audit.log` navigates to `BookSettingsPage` scrolled to Audit Log section (or dedicated `AuditLogPage` if list grows — see §1.5). |
| **Book Settings — Audit Log** | `BookSettingsPage.xaml/.cs`, `BookSettingsViewModel.cs` | Link **`Add general note…`** above notes list. | Read-only **`Audit Log`** section (two tabs/pivots: **Audit Notes** & **Event Log**). *Fix existing inverted `EmptyState.Visibility` bug on `BookSettingsPage.xaml.cs:37-39` here.* |

### 1.4 On-Demand Review Scan UI (`ReviewScanPage`) `[PROPOSED]`

New page `src/TheBook.App/Views/ReviewScanPage.xaml/.cs` + `ReviewScanViewModel.cs`, reachable via:
- Palette (`Alt+G` → `"Review scan"`),
- Reports hub link (`ReportsPage.xaml`),
- Familiar Gateway (**only** once built — optional `E` under `Display More Reports` → `EXCEPTION` or link inside `DashboardPage`).
- No background daemon: scan runs only on click (**`Run scan`** / page entry with cached last result for the session).

**Controls:**
- Header: `As of` (`SmartDateBox`, defaults today), threshold summary pill (*"45d dormant · 3m recurring · ±40% variance"*), optional `Settings` flyout to tweak `ReviewScanOptions` for this run, **`Run scan`** button (`TheBook.AccentButtonStyle`), checkbox **`Show dismissed`**.
- Findings grouped by `ReviewFindingKind`: `DormantAccount`, `RecurringStopped`, `SuddenPatternChange`.
- Each finding card (`TheBook.SurfaceBrush`, 1px `TheBook.LineBrush`) displays:
  - Account code + name (clickable → drills to `LedgerPage` for that account),
  - Kind pill, `finding.Explanation`, supporting stats (`DaysSinceLastActivity`, `MonthlyOccurrenceCount`, or `LatestMonthTotalMinor` / `TrailingMedianMinor` / `VariancePercent` formatted via `Money`/`ReportFormatting`),
  - Primary action: **`Record attestation`** → opens `AuditNoteDialog` prefilled with:
    - `AccountId = finding.AccountId`
    - `VoucherId = null` *(because `ReviewFinding` does not identify a single voucher; user may optionally select a recent voucher for that account inside the dialog)*
    - `Reason = finding.SuggestedReason`
    - `Date = finding.RelevantDate ?? asOf`
    - `Narrative = ""` (with muted placeholder copied from `finding.Explanation` — never auto-saving boilerplate text)
    On save, mark the finding key resolved/dismissed for that `asOf` snapshot.
  - Secondary action: **`Dismiss`** → stores a deterministic dismissal key (`"{kind}:{accountId:N}:{relevantDate:yyyy-MM-dd}"`) in a per-book local map (`ReportPreferences` or `review-dismissals.json` under `%LOCALAPPDATA%\TheBook\`, **not** inside `.ledger` and **zero** ledger/audit mutation). `Undo dismiss` available when `Show dismissed` is checked.
- **Note:** Recording an attestation or dismissing **never** posts a voucher or modifies balances.

### 1.5 Audit Event Log Viewer (Read-Only)

Hosted in `BookSettingsPage` under **`Audit Log` → `Events`** tab (or opened directly via palette `audit.log`):
- Filters: `From`/`To` (`DateRangeFilter`), `Event type` (`All`, `voucher_posted`, `voucher_reversed`, `audit_note_added`, `account_saved`, `flow_posted`, `tally_imported`, `tally_exported`, `backup_created`, `feature_toggled`), free-text `Search`.
- Columns (`ListView`, mono font for timestamps & IDs): `Timestamp (local)`, `Event`, `Entity`, `Summary`.
- Expanding/selecting a row reveals pretty-printed read-only `payload_json` (if present) and copy-to-clipboard button.
- Paged (`Load more`, 200 rows/page) so large Tally-imported books stay responsive.
- **No** delete, clear, or edit controls exist anywhere.

### 1.6 Keyboard Shortcuts (Zero Conflicts)

| Key | Action | Scope | Conflicts checked |
|---|---|---|---|
| `Alt+N` | Open `AuditNoteDialog` (prefilled for current context) | Ledger, Voucher Detail, Daybook | Free (not in `LayoutProfile` or page accelerators) |
| `A` / `Enter` | On `ReviewScanPage` selected finding: `A` = Record attestation, `D` = Dismiss, `Enter` = Open Ledger | `ReviewScanPage` | Page-local only (guarded when text input focused) |
| `Ctrl+Enter` | Save note inside `AuditNoteDialog` | `AuditNoteDialog` | Standard dialog confirm |
| `Esc` | Close `AuditNoteDialog` / read-only note popover before leaving page | Modals / pages | Preserves existing precedence |
| `Alt+G` | `"Add audit note"`, `"Review scan"`, `"Audit log"` | Global palette | Existing palette |

### 1.7 States, Immutability, Ledger Safety & Backup/Export

- **Empty states (Roadmap P1-10 — plain hint + one primary action):**
  - *Ledger (notes hidden or none):* existing statement message; note card omitted unless empty filter.
  - *Voucher Detail (no notes):* `"No audit notes on this voucher."` + **`Add note…`**.
  - *Daybook (`Notes` filter, empty):* `"No audit notes in this period."` + **`Add audit note…`**.
  - *Review scan (0 findings):* `"All clear as of {date}. No dormant accounts, stopped recurring items, or sharp variances found."` + **`Adjust thresholds`**.
  - *Audit Log (no events):* `"No audit events recorded yet. Events are logged automatically when you post, reverse, import, or back up."` + **`Add general note…`**.
- **Loading state:** `ProgressRing` (`IsActive`, `20px`) beside header + disabled action button while SQLite query runs; stale async loads guarded with generation counter (matching `ReportViewModelBase.BeginReload()`).
- **Error state:** `InfoBar` (`Severity="Error"`) or collapsed `ErrorText` when empty; actionable message naming cause (e.g., locked date, DB error, exhausted `ATT-YYYY-9999`). Failed writes roll back atomically and leave the dialog open with user input intact.
- **Immutability:** No `UPDATE` or `DELETE` SQL exists for `audit_notes` or `audit_events`. Follow-up notes reference the same `account_id`/`voucher_id` and appear chronologically.
- **Zero ledger impact:** Tests must prove TB/P&L/BS/Ratios totals and voucher counts are byte-identical before and after adding notes or dismissing review findings.
- **Backup / Import / Export:**
  - `BackupService.CreateBackupAsync` uses SQLite `BackupDatabase` → **automatically includes** `audit_notes` and `audit_events`.
  - `JsonExporter.ExportBookAsync` (`src/TheBook.Data/ImportExport/JsonExporter.cs`): bump `SchemaVersion` (`1` → `2` when WS-C lands, `3` for F2, `4` for F3), append deterministically ordered `auditNotes` and `auditEvents` arrays. (No JSON import exists today.)
  - `TallyExportPlanner.cs`: stays accounting-voucher-only; append export note noting audit notes/events are not exported to Tally XML.
  - `TallyXmlImportPlanner.cs`: emits `tally_imported` event in `audit_events` once WS-C lands.

---

## 2. F2 / F3 Normalization Technical Design

### 2.1 Incremental Migration Framework Prerequisite (`[WS-C]` + F2/F3)

`MigrationRunner.cs` currently pins `CurrentVersion = 1` and `BookSession.OpenAsync` (`BookSession.cs:97-101`) throws for `version < CurrentVersion`. Once WS-C introduces ordered embedded migrations (`v1 → v2`) + automatic pre-migration SQLite backup (`{path}.pre-v{target}.bak`):
- Each new `.sql` file is added as an `<EmbeddedResource>` in `src/TheBook.Data/TheBook.Data.csproj`.
- Each version step runs inside its own transaction, inserting into `schema_migrations` and updating `PRAGMA user_version`.
- `version > CurrentVersion` keeps throwing `BookVersionException`. `BookSession.OpenReadOnlyAsync` (`BookSession.cs:132-167`) never migrates.

### 2.2 `F11` Features & Per-Book Feature Flags (`v3`, F2)

Strict separation from `F12` Configure:
- **`F11` Features (`book_features` inside `.ledger`):** travels with the book; **hide-only** — turning a flag off hides entry UI only, never deletes rows, never alters totals, and never breaks reversals of historical rows.
- **`F12` Configure (`ReportPreferencesStore` JSON):** per-book, per-machine visual display options (hide zero rows, columns, sort, common-size `%`, expand state, show notes/FX hints).
- **Inventory row in `F11`:** always shown read-only/unchecked: *"Inventory / Stock Tracking — Out of scope (accounting-only; use a Stock-in-Hand ledger account)."*

Schema (`003_book_features_fx_cost_centres.sql` `[PROPOSED]`):
```sql
CREATE TABLE book_features (
  key TEXT PRIMARY KEY,
  value_json TEXT NOT NULL,
  updated_at TEXT NOT NULL
);
```

Typed keys (`[PROPOSED] BookFeatureKeys` + `BookFeaturesRepository(BookSession)` in `TheBook.Data`):
| Key | Default | Effect when `false` |
|---|---|---|
| `sales_purchase_enabled` | `true` | Hides `F8`/`F9` buttons and rejects new manual Sales/Purchase in UI (existing vouchers stay visible/reversible). |
| `fx_enabled` | `false` | Hides FX inputs in `ManualJournalPage` and rejects new foreign-currency lines in `VoucherValidator` (historical FX lines stay readable/reversible). |
| `cost_centres_enabled` | `false` | Hides cost-centre master page and line split chips (existing allocations remain and mirror on reversal). |
| `bill_by_bill_enabled` | `false` *(F3)* | Hides `is_bill_wise` toggle, bill allocation dialogs, and outstanding report (historical bills remain and mirror on reversal). |
| `fx_gain_loss_account_id` | `null` | Optional `Guid` leaf account used by the manual `"Add FX diff line"` helper in `ManualJournalPage`. |

Toggling any flag writes an `audit_events` row (`feature_toggled`) in the same transaction.

### 2.3 Forex Enable (`v3`, F2)

**Current code reality:**
- `001_initial.sql:56-57` already has `voucher_lines.currency_code TEXT` and `fx_rate TEXT`.
- `VoucherRepository.InsertAsync` (`VoucherRepository.cs:148-162`) hard-codes `currencyCode = session.Settings.Currency` and `fx_rate = NULL`.
- `VoucherRepository.GetLinesAsync` (`VoucherRepository.cs:70-87`), `VoucherLine` (`Voucher.cs`), and `VoucherLineDraft` (`VoucherDraft.cs`) omit both columns.
- `JsonExporter.cs:52-55,155-156` already exports `currency_code` and `fx_rate`.
- **Tally import gap (exact):**
  - `TallyLedgerLineRecord` (`TallyXmlSourceModels.cs:47`) stores only `(string LedgerName, string? AmountText)`.
  - `TallyXmlImportPlanner.TryParseAmountMinor` (`TallyXmlImportPlanner.cs:527-540`) discards everything before `candidate.LastIndexOf('=')`, keeping only base-currency minor units.
  - `TallyExportPlanner.cs:686` explicitly notes foreign-currency detail is omitted on export.

**Schema addition (`003_book_features_fx_cost_centres.sql`):**
```sql
ALTER TABLE voucher_lines ADD COLUMN fx_amount_minor INTEGER; -- signed, same Dr/Cr sign as amount_minor
ALTER TABLE voucher_lines ADD COLUMN fx_scale INTEGER CHECK (fx_scale IS NULL OR fx_scale BETWEEN 0 AND 4);
```
`voucher_lines.amount_minor` stays **strictly in base currency** (`book.base_currency`, scale `book.decimal_places`) so every aggregate in `TheBook.Reports` stays unchanged.

**Conversion, rounding & FX gain/loss policy:**
- Pure helper `[PROPOSED] FxConversion.ToBaseMinor(long fxAmountMinor, int fxScale, decimal fxRate, int baseScale)` in `TheBook.Core`:
  - Uses `decimal` only (never `float`/`double`), matching `Money.ScaleFactor` and `MidpointRounding.AwayFromZero` (`Money.cs:12-18`).
  - `fx_rate` stored as invariant `decimal` string representing **base units per 1 foreign unit** (`base_major = fx_major * fx_rate`).
  - If user overrides base amount from bank statement, keep bank's exact `amount_minor` and display implied effective rate without silently altering posted amounts.
- **No unrealized FX revaluation** (out of scope per roadmap §6). Realized FX difference on settlement is posted as an explicit balancing line to a Revenue/Expense ledger (optional `"Add FX diff line"` helper when `fx_gain_loss_account_id` is configured).

**Validation invariants (`VoucherValidator`):**
1. Base currency line (`currency_code` null or `== settings.Currency`): `fx_rate`, `fx_amount_minor`, `fx_scale` must all be `NULL`.
2. Foreign currency line (`currency_code != settings.Currency`):
   - Reject if `!features.FxEnabled`.
   - `currency_code` matches 3 uppercase ASCII letters.
   - `fx_amount_minor` non-null, non-zero, **same sign** as `amount_minor`; `fx_scale` in `0..4`.
   - `fx_rate` parses invariant `decimal > 0`.
3. `SUM(amount_minor) == 0` in base currency (`Int128`).
4. **Reversal (`PostingService.ReverseAsync`):** copies `currency_code`/`fx_rate`/`fx_scale` and negates both `amount_minor` and `fx_amount_minor` (guarding `long.MinValue` for both).

**Reports & Tally import follow-up:**
- TB/P&L/BS/Ratios remain strictly base currency; `VoucherDetailPage` shows muted `USD 100.00 @ 83.5025` annotation beneath foreign-currency lines; `LedgerPage` shows optional annotation behind `F12` `"Show original FX"` toggle.
- Tally import slice: extend `TallyLedgerLineRecord` to preserve pre-`=` segment; parse currency/amount/rate strictly when unambiguous, otherwise fall back cleanly to base currency with an import warning note.

### 2.4 Cost Centres (`v3`, F2)

**Schema (`003_book_features_fx_cost_centres.sql` `[PROPOSED]`):**
```sql
CREATE TABLE cost_categories (
  id TEXT PRIMARY KEY,
  name TEXT NOT NULL,
  is_active INTEGER NOT NULL DEFAULT 1 CHECK (is_active IN (0,1)),
  sort_order INTEGER NOT NULL DEFAULT 0,
  created_at TEXT NOT NULL,
  updated_at TEXT NOT NULL
);
CREATE UNIQUE INDEX ux_cost_categories_name ON cost_categories(name COLLATE NOCASE);

CREATE TABLE cost_centres (
  id TEXT PRIMARY KEY,
  category_id TEXT NOT NULL REFERENCES cost_categories(id),
  parent_id TEXT REFERENCES cost_centres(id) ON DELETE SET NULL,
  code TEXT,
  name TEXT NOT NULL,
  is_group INTEGER NOT NULL DEFAULT 0 CHECK (is_group IN (0,1)),
  is_active INTEGER NOT NULL DEFAULT 1 CHECK (is_active IN (0,1)),
  description TEXT,
  sort_order INTEGER NOT NULL DEFAULT 0,
  created_at TEXT NOT NULL,
  updated_at TEXT NOT NULL
);
CREATE UNIQUE INDEX ux_cost_centres_cat_name ON cost_centres(category_id, name COLLATE NOCASE);
CREATE INDEX ix_cost_centres_parent ON cost_centres(parent_id);

CREATE TABLE voucher_line_cost_allocations (
  id TEXT PRIMARY KEY,
  voucher_line_id TEXT NOT NULL REFERENCES voucher_lines(id) ON DELETE CASCADE,
  cost_centre_id TEXT NOT NULL REFERENCES cost_centres(id),
  amount_minor INTEGER NOT NULL CHECK (amount_minor <> 0), -- signed, matches parent line
  sort_order INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX ix_vlca_line ON voucher_line_cost_allocations(voucher_line_id);
CREATE INDEX ix_vlca_centre ON voucher_line_cost_allocations(cost_centre_id);
```
Seed `"Primary Cost Category"` lazily on first enable of `cost_centres_enabled`.

**Validation & posting invariants:**
- Allocations are optional per line. When present: every `cost_centre_id` exists, is active, and is a leaf (`is_group = 0`); no duplicate `cost_centre_id` per line; all splits carry the same sign as `voucher_line.amount_minor`; `SUM(amount_minor) == line.amount_minor` (`Int128`).
- Reversals **always** mirror allocations (negated `amount_minor`) even when `cost_centres_enabled` is turned off.
- **Reports:** `[PROPOSED] CostCentreSummaryService` in `TheBook.Reports` rolls up `voucher_line_cost_allocations` using the `CoatTree` pattern and emits an explicit `"Unallocated"` row so Cost Centre P&L ties out 100% to `ProfitAndLossService`.
- **UI:** `[PROPOSED] CostCentresPage` (masters CRUD) + `[PROPOSED] CostCentreAllocationDialog` (`Alt+C` on a voucher line when enabled, percentage or fixed split with live remaining counter) + read-only chips on `VoucherDetailPage`.

### 2.5 Bill-by-Bill Tracking (`v4`, F3)

**Schema (`004_bill_by_bill.sql` `[PROPOSED]`):**
```sql
ALTER TABLE accounts ADD COLUMN is_bill_wise INTEGER NOT NULL DEFAULT 0 CHECK (is_bill_wise IN (0,1));

CREATE TABLE bills (
  id TEXT PRIMARY KEY,
  account_id TEXT NOT NULL REFERENCES accounts(id),
  bill_number TEXT NOT NULL,
  bill_date TEXT NOT NULL,
  due_date TEXT,
  original_amount_minor INTEGER NOT NULL CHECK (original_amount_minor <> 0),
  created_by_line_id TEXT REFERENCES voucher_lines(id),
  created_at TEXT NOT NULL
);
CREATE UNIQUE INDEX ux_bills_account_number ON bills(account_id, bill_number COLLATE NOCASE);
CREATE INDEX ix_bills_account ON bills(account_id);
CREATE INDEX ix_bills_due_date ON bills(due_date);

CREATE TABLE bill_allocations (
  id TEXT PRIMARY KEY,
  voucher_line_id TEXT NOT NULL REFERENCES voucher_lines(id) ON DELETE CASCADE,
  bill_id TEXT REFERENCES bills(id), -- NULL only when allocation_type = 'OnAccount'
  allocation_type TEXT NOT NULL CHECK (allocation_type IN ('NewRef','AgainstRef','OnAccount')),
  amount_minor INTEGER NOT NULL CHECK (amount_minor <> 0),
  sort_order INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX ix_ba_line ON bill_allocations(voucher_line_id);
CREATE INDEX ix_ba_bill ON bill_allocations(bill_id);
```
*(Advances are represented as opposite-sign `NewRef` bills, labeled `"Advance / New Ref"` in UI.)*

**Validation, open balance & reversal invariants:**
- When `bill_by_bill_enabled` is on and line carries allocations (required prompt when `account.is_bill_wise == 1`): `SUM(alloc.amount_minor) == line.amount_minor` (`Int128`), all allocations match line sign.
  - `NewRef`: inserts into `bills` inside the same `BEGIN IMMEDIATE` transaction; unique `(account_id, bill_number)` case-insensitive.
  - `AgainstRef`: `bill_id` belongs to the same `account_id`, opposite sign to reduce open balance, blocks over-settlement (`ABS(alloc) <= ABS(open_balance)`) with an error naming the remaining open amount.
  - `OnAccount`: `bill_id` must be `NULL`.
- **Derived open balance (no mutable column):** always computed as `SUM(ba.amount_minor)` where `v.date <= asOf` — makes historical as-of outstanding exact and keeps rows append-only.
- **Reversal:** mirrors `bill_allocations` (negating `amount_minor` on same `bill_id`). **Refuses** reversal of a voucher whose `NewRef` bill already has later `AgainstRef` settlements, listing the settling voucher numbers so the user reverses settlements first.
- **Opening balances:** `Opening` voucher lines on `is_bill_wise` accounts may attach `NewRef` bills with historical `bill_date`/`due_date`.
- **Reports:** `[PROPOSED] BillOutstandingService` (Receivables/Payables, `On Account`, overdue days, ageing buckets `Not Due / 0–30 / 31–60 / 61–90 / 90+`). Invariant: `SUM(open bills) + OnAccount == Ledger closing balance` as of the same date.

### 2.6 UI Surfaces & Keys (`F11` / `F12`)

- `LayoutProfile.cs:46-47` currently marks `F11`/`F12` as `IsEnabled: false, PlannedPhase: "F2"`.
- Enable `F11` in `ShellPage.xaml/.cs` (global when a book is open) → opens `[PROPOSED] FeaturesDialog` (Utharam styling, `Esc` closes, `Save` commits to `book_features` + logs `feature_toggled`). Also linked from `BookSettingsPage` and palette `book.features`.
- `F12` stays owned by report pages (Workstream B popover backed by `ReportPreferencesStore`); in `ManualJournalPage`, `F12` can optionally toggle inline draft hints (FX/cost-centre/bill columns) only when the corresponding `F11` flag is enabled.
- `F8`/`F9` (Workstream A) check `sales_purchase_enabled` when `F11` ships.

### 2.7 Phased File-Level Tasks & Tests

| Phase | Files added / modified | Key xUnit tests |
|---|---|---|
| **Audit UI** (after WS-C `v2`) | `src/TheBook.App/Views/Dialogs/AuditNoteDialog.xaml/.cs` `[PROPOSED]`; `ReviewScanPage.xaml/.cs` + `ReviewScanViewModel.cs` `[PROPOSED]`; `LedgerPage/ViewModel`; `VoucherDetailPage/ViewModel`; `DaybookPage/ViewModel`; `BookSettingsPage/ViewModel` (incl. `EmptyState.Visibility` fix at `:37-39`); `CommandCatalog.cs`, `CommandDispatcher.cs`, `ShellPage.xaml.cs`, `ReportsPage.xaml`. | Note dialog validation/prefill; Ledger/Daybook merge ordering with `"—"` balances; Daybook `Notes` filter preserves saved `DaybookType` `0..7`; Review scan dismissal key stability; zero ledger balance delta after notes/dismissals. |
| **F2 (`v3`)** | `Migrations/003_book_features_fx_cost_centres.sql` `[PROPOSED]`; `TheBook.Data.csproj`; `Core/BookFeatures.cs`, `FxConversion.cs`, `CostCentre.cs` `[PROPOSED]`; `Core/Voucher.cs`, `VoucherDraft.cs`, `VoucherValidator.cs`; `Data/Repositories/BookFeaturesRepository.cs`, `CostCentreRepository.cs` `[PROPOSED]`; `VoucherRepository.cs`, `PostingService.cs`, `ImportExport/JsonExporter.cs`; `TallyXmlSourceModels.cs`, `TallyXmlImportPlanner.cs`; `Reports/CostCentreSummaryService.cs` `[PROPOSED]`; `App/Views/Dialogs/FeaturesDialog.xaml/.cs` (`F11`), `CostCentreAllocationDialog.xaml/.cs`, `CostCentresPage.xaml/.cs`; `ManualJournalPage/ViewModel`; `VoucherDetailPage/ViewModel`. | `v2 → v3` migration preserves balances + pre-migration backup; `BookFeaturesRepository` defaults & hide-only guarantee; `FxConversion` rounding (`AwayFromZero`), scale `0..4`, overflow, same-sign, reversal negation; Tally FX parse vs graceful warning fallback; Cost centre split sum equality, leaf/active/unique checks, reversal mirror, `"Unallocated"` tie-out to P&L. |
| **F3 (`v4`)** | `Migrations/004_bill_by_bill.sql` `[PROPOSED]`; `Core/Bill.cs` `[PROPOSED]`; `Core/Account.cs`; `Data/Repositories/BillRepository.cs` `[PROPOSED]`; `AccountRepository.cs`, `VoucherValidator.cs`, `PostingService.cs`, `JsonExporter.cs`; `Reports/BillOutstandingService.cs` `[PROPOSED]`; `App/Views/Dialogs/BillAllocationDialog.xaml/.cs`, `BillOutstandingPage.xaml/.cs`. | `v3 → v4` migration; `NewRef` uniqueness, `AgainstRef` same-account/opposite-sign/over-settlement block, `OnAccount` null bill; reversal refusal when bill settled; historical as-of derived open balance; `open bills + OnAccount == Ledger closing balance`. |

---

## 3. Remaining Report Keys Mapped onto Current Code

| Feature / Key | Current code status @ `31fb8c4` | Exact mapping / implementation plan |
|---|---|---|
| **`Ctrl+F` Find + Sort** (Roadmap P1-5, P2-4) | **Present** on `LedgerPage.xaml` (account search) & `DaybookPage.xaml` (voucher search). **Missing** on `TrialBalancePage`, `ProfitAndLossPage`, `BalanceSheetPage` (`TreeTable.xaml.cs` has no filter bar or sort). | Add a collapsible inline `FindBar` (`TextBox` + sort `ComboBox`: Default / Name A–Z / Z–A / Amount ↓ / ↑) to TB, P&L, and BS pages; wire `Ctrl+F` accelerator to show & focus `FindBox`; `Esc` clears text first, then hides `FindBar`, then leaves page (never shadows `ShellPage.OnShellKeyDown` exit/back once empty & closed). Implement pure helper `[PROPOSED] ReportTreeFilter.FilterAndSort(roots, query, sortMode)` in `TheBook.Reports` that keeps matching rows **plus their ancestor groups** and never reorders BS top-level sections or synthetic earnings rows above their groups. |
| **`[` / `]` Period stepping** (Roadmap P2-9) | **Not wired.** Note `TreeTable.xaml.cs:366-378` binds **`Ctrl+]`** (Expand all) and **`Ctrl+[`** (Collapse all) — keep those intact! | Add pure helper `[PROPOSED] DatePresets.Step(DatePreset preset, DateOnly start, DateOnly end, int delta, int fiscalYearStartMonth)` in `src/TheBook.Core/DatePresets.cs`: `Today` ±1 day, `ThisWeek` ±7 days, `ThisMonth` ±1 calendar month (clamping month-end), `ThisFiscalYear` ±1 year, `Custom` ±window length, `AllTime` no-op. For `BalanceSheetViewModel`, step `AsOf` ±1 month (or ±1 day with `Shift`). On TB/P&L/BS/Daybook/Ledger, handle plain `[` (OEM 219) / `]` (OEM 221) in preview key handler **only when no modifier (`Ctrl`/`Alt`) is held and focus is not inside `TextBox`/`SmartDateBox`/`AutoSuggestBox`**. Transition stepped presets cleanly to `DatePreset.Custom` (without clobbering `AllTime`) and reload through `ReportViewModelBase.OnFilterChanged()`. Add BS date preset chips (*End of last month*, *Last FY end*, *Today*). |
| **Saved Views (`Ctrl+L`)** (Roadmap P3-7) | **Not implemented.** `ReportPreferencesStore.cs` stores one `ReportPreferences` record per book path (`report-preferences.json`). | Extend `ReportPreferences` with optional trailing property `public IReadOnlyList<SavedReportView> SavedViews { get; init; } = [];` (zero SQLite migration; old JSON defaults to `[]`). Record `[PROPOSED] SavedReportView(Guid Id, string Name, string ReportTag, int Preset, DateOnly? CustomStart, DateOnly? CustomEnd, DateOnly? AsOf, string? SortMode, bool? HideZeroRows, bool? ShowNotes, string? F12OptionsJson)`. Press **`Ctrl+L`** on TB/P&L/BS/Daybook/Ledger to open compact `SaveViewDialog` (name input, overwrite existing). Surface saved views in `ShellPage.BuildPaletteCommandsAsync()` (`Alt+G`, prefix `"view:"`, group `Reports`). |
| **Personalized Reports** (Provision only, Roadmap §4.4) | **Already disabled placeholder** in `FamiliarGatewayMenu.cs:156-159` (`"Custom Reports"`, `GatewayActionKind.Disabled`). Pure `ReportDocument` contract exists (`src/TheBook.Reports/Export/ReportDocument.cs`). | **No schema, DSL, or builder UI now.** Keep all new report shaping (`ReportTreeFilter`, `CostCentreSummaryService`, `BillOutstandingService`, future comparatives) returning pure records convertible to `ReportDocument` so PDF/XLSX/CSV/JSON renderers remain reusable. Optionally add one quiet disabled caption under `ReportsPage.xaml` (*"Personalized reports — planned in a future release."*) in F4. |

## Verification Notes (Implementation Phases)

- Full `dotnet test TheBook.sln` plus `Debug` and `Release` builds of `TheBook.App` once code lands.
- Live WinUI smoke on a **copy** of a test ledger (never mutate `Venkateshwara Traders.ledger`): Light & Dark Utharam token check, `Alt+N` note creation on Ledger/Voucher/Daybook/palette, Review scan `Record attestation` & `Dismiss`, `F11` hide-only toggle & reversal of historical FX/cost/bill vouchers, `Ctrl+F`/`[`/`]`/`Ctrl+L` focus & `Esc` precedence.
