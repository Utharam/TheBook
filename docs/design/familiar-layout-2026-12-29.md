# Familiar Layout & Feature Normalization — Implementation Design Spec

**Date:** 2026-12-29  
**Scope:** Roadmap §4 (Familiar Layout) + integration points with §3 (Audit-backed books) and §5 (Reports & scrutiny P1–P3)  
**Baseline:** branch `t3/design-spec-familiar-layout`  
**Status:** Design proposal — docs only, no source code changes  

> **Notation:** Existing types, files, columns, and methods are cited verbatim from the repository. All proposed new types, files, tables, columns, and APIs are marked **`[PROPOSED]`**.

---

## Visual & Scope Guardrails

- **Utharam visual language always wins.** Familiar mode reproduces *keyboard rhythm, screen skeleton, and field order only*. It must **never** introduce Tally colors, blue/yellow chrome, high-contrast 1990s box borders, or copied Tally visuals.
- All surfaces, typography, and accent treatments use existing tokens in [`Themes/Tokens.xaml`](../../src/TheBook.App/Themes/Tokens.xaml), [`Themes/Light.xaml`](../../src/TheBook.App/Themes/Light.xaml), and [`Themes/Dark.xaml`](../../src/TheBook.App/Themes/Dark.xaml): `TheBook.PaperBrush`, `TheBook.SurfaceBrush`, `TheBook.SurfaceAltBrush`, `TheBook.LineBrush`, `TheBook.InkBrush`, `TheBook.InkSecondaryBrush`, `TheBook.AccentFillBrush`, `TheBook.AccentInkBrush`, `TheBook.AccentSoftBrush`, `TheBook.AccentForegroundBrush`, `TheBook.DangerBrush`, `TheBook.WarningBrush`, `TheBook.SuccessBrush`, `TheBook.DisplayFontFamily` (Plus Jakarta Sans), `TheBook.MonoFontFamily` (JetBrains Mono), and `TheBook.IndexRowButtonStyle` / `TheBook.AccentButtonStyle` / `TheBook.KickerTextBlockStyle`.
- **Ledger integrity invariant:** posted vouchers stay immutable. Switching layout or toggling `F11` feature flags **never** mutates, hides from totals, or deletes accounting data.
- **Accounting-only scope:** no inventory/stock masters, units, godowns, batches, FIFO/weighted-average valuation, or GST/TDS/TCS statutory engines.

---

## 1. Layout Architecture

### 1.1 `AppLayout` Enum & Per-User Persistence

Layout choice is a **per-user UI preference** stored in `%LOCALAPPDATA%\TheBook\settings.json` alongside theme and recent books — never inside the `.ledger` file.

**Existing code:** [`src/TheBook.Data/AppSettingsStore.cs`](../../src/TheBook.Data/AppSettingsStore.cs)

```csharp
// Existing positional record (lines 10–12)
public sealed record AppSettings(
    string? Theme,
    IReadOnlyList<RecentBook> RecentBooks);
```

`SerializerOptions` uses `PropertyNamingPolicy = JsonNamingPolicy.CamelCase` and `WriteIndented = true`.

**`[PROPOSED]` Changes:**

1. Add `[PROPOSED] AppLayout` enum in `TheBook.App/Services/LayoutService.cs`:
   ```csharp
   public enum AppLayout
   {
       Utharam,   // default — calm voucher-sheet & report design
       Familiar,  // Tally-compatible keyboard rhythm & Gateway skeleton
   }
   ```
   *(Alternatively place `AppLayout` in `TheBook.Core` if `LayoutProfile` / `ShortcutProfile` live in `TheBook.Core.Commands` and are unit-tested from `TheBook.Core.Tests` — recommended so profile resolution has zero WinUI dependency.)*

2. Extend `AppSettings` in [`AppSettingsStore.cs`](../../src/TheBook.Data/AppSettingsStore.cs) with a **trailing optional parameter** to preserve source compatibility with existing callers (`new AppSettings("Dark", [])` in [`AppSettingsStoreTests.cs`](../../tests/TheBook.Data.Tests/AppSettingsStoreTests.cs)) and full JSON backward compatibility:
   ```csharp
   public sealed record AppSettings(
       string? Theme,
       IReadOnlyList<RecentBook> RecentBooks,
       string? Layout = null);
   ```
   - Existing `settings.json` files without `"layout"` deserialize with `Layout == null`.
   - `LayoutService.FromName(null)` (and any unknown value) resolves to `AppLayout.Utharam`.
   - Update the three fallback returns in `LoadCoreAsync` to `new AppSettings(null, [], null)` (or rely on the default `null`).
   - Add `"layout"` round-trip and missing-property backward-compatibility tests in `AppSettingsStoreTests.cs`.

### 1.2 `LayoutService` `[PROPOSED]`

Modeled directly on [`src/TheBook.App/Services/ThemeService.cs`](../../src/TheBook.App/Services/ThemeService.cs):

| Member | Behavior |
|---|---|
| `Current` (`AppLayout`) | Defaults to `AppLayout.Utharam`. |
| `CurrentProfile` (`LayoutProfile`) | Derived from `Current` via `LayoutProfiles.For(Current)`. |
| `event Action<AppLayout>? LayoutChanged` | Raised after `Apply(...)` so `ShellPage`, `HomePage`, `SettingsPage`, `ManualJournalPage`, and report pages update footer hints, visible accelerators, and screen templates without requiring a restart. |
| `static AppLayout FromName(string? name)` | `"Familiar"` → `AppLayout.Familiar`; anything else (including `null`/empty) → `AppLayout.Utharam`. |
| `static string ToName(AppLayout layout)` | `"Familiar"` / `"Utharam"`. |
| `void Apply(AppLayout layout)` | Updates `Current` and `CurrentProfile`, raises `LayoutChanged`. Unlike `ThemeService`, it does not need a `Window` title-bar attachment. |

**Wiring:**
- Register `services.AddSingleton<LayoutService>()` in [`src/TheBook.App/AppHost.cs`](../../src/TheBook.App/AppHost.cs).
- In [`src/TheBook.App/MainWindow.xaml.cs`](../../src/TheBook.App/MainWindow.xaml.cs), load `settings.Layout` alongside `ApplySavedTheme(themeService)` (same non-blocking startup pattern; fallback to `Utharam` on missing/corrupt file).
- In [`src/TheBook.App/ViewModels/SettingsViewModel.cs`](../../src/TheBook.App/ViewModels/SettingsViewModel.cs) and [`SettingsPage.xaml`](../../src/TheBook.App/Views/SettingsPage.xaml): inject `LayoutService`, expose `SelectedLayout` + `SetLayoutAsync(AppLayout)`, add a `RadioButtons` pair under **Appearance** (`Utharam (default)` / `Familiar layout (Tally-style keyboard)`), matching the existing `ThemePicker` pattern.
- In [`src/TheBook.App/Views/ShellPage.xaml.cs`](../../src/TheBook.App/Views/ShellPage.xaml.cs): add palette command `"action.layout"` ("Switch layout (Utharam / Familiar)") in `BuildPaletteCommandsAsync()` alongside `"action.theme"`.

### 1.3 Centralized `LayoutProfile` & `ShortcutProfile` `[PROPOSED]`

Keep pure keyboard/layout metadata in `TheBook.Core.Commands` (no WinUI dependency) so it can be unit-tested in `TheBook.Core.Tests` and consumed by `CommandCatalog`, `ShellPage`, `ManualJournalPage`, `TreeTable`, and all report pages.

```csharp
// [PROPOSED] src/TheBook.Core/Commands/ShortcutProfile.cs
public enum ShortcutAction
{
    // Global shell
    GoToPalette,
    CommandPalette,
    ShortcutSheet,
    CompanyLibrary,
    PeriodFocus,
    RailHome, RailFlows, RailDaybook, RailLedger,
    RailReports, RailOpeningBalances, RailAccounts, RailSettings,

    // Voucher entry / type switching
    NewContra, NewPayment, NewReceipt, NewJournal,
    NewSales, NewPurchase,
    EntryDate, AddLine, PostVoucher, RemoveLine, AutoBalance,

    // Features & config
    BookFeatures,       // F11
    Configure,          // F12

    // Reports & TreeTable
    ReportFind,         // Ctrl+F
    ReportExport,       // Ctrl+E
    ReportToggleDetail, // Alt+F1 (expand/collapse all)
    ReportExpandAll,    // Ctrl+] (kept as alias)
    ReportCollapseAll,  // Ctrl+[ (kept as alias)
    ReportGroupLedgerToggle, // Alt+L (Trial Balance)
    ReportStepPrev,     // [
    ReportStepNext,     // ]
    ReportSaveView,     // Ctrl+L (P3-7 / F4)
}

public sealed record ShortcutBinding(
    ShortcutAction Action,
    string Keys,          // display & chord key, e.g. "Alt+F1", "F8"
    CommandScope Scope,
    string Label,
    bool RequiresBook = false,
    bool RequiresFamiliarLayout = false,
    bool RequiresFeatureFlag = false);

public sealed record ShortcutProfile(
    AppLayout Layout,
    IReadOnlyList<ShortcutBinding> Bindings)
{
    public string? KeysFor(ShortcutAction action) => ...;
    public IReadOnlyList<ShortcutBinding> ForScope(CommandScope scope) => ...;
    public string FormatHints(params ShortcutAction[] actions) => ...;
}

public sealed record LayoutProfile(
    AppLayout Layout,
    string DisplayName,
    bool UseGatewayHome,
    bool UseCompactVoucherFlow,
    bool ShowVoucherTypeKeyHints,
    bool EnableExtendedVoucherKeys, // F8/F9 when feature-enabled
    ShortcutProfile Shortcuts);
```

