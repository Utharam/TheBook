# Familiar Gateway, Dashboard, Ratio Analysis, Book Settings & Agent/MCP — Design Spec

**Date:** 2026-12-29  
**Plan:** [`docs/superpowers/plans/2026-12-29-familiar-gateway-dashboard-settings-agent.md`](../superpowers/plans/2026-12-29-familiar-gateway-dashboard-settings-agent.md)  
**Predecessor spec:** [`docs/design/familiar-layout-2026-12-29.md`](familiar-layout-2026-12-29.md)  
**Research basis:** [`docs/research/tally-prime/observations.md`](../research/tally-prime/observations.md) and captured shots (`69-gateway.png`, `50-more-reports.png`, `44-balance-sheet.png`, `55-profit-loss-screen.png`). *Note: no TallyPrime Dashboard or Ratio Analysis screenshots exist in `docs/research/tally-prime/shots/`; those two screens are designed purely from the approved plan and Utharam principles.*  
**Scope:** Docs-only design specification. No source files or `docs/ROADMAP.md` are modified.

> **Notation:** Existing types, files, columns, and methods are cited verbatim from the repository. All proposed new types, files, routes, methods, and JSON fields are marked **`[PROPOSED]`**.

---

## Global Guardrails

- **Utharam visual language only.** Never introduce Tally blue/yellow chrome, solid yellow focus bars, heavy wireframe tables, or copied Tally layouts. Every surface, rule, font, and accent uses existing tokens in [`Themes/Tokens.xaml`](../../src/TheBook.App/Themes/Tokens.xaml), [`Themes/Light.xaml`](../../src/TheBook.App/Themes/Light.xaml), and [`Themes/Dark.xaml`](../../src/TheBook.App/Themes/Dark.xaml): `TheBook.PaperBrush`, `TheBook.SurfaceBrush`, `TheBook.SurfaceAltBrush`, `TheBook.LineBrush`, `TheBook.InkBrush`, `TheBook.InkSecondaryBrush`, `TheBook.AccentFillBrush`, `TheBook.AccentInkBrush`, `TheBook.AccentSoftBrush`, `TheBook.AccentForegroundBrush`, `TheBook.DangerBrush`, `TheBook.WarningBrush`, `TheBook.SuccessBrush`, `TheBook.DisplayFontFamily` (Plus Jakarta Sans), `TheBook.MonoFontFamily` (JetBrains Mono), `TheBook.IndexRowButtonStyle`, `TheBook.AccentButtonStyle`, and `TheBook.KickerTextBlockStyle`.
- **Ledger integrity invariant:** posted vouchers remain immutable. No menu, dashboard, ratio calculation, Book Settings change, or Agent/MCP tool can alter or delete posted vouchers.
- **Read-only agent v1:** `TheBook.Agent`, `TheBook.Mcp`, and the `Ctrl+K` Agent Console are strictly read-only.
- **No schema changes in this pass:** `MigrationRunner.CurrentVersion` stays `1` (`001_initial.sql`).
- **Accounting-only scope:** no inventory module, no Banking menu, no statutory/GST screens.

---

## 1. Familiar Gateway Model

In the existing codebase, Familiar layout is rendered inside [`HomePage.xaml`](../../src/TheBook.App/Views/HomePage.xaml) via `FamiliarSheet`, populated by `LayoutProfile.FamiliarGatewayGroups()` in [`src/TheBook.App/Services/LayoutProfile.cs`](../../src/TheBook.App/Services/LayoutProfile.cs). That static 4-group list does **not** match Tally's Gateway hierarchy, chained panels, or single-letter mnemonics.

This design promotes Familiar Gateway to a dedicated **`[PROPOSED] GatewayPage`** with a stacked mnemonic panel model, while retiring `FamiliarSheet` from `HomePage.xaml` so Utharam `HomePage` stays clean and Familiar opens on **`[PROPOSED] DashboardPage`** (see §2).

### 1.1 Panel Tree & Mnemonic Map

Every label matches TallyPrime's muscle-memory key (`69-gateway.png`, `50-more-reports.png`) with bold mnemonic emphasis rendered exclusively in Utharam ink/emerald.

#### Root panel: `Gateway of The Book`

| Section | Display label (mnemonic **bold**) | Key | Enabled | Destination / intent |
|---|---|---|---|---|
| **MASTERS** | **C**reate | `C` | Yes | `Accounts` with `[PROPOSED] ChartOfAccountsRequest(Intent: ChartIntent.Create)` |
| **MASTERS** | **A**lter | `A` | Yes | `Accounts` with `[PROPOSED] ChartOfAccountsRequest(Intent: ChartIntent.Alter)` |
| **MASTERS** | **CH**art of Accounts | `H` | Yes | `Accounts` (browse tree) |
| **TRANSACTIONS** | **V**ouchers | `V` | Yes | `ManualJournal` with `new ManualEntryRequest(VoucherType.Journal)` (`F4`–`F7` switch type in place via existing `ManualJournalPage`) |
| **TRANSACTIONS** | Day Boo**K** | `K` | Yes | `Daybook` (all types) |
| **REPORTS** | **B**alance Sheet | `B` | Yes | `BalanceSheet` |
| **REPORTS** | **P**rofit & Loss A/c | `P` | Yes | `ProfitAndLoss` |
| **REPORTS** | **R**atio Analysis | `R` | Yes | `Ratios` (`[PROPOSED] RatioAnalysisPage`, §3) |
| **REPORTS** | **D**isplay More Reports | `D` | Yes | Push panel `DisplayMoreReports` |
| **REPORTS** | Dashb**O**ard | `O` | Yes | `Dashboard` (`[PROPOSED] DashboardPage`, §2) |
| *(footer action)* | **Q**uit | `Q` | Yes | Shell exit prompt (`ShowExitPromptAsync()`) |

*Note on `CHart of Accounts`:* matching Tally's `69-gateway.png`, `H` is the active single-letter mnemonic because `C` is bound to `Create`. Render `C` in standard weight (or subtle secondary) and **`H`** bold + `TheBook.AccentInkBrush` so the shortcut key is unambiguous.

#### Stacked panel (`D`): `Display More Reports`

Breadcrumb above panel header (muted, italic, matching `50-more-reports.png` hierarchy in Utharam tokens): `Gateway of The Book` → **`Display More Reports`**.

| Section | Display label (mnemonic **bold**) | Key | Enabled | Destination / intent |
|---|---|---|---|---|
| **ACCOUNTING** | **T**rial Balance | `T` | Yes | `TrialBalance` |
| **ACCOUNTING** | **D**ay Book | `D` | Yes | `Daybook` (all types) |
| **ACCOUNTING** | **A**ccount Books | `A` | Yes | Push panel `AccountBooks` |
| **CUSTOM REPORTS** | **C**ustom Reports | `C` | **No** (disabled) | Greyed placeholder (`Opacity="0.45"`, caption: *"Personalized Reports — coming later"*) |
| *(footer action)* | **Q**uit | `Q` | Yes | Pop panel → `Gateway of The Book` |

#### Stacked panel (`A`): `Account Books`

Breadcrumb: `Gateway of The Book › Display More Reports` → **`Account Books`**.