### 1.4 Migration of Existing Shortcuts (Zero Regressions)

**Audit of current hard-coded bindings:**

| Location | Existing binding(s) | Behavior today | Migration to `ShortcutProfile` |
|---|---|---|---|
| [`ShellPage.xaml`](../../src/TheBook.App/Views/ShellPage.xaml#L10-L28) | `Alt+G`, `Ctrl+K`, `F4–F7`, `F1`, `F3`, `Alt+F2`, `Alt+1–8` | Declared directly as `<KeyboardAccelerator>` elements | Keep accelerators in XAML (WinUI reliability), add `F8`/`F9`/`F11`/`F12` accelerators that consult `LayoutService.CurrentProfile` and `CommandDispatcher` before setting `args.Handled = true`. |
| [`ShellPage.xaml.cs`](../../src/TheBook.App/Views/ShellPage.xaml.cs#L317-L343) | `OnEntryAccelerator` (`F4–F7`) | Yields when `ContentFrame.Content is ManualJournalPage`; otherwise calls `NavigateToAsync("ManualJournal", new ManualEntryRequest(type))` | Extend switch to handle `F8`→`Sales` and `F9`→`Purchase` when allowed by active layout/feature flag; keep yielding to `ManualJournalPage`. |
| [`ManualJournalPage.xaml`](../../src/TheBook.App/Views/ManualJournalPage.xaml#L22-L29) | `Ctrl+Enter`, `F2`, `F4–F7`, `Alt+A` | `OnTypeAccelerator` switches type **in place** without losing lines | Add `F8`/`F9` to `OnTypeAccelerator` (only when Sales/Purchase enabled in `ManualJournalViewModel.AvailableTypes`). Keep `F4–F7` identical in both layouts. |
| [`ManualJournalPage.xaml.cs`](../../src/TheBook.App/Views/ManualJournalPage.xaml.cs#L225-L315) | `Ctrl+Del`/`Ctrl+Back`, `=` / `+` (auto-balance), `D`/`C` (side), `↑`/`↓`, `Enter` | Handled in `OnLinesPreviewKeyDown` | Keep exact behavior; gate only the extended Familiar Enter choreography on `LayoutService.CurrentProfile.UseCompactVoucherFlow` (see §2.2). |
| [`TreeTable.xaml.cs`](../../src/TheBook.App/Controls/TreeTable.xaml.cs#L326-L420) | `Ctrl+]` Expand all, `Ctrl+[` Collapse all, arrows, `Home`/`End`, `PgUp`/`PgDn`, `←`/`→`, `Space`/`Enter` | Direct `OnRowsPreviewKeyDown` | **Gap closed:** add `Alt+F1` toggle (Detailed/Condensed = Expand All / Collapse All) calling the existing `ExpandAll()` / `CollapseAll()` **and** notifying view model persistence (roadmap P1-6f). Keep `Ctrl+]` and `Ctrl+[` as permanent aliases in both layouts. |
| [`TrialBalancePage.xaml.cs`](../../src/TheBook.App/Views/TrialBalancePage.xaml.cs), [`ProfitAndLossPage.xaml.cs`](../../src/TheBook.App/Views/ProfitAndLossPage.xaml.cs), [`BalanceSheetPage.xaml.cs`](../../src/TheBook.App/Views/BalanceSheetPage.xaml.cs) | `Alt+F2` (via Shell `IPeriodFocus`); **no `Ctrl+E` or `Ctrl+F` wired yet** | Export is button-flyout only; no Find bar yet | Add `IReportShortcuts` `[PROPOSED]` interface (`OpenConfigure()`, `ToggleFind()`, `OpenExport()`, `ToggleDetail()`, `StepPeriod(int delta)`). Wire `Ctrl+E` (Export flyout), `Ctrl+F` (Find bar), `F12` (Configure popover), `Alt+F1` (detail toggle), and `[` / `]` (step period when focus is not in a text input) uniformly across TB/P&L/BS/Daybook/Ledger. |
| [`DaybookPage.xaml.cs`](../../src/TheBook.App/Views/DaybookPage.xaml.cs) | `Ctrl+F`, arrows, `Home`/`End`, `PgUp`/`PgDn`, `Enter`, `Space`, `←`/`→` | Wired directly | Implement `IReportShortcuts` where applicable; keep `Esc` clearing `SearchBox` before leaving page. |
| [`LedgerPage.xaml.cs`](../../src/TheBook.App/Views/LedgerPage.xaml.cs) | `Ctrl+F` (account search), `Ctrl+E` (CSV export directly), `Alt+F2` | Wired directly | Upgrade `Ctrl+E` to open Export flyout once XLSX/PDF/CSV options align, or keep CSV default while matching `IReportShortcuts`. |
| [`ReportsPage.xaml`](../../src/TheBook.App/Views/ReportsPage.xaml) | `T` (TB), `P` (P&L), `B` (BS) | Direct page accelerators | Keep unchanged in both layouts; add future `D` (Daybook) / `L` (Ledger) only if non-conflicting. |
| [`VoucherDetailPage.xaml`](../../src/TheBook.App/Views/VoucherDetailPage.xaml) | `Ctrl+D` (Duplicate), `Alt+R` (Reverse), `PgUp`/`PgDn` (prev/next voucher), `↑`/`↓`/`Home`/`End`/`Enter` | Wired directly | Keep unchanged; note that `PgUp`/`PgDn` navigates vouchers on detail view and scrolls 10 rows on `TreeTable`/`DaybookPage`. |

**Footer & F1 shortcut sheet:**
- Replace hard-coded strings in `ShellPage.ShowShortcutCheatSheetAsync()` ([`ShellPage.xaml.cs:718-733`](../../src/TheBook.App/Views/ShellPage.xaml.cs#L718-L733)) and `UpdateFooterHints()` with reads from `LayoutService.CurrentProfile.Shortcuts` plus `CommandCatalog.GlobalShortcuts`.
- All non-conflicting extras remain active and visible in **both** layouts:
  - `F1` — Shortcut sheet (shows the active profile's bindings + current screen's hints)
  - `F3` — Company library
  - `Alt+G` / `Ctrl+K` — Go To / command palette (always available, even with no book open)
  - `Alt+1` through `Alt+8` — Left-rail destinations (Home, Flows, Daybook, Ledger, Reports, Opening Balances, Accounts, Settings)
- **Precedence rule:** A `ContentDialog` or open `AutoSuggestBox` dropdown owns `Enter`/`Esc`/arrows; `ShellPage` never steals them (`HasOpenContentDialog()`). Text inputs (`TextBox`, `SmartDateBox`, `AutoSuggestBox`) own `[` and `]` so period stepping only fires when focus is outside text inputs.
- **No conflict with `F5`:** `Alt+L` is reserved for Trial Balance Group-wise / Ledger-wise toggle (roadmap P2-3); `F5` remains globally **New Payment** in both layouts.

**Command catalog update:** Extend [`CommandCatalog.cs`](../../src/TheBook.Core/Commands/CommandCatalog.cs) and [`CommandDispatcher.cs`](../../src/TheBook.App/Services/CommandDispatcher.cs) so `CommandCatalog` exposes `entry.sales` (`F8`), `entry.purchase` (`F9`), `book.features` (`F11`), and `report.configure` (`F12`), filtered by `CommandDispatcher.CanExecute` against open-book state, active `LayoutProfile`, and active book feature flags (see §3.5).

---

## 2. Familiar Gateway Home & Voucher-Entry Choreography

### 2.1 Gateway-Style Home (Familiar Layout Only)

When `LayoutService.Current == AppLayout.Familiar`, [`HomePage.xaml`](../../src/TheBook.App/Views/HomePage.xaml) swaps its visual template (or switches between two `UserControl` views inside `HomePage`: existing calm sheet vs `[PROPOSED] GatewayHomeView`), **reusing the exact same `HomeViewModel`** so no accounting query logic is duplicated.

**Structure (single calm Utharam sheet, max width 1040, `TheBook.PaperBrush` background):**

1. **Compact Masthead:** book name (`TheBook.DisplayTitleTextBlockStyle` scaled to page title or `26px`), FY label, as-of date, base currency, and a single subtle `IN BALANCE` / `OUT OF BALANCE` / `NO ENTRIES YET` badge — reusing the exact existing bindings (`BookName`, `FiscalYearText`, `AsOfText`, `CurrencyText`, `BalanceBadgeText`, `FiscalYearNotice`).
2. **Compact Equation Strip:** one horizontal 3-cell hairline bar (`Assets = Liabilities + Equity`) using `TheBook.SurfaceBrush` + `TheBook.LineBrush`, instead of the large hero block.
3. **Grouped Command Sheet** (four columns on wide windows, 2×2 below 900px, matching `HomePage.UpdateEquationLayout()`):
   - **TRANSACTIONS:**
     - `F4` Contra
     - `F5` Payment
     - `F6` Receipt
     - `F7` Journal
     - `F8` Sales *(accounting-only; hidden until F2 or when disabled)*
     - `F9` Purchase *(accounting-only; hidden until F2 or when disabled)*
     - Flows
   - **MASTERS:**
     - Chart of Accounts (`Alt+7`)
     - Opening Balances (`Alt+6`)
     - Cost Centres *(only when enabled via `F11`)*
   - **REPORTS:**
     - Balance Sheet (`B` or click)
     - Profit & Loss (`P` or click)
     - Trial Balance (`T` or click)
     - Daybook (`Alt+3`)
     - Ledger (`Alt+4`)
     - Review scan *(when P1-3 lands)*
     - Personalized Reports *(disabled placeholder — see §4)*
   - **UTILITIES:**
     - `F11` Features *(per-book flags)*
     - `F3` Switch / Company Library
     - `Alt+8` Settings (Backup / Import / Export)
     - `Alt+G` Go To / Palette
4. **Row styling:** Every row uses `TheBook.IndexRowButtonStyle` with a left-aligned mono keycap hint (`TheBook.MonoFontFamily`, `TheBook.AccentInkBrush` or `TheBook.InkSecondaryBrush`, no solid yellow/blue highlight blocks).
5. **Recent Entries strip:** compact 4-row preview underneath reusing `RecentEntries` and `OnRecentEntryClick`, keeping continuity with Utharam Home.
6. **Keyboard navigation on Gateway Home:**
   - Initial focus lands on the first command (`Vouchers` / `Journal`) rather than a hero CTA button.
   - `↑` / `↓` moves within a group; `←` / `→` moves across groups; `Enter` invokes; single-letter mnemonic jump is optional later (F4 polish) so it never collides with `Alt+G` or `F` keys.
   - `Esc` shows the existing exit confirmation prompt (`ShellPage.ShowExitPromptAsync()`).
   - **Live layout switch:** toggling Utharam ↔ Familiar immediately swaps the view via `LayoutService.LayoutChanged`.

### 2.2 Familiar Voucher-Entry Choreography

Both layouts share [`ManualJournalPage`](../../src/TheBook.App/Views/ManualJournalPage.xaml) and [`ManualJournalViewModel`](../../src/TheBook.App/ViewModels/ManualJournalViewModel.cs), plus existing controls (`SmartDateBox`, `AccountComboPicker`), `AmountExpression.TryEvaluateMinor`, and immutable `PostingService.PostManualAsync`.

**Field order (left-to-right / top-to-bottom):**

1. **Compact Posting Context Bar** *(roadmap P1-9)*: single hairline strip (`TheBook.SurfaceAltBrush`, `TheBook.MonoFontFamily`, 11px) showing active book name, base currency, fiscal year, and lock-date status (once P3-3 lands).
2. **Voucher Header:**
   - `Voucher Type` (`ComboBox`, switchable at any time via `F4–F7`, and `F8–F9` in F2 — **in place**, preserving entered lines).
   - `Date` (`SmartDateBox`, `F2` focuses input; sticky last-posted date preserved via `ManualJournalViewModel.LastEntryDates`).
   - `Reference` (`TextBox`, optional invoice/bill/cheque reference).
3. **Lines Grid:** `Account` (`AccountComboPicker`) → `Side` (`Dr`/`Cr` `ComboBox`, `D`/`C` single-key flip) → `Amount` (`TextBox`, inline arithmetic via `AmountExpression`, `=` auto-balances) → *(optional inline chips/sub-panel when `F11` enabled: FX currency/rate, Cost Centre split trigger, Bill Ref trigger)* → `Memo` (optional per line).
   - *Familiar compact density:* slightly tighter vertical row padding (e.g., `Margin="12,2"` instead of `"16,4"`), hairline dividers using `TheBook.LineBrush`, **no** heavy grid boxes or inverted colors.
4. **Totals & Actionable Variance Bar** *(roadmap P1-8)*: shows `Total Debit`, `Total Credit`, and explicit side/magnitude variance (e.g., *"Credits are short by 1,000.00 — add to a Credit line or reduce Debit."*).
5. **Narration at the bottom:** full-width multi-line `TextBox` below the lines grid (already in this position in [`ManualJournalPage.xaml:228-249`](../../src/TheBook.App/Views/ManualJournalPage.xaml#L228-L249)).
6. **Sticky footer:** `Add line`, `Cancel`, `Post` (`TheBook.AccentButtonStyle`).

**Enter / Esc choreography in Familiar mode (`UseCompactVoucherFlow == true`):**

| Focus / State | `Enter` | `Esc` |
|---|---|---|
| `AccountComboPicker` with suggestion dropdown open | Accepts highlighted account (`AccountChosen`), auto-fills balancing amount if empty, moves to `Amount` | Closes dropdown only; stays on `Account` |
| `AccountComboPicker` with **blank** text on a **balanced** line (`Lines.Count >= 2` and `DifferenceMinor == 0` and row is untouched/empty) | **Jumps straight to `Narration`** (classic Tally end-of-lines rhythm) | Proceeds to leave-guard (`ConfirmLeaveAsync`) |
| `Date` (`SmartDateBox`) | Commits date, moves to `Reference` (or first line `Account` if user skips Ref) | Leaves / prompts discard if dirty |
| `Reference` | Moves to Line 1 `Account` | Leaves / prompts discard if dirty |
| `Side` (`ComboBox`, closed) | Advances to `Amount` | Leaves / prompts discard if dirty |
| `Amount` | Commits arithmetic (`CommitRowAmount`); if voucher is now **balanced** and this is the last line, advances to `Narration` (with `Memo` still reachable via `Tab`); otherwise advances to next line `Account` (adding a blank line if on the last row) | Leaves / prompts discard if dirty |
| `Memo` | Advances to next line `Account` (or `Narration` if balanced on last line) | Leaves / prompts discard if dirty |
| `Narration` | Inserts newline only when `Shift+Enter`; plain `Enter` opens a lightweight **"Accept? (Y / Enter to post, N / Esc to keep editing)"** confirm state *when `CanPost` is true* — **or** user presses `Ctrl+Enter` at any time to post immediately | Cancels Accept prompt if shown; otherwise `ConfirmLeaveAsync` |
| Anywhere on page | `Ctrl+Enter` posts immediately if `CanPost`, else calls `RevealValidationErrors()` | Never bypasses unsaved-draft confirmation when `IsDirty` |

> **Important:** In **Utharam** mode (default), `Enter` inside `Narration` keeps inserting newlines (`AcceptsReturn="True"`) and `Enter` in `Amount` keeps the existing behavior (add line or move to next line `Account`). Only `LayoutProfile.UseCompactVoucherFlow` changes the Enter-to-Narration / Enter-to-Accept rhythm.

---

## 3. Feature Normalization Designs

### 3.0 Schema Migration Strategy (Prerequisite for F2/F3)

**Current limitation found in code:**
- [`src/TheBook.Data/MigrationRunner.cs`](../../src/TheBook.Data/MigrationRunner.cs) defines `internal const int CurrentVersion = 1` and only loads `001_initial.sql`.
- [`src/TheBook.Data/BookSession.cs`](../../src/TheBook.Data/BookSession.cs#L95-L99) **throws `InvalidOperationException`** if `version < MigrationRunner.CurrentVersion` instead of running pending migrations!
- [`src/TheBook.Data/TheBook.Data.csproj`](../../src/TheBook.Data/TheBook.Data.csproj#L13-L16) embeds only `001_initial.sql` explicitly as an `<EmbeddedResource>`.

**`[PROPOSED]` Migration upgrade (required before any new table):**
1. Refactor `MigrationRunner` to hold an ordered list of embedded migrations:
   - `1` → `001_initial.sql` (existing, immutable — never edit)
   - `2` → `002_book_features_and_fx.sql` `[PROPOSED]` (F2: `book_features`, `fx_amount_minor`, `fx_scale`, `cost_categories`, `cost_centres`, `voucher_line_cost_allocations`)
   - `3` → `003_bill_by_bill.sql` `[PROPOSED]` (F3: `bills`, `bill_allocations`, optional `accounts.is_bill_wise`)
   *(If audit-backed roadmap P1-1/P1-2 lands first, its `audit_notes` / `audit_events` migration takes version `2`, and Familiar F2 shifts to `3`, F3 to `4`. Never reuse a version number.)*
2. Update `BookSession.OpenAsync`: when `version < MigrationRunner.CurrentVersion`, create an automatic pre-migration safety backup copy (`{path}.pre-v{CurrentVersion}.bak` or atomic SQLite backup via `BackupDatabase`), then run `MigrationRunner.ApplyAsync(connection, cancellationToken)` in a transaction per version step, inserting into `schema_migrations` and updating `PRAGMA user_version`.
3. Keep `version > CurrentVersion` throwing `BookVersionException` (forward-compatibility refusal stays intact).
4. Add `<EmbeddedResource>` entries in `TheBook.Data.csproj` for each new `.sql` file.
5. **Backups & JSON export:**
   - [`BackupService.cs`](../../src/TheBook.Data/BackupService.cs) uses `session.Connection.BackupDatabase(target)` and re-opens via `BookSession.OpenAsync`, so all new SQLite tables are automatically included.
   - [`JsonExporter.cs`](../../src/TheBook.Data/ImportExport/JsonExporter.cs) currently writes `schemaVersion: 1`. Bump to `2` (or `3`) whenever exporting new tables/columns (`bookFeatures`, `fxAmountMinor`, `fxScale`, `costCategories`, `costCentres`, `costAllocations`, `bills`, `billAllocations`) while preserving all existing keys and deterministic ordering.
6. **Conventions for all new DDL:** match [`001_initial.sql`](../../src/TheBook.Data/Migrations/001_initial.sql) — `TEXT PRIMARY KEY` (UUID `"N"` format), `INTEGER` booleans with `CHECK (... IN (0,1))`, signed/unsigned minor units as `INTEGER`, dates as ISO `yyyy-MM-dd`, timestamps as ISO 8601 `"O"`.

---

### 3.1 F8 Sales / F9 Purchase (Accounting-Only)

**What already exists in the codebase:**
- `VoucherType.Sales` and `VoucherType.Purchase` exist in [`src/TheBook.Core/VoucherType.cs`](../../src/TheBook.Core/VoucherType.cs).
- `VoucherNumbering.PrefixFor` already maps them to `"SL"` and `"PU"` in [`src/TheBook.Core/VoucherNumbering.cs`](../../src/TheBook.Core/VoucherNumbering.cs).
- `vouchers.type` `CHECK` constraint already permits `'Sales'` and `'Purchase'` in [`001_initial.sql`](../../src/TheBook.Data/Migrations/001_initial.sql#L30).
- [`TallyXmlImportPlanner.cs`](../../src/TheBook.Data/ImportExport/Tally/TallyXmlImportPlanner.cs#L735-L746) already imports Tally `SALES`, `PURCHASE`, `CREDIT NOTE`→`Sales`, `DEBIT NOTE`→`Purchase`.
- [`TallyExportXmlWriter.cs`](../../src/TheBook.Data/ImportExport/Tally/TallyExportXmlWriter.cs#L196-L228) already exports them with `ISINVOICE = No` and `LEDGERENTRIES.LIST`.
- **No schema migration required.**

**What currently blocks manual entry:**
- [`ManualJournalViewModel.cs`](../../src/TheBook.App/ViewModels/ManualJournalViewModel.cs#L95-L101): `EntryTypes` contains only `[Journal, Receipt, Payment, Contra]`. Its XML doc says *"Sales and Purchase stay Flow templates and are not offered."*
- [`CommandCatalog.cs`](../../src/TheBook.Core/Commands/CommandCatalog.cs): no `entry.sales` / `entry.purchase` entries.
- [`CommandDispatcher.cs`](../../src/TheBook.App/Services/CommandDispatcher.cs#L39-L45): maps only receipt/payment/contra; defaults everything else to `VoucherType.Journal`.
- [`ShellPage.xaml.cs`](../../src/TheBook.App/Views/ShellPage.xaml.cs#L329-L335) and [`ManualJournalPage.xaml.cs`](../../src/TheBook.App/Views/ManualJournalPage.xaml.cs#L209-L215): only bind `F4–F7`.
- Note: [`SampleFlows.cs`](../../src/TheBook.Data/SampleFlows.cs#L82-L130) currently models `Cash Sale` and `Credit Sale` with `VoucherType.Journal` steps; leave existing sample flows unchanged (they remain valid).

**`[PROPOSED]` Design:**
1. **Voucher types:** Add `VoucherType.Sales` and `VoucherType.Purchase` to `ManualJournalViewModel.EntryTypes` when `sales_purchase_enabled` feature flag is on (default **on** for new books or in Familiar mode; see §3.5 — keeping them out of Utharam if the user turns the flag off keeps existing UX calm).
2. **Default side hints (non-enforcing):**
   - When opening a blank `Sales` voucher: starter line 0 defaults to `Debit` (party / cash / bank), line 1 defaults to `Credit` (sales / income ledger). Optional helper text: *"Accounting-only sale — no inventory or GST."*
   - When opening a blank `Purchase` voucher: starter line 0 defaults to `Debit` (purchase / expense ledger), line 1 defaults to `Credit` (supplier / cash / bank).
   - Switching type in place (`F4–F9`) **never** clears lines or flips existing sides.
3. **Posting invariants:** Identical to `VoucherValidator.Validate` — ≥ 2 lines, non-zero amounts, active leaf accounts only, `SUM(amount_minor) == 0`, date ≥ `BooksStartDate`, unique `SL-YYYY-####` / `PU-YYYY-####` sequence via `SequenceRepository`. No inventory fields, no GST tax splits, no invoice line-item table.
4. **Duplication:** Existing behavior (*"duplicating always opens as a Journal"*) stays unchanged unless explicitly revisited in F4.
5. **Report coverage:** Automatically included in Trial Balance, P&L, Balance Sheet, Ledger, and Daybook (which filter/read `voucher_lines` / `vouchers` across all types). Confirm Daybook voucher-type filter dropdown includes `Sales` and `Purchase`.
6. **Tally round-trip:** Already supported at the accounting-voucher level (`ISINVOICE = No`).

---

### 3.2 Forex Enabling (`F11 Features`)

**What already exists in the codebase:**
- [`001_initial.sql`](../../src/TheBook.Data/Migrations/001_initial.sql#L56-L57): `voucher_lines` already has `currency_code TEXT` and `fx_rate TEXT`.
- [`VoucherRepository.InsertAsync`](../../src/TheBook.Data/Repositories/VoucherRepository.cs#L148-L162): hard-codes `currencyCode = session.Settings.Currency` and `fx_rate = NULL`.
- [`VoucherRepository.GetLinesAsync`](../../src/TheBook.Data/Repositories/VoucherRepository.cs#L70-L87) and [`VoucherLine`](../../src/TheBook.Core/Voucher.cs) / [`VoucherLineDraft`](../../src/TheBook.Core/VoucherDraft.cs): **do not read or carry** `currency_code` or `fx_rate`.
- [`JsonExporter.cs`](../../src/TheBook.Data/ImportExport/JsonExporter.cs#L52-L159): **already exports** `currency_code` and `fx_rate`.
- **No floating-point money anywhere** — `Money` uses `long MinorUnits` and `decimal` scale conversion with `MidpointRounding.AwayFromZero` ([`src/TheBook.Core/Money.cs`](../../src/TheBook.Core/Money.cs#L12-L18)).

**Tally import gap (exact code reality):**
- [`TallyXmlImportPlanner.TryParseAmountMinor`](../../src/TheBook.Data/ImportExport/Tally/TallyXmlImportPlanner.cs#L801-L824) finds `candidate.LastIndexOf('=')` and **discards everything before `=`**, storing only the base-currency amount.
- [`TallyLedgerLineRecord`](../../src/TheBook.Data/ImportExport/Tally/TallyXmlSourceModels.cs#L46) holds only `(string LedgerName, string? AmountText)` — no currency code, rate, or foreign amount.
- The planner explicitly adds a note: *"foreign-currency detail were not stored."* ([`TallyXmlImportPlanner.cs:235`](../../src/TheBook.Data/ImportExport/Tally/TallyXmlImportPlanner.cs#L235)).
- [`TallyExportPlanner.cs:685`](../../src/TheBook.Data/ImportExport/Tally/TallyExportPlanner.cs#L685) similarly notes FX detail is not exported.

**`[PROPOSED]` Schema (`002_book_features_and_fx.sql`):**

Keep `voucher_lines.amount_minor` **strictly in the book's base currency** (`book.base_currency`, scale `book.decimal_places`). This preserves every single existing SQL aggregate in `TrialBalanceService`, `ProfitAndLossService`, `BalanceSheetService`, `DaybookService`, and `LedgerService` with zero change!

Add two nullable columns to `voucher_lines` (alongside existing `currency_code` and `fx_rate`):

```sql
ALTER TABLE voucher_lines ADD COLUMN fx_amount_minor INTEGER; -- signed, same Dr/Cr sign as amount_minor
ALTER TABLE voucher_lines ADD COLUMN fx_scale INTEGER CHECK (fx_scale IS NULL OR fx_scale BETWEEN 0 AND 4);
```

- When a line is in base currency (default): `currency_code = book.base_currency`, `fx_rate = NULL`, `fx_amount_minor = NULL`, `fx_scale = NULL`.
- When a line is in a foreign currency (e.g., `USD` in an `INR` book):
  - `currency_code` = `'USD'` (3-letter uppercase ISO code).
  - `fx_amount_minor` = signed foreign minor units (e.g., `-10000` for `$100.00 Dr`).
  - `fx_scale` = foreign decimal places (0–4, e.g., `2`).
  - `fx_rate` = exact decimal string using `CultureInfo.InvariantCulture` (e.g., `"83.5025"`), representing **base currency units per 1 unit of foreign currency** (`base_major = fx_major * fx_rate`).
  - `amount_minor` = exact converted base minor units (negative = Dr, positive = Cr).

**Conversion & rounding policy:**
- Pure helper `[PROPOSED] FxConversion.ToBaseMinor(long fxAmountMinor, int fxScale, decimal fxRate, int baseScale)` in `TheBook.Core`:
  1. Require `fxRate > 0`, `fxScale` and `baseScale` in `0..4`, `fxAmountMinor != 0`.
  2. Convert with `decimal` (never `double`/`float`): `baseMajor = (fxAmountMinor / ScaleFactor(fxScale)) * fxRate`.
  3. Round once with `decimal.Round(baseMajor, baseScale, MidpointRounding.AwayFromZero)` (matching [`Money.FromMajor`](../../src/TheBook.Core/Money.cs#L16)).
  4. Multiply by `ScaleFactor(baseScale)` with `checked((long)...)`.
- **Rounding tolerance rule:** If a user enters both foreign amount and an explicit base amount (e.g., from a bank statement), allow storing the bank's exact `amount_minor` and recompute/display the implied effective rate (within a small tolerance warning, never silently mutating the posted base amount).

**FX gain/loss policy (manual, explicit, accounting-only):**
- **No automatic unrealized FX revaluation** (explicitly excluded by roadmap §6).
- **Realized FX difference on settlement** (e.g., invoice booked at `₹83.00/USD`, settled at `₹84.50/USD`):
  - The user posts an explicit balancing line to their chosen `FX Gain / Loss` revenue/expense ledger (optional helper button `[PROPOSED] "Add FX diff line"` on the draft sheet when `fx_enabled` is on and a single-account gain/loss ledger is configured in `book_features`).
  - All double-entry checks still validate the final base-currency `amount_minor` sum equals zero.

**Validation invariants (added to `VoucherValidator`):**
1. If `currency_code` is null or equals `settings.Currency`: `fx_rate`, `fx_amount_minor`, `fx_scale` must all be `NULL`.
2. If `currency_code != settings.Currency`:
   - Reject posting if book feature `fx_enabled` is false (prevent accidental FX lines while feature is off; existing historical FX lines still read/reverse cleanly!).
   - `currency_code` must be 3 ASCII uppercase letters.
   - `fx_amount_minor` must be non-null, non-zero, and have the **same sign** as `amount_minor`.
   - `fx_scale` must be `0..4`.
   - `fx_rate` must parse as invariant `decimal > 0`.
3. `SUM(amount_minor) == 0` **in base currency** (unchanged invariant).
4. **Reversal:** [`PostingService.ReverseAsync`](../../src/TheBook.Data/PostingService.cs#L325-L341) negates both `amount_minor` and `fx_amount_minor` (checking `!= long.MinValue` for both) and copies `currency_code`, `fx_rate`, `fx_scale`.

**Report treatment:**
- TB, P&L, and BS stay strictly **base currency** — zero change to statement totals or balance checks.
- `VoucherDetailPage` shows an optional subtle FX annotation under any foreign-currency line (e.g., `USD 100.00 @ 83.5025` in `TheBook.MonoFontFamily`, `TheBook.InkSecondaryBrush`).
- `LedgerPage` optionally shows a muted FX hint in Narration/Memo when `fx_enabled` and `F12` option `"Show original FX"` is toggled on.
- Report FX translation/revaluation columns remain **out of scope**.

**Tally import follow-up (separate small slice inside F2):**
- Extend `TallyLedgerLineRecord` to preserve raw `AmountText` parts when `=` is present (e.g., `"-100.00 USD = -8350.25 INR"` or `"$100.00 @ ₹83.5025/$ = ₹8350.25"`), populate `currency_code`, `fx_amount_minor`, `fx_scale`, `fx_rate` when unambiguous; otherwise keep base-currency-only with the existing warning note.

---

### 3.3 Cost Centres (`F11 Features`)

**`[PROPOSED]` Schema (`002_book_features_and_fx.sql`):**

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
  amount_minor INTEGER NOT NULL CHECK (amount_minor <> 0), -- signed, matches parent line sign
  sort_order INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX ix_vlca_line ON voucher_line_cost_allocations(voucher_line_id);
CREATE INDEX ix_vlca_centre ON voucher_line_cost_allocations(cost_centre_id);
```

Seed one default category `"Primary Cost Category"` lazily on first enable of `cost_centres_enabled` (never pollutes books that never enable it).

**Posting invariants:**
1. Cost allocations are **optional per line** unless a future per-account flag `require_cost_centre` is enabled (not needed in F2 v1 — keep friction low).
2. If a `voucher_line` has **one or more** allocations:
   - Every allocation references an existing, **active**, **leaf** (`is_group = 0`) cost centre.
   - All allocations on a line carry the **same sign** as `voucher_line.amount_minor` (prevents negative split abuse).
   - `SUM(alloc.amount_minor) == line.amount_minor` exactly (checked with `Int128` to avoid overflow).
   - No duplicate `cost_centre_id` on the same line (collapse/validate in UI and validator).
3. If `cost_centres_enabled` is turned **off** via `F11`: UI hides allocation pickers and Cost Centre reports; existing `voucher_line_cost_allocations` stay untouched in SQLite and remain included in backups/exports. Reversals **always** mirror allocations (negating `amount_minor`) even if the flag is currently off.
4. Cost centres **never** alter TB, P&L, or BS totals — they are purely an analytical slice over `voucher_lines`.

**Reports & UI (`TheBook.Reports` + `TheBook.App`):**
- `[PROPOSED] CostCentreSummaryService` in `TheBook.Reports`: queries `voucher_line_cost_allocations` joined to `voucher_lines`, `vouchers`, `accounts`, and `cost_centres`, rolling up groups via the same tree pattern as `CoatTree`. Includes an explicit `"Unallocated"` row for lines on Revenue/Expense accounts without allocations so Cost Centre P&L ties out 100% to the main P&L.
- `[PROPOSED] CostCentreDialog` (reachable from a line chip / `Alt+C` inside the line editor when enabled) allows quick percentage or fixed-amount split with live `"Remaining to allocate"` counter and auto-balance on the last row.
- `[PROPOSED] CostCentresPage` (master CRUD under Masters on Gateway Home / Chart of Accounts tab).

---

### 3.4 Bill-by-Bill Tracking (`F11 Features`, deferred to F3)

Bill-by-bill is a larger sub-ledger and stays in **Phase F3** per roadmap §4.3. It is designed here so F2 schema and `PostingService` leave clean extension points.

**`[PROPOSED]` Schema (`003_bill_by_bill.sql`):**

```sql
ALTER TABLE accounts ADD COLUMN is_bill_wise INTEGER NOT NULL DEFAULT 0 CHECK (is_bill_wise IN (0,1));

CREATE TABLE bills (
  id TEXT PRIMARY KEY,
  account_id TEXT NOT NULL REFERENCES accounts(id),
  bill_number TEXT NOT NULL,
  bill_date TEXT NOT NULL,            -- yyyy-MM-dd
  due_date TEXT,                      -- yyyy-MM-dd, optional
  original_amount_minor INTEGER NOT NULL CHECK (original_amount_minor <> 0), -- signed (Dr receivable / Cr payable)
  created_by_line_id TEXT REFERENCES voucher_lines(id),
  created_at TEXT NOT NULL
);
CREATE UNIQUE INDEX ux_bills_account_number ON bills(account_id, bill_number COLLATE NOCASE);
CREATE INDEX ix_bills_account ON bills(account_id);
CREATE INDEX ix_bills_due_date ON bills(due_date);

CREATE TABLE bill_allocations (
  id TEXT PRIMARY KEY,
  voucher_line_id TEXT NOT NULL REFERENCES voucher_lines(id) ON DELETE CASCADE,
  bill_id TEXT REFERENCES bills(id),  -- NULL only when allocation_type = 'OnAccount'
  allocation_type TEXT NOT NULL CHECK (allocation_type IN ('NewRef','AgainstRef','OnAccount')),
  amount_minor INTEGER NOT NULL CHECK (amount_minor <> 0), -- signed, matches parent line sign
  sort_order INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX ix_ba_line ON bill_allocations(voucher_line_id);
CREATE INDEX ix_ba_bill ON bill_allocations(bill_id);
```

*(Note: `Advance` is naturally represented as a `NewRef` bill with opposite sign on the party ledger, matching standard accounting without adding a redundant enum value; UI can label it clearly as `"Advance / New Ref"`.)*

**Posting invariants:**
1. When `bill_by_bill_enabled` is on **and** the account has `is_bill_wise = 1` (or user explicitly adds allocations):
   - `SUM(alloc.amount_minor) == line.amount_minor` exactly (`Int128`).
   - All allocations on a line match the line's sign.
   - `NewRef`: creates a row in `bills` inside the **same `BEGIN IMMEDIATE` transaction** as voucher posting; `bill_number` must be unique per account (case-insensitive).
   - `AgainstRef`: `bill_id` must belong to the **same `account_id`**, must not be a net-closed reversal-only bill, and must carry the **opposite sign** to reduce open balance (block over-settlement by default: `ABS(new_alloc) <= ABS(open_balance)`, with a clear error message naming the remaining open amount).
   - `OnAccount`: `bill_id` must be `NULL`.
2. **Derived open balance (no mutable running column!):**
   - A bill's open balance as of date `D` is always computed from `SUM(ba.amount_minor)` joined to `voucher_lines`/`vouchers` where `v.date <= D`. This guarantees historical as-of outstanding reports are exact and posted vouchers/bills remain append-only.
3. **Reversal:** Reversing a voucher inserts mirror `bill_allocations` with negated `amount_minor` pointing to the same `bill_id` (reopening a settled bill or zeroing out a `NewRef` bill) inside the same transaction. Reversing a voucher whose `NewRef` bill already has later `AgainstRef` settlements is **refused** with a clear message listing the settling voucher numbers (user must reverse settlements first).
4. **Opening balances:** Opening voucher lines on `is_bill_wise` accounts can attach `NewRef` bill allocations with original historical `bill_date` / `due_date`.

**Reports (`TheBook.Reports`):**
- `[PROPOSED] BillOutstandingService`: returns open bills per account (Receivables / Payables), `On Account` unallocated balance, total due, overdue days relative to `asOf`, and ageing buckets (`Not Due`, `0–30`, `31–60`, `61–90`, `90+` — configurable later).
- Invariant test: for every `is_bill_wise` account, `SUM(open bills) + OnAccount == Ledger closing balance` as of the same date.

---

### 3.5 Per-Book Feature Flags (`F11 Features`) vs `F12 Configure`

Keep a **strict, clean boundary** between book-level capabilities and viewer-level display options:

| Mechanism | Scope | Storage | What belongs here | Effect when turned off |
|---|---|---|---|---|
| **`F11` Features** `[PROPOSED]` | Per **book** (travels with `.ledger` file) | New SQLite table `book_features` inside `.ledger` | `sales_purchase_enabled` (F8/F9), `fx_enabled`, `cost_centres_enabled`, `bill_by_bill_enabled` *(F3)*, optional `fx_gain_loss_account_id` | **Hides UI entry points only.** Never deletes rows, never alters totals, never breaks reversals of historical data. |
| **`F12` Configure** (roadmap P2-1) | Per **book**, per **user machine** (UI/view preferences) | Existing [`ReportPreferencesStore`](../../src/TheBook.Data/ReportPreferencesStore.cs) (`report-preferences.json`) | Hide zero rows, TB column mode (`Opening`/`Dr-Cr`/`Net`/`Closing`), Group vs Ledger-wise TB, sort order, common-size `%`, show original FX hint, show counter-ledger, expand/collapse state | Resets/changes visual presentation only; no ledger impact. |
| **Inventory row in `F11`** | Read-only informational row | Not stored (constant) | *"Inventory / Stock Tracking — Out of scope (accounting-only; use a Stock-in-Hand ledger account)"* | Always disabled/unchecked; prevents dead UI and documents roadmap §2 decision in-app. |

**`[PROPOSED]` Schema (`002_book_features_and_fx.sql`):**

```sql
CREATE TABLE book_features (
  key TEXT PRIMARY KEY,
  value_json TEXT NOT NULL,
  updated_at TEXT NOT NULL
);
```

- Using `key` / `value_json` mirrors an extensible feature store without needing a migration every time a book-level flag or default account reference is added.
- `[PROPOSED] BookFeatureKeys`: `sales_purchase_enabled`, `fx_enabled`, `cost_centres_enabled`, `bill_by_bill_enabled`, `fx_gain_loss_account_id`.
- `[PROPOSED] BookFeatures` typed record + `BookFeaturesRepository(BookSession session)` in `TheBook.Data`. Missing keys always default to safe values (`sales_purchase_enabled = true` or layout-sensitive default — see Open Question #1; all others `false`).
- **Audit integration:** Toggling any `F11` flag writes one row to `audit_events` (roadmap P1-2) inside the same transaction once `audit_events` exists.
- **`F11` dialog:** `[PROPOSED] FeaturesDialog` (`ContentDialog`, Utharam styling, `Esc` closes, `Ctrl+Enter` / `Save` commits). Accessible via `F11` (when a book is open), Gateway Home → Utilities, palette (`Alt+G`), and Settings → Book.

---

## 4. Personalized Reports Module (Provision Only)

Per roadmap §4.4, **do not build a custom report builder, query DSL, schema, or editor UI now.** Only enforce clean boundaries so a future Personalized Reports module can plug in without rewriting existing report services.

### 4.1 Audit of Current `TheBook.Reports` Coupling

| File | Current state | Provision guideline |
|---|---|---|
| [`TrialBalanceService.cs`](../../src/TheBook.Reports/TrialBalanceService.cs), [`ProfitAndLossService.cs`](../../src/TheBook.Reports/ProfitAndLossService.cs), [`BalanceSheetService.cs`](../../src/TheBook.Reports/BalanceSheetService.cs), [`DaybookService.cs`](../../src/TheBook.Reports/DaybookService.cs), [`LedgerService.cs`](../../src/TheBook.Reports/LedgerService.cs) | Good: return pure immutable records (`TrialBalanceReport`, `ProfitAndLossReport`, `BalanceSheetReport`, `IReadOnlyList<DaybookEntry>`, `LedgerReport`). | **Keep this contract.** Never leak WinUI types, `TreeTableRow`, or formatted currency strings into report query services. When adding F12 options (hide-zero, sorting, common-size `%`, FX hints, cost-centre slices), pass an options record into the query/projection layer instead of mutating inside ViewModels. |
| [`Export/ReportDocument.cs`](../../src/TheBook.Reports/Export/ReportDocument.cs) | Good: already format-neutral (`ReportColumn`, `ReportRow`, `ReportCell`, `ReportTotalLine`, `ReportDocument`). | Treat `ReportDocument` as the **universal export contract** for CSV, XLSX, PDF, and future Personalized Reports. Keep `PdfReportRenderer` and `XlsxReportRenderer` consuming `ReportDocument` only. |
| [`Export/ReportDocumentBuilder.cs`](../../src/TheBook.Reports/Export/ReportDocumentBuilder.cs) | Minor coupling: hard-codes `CultureInfo.CurrentCulture` and builds columns for TB/P&L/BS specifically. | Accept optional `CultureInfo` when adding new builders; don't add Personalized-Report-specific switches yet. |
| `TrialBalanceTreeBuilder.cs`, `FinancialStatementTreeBuilder.cs` | UI tree shaping (`TreeTableRow`) sits inside `TheBook.Reports`. | Leave existing builders intact; keep any *new* analytical shaping (e.g., sorting, hide-zero, cost-centre grouping, comparative merge) as pure functions over report records **before** converting to `TreeTableRow`. |
| `Csv*Renderer.cs` / `JsonTrialBalanceRenderer.cs` | Good: render from report records + `ReportRenderContext`. | Ensure formula-injection escaping and UTF-8 BOM (roadmap P1-7) live in `CsvFormatting.cs` so every future exporter inherits them automatically. |

### 4.2 What a Future Report-Definition Engine Will Need

Documented as a conceptual contract only — **no code now**:

- **Query sources (read-only projections):** `Accounts`, `Vouchers`, `VoucherLines`, `AuditNotes` *(P1-1)*, `Tags` *(P3-6)*, `CostCentres` *(F2)*, `Bills` *(F3)*.
- **Definition shape (future per-book JSON):**
  - `source` (entity/projection id)
  - `columns[]` (field key, label, alignment, format/sign convention)
  - `filters[]` (date window/preset, account group, voucher type, tag exact-match, cost centre, non-zero toggle)
  - `groupBy[]` (account parent tree, month/quarter, cost centre, tag, voucher type)
  - `sort[]` (field key, asc/desc, preserving synthetic/section anchors where appropriate)
  - `totals[]` (sum/count/ratio rules, leaf-only rollup rule to prevent double counting)
- **Execution model:** compiles definition → parameterized SQL / in-memory pure projection → `ReportDocument` (so PDF, XLSX, CSV, JSON, and `TreeTable` display all work for free).
- **Keyboard UX:** editable via a future `F12`-style definition sheet, runnable from `Alt+G` / Saved Views (P3-7).

### 4.3 Navigation Placeholder

- In [`ReportsPage.xaml`](../../src/TheBook.App/Views/ReportsPage.xaml): optionally show a single quiet, disabled/informational footer note in F4 (or keep roadmap-only until scoped): *"Personalized reports — planned in a future release."* No empty builder page, no stub database table.

### 4.4 What NOT to Build Now

- No `custom_reports` / `report_definitions` SQLite table.
- No drag-and-drop column designer or expression/formula language.
- No ad-hoc SQL input box.
- No report-definition import/export format.
- No runtime plugin loader or scripting engine.

---

## 5. Phased Delivery Plan, File List, Test Strategy & Risks

### 5.1 Phases Mapped to Roadmap F1–F4 & Audit-Backed Roadmap (P1–P3)

| Phase | Goal | Dependencies | Integration with §5 Roadmap (P1–P3) |
|---|---|---|---|
| **F1 — Interaction shell** | `AppLayout` + `settings.json` persistence + `LayoutService` + centralized `LayoutProfile`/`ShortcutProfile` + `GatewayHomeView` + Familiar `ManualJournalPage` Enter/Esc choreography + unified `IReportShortcuts` (`Alt+F1`, `Ctrl+E`, `Ctrl+F`, `[`/`]`, `F11`/`F12` hooks) + dynamic `F1` sheet & footer hints | None (no DB schema migration!) | Lands cleanly alongside **P1-5** (Find), **P1-6** (TB/P&L/BS `Ctrl+E`, `Alt+F1` persistence, BS synthetic row drill guard), **P1-8** (actionable variance copy), **P1-9** (Posting Context Bar). |
| **F2 — Accounting normalization I** | Multi-version `MigrationRunner` + auto pre-migration backup + `book_features` (`F11` dialog) + **F8/F9** Sales/Purchase accounting-only + **Forex** (`fx_amount_minor`, `fx_scale`, `FxConversion`, voucher/ledger FX annotation, Tally import FX capture) + **Cost Centres** (masters, line splits, `CostCentreSummaryService`, UI) + `JsonExporter` v2 | F1 (`ShortcutProfile`, `F11` hook); coordinate migration version number with **P1-1/P1-2** (`audit_notes`/`audit_events`) | Uses **P1-2** (`audit_events`) for `F11` toggle auditing if already shipped; pairs naturally with **P2-1** (`F12` Configure popover persisted in `ReportPreferencesStore`). |
| **F3 — Accounting normalization II** | **Bill-by-bill** (`003_bill_by_bill.sql`, `bills`, `bill_allocations`, `BillOutstandingService`, ageing UI, reversal guard against settled bills) + `JsonExporter` v3 | F2 (`MigrationRunner` v2+, `book_features` `F11`) | Pairs with **P3-1** (Comparative columns), **P3-2** (Auto-column), **P3-3** (`lock_date` guard checked alongside bill/posting dates), **P3-6** (`#Tag` dimension). |
| **F4 — Polish** | Saved views wired into Go To + shortcut cheat-sheet parity check + optional compact density token multiplier + optional Gateway single-letter mnemonics + Personalized Reports placeholder line on `ReportsPage` | F1–F3 + **P2-1** (`F12` report options) | Pairs with **P3-7** (Saved Views in Go To) and **P1-11** (3-persona testing rubrics). |

### 5.2 File-Level Touch List

**Phase F1 (docs + shell/layout, zero DB changes):**
- `[PROPOSED]` `src/TheBook.Core/Commands/AppLayout.cs` — `AppLayout` enum.
- `[PROPOSED]` `src/TheBook.Core/Commands/ShortcutProfile.cs` — `ShortcutAction`, `ShortcutBinding`, `ShortcutProfile`, `LayoutProfile`, `LayoutProfiles`.
- `src/TheBook.Core/Commands/CommandCatalog.cs` — add profile-aware metadata & future-gated entries (`entry.sales`, `entry.purchase`, `book.features`, `report.configure`).
- `src/TheBook.Data/AppSettingsStore.cs` — add optional trailing `string? Layout = null` to `AppSettings`.
- `[PROPOSED]` `src/TheBook.App/Services/LayoutService.cs` — modeled on `ThemeService`.
- `src/TheBook.App/AppHost.cs` — register `LayoutService` singleton.
- `src/TheBook.App/MainWindow.xaml.cs` — load saved layout at startup alongside theme.
- `src/TheBook.App/Services/CommandDispatcher.cs` — filter by layout/features; map Sales/Purchase voucher types.
- `src/TheBook.App/Views/ShellPage.xaml` & `.cs` — add `F8`/`F9`/`F11`/`F12` accelerators, palette toggle `"action.layout"`, profile-driven `UpdateFooterHints()` and `ShowShortcutCheatSheetAsync()`.
- `src/TheBook.App/Views/NavigationFocus.cs` — add `[PROPOSED]` `IReportShortcuts` interface.
- `src/TheBook.App/Views/HomePage.xaml` & `.cs` + `[PROPOSED]` `src/TheBook.App/Views/Controls/GatewayHomeView.xaml` & `.cs` — layout-switched Gateway view reusing `HomeViewModel`.
- `src/TheBook.App/Views/ManualJournalPage.xaml` & `.cs` — Familiar Enter/Esc choreography, optional compact row spacing, `F8`/`F9` hookup.
- `src/TheBook.App/Views/SettingsPage.xaml` & `.cs` + `src/TheBook.App/ViewModels/SettingsViewModel.cs` — Appearance → Layout selector.
- `src/TheBook.App/Controls/TreeTable.xaml.cs` — add `Alt+F1` toggle alias wired to `ExpandAll`/`CollapseAll` + persistence callback.
- `src/TheBook.App/Views/TrialBalancePage.xaml.cs`, `ProfitAndLossPage.xaml.cs`, `BalanceSheetPage.xaml.cs`, `DaybookPage.xaml.cs`, `LedgerPage.xaml.cs` — implement `IReportShortcuts` (`Ctrl+E`, `Ctrl+F`, `F12`, `Alt+F1`, `[`/`]`).

**Phase F2 (schema v2, F8/F9, Forex, Cost Centres, F11):**
- `[PROPOSED]` `src/TheBook.Data/Migrations/002_book_features_and_fx.sql`
- `src/TheBook.Data/TheBook.Data.csproj` — embed new migration SQL.
- `src/TheBook.Data/MigrationRunner.cs` — ordered multi-step migration runner.
- `src/TheBook.Data/BookSession.cs` — auto pre-migration backup + apply pending migrations when `version < CurrentVersion`.
- `[PROPOSED]` `src/TheBook.Core/BookFeatures.cs` & `src/TheBook.Core/FxConversion.cs`
- `src/TheBook.Core/Voucher.cs`, `VoucherDraft.cs`, `VoucherValidator.cs` — optional FX + cost-centre allocation fields and validation invariants.
- `[PROPOSED]` `src/TheBook.Core/CostCentre.cs` (models + allocation validator).
- `[PROPOSED]` `src/TheBook.Data/Repositories/BookFeaturesRepository.cs`, `CostCentreRepository.cs`
- `src/TheBook.Data/Repositories/VoucherRepository.cs` — read/write FX columns & cost allocations.
- `src/TheBook.Data/PostingService.cs` — validate/insert/reverse FX + cost allocations inside `BEGIN IMMEDIATE`.
- `src/TheBook.Data/ImportExport/JsonExporter.cs` — bump export schema version, serialize new tables/columns.
- `src/TheBook.Data/ImportExport/Tally/TallyXmlSourceModels.cs`, `TallyXmlReader.cs`, `TallyXmlImportPlanner.cs` — preserve FX details when unambiguous.
- `src/TheBook.App/ViewModels/ManualJournalViewModel.cs` — enable `Sales`/`Purchase`, FX inputs, cost-centre splits.
- `[PROPOSED]` `src/TheBook.App/Views/Dialogs/FeaturesDialog.xaml` & `.cs` (`F11`)
- `[PROPOSED]` `src/TheBook.App/Views/Dialogs/CostCentreAllocationDialog.xaml` & `.cs`
- `[PROPOSED]` `src/TheBook.App/Views/CostCentresPage.xaml` & `.cs` + `CostCentresViewModel.cs`
- `[PROPOSED]` `src/TheBook.Reports/CostCentreSummaryService.cs`
- `src/TheBook.App/Views/VoucherDetailPage.xaml` & `.cs` — display optional FX & cost-centre chips (read-only).

**Phase F3 (schema v3, Bill-by-bill):**
- `[PROPOSED]` `src/TheBook.Data/Migrations/003_bill_by_bill.sql`
- `[PROPOSED]` `src/TheBook.Core/Bill.cs` (bill + allocation models & invariants).
- `[PROPOSED]` `src/TheBook.Data/Repositories/BillRepository.cs`
- `src/TheBook.Core/Account.cs` & `src/TheBook.Data/Repositories/AccountRepository.cs` — `is_bill_wise` flag.
- `src/TheBook.Core/VoucherDraft.cs`, `VoucherValidator.cs`, `src/TheBook.Data/PostingService.cs` — transactional `NewRef`/`AgainstRef`/`OnAccount` + reversal-settlement guard.
- `[PROPOSED]` `src/TheBook.Reports/BillOutstandingService.cs` & CSV/XLSX/PDF `ReportDocumentBuilder` support.
- `[PROPOSED]` `src/TheBook.App/Views/Dialogs/BillAllocationDialog.xaml` & `.cs`
- `[PROPOSED]` `src/TheBook.App/Views/BillOutstandingPage.xaml` & `.cs` + `BillOutstandingViewModel.cs`

**Phase F4 (polish):**
- `src/TheBook.App/Views/ReportsPage.xaml` — optional quiet Personalized Reports roadmap note.
- `src/TheBook.App/Themes/Tokens.xaml` — optional compact spacing tokens if validated as needed (no color changes).
- `docs/testing/familiar-layout-checklist.md` `[PROPOSED]` — keyboard/visual smoke checklist.

### 5.3 Test Strategy

**Automated unit & integration tests (xUnit, `dotnet test --nologo`):**
- **`TheBook.Core.Tests`:**
  - `ShortcutProfile` / `LayoutProfile` tests: zero duplicate active chords per scope; `F5` is always `NewPayment`; `Alt+L` never collides; `Utharam` vs `Familiar` resolution.
  - `FxConversion` tests: rounding (`MidpointRounding.AwayFromZero`), scale 0–4, negative/zero rate rejection, overflow guard (`checked`), same-sign enforcement.
  - `VoucherValidator` tests: `Sales`/`Purchase` valid/invalid, FX rules (base-currency nullity, mismatched feature flag, wrong sign), cost-centre allocation sum equality / duplicate centre / group centre / inactive centre, bill-by-bill allocation invariants.
- **`TheBook.Data.Tests`:**
  - `AppSettingsStoreTests`: old JSON without `"layout"` loads as `null`→`Utharam`; `"Familiar"` round-trips without clobbering `theme` or `recentBooks`.
  - `MigrationTests`: upgrade from v1 → v2 → v3 preserves all existing accounts/vouchers/balances; pre-migration backup is created; newer schema still throws `BookVersionException`.
  - `BookFeaturesRepositoryTests`: default values when table empty; toggle off hides feature without deleting FX/cost-centre/bill rows.
  - `PostingServiceTests` / `ReversalTests`: F8/F9 numbering (`SL`/`PU`), FX insertion & exact reversal negation, cost-centre split insertion & reversal mirror, bill `NewRef`/`AgainstRef`/`OnAccount` open-balance derivation, over-settlement rejection, reversal refusal when bill already settled.
  - `JsonExporterTests`: deterministic byte output including new v2/v3 fields.
  - `TallyXmlImportPlannerTests`: FX parsing for unambiguous `"= "` strings vs graceful fallback note.
- **`TheBook.Reports.Tests`:**
  - Base-currency invariance: posting FX, cost-centre splits, and bill allocations produces identical TB/P&L/BS totals.
  - `CostCentreSummaryService`: allocated + unallocated rows tie out exactly to P&L.
  - `BillOutstandingService`: ageing buckets and `open bills + OnAccount == Ledger closing balance`.

**Live WinUI smoke (implementation phases only, using `winapp` per [`src/TheBook.App/AGENTS.md`](../../src/TheBook.App/AGENTS.md)):**
- Toggle Utharam ↔ Familiar in Settings and via `Ctrl+K` palette; verify immediate swap on Home, Voucher Entry, and footer hints.
- Verify no Tally colors/chrome in both Light and Dark themes (screenshots).
- Keyboard-only walkthrough on a **copy** of a test ledger (never mutate `Venkateshwara Traders.ledger`): Gateway → `F8`/`F9`/`F5` → Enter choreography through `Narration` → `Ctrl+Enter` post → `F11` toggle off/on → TB `Alt+F1`/`Ctrl+F`/`Ctrl+E`/`F12` → `Esc` focus restoration.

### 5.4 Risks & Open Questions

1. **Default for `sales_purchase_enabled` in Utharam mode:** Should F8/F9 be enabled by default for *all* books (visible in Familiar mode and palette) or off by default until toggled in `F11`? *Recommendation:* default `true` in `book_features` so books work smoothly when switching layouts, while only showing `F8`/`F9` buttons/hints on Home & voucher header when in Familiar mode (or when explicitly pinned).
2. **Migration version sequencing with §3 Audit-backed work:** Both audit-backed (`audit_notes`/`audit_events`) and Familiar F2 need a schema migration. Whichever merges first claims version `2`; the second takes version `3`. Do not ship both as version `2`.
3. **WinUI `KeyboardAccelerator` dynamism:** Re-registering/removing `KeyboardAccelerator` objects dynamically can be brittle in WinUI 3. *Mitigation:* keep static accelerators in XAML and gate execution inside the single handler via `LayoutService.CurrentProfile` + `CommandDispatcher`.
4. **Narration `Enter` ambiguity in Familiar mode:** Users accustomed to modern multi-line editors may accidentally trigger Accept when pressing `Enter` inside `Narration`. *Mitigation:* show a clear non-modal/inline confirmation (`"Accept voucher? Enter to post, Esc to edit"`) and display `"Shift+Enter newline"` hint when `UseCompactVoucherFlow` is on.
5. **Tally FX XML variety:** TallyPrime exports FX strings in varied formats (`-100.00 USD = -8350.25 INR`, `($ 100.00 @ Rs. 83.50/$) = Rs. 8,350.00`, locale-dependent symbols). *Mitigation:* parse strictly and conservatively; whenever currency code or rate is ambiguous, fall back cleanly to base currency with an explicit import note rather than guessing.
6. **Over-settlement / advance bills:** Confirm whether `AgainstRef` should strictly block over-settlement (recommended) or offer an inline split into `AgainstRef` + `NewRef (Advance)`. Default: block with actionable error naming the open balance.
7. **Compact density scope:** Keep F1 focused on keyboard rhythm and Gateway skeleton; defer global compact density token adjustments to F4 after testing readability in both Light and Dark themes.