| Section | Display label (mnemonic **bold**) | Key | Enabled | Destination / intent |
|---|---|---|---|---|
| **SUMMARY** | **L**edger | `L` | Yes | `Ledger` (lands with focus on `AccountSearchBox`, already implemented in [`LedgerPage.xaml.cs:71-83`](../../src/TheBook.App/Views/LedgerPage.xaml.cs#L71-L83)) |
| **SUMMARY** | Cash/**B**ank Book(s) | `B` | **Conditional / omitted in v1** | Include as enabled **only** if a Ledger group filter request exists; otherwise omit (do not send users to an unfiltered Ledger pretending it is a Cash/Bank Book) |
| **REGISTERS** | Con**T**ra Register | `T` | Yes | `Daybook` with `[PROPOSED] DaybookNavigationRequest(Type: VoucherType.Contra)` |
| **REGISTERS** | **P**ayment Register | `P` | Yes | `Daybook` with `DaybookNavigationRequest(Type: VoucherType.Payment)` |
| **REGISTERS** | **R**eceipt Register | `R` | Yes | `Daybook` with `DaybookNavigationRequest(Type: VoucherType.Receipt)` |
| **REGISTERS** | **S**ales Register | `S` | Yes | `Daybook` with `DaybookNavigationRequest(Type: VoucherType.Sales)` |
| **REGISTERS** | P**U**rchase Register | `U` | Yes | `Daybook` with `DaybookNavigationRequest(Type: VoucherType.Purchase)` |
| **REGISTERS** | **J**ournal Register | `J` | Yes | `Daybook` with `DaybookNavigationRequest(Type: VoucherType.Journal)` |
| *(footer action)* | **Q**uit | `Q` | Yes | Pop panel → `Display More Reports` |

*Register key note:* `P` is Payment and `U` is Purchase (since `P` collides on the same panel); `T` is Contra (matches Tally's `ConTra` mnemonic inside registers). All six voucher types already exist in [`VoucherType.cs`](../../src/TheBook.Core/VoucherType.cs) and in `DaybookViewModel.TypeLabels` ([`DaybookViewModel.cs:87-90`](../../src/TheBook.App/ViewModels/DaybookViewModel.cs#L87-L90)).

### 1.2 Tally Items Omitted or Greyed (and Why)

| Tally item (observed) | Panel | Decision | Reason |
|---|---|---|---|
| **UTILITIES → BaNking** | Root Gateway (`69-gateway.png`) | **Omitted** | Explicitly excluded in plan; no banking/reconciliation engine in v1. |
| **Cash Flow, Funds Flow, Statistics** | Display More Reports (`50-more-reports.png`) | **Omitted** | Services do not exist in `TheBook.Reports` yet. |
| **STATUTORY → GST RepOrts** | Display More Reports (`50-more-reports.png`) | **Omitted** (replaced by `CUSTOM REPORTS`) | Statutory/GST engines are permanently out of scope per roadmap/plan. |
| **EXCEPTION → Exception Reports, Analysis & Verification** | Display More Reports (`50-more-reports.png`) | **Omitted** | Belongs to future Review/Audit scan work, not current v1 Gateway. |
| **CUSTOM REPORTS → Custom Reports** | Display More Reports | **Greyed / disabled** | Approved placeholder for the future Personalized Reports module. |
| **Debit Note, Credit Note, Voucher Clarification** | Account Books → Registers | **Omitted** | Not distinct `VoucherType` values in [`VoucherType.cs`](../../src/TheBook.Core/VoucherType.cs) (Tally importer maps notes to Sales/Purchase). |
| **Inventory / Stock reports** | Reports / Gateway | **Omitted** | Accounting-only scope; no stock masters/godowns. |

### 1.3 Data Model & Rendering `[PROPOSED]`

Keep the menu definition pure (zero WinUI dependencies) so chained key dispatch and mnemonic uniqueness can be unit-tested:

```csharp
// [PROPOSED] src/TheBook.App/Services/FamiliarMenu.cs (or TheBook.Core.Commands if tested in Core.Tests)
public enum GatewayPanelId
{
    Root,
    DisplayMoreReports,
    AccountBooks,
}

public sealed record GatewayMenuItem(
    string Label,               // e.g. "CHart of Accounts"
    char MnemonicKey,           // uppercase, e.g. 'H'
    int MnemonicCharIndex,      // index inside Label to bold + accent, e.g. 1
    int MnemonicLength = 1,     // 1 for single highlighted letter
    string? NavigationTag = null,
    object? NavigationParameter = null,
    VoucherType? EntryType = null,
    GatewayPanelId? SubPanel = null,
    string? ActionId = null,    // "quit-panel", "exit-app"
    bool IsEnabled = true,
    string? DisabledHint = null);

public sealed record GatewayMenuSection(
    string Title,               // e.g. "MASTERS" (empty for trailing Quit)
    IReadOnlyList<GatewayMenuItem> Items);

public sealed record GatewayMenuPanel(
    GatewayPanelId Id,
    string Title,               // e.g. "Gateway of The Book"
    IReadOnlyList<string> Breadcrumb,
    IReadOnlyList<GatewayMenuSection> Sections);
```

**Mnemonic invariant (unit-tested):** within every `GatewayMenuPanel`, all enabled `GatewayMenuItem` entries have distinct `char.ToUpperInvariant(MnemonicKey)` values.

**Bold mnemonic rendering (Utharam only):**
- Render each row inside a `Button` styled with `TheBook.IndexRowButtonStyle` (`Padding="10,7,10,7"` for calm density without boxy chrome).
- Label splits into three `Run` elements inside a `TextBlock` (`FontSize="14"`, `Foreground="{ThemeResource TheBook.InkBrush}"`):
  - `prefix`: normal weight
  - `mnemonic`: `FontWeight="Bold"`, `Foreground="{ThemeResource TheBook.AccentInkBrush}"` (subtle emerald ink — `#166534` Light / `#34D399` Dark; **never** Tally blue or yellow)
  - `suffix`: normal weight
- Disabled item (`Custom Reports`): entire row rendered with `Opacity="0.45"`, `IsEnabled="False"`, italic `DisabledHint` aligned right.
- Selected / keyboard-focused row: uses `TheBook.AccentSoftBrush` left-border indicator (2px `TheBook.AccentFillBrush`) + `TheBook.SurfaceAltBrush` fill via focus visual / `SelectedIndex` state — zero yellow rectangles.

### 1.4 Interaction, Chained Keys & `Esc` Stack

1. **Panel stack:** `GatewayViewModel` `[PROPOSED]` maintains `Stack<GatewayPanelId> PanelStack` initialized to `[Root]`.
   - `Push(SubPanel)`: pushes panel, resets selection index to first enabled item, updates breadcrumb.
   - `Pop()`: if `PanelStack.Count > 1`, pops and restores previous selection index; if on `Root`, raises shell exit prompt.
   - **Chained keys work naturally:** `D` → `A` → `L` pushes `DisplayMoreReports`, pushes `AccountBooks`, then navigates to `Ledger`. `D` → `T` opens `TrialBalance`. `D` → `A` → `P` opens `Daybook` filtered to `Payment`.
2. **Letter key guard:** mnemonic letters (`A–Z`) are **case-insensitive** and handled **only** when:
   - `e.Key` has no `Control`, `Menu` (`Alt`), or `Windows` modifier pressed,
   - no `ContentDialog` is open (`HasOpenContentDialog()`),
   - focused element is **not** a text input (`TextBox`, `PasswordBox`, `AutoSuggestBox`, `RichEditBox`).
3. **Arrow / Enter / Mouse equivalence:**
   - `↑` / `↓`: moves selection across **enabled** items (wrapping or clamping; skipping disabled `Custom Reports`).
   - `Home` / `End`: jumps to first / last enabled item.
   - `Enter`: activates the currently selected item (identical code path to clicking with mouse or pressing the mnemonic letter).
   - Mouse hover moves visual hover only; clicking activates the row.
4. **`Esc` stack behavior:**
   - Inside `GatewayPage`: `Esc` calls `Pop()`. On `DisplayMoreReports` → returns to `Root`. On `AccountBooks` → returns to `DisplayMoreReports`. On `Root` → calls `ShowExitPromptAsync()` (or `Q` does the same).
   - Leaving `GatewayPage` to a report (e.g., `BalanceSheet`) pushes onto `ContentFrame` back stack; pressing `Esc` in `ShellPage.OnShellKeyDown` ([`ShellPage.xaml.cs:603-633`](../../src/TheBook.App/Views/ShellPage.xaml.cs#L603-L633)) calls `ContentFrame.GoBack()`, which returns to `GatewayPage`.
   - *Preserving panel on return:* store the active `PanelStack` in a lightweight session-scoped service or `NavigationFocus` / `Page.NavigationCacheMode = Required` so `Esc` from `Ledger` after `D → A → L` returns cleanly to `Account Books` (or `Gateway Root` if navigated fresh via `Alt+G` / rail).
5. **Global keys remain active:** `F4`–`F7` (new Contra/Payment/Receipt/Journal), `F1` (shortcut sheet), `F3` (Company library), `Alt+G` (Go To command palette), `Ctrl+K` (Agent Console, §5), `Alt+F2` (period focus), `Alt+1`–`Alt+8` (rail jumps). Planned `F8`/`F9`/`F11`/`F12` remain `IsEnabled: false` metadata in [`LayoutProfile.cs:61-65`](../../src/TheBook.App/Services/LayoutProfile.cs#L61-L65) — never wired as dead accelerators.

### 1.5 Shell Integration & `LayoutProfile`

- **Routes in [`ShellPage.xaml.cs`](../../src/TheBook.App/Views/ShellPage.xaml.cs):**
  - Add `"Gateway" => (typeof(GatewayPage), "Gateway")` (or `null` rail highlight / optional rail item in Familiar mode — see §6 Open Question #1).
  - Add `"Dashboard" => (typeof(DashboardPage), "Home")` so in Familiar mode, `Alt+1` / `Home` rail item maps to `DashboardPage`.
  - Keep `"Home" => (typeof(HomePage), "Home")` in **Utharam** mode; `ResolveDestination` becomes instance-aware (reading `_layout.Current`) so `"Home"` resolves to `DashboardPage` in Familiar mode and `HomePage` in Utharam mode.
  - Update `RailTagForPage` ([`ShellPage.xaml.cs:190-204`](../../src/TheBook.App/Views/ShellPage.xaml.cs#L190-L204)) and `OnShellKeyDown` ([`ShellPage.xaml.cs:618`](../../src/TheBook.App/Views/ShellPage.xaml.cs#L618)) so `Esc` on `GatewayPage` root prompts exit, while `Esc` on `DashboardPage` goes back to `GatewayPage` (or prompts exit if back stack is empty).
- **Retiring `FamiliarSheet`:** once `GatewayPage` + `DashboardPage` land, remove `FamiliarSheet` and `FamiliarHomeVisibility` / `GatewayGroups` bindings from [`HomePage.xaml`](../../src/TheBook.App/Views/HomePage.xaml) and [`HomeViewModel.cs`](../../src/TheBook.App/ViewModels/HomeViewModel.cs).
- **Existing page navigation parameters (small, targeted additions):**
  - `DaybookPage.OnNavigatedTo`: accept `[PROPOSED] DaybookNavigationRequest(VoucherType? Type)` and apply `TypeIndex = (int)type + 1` (since `0` is `"All types"` and `1..7` follow `VoucherType` enum order in [`DaybookViewModel.cs:87-90,157`](../../src/TheBook.App/ViewModels/DaybookViewModel.cs#L87-L90)). Do not overwrite persisted `DaybookType` preference when opened via a register shortcut.
  - `ChartOfAccountsPage.OnNavigatedTo`: accept `[PROPOSED] ChartOfAccountsRequest(ChartIntent Intent)` (`Browse`, `Create`, `Alter`). `Create` opens `AddAccountCommand` after load; `Alter` focuses `FilterBox` with an info hint so the user picks the account/group to edit (`Enter`/`F2`).
- **`LayoutProfile` updates:** replace `Ctrl+K` binding label from `"Commands"` to `"Agent console"` in both layouts (`SharedBindings`, `FooterHints`, `ShortcutSheetRows`), add Familiar Gateway mnemonic summary rows to `ShortcutSheetRows`, and keep `F8`/`F9`/`F11`/`F12` disabled.
- **Left pane of `GatewayPage`:** mirrors Tally's useful context column (`69-gateway.png`) in Utharam style:
  - Left column (~38% width, max 360px): `CURRENT PERIOD` (fiscal year start–end), `CURRENT DATE`, book card (`Name`, `LegalName` if set, date of last entry or `"No vouchers entered"`), quick link **`O` Open Dashboard**.
  - Right column (~62% width, max 420px): active stacked `GatewayMenuPanel` card (`TheBook.SurfaceBrush`, 1px `TheBook.LineBrush`, rounded 8px). On narrow windows (`< 820px`), stack panel below compact context bar.

---

## 2. Dashboard as Familiar Default Landing

When `LayoutService.Current == AppLayout.Familiar`:
- Opening a book (`ShellPage.OnBookOpened`, [`ShellPage.xaml.cs:71-85`](../../src/TheBook.App/Views/ShellPage.xaml.cs#L71-L85)) navigates to **`Dashboard`** (`[PROPOSED] DashboardPage`).
- Pressing `Home` / `Alt+1` navigates to **`Dashboard`**.
- Pressing `O` on `GatewayPage` navigates to **`Dashboard`**.
- In **Utharam** mode, book open and `Alt+1` continue to land on existing [`HomePage`](../../src/TheBook.App/Views/HomePage.xaml).

### 2.1 Card Composition (No Inventory)

Clean 2-column responsive grid (`MaxWidth="1120"`, `TheBook.PaperBrush` background, cards in `TheBook.SurfaceBrush` with 1px `TheBook.LineBrush`, subtle 8px corner radius, generous whitespace):

1. **Book Header Card (full width):**
   - Kicker: `UTHARAM · DASHBOARD`, book name (`TheBook.DisplayTitleTextBlockStyle`), FY label, as-of date, currency label.
   - Balance badge reusing `HomeViewModel` triad: `IN BALANCE` (`TheBook.AccentFillBrush` outline / `TheBook.AccentInkBrush`), `OUT OF BALANCE BY … →` (`TheBook.DangerBrush`, clicks to `TrialBalance`), or `NO ENTRIES YET` (neutral `TheBook.LineBrush`).
   - Quick actions: **`Gateway`** button (navigates to `Gateway`), **`New entry`** (`TheBook.AccentButtonStyle`, opens `ManualJournal`).
2. **Financial Snapshot Card (full width, 6 tiles in 2 rows of 3 or 1×6 wide):**
   - Row A (Balance Sheet as of today): **Assets**, **Liabilities**, **Equity** — each links to `BalanceSheet`.
   - Row B (Profit & Loss FY-to-date): **Revenue**, **Expenses**, **Net Profit / Loss** — each links to `ProfitAndLoss` (`Loss` shown in `TheBook.DangerBrush`, `Profit` in `TheBook.AccentInkBrush` or `TheBook.InkBrush`).
   - Prior-year notice banner if latest voucher predates `fiscalYear.Start` (mirrors [`HomeViewModel.cs:234-246`](../../src/TheBook.App/ViewModels/HomeViewModel.cs#L234-L246)).
3. **6-Month Revenue vs Expenses Trend Card (wide, ~60%):**
   - Pure XAML horizontal/vertical **paired bars** (no third-party charting package!) — Revenue bar in `TheBook.AccentFillBrush`, Expenses bar in `TheBook.InkSecondaryBrush` (at subtle opacity) or `TheBook.WarningBrush`, baseline in `TheBook.LineBrush`.
   - Each month column shows short month label (`Jul`, `Aug`, … in `TheBook.MonoFontFamily` 11px), tooltip with exact formatted Revenue, Expenses, and Net amount.
   - Bar heights scale linearly against `max(all 6 months' Revenue and Expenses, 1)` inside a fixed chart height (e.g., `140px`).
4. **Ratios Snapshot Card (narrow, ~40%):**
   - Top **3 available ratios** from `RatioAnalysisService` (prefer order: `Net Profit %`, `Expense Ratio %`, `Return on Equity %`, then `Current Ratio` if available, filling from available items).
   - Each shows title, large tabular value (`TheBook.DisplayFontFamily`), and short formula caption.
   - If fewer than 3 are available (e.g. zero revenue or equity), show the unavailable reason cleanly rather than `0.00`.
   - Footer link: **`View all ratios →`** → navigates to `Ratios`.
5. **Top 5 Ledgers by Closing Balance Card (50%):**
   - Lists top 5 active leaf accounts (`!IsGroup`) ranked by absolute closing balance magnitude `Math.Abs(closingMinor)` (excluding zero balances).
   - Shows code, name, account type tag, and signed closing balance via `ReportFormatting.Balance(closingMinor, settings)` (`Dr`/`Cr`).
   - Clicking a row navigates to `Ledger` with `new LedgerNavigationRequest(accountId)`.
6. **Recent Entries Card (50%):**
   - Latest **5** vouchers (date, narration fallback via [`VoucherNarration.For`](../../src/TheBook.App/ViewModels/VoucherNarration.cs), voucher number, debit total).
   - Clicking a row opens `VoucherDetailPage` via `ShellViewModel.RequestVoucher(entry.VoucherId)`.
   - Footer link: **`Open daybook →`**.

### 2.2 Data Sources & `DashboardService` `[PROPOSED]`

Add pure service `[PROPOSED] src/TheBook.Reports/DashboardService.cs` (zero WinUI dependency, fully unit-testable in `TheBook.Reports.Tests`):

| Dashboard element | Source (existing vs `[PROPOSED]`) |
|---|---|
| Balance Sheet snapshot (Assets, Liabilities, Equity, `IsBalanced`) | Existing `BalanceSheetService.BuildAsync(session, asOf, ct)` |
| P&L FY-to-date (Revenue, Expenses, Net Profit) | Existing `ProfitAndLossService.BuildAsync(session, fiscalYear.Start, asOf, ct)` |
| Trial Balance / Top 5 leaf ledgers by `|closing|` | Existing `TrialBalanceService.BuildAsync(session, DateOnly.MinValue, asOf, ct)` filtered to `!row.IsGroup && row.ClosingMinor != 0`, ordered by `Math.Abs(ClosingMinor) DESC`, `Code ASC`, `.Take(5)` |
| Ratios snapshot (up to 3 available) | `[PROPOSED] RatioAnalysisService.BuildAsync(session, fiscalYear.Start, asOf, ct)` (§3) |
| Recent entries (latest 5) | Existing `DaybookService.GetRecentAsync(session, 5, ct)` (already bounded in SQL) |
| 6-month Revenue / Expenses trend | **Single SQLite aggregate query** inside `DashboardService` (see §2.3) |

```csharp
// [PROPOSED] src/TheBook.Reports/DashboardService.cs
public sealed record MonthlyTrendPoint(
    int Year,
    int Month,
    long RevenueMinor,
    long ExpensesMinor)
{
    public long NetMinor => RevenueMinor - ExpensesMinor;
}

public sealed record TopLedgerItem(
    Guid AccountId,
    string Code,
    string Name,
    AccountType Type,
    long ClosingMinor);

public sealed record DashboardSnapshot(
    DateOnly AsOf,
    DateOnly FiscalYearStart,
    DateOnly FiscalYearEnd,
    BalanceSheetTotals BalanceSheet,
    ProfitAndLossTotals ProfitAndLoss,
    IReadOnlyList<MonthlyTrendPoint> SixMonthTrend,
    IReadOnlyList<TopLedgerItem> TopLedgers,
    IReadOnlyList<DaybookEntry> RecentEntries,
    bool HasAnyVouchers);
```

*Note:* Keep `DashboardService` decoupled from `RatioAnalysisService` OR accept optional `RatioAnalysisReport` at the ViewModel level so Task 1 (`DashboardService`) and Task 2 (`RatioAnalysisService`) can build independently in parallel and merge cleanly in Task 5.

### 2.3 6-Month Trend Computation

Compute the 6 calendar months ending in `asOf`'s month (inclusive): `[M-5, M-4, M-3, M-2, M-1, M]`, where `windowStart = new DateOnly(asOf.Year, asOf.Month, 1).AddMonths(-5)` and `windowEnd = asOf`.

Use a **single SQL query** with `SqliteCommand` + explicit `DbDataReader` (not Dapper — per the existing empty-`GROUP BY` BLOB quirk documented in [`TrialBalanceService.cs:111-113`](../../src/TheBook.Reports/TrialBalanceService.cs#L111-L113)):

```sql
SELECT
    substr(v.date, 1, 4) AS yr,
    substr(v.date, 6, 2) AS mo,
    a.type,
    CAST(COALESCE(SUM(l.amount_minor), 0) AS INTEGER) AS net_minor
FROM voucher_lines l
JOIN vouchers v ON v.id = l.voucher_id
JOIN accounts a ON a.id = l.account_id
WHERE v.date >= @start AND v.date <= @end
  AND a.type IN ('Revenue', 'Expense')
  AND a.is_group = 0
GROUP BY yr, mo, a.type;
```

Sign convention (matches [`ProfitAndLossService.cs:31-33`](../../src/TheBook.Reports/ProfitAndLossService.cs#L31-L33)):
- `Revenue`: `amount_minor` is credit-positive, so `RevenueMinor = net_minor`.
- `Expense`: `amount_minor` is debit-negative, so `ExpensesMinor = -net_minor`.
- Zero-fill all 6 month buckets so sparse or empty months always produce exactly 6 ordered `MonthlyTrendPoint` entries.
- Contra/reversal activity in a month naturally nets out inside `SUM(l.amount_minor)`.
- *Edge case:* `Math.Abs` / negative values (e.g., net refund month): clamp bar height to `0` while still displaying the exact signed figure in the tooltip.

### 2.4 Empty-Book Behavior

When `HasAnyVouchers == false`:
- Header badge shows `NO ENTRIES YET`.
- Financial Snapshot tiles show formatted `0.00` (with book currency/decimal places).
- 6-Month Trend card renders 6 muted baseline ticks with centered caption: *"Post entries to see your 6-month revenue and expense trend."*
- Top 5 Ledgers card shows: *"No account balances yet."* + link to `OpeningBalances`.
- Ratios Snapshot shows unavailable state gracefully (*"Post entries to compute ratios."*).
- Recent Entries shows *"No entries yet."* with two quiet links: **`Set opening balances`** and **`Write the first entry`**.

### 2.5 Navigation, Focus & `Esc` Behavior

- `IFocusLanding`: initial keyboard focus lands on the **`Gateway`** button (or **`New entry`**) without stealing focus from dialogs.
- `DashboardPage` registers key handler for **`G`** (optional convenience) or uses the visible **`Gateway`** button; **`O`** on `GatewayPage` opens `DashboardPage`.
- **`Esc` on `DashboardPage`:** navigates back to `GatewayPage` if `Gateway` is the previous page (or explicitly navigates to `"Gateway"` in Familiar mode when `ContentFrame.CanGoBack` is false, so users can always bounce `Dashboard ↔ Gateway` with `O` / `Esc`). Pressing `Esc` again on root `GatewayPage` shows the exit confirmation dialog.
- **No accidental `Esc` loop:** `ShellPage.OnShellKeyDown` checks `ContentFrame.Content is DashboardPage` → navigate to `"Gateway"` (rather than bouncing back and forth on the `Frame` stack when opening the book directly onto `Dashboard`). Use `ContentFrame.Navigate(typeof(GatewayPage))` when stack is empty, or push `Gateway` below? Cleanest rule: **on `DashboardPage`, `Esc` navigates to `"Gateway"` if `Gateway` is not directly behind it; on root `GatewayPage`, `Esc` prompts Exit.**

---

## 3. Graceful Ratio Analysis

New pure service **`[PROPOSED] RatioAnalysisService`** in `TheBook.Reports` (zero WinUI dependency, xUnit-tested in `TheBook.Reports.Tests`), surfaced in **`[PROPOSED] RatioAnalysisPage`** + **`RatioAnalysisViewModel`**, reachable via Gateway `R`, Reports hub link, Dashboard snapshot link, and Go To palette (`"report.ratios"`).

### 3.1 Ratio Models `[PROPOSED]`

```csharp
// [PROPOSED] src/TheBook.Reports/RatioAnalysisModels.cs
public enum RatioCategory
{
    AlwaysAvailable,      // computable from standard TB/P&L/BS totals
    ClassificationBased,  // requires recognizable Tally-like group hierarchy
}

public enum RatioStatus
{
    Available,
    ZeroDenominator,      // totals exist, denominator is 0
    NeedsClassification,  // chart lacks unambiguous group mapping
    NeedsActivity,        // empty book / zero relevant flow
}

public sealed record RatioItem(
    string Id,
    string Title,
    RatioCategory Category,
    RatioStatus Status,
    decimal? NumericValue,    // null whenever Status != Available
    string ValueText,         // formatted (e.g. "24.5%", "1.82 : 1", "₹45,000.00", "32 days") or "—"
    string Formula,           // human-readable formula caption
    string Explanation,       // one-line plain-English meaning
    string? UnavailableReason // populated when Status != Available
);

public sealed record RatioAnalysisReport(
    DateOnly Start,
    DateOnly End,
    bool HasTallyLikeGroups,
    IReadOnlyList<string> DetectedGroups,
    IReadOnlyList<RatioItem> Items);
```

Never render fake `0.00 : 1` or `NaN` or `∞` walls. Every unavailable card carries `Status != Available`, `NumericValue = null`, and a specific `UnavailableReason`.

### 3.2 Exact Ratio Catalog & Formulas

All inputs are exact minor-unit `long` / `decimal` arithmetic (no `double`/`float`). Default period: fiscal year to date (`FiscalYear.Range(today, settings.FiscalYearStartMonth).Start` to `today`). Days in period = `(end.DayNumber - start.DayNumber) + 1` (minimum `1`).

#### Group A — Always Computable from Standard Totals

Uses `BalanceSheetService.BuildAsync(session, end)` and `ProfitAndLossService.BuildAsync(session, start, end)`.

| Id | Title | Formula | Format | Unavailable condition |
|---|---|---|---|---|
| `net_profit_pct` | **Net Profit %** | `(NetProfit / Revenue) × 100` | `0.0%` | `Revenue == 0` → *"No revenue recorded in this period."* |
| `expense_ratio` | **Expense Ratio** | `(Expenses / Revenue) × 100` | `0.0%` | `Revenue == 0` → *"No revenue recorded in this period."* |
| `debt_to_equity` | **Debt-to-Equity** | `Total Liabilities / Total Equity` | `0.00 : 1` | `Equity == 0` → *"Equity is zero."* |
| `return_on_equity` | **Return on Equity %** | `(NetProfit / Total Equity) × 100` | `0.0%` | `Equity == 0` → *"Equity is zero."* (If `Equity < 0`, show reason: *"Equity is negative — ratio is not meaningful."*) |

*Note on Debt-to-Equity with negative equity:* if `Equity < 0`, set `Status = ZeroDenominator` (or `NeedsActivity` / add clear reason *"Equity is negative — ratio is not meaningful."*). Never divide into misleading negative leverage multiples.

#### Group B — Classification-Dependent (Recognizable Tally-Like Groups Only)

No inventory ratios (Inventory Turnover, Days Inventory Outstanding, etc.) are included.

| Id | Title | Formula | Format | Required group(s) |
|---|---|---|---|---|
| `current_ratio` | **Current Ratio** | `Current Assets / Current Liabilities` | `0.00 : 1` | `Current Assets` AND `Current Liabilities` |
| `quick_ratio` | **Quick Ratio** | `(Current Assets − Stock-in-Hand) / Current Liabilities` | `0.00 : 1` | `Current Assets` AND `Current Liabilities` (`Stock-in-Hand` treated as `0` if absent, with explanation note *"No Stock-in-Hand group; equals Current Ratio."*) |
| `working_capital` | **Working Capital** | `Current Assets − Current Liabilities` | Currency (`Money.Format`) | `Current Assets` AND `Current Liabilities` |
| `gross_profit_pct` | **Gross Profit %** | `((Sales − DirectCosts) / Sales) × 100` where `DirectCosts = Purchases + Direct Expenses − Direct Incomes` | `0.0%` | `Sales Accounts` (AND at least one of `Purchase Accounts` or `Direct Expenses`) |
| `receivable_days` | **Receivable Days** | `(Sundry Debtors / Sales) × DaysInPeriod` | `0 days` | `Sundry Debtors` AND `Sales Accounts` (`Sales > 0`) |
| `payable_days` | **Payable Days** | `(Sundry Creditors / Purchases) × DaysInPeriod` | `0 days` | `Sundry Creditors` AND `Purchase Accounts` (`Purchases > 0`) |

*Gross Profit sign note:* for period P&L groups, `Sales Accounts` / `Direct Incomes` use natural credit-positive (`CreditMinor - DebitMinor`); `Purchase Accounts` / `Direct Expenses` use natural debit-positive (`DebitMinor - CreditMinor`). For balance-sheet groups, `Current Assets` / `Stock-in-Hand` / `Sundry Debtors` use natural debit-positive (`-ClosingMinor`); `Current Liabilities` / `Sundry Creditors` use natural credit-positive (`ClosingMinor`).

### 3.3 Recognizing Tally-Like Groups (No Blanket Name-Guessing)

In this codebase, [`TallyXmlImportPlanner.cs`](../../src/TheBook.Data/ImportExport/Tally/TallyXmlImportPlanner.cs#L100-L110) preserves Tally's exact group names and parent hierarchy into the `accounts` table (`is_group = 1`). By contrast, [`StarterChartOfAccounts.cs`](../../src/TheBook.Data/StarterChartOfAccounts.cs#L101-L115) seeds only five flat root groups (`Assets`, `Liabilities`, `Equity`, `Revenue`, `Expenses`) with leaf ledgers directly beneath them.

**Strict matching rules (prevent false classification on generic charts):**

1. **Only inspect group accounts (`account.IsGroup == true`)** — **never** match leaf ledger names (a user naming a leaf account `"Bank Loan"` or `"Sales Tax"` must never be guessed as a ratio group).
2. **Validate `account.Type` compatibility** alongside exact normalized group name (`Trim()`, collapsed whitespace, case-insensitive):

| Canonical bucket | Allowed normalized group names (`IsGroup == true`) | Required `AccountType` |
|---|---|---|
| `CurrentAssets` | `"Current Assets"` | `Asset` |
| `CurrentLiabilities` | `"Current Liabilities"` | `Liability` |
| `StockInHand` | `"Stock-in-Hand"`, `"Stock in Hand"` | `Asset` |
| `SundryDebtors` | `"Sundry Debtors"` | `Asset` |
| `SundryCreditors` | `"Sundry Creditors"` | `Liability` |
| `SalesAccounts` | `"Sales Accounts"` | `Revenue` |
| `PurchaseAccounts` | `"Purchase Accounts"` | `Expense` |
| `DirectIncomes` | `"Direct Incomes"` | `Revenue` |
| `DirectExpenses` | `"Direct Expenses"` | `Expense` |

3. **Roll up via hierarchy, never double-count:** build lookup via `CoatTree.Build(accounts)` ([`src/TheBook.Core/CoatTree.cs`](../../src/TheBook.Core/CoatTree.cs)). For a matched bucket group, sum **descendant leaf balances** using `visited` set deduplication (so if both `Current Assets` and a nested duplicate group ever existed, each leaf account ID is counted at most once).
4. **Ancestor constraint for sub-groups:** `Stock-in-Hand`, `Sundry Debtors` should sit under `Current Assets` (if `Current Assets` exists); `Sundry Creditors` under `Current Liabilities` (if `Current Liabilities` exists). Still allow direct match if the user imported a trimmed Tally chart where `Sundry Debtors` sits directly under `Assets`, while validating `AccountType`.
5. **Generic charts stay honest:** on a book using `StarterChartOfAccounts` (flat `Assets`/`Liabilities`/`Equity`/`Revenue`/`Expenses`), `HasTallyLikeGroups == false`, `DetectedGroups == []`, Group A ratios still render normally, and Group B ratios move cleanly to the muted **"Needs more detail"** section.

### 3.4 Unavailable-State Copy & Layout Cards

**Page layout (`RatioAnalysisPage.xaml`):**
- Header: `Ratio Analysis`, period picker (`DateRangeFilter`, defaults to FY-to-date, `Alt+F2` focuses period), export/refresh.
- **Section 1 — Key Ratios (Always Available):** responsive 2–3 column card grid (`TheBook.SurfaceBrush`, 1px `TheBook.LineBrush`, 12px–16px padding). Each card shows:
  - Ratio title (`TheBook.SectionTitleTextBlockStyle` or 14px SemiBold)
  - Primary value (`TheBook.DisplayAmountTextBlockStyle` scaled to ~24px; `TheBook.AccentInkBrush` or `TheBook.InkBrush`, `"—"` muted when unavailable)
  - Formula caption (`TheBook.MonoFontFamily`, 11px, `TheBook.InkSecondaryBrush`)
  - One-line explanation or `"Not available — <reason>"` (`TheBook.HintTextBlockStyle`)
- **Section 2 — Balance Sheet & Liquidity Ratios (Group B):**
  - Available Group B cards render in the same clean card grid.
  - Unavailable Group B cards render in a subtle collapsible/muted **"Needs more detail"** section (`TheBook.SurfaceAltBrush`, slightly reduced contrast) with exact copy:
    - Missing groups: *"Not available — requires a 'Current Assets' and 'Current Liabilities' group in your Chart of Accounts (Tally-imported books have these automatically)."*
    - Missing Gross Profit groups: *"Not available — requires 'Sales Accounts' and 'Purchase Accounts' (or 'Direct Expenses') groups."*
    - Zero denominator: *"Not available — Sales in this period are zero."* / *"Not available — Equity is zero."*
    - Negative equity: *"Not available — Equity is negative, so this ratio is not meaningful."*
- No inventory cards, no warning red error walls, no fabricated zeroes.

---

## 4. Book Settings Information Architecture

Currently [`SettingsPage.xaml`](../../src/TheBook.App/Views/SettingsPage.xaml) and [`SettingsViewModel.cs`](../../src/TheBook.App/ViewModels/SettingsViewModel.cs) mix **per-book** settings (stored in the `.ledger` SQLite database and portability actions acting on the open book) with **per-user** app preferences (stored in `%LOCALAPPDATA%\TheBook\settings.json`).

### 4.1 Exact Split: Moved vs Retained

| Section (current `SettingsPage.xaml` lines) | Destination | Storage / target |
|---|---|---|
| **Book identity** — `BookPathText`, `BookNameBox`, `LegalNameBox`, `Save name` (lines 33–53) | **Moved → `BookSettingsPage`** | `.ledger` SQLite (`book.name`, `book.legal_name`) via `BookRepository.UpdateNameAsync` |
| **Book properties** — `LockHint`, `CurrencyBox`, `DecimalPlacesBox`, `FiscalYearStartBox`, `BooksStartDateBox`, `Save properties` (lines 56–81) | **Moved → `BookSettingsPage`** | `.ledger` SQLite (`book` table; locked after first voucher) via `BookRepository.UpdateCoreAsync` |
| **Backup** — `Back up to a file…` (lines 109–120) | **Moved → `BookSettingsPage`** | Writes verified `.ledger` copy via `BackupService.CreateBackupAsync` |
| **Share a copy** — `Copy book to a new file…` (lines 123–134) | **Moved → `BookSettingsPage`** | Closes `.lock`, copies file, reopens via `ShareService.CopyAsync` |
| **Import (CSV)** — `Import chart of accounts…`, `Import opening balances…` (lines 137–151) | **Moved → `BookSettingsPage`** | Imports into `.ledger` via `CsvImporter` |
| **Export** — `Export book as JSON…`, `Export to Tally (XML)…` (lines 154–173) | **Moved → `BookSettingsPage`** | Exports `.ledger` via `JsonExporter` / `TallyExportPlanner` + `TallyExportXmlWriter` |
| **Appearance** — `ThemePicker`, `LayoutPicker`, helper copy (lines 84–106) | **Stays in `SettingsPage`** | `%LOCALAPPDATA%\TheBook\settings.json` (`theme`, `layout`) |
| **Book Settings link section** `[PROPOSED]` | **Added to `SettingsPage`** | Read-only summary of open book name/path + **`Open Book Settings →`** button (disabled with hint *"Open a book first."* when `!IsBookOpen`) |
| **Agent Console (AI Assistant)** `[PROPOSED]` (Task 5) | **Added to `SettingsPage`** | `%LOCALAPPDATA%\TheBook\settings.json` (`agent` section, see §5.4) |

*(Note: per-book UI view preferences like report date presets and expanded tree groups remain in `%LOCALAPPDATA%\TheBook\report-preferences.json` via [`ReportPreferencesStore.cs`](../../src/TheBook.Data/ReportPreferencesStore.cs) — not edited on either settings page.)*

### 4.2 Helper Copy Explaining Storage Scope

- On **`SettingsPage`**: *"App settings are saved per user on this computer (`settings.json`) and apply to every book you open."*
- On **`BookSettingsPage`**: *"Book settings and portability actions apply only to the currently open `.ledger` file. Changes to the book name or properties travel with the file when backed up or shared."*

### 4.3 Navigation, Links & Route Behavior

- **New files:** `[PROPOSED] BookSettingsPage.xaml`, `BookSettingsPage.xaml.cs`, `BookSettingsViewModel.cs`.
- **Shell route:** `"BookSettings" => (typeof(BookSettingsPage), "Settings")` (rail stays highlighted on `Settings`, matching how `TrialBalance`/`ProfitAndLoss`/`BalanceSheet` keep `Reports` highlighted in [`ShellPage.xaml.cs:197-200`](../../src/TheBook.App/Views/ShellPage.xaml.cs#L197-L200)).
- **`Alt+8`:** always opens app **`SettingsPage`**, which links directly to `BookSettings` when a book is open.
- **No-book guard:** if navigated to `BookSettings` with `_shell.Session == null`, show empty-state message *"Open a book to manage its settings."* and disable action buttons (do not throw).
- **Palette & Gateway:** keep existing `"action.backup"` and `"action.export-tally"` palette commands in [`ShellPage.xaml.cs:447-463`](../../src/TheBook.App/Views/ShellPage.xaml.cs#L447-L463) — update their call sites (`BackupFromPaletteAsync` / `ExportTallyFromPaletteAsync`, [`ShellPage.xaml.cs:512-565`](../../src/TheBook.App/Views/ShellPage.xaml.cs#L512-L565)) in Task 5 from `SettingsViewModel` to `BookSettingsViewModel`! Add `[PROPOSED] "settings.book"` ("Book Settings") to `CommandCatalog`.
- **Zero schema changes.** `BookRepository` and all import/export services stay untouched.

---

## 5. Agent CLI, MCP Server & In-App Agent Console

### 5.1 Project Boundaries & Dependency Graph

Add two new projects to [`TheBook.sln`](../../TheBook.sln) (`net10.0`, nullable/implicit usings/latest matching [`Directory.Build.props`](../../Directory.Build.props)):

```
TheBook.Core        (domain models, Money, CoatTree, FiscalYear)
TheBook.Contracts   (shared contracts)
TheBook.Data        (BookSession + [PROPOSED] OpenReadOnlyAsync, repositories)
TheBook.Reports     (TB, P&L, BS, Ledger, Daybook, [PROPOSED] RatioAnalysisService)
       ▲
       │
[PROPOSED] TheBook.Agent   (class library, net10.0 — zero WinUI dependency)
  • AgentToolCatalog       (tool definitions + JSON schemas)
  • AgentToolExecutor      (read-only dispatch over BookSession / AppSettingsStore)
  • OpenAiAgentClient      (OpenAI-compatible /chat/completions + tool-calling loop)
  • LocalSlashCommands     (offline /help, /tb, /pl, /bs, /ratios, /accounts, /daybook)
       ▲                    ▲
       │                    │
[PROPOSED] TheBook.Mcp    TheBook.App
  (console exe, net10.0)    (WinUI 3 desktop app)
  • stdio JSON-RPC server   • Ctrl+K AgentConsoleDialog / overlay
  • --book / THEBOOK_BOOK   • SettingsPage agent config UI
```

No mutation services (`PostingService`, `AccountRepository.InsertAsync/UpdateAsync`, `BookRepository.Update*`) are ever referenced by `TheBook.Agent` or `TheBook.Mcp`.

### 5.2 Read-Only `BookSession.OpenReadOnlyAsync` `[PROPOSED]`

**Current limitation in codebase:**
- [`SqliteConnectionFactory.cs`](../../src/TheBook.Data/SqliteConnectionFactory.cs#L7-L14) hard-codes `Mode = SqliteOpenMode.ReadWriteCreate` and executes `PRAGMA journal_mode=DELETE; PRAGMA busy_timeout=5000;`.
- [`BookSession.OpenAsync`](../../src/TheBook.Data/BookSession.cs#L71-L120) always acquires an exclusive [`BookFileLock`](../../src/TheBook.Data/BookFileLock.cs) (`FileShare.None` on `{path}.lock`), which prevents `TheBook.Mcp` from reading a ledger while The Book GUI has it open.

**`[PROPOSED]` Design:**

1. Add `internal static Task<SqliteConnection> OpenReadOnlyAsync(string path, CancellationToken cancellationToken = default)` to [`SqliteConnectionFactory.cs`](../../src/TheBook.Data/SqliteConnectionFactory.cs):
   ```csharp
   new SqliteConnectionStringBuilder
   {
       DataSource = path,
       Mode = SqliteOpenMode.ReadOnly,
       Pooling = false,
       ForeignKeys = true,
   }.ToString()
   ```
   Execute `PRAGMA query_only=ON; PRAGMA busy_timeout=5000;` after open (do **not** set `PRAGMA journal_mode`, which requires a write lock on SQLite!).
2. Add `public static async Task<BookSession> OpenReadOnlyAsync(string path, CancellationToken cancellationToken = default)` to [`BookSession.cs`](../../src/TheBook.Data/BookSession.cs):
   - Validates `File.Exists(fullPath)` (throws `FileNotFoundException`).
   - Does **not** acquire `BookFileLock` (allows concurrent reads while The Book holds the `.lock` file; SQLite's own reader/writer locking + `busy_timeout=5000` handles short write transactions cleanly).
   - Reads `schema_migrations` / `PRAGMA user_version` and still throws `BookVersionException` if `version > MigrationRunner.CurrentVersion` or `InvalidOperationException` if `version < MigrationRunner.CurrentVersion` — **never** runs migrations.
   - Loads `BookSettings` via existing `LoadSettingsAsync`.
   - Sets `[PROPOSED] public bool IsReadOnly { get; }` (default `false` for `CreateAsync`/`OpenAsync`, `true` for `OpenReadOnlyAsync`).
   - `DisposeAsync` skips `_fileLock.Dispose()` when `_fileLock` is `null` (change `_fileLock` field to `BookFileLock?`).
   - Note: write repositories can optionally guard `if (session.IsReadOnly) throw new InvalidOperationException("Cannot modify a read-only book session.");` as defense-in-depth alongside SQLite's `Mode=ReadOnly` + `PRAGMA query_only=ON`.

### 5.3 Tool Catalog & JSON Contracts (`TheBook.Agent`) `[PROPOSED]`

All amounts in JSON outputs carry **both** exact integer `minor` units (never floats) and formatted `text` strings (using book `Currency` and `DecimalPlaces`), plus `currency` and `decimalPlaces` metadata where relevant. Dates use ISO `yyyy-MM-dd`. All list tools cap page size (`limit`, default 50, max 200) to avoid flooding model context windows.

| Tool name | Purpose | JSON arguments (`required` bold) | JSON output summary |
|---|---|---|---|
| `list_recent_books` | List recent `.ledger` books from `settings.json` | `{}` | `{ books: [{ name, path, lastOpenedAt, exists }] }` |
| `book_summary` | Metadata, FY window, voucher count, BS/P&L headline | `{ asOf?: "yyyy-MM-dd" }` | `{ name, legalName, currency, decimalPlaces, fiscalYearStartMonth, booksStartDate, fiscalYearStart, fiscalYearEnd, asOf, voucherCount, latestVoucherDate, balanceSheet: { assetsMinor, liabilitiesMinor, equityMinor, isBalanced }, profitAndLoss: { revenueMinor, expensesMinor, netProfitMinor } }` |
| `list_accounts` | Chart of accounts (optionally filtered) | `{ type?: "Asset"\|"Liability"\|"Equity"\|"Revenue"\|"Expense", includeGroups?: bool, includeInactive?: bool, search?: string, limit?: int }` | `{ total, truncated, accounts: [{ id, parentId, code, name, type, isGroup, isActive }] }` |
| `search_vouchers` | Case-insensitive search across voucher number/narration/reference | `{ query: string, from?: "yyyy-MM-dd", to?: "yyyy-MM-dd", type?: VoucherType, limit?: int }` | `{ total, truncated, vouchers: [{ id, number, type, date, narration, reference, debitMinor, creditMinor, debitText, creditText }] }` |
| `daybook` | Vouchers in date window with optional type filter & line summary | `{ from: "yyyy-MM-dd", to: "yyyy-MM-dd", type?: VoucherType, search?: string, includeLines?: bool, limit?: int }` | `{ from, to, total, truncated, entries: [{ id, number, type, date, narration, reference, debitMinor, creditMinor, lines?: [{ accountCode, accountName, side, amountMinor, memo }] }] }` |
| `trial_balance` | Trial balance over date window (defaults to FY-to-date) | `{ from?: "yyyy-MM-dd", to?: "yyyy-MM-dd", hideZero?: bool }` | `{ from, to, isBalanced, totals: { openingDebitMinor, openingCreditMinor, debitMinor, creditMinor, closingDebitMinor, closingCreditMinor }, rows: [{ code, name, type, isGroup, level, openingMinor, debitMinor, creditMinor, closingMinor }] }` |
| `profit_and_loss` | P&L statement over date window (defaults to FY-to-date) | `{ from?: "yyyy-MM-dd", to?: "yyyy-MM-dd", hideZero?: bool }` | `{ from, to, totals: { revenueMinor, expensesMinor, netProfitMinor }, rows: [{ code, name, type, isGroup, level, amountMinor }] }` |
| `balance_sheet` | Balance sheet as of date (defaults to today) | `{ asOf?: "yyyy-MM-dd", hideZero?: bool }` | `{ asOf, totals: { assetsMinor, liabilitiesMinor, equityMinor, isBalanced }, rows: [{ section, code, name, type, isGroup, level, amountMinor, isSynthetic }] }` |
| `ledger_statement` | Single-account statement with running balance | `{ account: string (GUID \| exact code \| unique name), from?: "yyyy-MM-dd", to?: "yyyy-MM-dd", limit?: int }` | `{ account: { id, code, name, type }, from, to, openingMinor, closingMinor, truncated, lines: [{ voucherId, date, type, number, narration, reference, debitMinor, creditMinor, runningMinor }] }` |

*Future extension (after Task 2 merges):* add `ratio_analysis` returning `RatioAnalysisReport` JSON.

**Tool execution error contract:** invalid arguments, unknown account, ambiguous account name, missing book, or bad date return structured MCP/tool error text (`isError: true`, `{ error: "clear human-readable message" }`) instead of crashing the server or console.

### 5.4 `TheBook.Mcp` Stdio JSON-RPC Server `[PROPOSED]`

**Launch CLI & configuration:**
- Arguments: `TheBook.Mcp --book <path-to-.ledger>` (optional; falls back to env var `THEBOOK_BOOK`). If neither is provided, `list_recent_books` still works; book-scoped tools return a clear `isError: true` telling the caller to pass `--book <path>` or set `THEBOOK_BOOK`.
- Optional `--settings <path>` override for tests (defaults to `%LOCALAPPDATA%\TheBook\settings.json`).
- **Transport:** newline-delimited JSON-RPC 2.0 over **stdin / stdout** only (v1).
- **Stream hygiene:** `stdout` carries **strictly** JSON-RPC responses (one line per message, UTF-8 without BOM). All diagnostics/errors write to `stderr` only.

**Supported JSON-RPC methods:**

| Method | Request / Behavior | Response |
|---|---|---|
| `initialize` | Negotiates MCP protocol version (e.g., `2024-11-05` or client-offered version), returns server info (`name: "thebook-mcp"`, `version`) and `capabilities: { tools: {} }`. | `{ protocolVersion, capabilities: { tools: {} }, serverInfo }` |
| `notifications/initialized` | Notification (no `id`) — acknowledged silently, **no response written**. | *(none)* |
| `ping` | Health check. | `{}` |
| `tools/list` | Returns `AgentToolCatalog.All` formatted as MCP tools (`name`, `description`, `inputSchema`). | `{ tools: [...] }` |
| `tools/call` | Validates `params.name` & `params.arguments`, opens book via `BookSession.OpenReadOnlyAsync` (or reuses cached read-only session disposed cleanly on shutdown), executes via `AgentToolExecutor`. | `{ content: [{ type: "text", text: "<json>" }], isError: bool }` |
| Unknown method | Returns JSON-RPC error `-32601` (`Method not found`). Malformed JSON returns `-32700` (`Parse error`). Invalid params returns `-32602`. | `{ jsonrpc: "2.0", id, error: { code, message } }` |

### 5.5 In-App Agent Console (`Ctrl+K`) UX & Tool-Calling Loop `[PROPOSED]`

**Shortcut migration:**
- **`Ctrl+K`** opens the **Agent Console** in both Utharam and Familiar layouts.
- **`Alt+G`** stays the **Go To command palette** (`CommandPaletteDialog`).
- Update `ShellPage.xaml` accelerators (`OnAgentConsoleAccelerator` for `Ctrl+K`, `OnCommandPaletteAccelerator` for `Alt+G`), `LayoutProfile.FooterHints`, `LayoutProfile.ShortcutSheetRows`, `CommandCatalog.GlobalShortcuts`, and `README.md`.

**UX (`[PROPOSED] AgentConsoleDialog` or non-modal bottom/center overlay styled in Utharam tokens):**
- CLI-inspired clean transcript (`ScrollViewer` with `TheBook.MonoFontFamily` 12.5px output, muted kicker labels for `YOU`, `TOOL`, `AGENT`, `ERROR`), plus bottom prompt `TextBox` (`>` prefix, `TheBook.AccentInkBrush`).
- `Enter` sends; `Shift+Enter` inserts newline; `Esc` closes console (canceling any in-flight HTTP call first if busy); `↑`/`↓` cycles prompt history when input is empty or single-line.
- **Offline slash commands (zero API key required, instant local execution):**
  - `/help` — lists slash commands and setup hint
  - `/tb` `[from to]` — Trial Balance summary (calls `AgentToolExecutor`)
  - `/pl` `[from to]` — Profit & Loss summary
  - `/bs` `[asOf]` — Balance Sheet summary
  - `/ratios` `[from to]` — Ratio Analysis summary (wired once Task 2 merges)
  - `/accounts` `[search]` — matching chart accounts
  - `/daybook` `[from to]` — recent/filtered daybook entries
  - `/settings` — navigates to `SettingsPage` Agent section
  - `/clear` — clears transcript
- **Free-text chat (OpenAI-compatible tool-calling loop):**
  1. Resolve config: `settings.json` (`agent` section) with env-var fallbacks (`THEBOOK_AGENT_API_KEY`, `THEBOOK_AGENT_ENDPOINT`, `THEBOOK_AGENT_MODEL`).
  2. If API key is missing **and** endpoint is not a keyless local URL (e.g., user explicitly configured Ollama/LM Studio without requiring a key — see Open Question #3), display a friendly **setup hint** pointing to `/settings` and the env vars (never a red error wall).
  3. `POST {endpoint}/chat/completions` with `model`, `messages`, `tools` (OpenAI function schema derived directly from `AgentToolCatalog.All`), `tool_choice: "auto"`.
  4. While response `finish_reason == "tool_calls"` and `iteration < MaxToolTurns` (default **6**):
     - Show compact status line in transcript (e.g., `→ running trial_balance(...)`).
     - Execute each requested tool locally through `AgentToolExecutor` (strictly read-only against the active book session).
     - Append `role: "tool"` messages with `tool_call_id` and JSON result.
     - Re-POST to `/chat/completions`.
  5. Render final assistant text reply. Hard per-request timeout (e.g., 60s) and `CancellationToken` wired to dialog close / `Cancel` button.

**Config persistence (`AppSettings` extension in [`src/TheBook.Data/AppSettingsStore.cs`](../../src/TheBook.Data/AppSettingsStore.cs)):**

```csharp
// [PROPOSED] trailing optional parameter preserves backward compatibility
public sealed record AgentSettings(
    string? Endpoint = null,   // default "https://api.openai.com/v1"
    string? ApiKey = null,     // optional; env fallback THEBOOK_AGENT_API_KEY
    string? Model = null);     // e.g. "gpt-4o-mini" or local model name

public sealed record AppSettings(
    string? Theme,
    IReadOnlyList<RecentBook> RecentBooks,
    string? Layout = null,
    AgentSettings? Agent = null);
```

Precedence: explicit non-empty value in `settings.json` → env var fallback (`THEBOOK_AGENT_ENDPOINT`, `THEBOOK_AGENT_API_KEY`, `THEBOOK_AGENT_MODEL`) → default (`Endpoint = "https://api.openai.com/v1"`).

### 5.6 Security & Read-Only Constraints

- **Read-only enforced at 3 layers:** (1) no write/mutation tools in `AgentToolCatalog`, (2) `TheBook.Mcp` opens books via `BookSession.OpenReadOnlyAsync` (`SqliteOpenMode.ReadOnly` + `PRAGMA query_only=ON`), (3) `AgentToolExecutor` uses Dapper/report services exclusively with parameterized SQL — zero raw SQL tool.
- **No arbitrary file-read vulnerability:** `TheBook.Mcp` only opens the configured `--book` / `THEBOOK_BOOK` path; `list_recent_books` reads only `settings.json`.
- **No secret leakage:** never log or echo `ApiKey` into transcripts, tool payloads, stderr, or exception messages. Send `Authorization: Bearer <key>` only over HTTPS (or `http://localhost` / `http://127.0.0.1` for local Ollama/LM Studio; warn in Settings if non-loopback HTTP is entered).
- **Prompt-injection containment:** because v1 has **zero** mutation tools and zero network/shell tools, malicious ledger narrations cannot post vouchers, delete files, or execute commands.
- **Context bounds:** cap tool output rows (`limit <= 200`), truncate very long narration strings if needed, and cap agent loop at 6 tool rounds.

### 5.7 Test Strategy

| Layer | Test project | Key tests |
|---|---|---|
| Pure tool catalog | `[PROPOSED] TheBook.Agent.Tests` (or in `TheBook.Reports.Tests`) | Every tool has unique name, valid JSON Schema object, non-empty description; zero mutation tool names. |
| Tool executor (read-only) | `TheBook.Agent.Tests` | Seed temp book with sample vouchers; verify all 9 tools match `TrialBalanceService`/`ProfitAndLossService`/`BalanceSheetService`/`LedgerService`/`DaybookService` figures; verify `OpenReadOnlyAsync` succeeds **while** another `BookSession.OpenAsync` holds `.lock`; verify writes fail on read-only connection. |
| Slash commands | `TheBook.Agent.Tests` | Offline `/help`, `/tb`, `/pl`, `/bs`, `/accounts`, `/daybook` parse arguments and return readable output without HTTP. |
| OpenAI tool-calling loop | `TheBook.Agent.Tests` | Fake `HttpMessageHandler`: single-turn reply, multi-step tool call (`book_summary` → `trial_balance` → final answer), `MaxToolTurns` cap, missing key hint, HTTP 401/500 clean error, cancellation. |
| MCP stdio JSON-RPC | `TheBook.Agent.Tests` (or `TheBook.Mcp.Tests`) | Pipe in-memory `TextReader`/`TextWriter` streams: `initialize`, `notifications/initialized` emits zero bytes, `ping`, `tools/list` returns all tools, `tools/call` executes read-only, unknown method returns `-32601`, bad JSON returns `-32700`, missing `--book` returns graceful `isError: true`. |

---

## 6. Phasing, Integration Notes & Risks

### 6.1 Mapping to Approved Plan Tasks

| Wave | Task | Key deliverables | Key integration seams |
|---|---|---|---|
| **1 (parallel)** | Task 1 (Gateway + Dashboard) | `FamiliarMenu`, `GatewayPage/ViewModel`, `DashboardService`, `DashboardPage/ViewModel`, `ShellPage` routing for `Gateway`/`Dashboard`, `LayoutProfile` update, retire `HomePage.FamiliarSheet` | Add `DaybookNavigationRequest` & `ChartOfAccountsRequest`; leave `Ratios` route stub or ready for Task 5 |
| **1 (parallel)** | Task 2 (Ratio Analysis) | `RatioAnalysisModels`, `RatioAnalysisService`, tests, `RatioAnalysisPage/ViewModel`, `ReportsPage` link | Route `"Ratios"` wired in Task 5; Dashboard snapshot pulls top 3 in Task 5 |
| **1 (parallel)** | Task 3 (`TheBook.Agent` + `TheBook.Mcp`) | `BookSession.OpenReadOnlyAsync`, `SqliteConnectionFactory.OpenReadOnlyAsync`, `TheBook.Agent`, `TheBook.Mcp`, `TheBook.sln` wiring, tests | Adds `AgentSettings` to `AppSettings` (coordinate with Task 4/5 so no merge conflict in `AppSettingsStore.cs`) |
| **1 (parallel)** | Task 4 (Book Settings) | `BookSettingsPage/ViewModel`, slim `SettingsPage/ViewModel` with link | No `ShellPage`/`AppHost` edits in Task 4 — wired in Task 5 |
| **2 (integration)** | Task 5 (Wiring + Agent Console) | Register `BookSettingsViewModel`, `RatioAnalysisViewModel`, `AgentConsole` overlay/dialog, `Ctrl+K` swap, `SettingsPage` agent config UI, Dashboard↔Ratios snapshot, Gateway `R` route, palette backup/Tally call-site switch to `BookSettingsViewModel`, `README.md` update | Full `dotnet test TheBook.sln --nologo` + `dotnet build TheBook.sln -c Release --nologo` + live smoke |

### 6.2 Key Risks & Mitigations

1. **`Ctrl+K` muscle memory change:** existing users expect `Ctrl+K` to open Command Palette. **Mitigation:** keep `Alt+G` prominently in footer hints, header button tooltip, F1 shortcut sheet, and add `/help` + clear banner in Agent Console noting *"Use Alt+G for Go To navigation."*
2. **WinUI letter-key collisions on `GatewayPage`:** single-letter keys (`C`, `A`, `H`, `V`, `K`, `B`, `P`, `R`, `D`, `O`, `Q`, etc.) can interfere with typing or dialogs. **Mitigation:** gate on `KeyDown` (not global `KeyboardAccelerator`), verify no modifiers, no `ContentDialog`, and focused control is not a text input.
3. **SQLite concurrent read contention (`journal_mode=DELETE`):** because [`SqliteConnectionFactory.cs:26`](../../src/TheBook.Data/SqliteConnectionFactory.cs#L26) uses `DELETE` journal mode (not `WAL`), a writer transaction briefly holds an exclusive lock. **Mitigation:** `PRAGMA busy_timeout=5000;` on `OpenReadOnlyAsync` rides out normal posting transactions cleanly without altering existing journal mode or risking `.ledger-wal` portability surprises.
4. **Empty `GROUP BY` BLOB quirk in SQLite:** Dapper fails on untyped empty `SUM` aggregates in `GROUP BY` queries (already noted in [`TrialBalanceService.cs:111-113`](../../src/TheBook.Reports/TrialBalanceService.cs#L111-L113)). **Mitigation:** use `SqliteCommand` + explicit `DbDataReader` with `CAST(COALESCE(..., 0) AS INTEGER)` in `DashboardService`'s 6-month trend query.
5. **Tally group name edge cases:** custom user-renamed groups or nested Tally sub-groups could miss or double-count. **Mitigation:** match strictly on `IsGroup == true`, exact normalized canonical names + `AccountType` check, deduplicate leaves with a `visited` set, and fall back transparently to `"Needs more detail"`.
6. **Plaintext API key in `settings.json`:** convenient and matches existing `AppSettingsStore`, but anyone with local user-profile read access can see it. **Mitigation:** support `THEBOOK_AGENT_API_KEY` env var as the preferred secret path (documented in Settings & README) and consider Windows Credential Manager (`PasswordVault`) in a follow-up pass.
7. **`DaybookPage` `TypeIndex` coupling:** `DaybookViewModel` maps `TypeIndex - 1` directly to `(VoucherType)` enum order (`Opening=0 .. Purchase=6`). **Mitigation:** keep `DaybookNavigationRequest(VoucherType? Type)` converting via `(int)type + 1` and add a unit test asserting `TypeLabels[i]` matches `((VoucherType)(i - 1)).ToString()`.
8. **Missing Tally reference captures for Dashboard & Ratio Analysis:** `docs/research/tally-prime/shots/` has Gateway/Display More Reports/BS/P&L/TB captures but no Dashboard or Ratio Analysis shots. **Mitigation:** rely on the approved plan decisions and Utharam design tokens; keep both screens clean and self-explanatory rather than imitating unseen Tally layouts.

### 6.3 Open Questions (Non-Blocking Defaults Recommended)

1. **Familiar nav rail:** should `NavRail` add a `Gateway` item above `Home` when in Familiar mode, or keep `NavRail` identical (with `Home`/`Alt+1` opening Dashboard and a `Gateway` button on Dashboard + `Esc` from Dashboard)? *Recommendation: keep `NavRail` identical for v1; `Dashboard` ↔ `Gateway` via button/`O`/`Esc`, plus `"Gateway"` in `Alt+G`.*
2. **`Cash/Bank Book(s)` in Account Books:** omit for v1 until `LedgerPage` supports a group filter (`Cash-in-Hand` / `Bank Accounts`), or include disabled? *Recommendation: omit cleanly per plan wording ("listed as available only when implemented").*
3. **Keyless local OpenAI-compatible endpoints:** Ollama (`http://localhost:11434/v1`) and LM Studio (`http://localhost:1234/v1`) often accept requests without an API key. *Recommendation: allow empty `ApiKey` when `Endpoint` host is `localhost` or `127.0.0.1`; require a key for remote hosts.*
4. **Book Settings lock reminder:** when a user imports opening balances via CSV on `BookSettingsPage`, reload `IsCoreLocked` immediately (preserving existing behavior in [`SettingsPage.xaml.cs:256-261`](../../src/TheBook.App/Views/SettingsPage.xaml.cs#L256-L261)).
