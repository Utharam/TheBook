# The Book — Keyboard-First UI/UX Audit

**Date:** 2026-12-25  
**Target:** `main` @ `2a8db62` (`feat: redesign voucher workspace for view and draft editing`)  
**Brand constraint:** Preserve Utharam emerald branding, left navigation rail, Plus Jakarta Sans / JetBrains Mono typography, and native WinUI 3 surfaces. TallyPrime patterns are recommended purely as interaction inspiration (F-key flows, type-to-select, date entry, fast voucher posting, keyboard-operable grids), never as visual chrome.  
**Live book inspected:** `Venkateshwara Traders.ledger` (400 Tally-imported vouchers dated FY 2020–21, 126 accounts: 95 posting accounts). No `.ledger` data was mutated; theme was restored to `System` and the app was returned to `Home`.  
**Live window geometry:** Running instance (`PID 10076`) was maximized at `1920x1020` physical pixels (125% DPI; effective width ~1536ePx). Behavior at `1280x860` was assessed from XAML layout constraints and explicitly noted where not tested at that size.

---

## 1. Executive Verdict & Top Blockers

**Verdict: Visually refined foundation, not yet keyboard-first.**

The Utharam light/dark titanium-and-emerald aesthetic, typography, `Home` accounting-equation hierarchy, `VoucherDetailPage` sheet layout concept, and `TrialBalancePage` presentation are genuinely strong. However, **keyboard-only users hit dead ends, clipped controls, silent data loss, and broken focus flows on almost every core workflow**:

### Top Blockers (P0)

1. **Right-edge horizontal overflow & clipping on both voucher workspace pages (`ManualJournalPage`, `VoucherDetailPage`) — Verified live (Light & Dark, 1920×1020)**
   - Even when maximized at `1920x1020`, the `MaxWidth="1180"` voucher sheet starts shifted ~375px right of the rail edge instead of centered, pushing key columns offscreen:
     - `ManualJournalPage`: the entire **Remove line (`X`)** column and **Total Debit / Total Credit** block (`TOT...`) are clipped offscreen (`btn-removeline-*` reported `[offscreen]`).
     - `VoucherDetailPage`: the **Previous / Next (`PgUp` / `PgDn`)** voucher pager buttons are `[offscreen]`, the `MEMO` column is compressed against `CREDIT`, and the focused row's outer focus rectangle extends past the right card edge.
2. **`AccountPickerDialog` is pinned hard-left over the nav rail AND `Down` arrow cannot move from Search into the list — Verified live**
   - Setting `MaxWidth="480"` directly on `<ContentDialog>` (`Views/Dialogs/AccountPickerDialog.xaml:13`) instead of overriding `ContentDialogMaxWidth` in `ContentDialog.Resources` collapses the modal overlay anchor to `x=0` over the rail.
   - Pressing `Down` inside `SearchBox` keeps focus trapped in `SearchBox` (`AccountPickerDialog.xaml.cs:66-74` has no `Down`/`Up` handler and uses `KeyDown` instead of `PreviewKeyDown`).
3. **`CommandPaletteDialog` `Up` arrow traps focus on a non-interactive `Group` header, swallowing typed queries — Verified live**
   - Pressing `Down` from `SearchBox` moves to `ListItem "Home"`, then pressing `Up` moves focus to `Group "Book"` instead of returning to `SearchBox`. Subsequent typed characters (e.g., `day`) are silently dropped and pressing `Enter` activates `Home` instead of filtering.
4. **Silent unsaved-draft loss in `ManualJournalPage` — Verified live (`Esc`) / Inferred (`F4–F7`)**
   - Pressing `Esc` on `ManualJournalPage` triggers `ShellPage.OnShellKeyDown` (`Views/ShellPage.xaml.cs:297-325`) which immediately calls `ContentFrame.GoBack()` with no dirty-state prompt. `OnEntryAccelerator` (`F4–F7`, `ShellPage.xaml.cs:233-253`) likewise navigates away unconditionally.
5. **No focus landing / focus restoration across page navigation — Verified live**
   - Navigating via Command Palette (`Ctrl+K` → `day` → `Enter`, `trial` → `Enter`) dumps focus onto the top-bar `New entry` button.
   - Pressing `Esc` from `VoucherDetailPage` back to `Daybook` dumps focus onto `New entry` instead of restoring the previously opened voucher row.
   - Clicking a rail destination (`Ledger`, `Opening Balances`, `Chart of Accounts`, `Flows`, `Settings`) leaves focus on the rail item rather than entering the page content.
6. **Core grids and trees lack full keyboard operation — Verified live + Inferred from code**
   - `TreeTable` (`Controls/TreeTable.xaml.cs`) has no `Left`/`Right`/`Space` expand/collapse handling, and expanding a group replaces `RowsList.ItemsSource`, destroying selection, RuntimeIds, and keyboard focus.
   - `DaybookPage` uses `SelectionMode="None"` with separate `Toggle` button and `HyperlinkButton` per row — no `Up`/`Down` row cursor, no `Enter` to open, no `Space` to expand, no `Ctrl+F` to search.
   - `LedgerPage` `Down` arrow in `AccountSearchBox` does not enter `AccountSearchResultsList`; `Enter` blindly opens the first match, which for `"cash"` is the group `G018 Cash-in-Hand` (empty statement!).
   - `OpeningBalancesPage` has `SelectionMode="None"` with two `TextBox`es per row (no `Up`/`Down`, `Enter`, `Ctrl+Enter`, or search).
   - `ChartOfAccountsPage` has no search box for 126+ accounts and no keyboard shortcuts (`F2` edit, `Insert` add, `Delete` deactivate).

---

## 2. Screen-by-Screen Findings

Severity definitions:
- **P0** — Blocks keyboard-only use, clips critical controls, causes silent data loss, or traps focus.
- **P1** — Major friction, broken UX contract, severe discoverability/a11y failure, or glaring visual defect.
- **P2** — Polish, ergonomic speedup, consistency, or minor visual issue.

### 2.1 Shell, Top Bar, Rail & Theme (`ShellPage`, `ThemeService`)

| Sev | Evidence | Issue | Concrete Fix |
|---|---|---|---|
| **P1** | `Services/ThemeService.cs:88-90`; live screenshots `01-home-light.png`, `16-home-dark.png` | Title bar colors are stale warm-paper/neutral values (`#FBF7F0` / `#1F1F23`) that visibly mismatch `Light.xaml` (`#FBFBFA`) and `Dark.xaml` (`#090D14`). | Pull title bar colors directly from `Light.xaml` / `Dark.xaml` (or shared constants matching `TheBook.PaperBrush` / `TheBook.InkBrush` / `TheBook.SurfaceAltBrush`). |
| **P1** | `Views/ShellPage.xaml:113-163`; live inspect | `NavRail` items have no `AccessKey`, no `KeyboardAccelerator`, and no numeric chord shortcuts (e.g., `Alt+1`–`Alt+8`). | Add `KeyboardAccelerator` chords (`Alt+1` Home … `Alt+8` Settings or `Ctrl+1`–`8`) and show shortcut hints in tooltips and footer cheat sheet (`?` / `F1`). |
| **P1** | `Views/ShellPage.xaml:83-111`; live screenshots | Top-bar controls (`New entry`, `Company library`, `Go to…`, `Theme: …`) expose no visible shortcut badges; only `Go to…` even mentions `Alt+G` in a tooltip. | Add subtle mono kbd badges inside `Go to…` (`Alt+G`) and tooltips on `New entry` (`F4–F7`) and `Company library` (e.g. `F3`). |
| **P1** | `Views/ShellPage.xaml.cs:370-377`, `SettingsPage.xaml.cs:96-99`; inferred | Changing theme in `SettingsPage` does not call `ShellPage.UpdateThemeToggle()`, so the top-bar button text goes out of sync. | Expose a `ThemeChanged` event on `ThemeService` and subscribe in both `ShellPage` and `SettingsPage`. |
| **P1** | `Views/ShellPage.xaml.cs:233-253`, `TheBook.Core/Commands/CommandCatalog.cs`; code | Global `F4–F7` only cover Contra/Payment/Receipt/Journal; no `F8` Sales / `F9` Purchase / `F1` help/shortcuts overlay / `F2` date / `Alt+F2` period / `F3` company switch. Also no `ContentFrame.BackStack` reset when switching books. | Clear `BackStack` on book open; reserve `F1` (or `?`) for a keyboard shortcut sheet, `F3` for Company switcher, `F2`/`Alt+F2` for active page date/period, and document `F8`/`F9` if/when Flows or vouchers bind to them. |
| **P1** | Live screenshots `03-command-palette.png`, `05-daybook-alltime.png`, `08-account-picker.png`, `10-trial-balance.png` | WinUI default **system blue** accent bleeds into `NavigationView` active pill, `HyperlinkButton` defaults (Daybook voucher numbers, Report `"All reports"`), `TextBox` focus underline, `ListView` selection pill, and `ContentDialog` primary button — clashing with Utharam emerald. | Override WinUI `SystemAccentColor` / control accent brushes in `App.xaml` / `Palette.xaml` (`AccentButtonBackground`, `TextControlBorderBrushFocused`, `NavigationViewSelectionIndicatorForeground`, `HyperlinkButtonForeground`, `ListViewItemSelectionIndicatorBrush`) to use Utharam emerald tokens. |
| **P2** | `Views/ShellPage.xaml:176-184`; live | Footer hint bar is static global-only (`Alt+G  Go to    Ctrl+K  Commands    F4–F7  New entry`), leaving zero per-screen discoverability outside voucher pages (which add a second stacked footer bar!). | Introduce a shared context-hint slot on `ShellViewModel` so the single shell footer renders global + active-screen shortcuts cleanly without double footers. |
| **P2** | Live `06-voucher-detail.png`..`13-flows.png` | Pressing `Alt+G` leaves a stray `PopupHost` tooltip (`"Alt+G"`) floating at the top of the screen during subsequent page navigation (WinUI tooltip/popup lifecycle quirk). | Investigate `ToolTipService` suppression when invoking `CommandPaletteButton` via `KeyboardAccelerator` (or replace tooltip with inline kbd badge). |
| **P2** | `Views/ShellPage.xaml:221-225`; code | `Escape` calls `ShowExitPromptAsync()` at `Home` or when `!CanGoBack`, but `Exit` / `Stay` are mouse/Tab buttons — no `Y`/`N` mnemonic for instant Tally-style quit confirmation. | Support `Y`/`N` keys on the exit `ContentDialog` (while preserving `Enter`/`Esc` defaults). |

### 2.2 Command Palette (`CommandPaletteDialog`)

| Sev | Evidence | Issue | Concrete Fix |
|---|---|---|---|
| **P0** | `Views/Dialogs/CommandPaletteDialog.xaml.cs:96-119`; verified live | `Down` enters `ListItem "Home"`, then `Up` focuses `Group "Book"` instead of returning to `SearchBox`; typing `"day"` then does nothing and `Enter` runs `Home`. | Handle `PreviewKeyDown` on `CommandList`: if `Up` is pressed on the first visible item, return focus to `SearchBox` (`Caret` at end). Also route printable keys in `CommandList` back to `SearchBox` or keep focus permanently on `SearchBox` while moving `SelectedItem` with `Up`/`Down` (raycast/VS Code pattern — cleanest!). |
| **P1** | `Views/Dialogs/CommandPaletteDialog.xaml:33`; live `03-command-palette.png` | `MaxHeight="360"` clips `"Transfer between cash and bank"` vertically in half on `New contra`, and hides all Reports/Accounts/Settings below the fold even on a 1020px tall screen. | Increase list height (e.g. `MaxHeight="480"` or responsive to `XamlRoot.Size.Height * 0.55`), tighten row density (single-line or compact 2-line), and show compact inline footer hints (`↑↓ Move   Enter Open   Esc Close`). |
| **P1** | Live inspect output | List items expose raw C# record `.ToString()` to UIA/screen readers (`"AppCommand { Id = book.home, Label = Home, ... }"`). | Set `AutomationProperties.Name="{Binding Label}"` (or override `ToString()` on `AppCommand`) on the `ItemTemplate` / `ListViewItem`. |
| **P2** | `CommandCatalog.cs`; live `03-command-palette.png` | `Cancel` button is oversized (half-dialog width `297x40`) because it uses default `ContentDialog` button chrome with no primary button. | Use a custom minimal dismiss hint (`Esc`) or compact secondary button. Also add action commands (Toggle theme, Backup, Export Tally XML, Find voucher/ledger, Open recent books). |

### 2.3 Home Dashboard (`HomePage`)

| Sev | Evidence | Issue | Concrete Fix |
|---|---|---|---|
| **P1** | Live `01-home-light.png` & `16-home-dark.png` (`HomeViewModel.cs:164`) | All 4 Recent Entries read `"No narration"` with no year (`31 Mar`) and no counter-party/ledger name, making Tally-imported entries indistinguishable. | Fall back to primary/counter-party account summary + voucher type when narration is blank (e.g., `"Sales · <Customer>"`), and include the year when not in current year (`31 Mar 2021`). |
| **P1** | Live `01-home-light.png`, `16-home-dark.png` | `Profit & loss` summary reads `Revenue 0.00 · Expenses 0.00 · Net 0.00` (`Fiscal year 2026–27` / `As of 25 December 2026`) even though all 400 vouchers are in FY 2020–21 — misleading empty signal with no cue to switch period or view latest active FY. | Show latest-activity FY notice or a quick link when current FY has zero entries (e.g., `"No entries in FY 2026–27 · Last entry 31 Mar 2021"`). |
| **P1** | `Views/HomePage.xaml:249-360`; live inspect | The 3 `CONTENTS` row buttons (`Balance sheet`, `Profit & loss`, `Trial balance`) have no `AutomationProperties.Name` (`Focused: Button (unnamed)`). | Bind `AutomationProperties.Name` on each row button (e.g., `"Balance sheet, Assets ..."`). |
| **P2** | `Views/HomePage.xaml:245-485` | No keyboard shortcut hints on `Write an entry` (`F7`), `CONTENTS` rows (`B`/`P`/`T` or `Alt+G`), or `Recent entries` (`Up`/`Down` list navigation). | Add quiet right-aligned mono key hints on `CONTENTS` rows and support `Up`/`Down` across `CONTENTS` and `RECENT ENTRIES` buttons (and optional single-key Home jump letters when not in an input). |
| **P2** | `Views/HomePage.xaml.cs` | Initial focus is not explicitly set to the first meaningful action (`Write an entry` or `Balance sheet` row), and programmatic scroll jumped down to `Balance sheet` leaving masthead offscreen in `01-home-light.png`. | Set predictable initial focus on `Write an entry` or first `CONTENTS` row while keeping masthead scrolled to top. |

### 2.4 Voucher View (`VoucherDetailPage`)

| Sev | Evidence | Issue | Concrete Fix |
|---|---|---|---|
| **P0** | Live `06-voucher-detail.png` + inspect (`VoucherDetailPage.xaml:59-68, 224-275`) | **Major right-edge layout overflow & clipping** at `1920x1020`: `Previous`/`Next` voucher buttons (`PgUp`/`PgDn`) are `[offscreen]`, `MEMO` column collapses next to `CREDIT`, and the focused line button's focus rectangle extends past the right card border. | Constrain inner `StackPanel` width explicitly in `SizeChanged` (matching `HomePage.xaml.cs:35-42`, or remove `MaxWidth="1180"` inside an unconstrained `ScrollViewer` / wrap in a properly constrained `Grid`) so header, sheet, narration, and footer align identically. |
| **P1** | `Views/VoucherDetailPage.xaml:226-232`, `VoucherDetailPage.xaml.cs:96-102` | Pressing `Enter` / `Space` on a selected voucher line only re-selects the same line (`OnLineClick`). Unlike Tally, it does **not** drill into that account's Ledger statement. | Make `Enter` on a selected line navigate to `LedgerPage` pre-selected to that line's `AccountId` (with `Esc` returning to the voucher!). Keep click = select, double-click/Enter = open ledger. |
| **P1** | `Views/VoucherDetailPage.xaml:397-405` | `Reverse…` and `Duplicate as Journal` have no keyboard shortcuts or `AccessKey`s. Footer hints omit `Enter` (drill-in once added), `Ctrl+D` duplicate, `Alt+R` reverse, `Home`/`End` first/last line. | Add `KeyboardAccelerator` / `AccessKey` (e.g., `Ctrl+D` Duplicate as Journal, `Alt+R` Reverse…, `Enter` Open ledger) and show them on buttons & footer hints. |
| **P1** | `Views/VoucherDetailPage.xaml.cs:111-116`, live test | `Reverse` dialog (`OnReverseRequested`) uses WinUI 3-drum `DatePicker` and does not restore focus to the voucher line or `Reverse…` button on Cancel. | Save previous focused element before dialog, restore on Cancel, and replace `DatePicker` with a keyboard-typeable date field (see §4). |
| **P2** | `Views/VoucherDetailPage.xaml.cs:118-137` | `OnPageKeyDown` handles `Up`/`Down`/`Home`/`End` via `PreviewKeyDown` unconditionally, so pressing `Up`/`Down` even while focused on `Reverse…` or a hyperlink hijacks navigation to ledger lines. | Scope `Up`/`Down`/`Home`/`End` handling to when focus is inside `LinesItems` or not inside a dialog/menu/input. |
| **P2** | `Views/VoucherDetailPage.xaml.cs:200` | `ReversalLinkText` / `OriginalLinkText` / sibling entries use default Windows blue `HyperlinkButton` styling. | Theme `HyperlinkButton` with `TheBook.AccentInkBrush`. |

### 2.5 New / Duplicate Voucher Draft Editor (`ManualJournalPage`)

| Sev | Evidence | Issue | Concrete Fix |
|---|---|---|---|
| **P0** | Live `07-manual-journal.png`, `18-journal-dark.png` + inspect (`ManualJournalPage.xaml:32-40, 127-194`) | **Major right-edge layout overflow & clipping** in both Light and Dark modes even at `1920x1020`: the `Remove line` (`X`) button column (`btn-removeline-*`) is completely `[offscreen]`, and `TOTAL DEBIT` / `TOTAL CREDIT` are clipped down to `"TOT"`. | Apply the same explicit width fix as `VoucherDetailPage` (bind/set sheet width from `ScrollViewer.ViewportWidth - padding`, capped at `1180`, and ensure `ListView` items use `HorizontalContentAlignment="Stretch"`). |
| **P0** | Live verified (`Esc`); `ShellPage.xaml.cs:233-253, 297-325` | **Silent data loss on `Esc` and `F4–F7`:** pressing `Esc` immediately pops the page with zero confirmation. `F4–F7` while already editing replaces the draft unconditionally. | Track `IsDirty` on `ManualJournalViewModel`; prompt `"Discard draft? (Y/N)"` on `Esc`, `Cancel`, rail nav, and `F4–F7` — or even better, make `F4–F7` **switch `SelectedType` in place** (Tally pattern!) preserving entered lines when possible. |
| **P1** | `Views/ManualJournalPage.xaml.cs:86-91`; code | Picking an account jumps focus directly to `Amount` (`FocusCell(row, "Amount")`), **skipping `Side` (`Debit`/`Credit`)**. Also all 3 starter lines default to `Debit` (`ManualJournalViewModel.cs:229-232`). | Default Line 1 = `Debit`, Line 2 = `Credit` (auto-flipped relative to prior line or net difference sign). Support single-key `D`/`C` toggle in `Side` (or type `Dr`/`Cr`), and let `Enter` walk naturally `Account → Side → Amount → next row Account` (or skip `Side` only when user presses `Enter` on an already-defaulted side with visible `D/C` badge). |
| **P1** | `Views/ManualJournalPage.xaml:135-190`; live `07-manual-journal.png` | `Tab` traversal hits `Account` → `Side` → `Amount` → `Memo` → `Remove` (`X`) on every row, risking accidental deletion when pressing `Space`/`Enter` fast. | Set `IsTabStop="False"` on the `Remove` button and expose `Ctrl+Delete` / `Ctrl+Backspace` to remove the current line (plus `Ctrl+Shift+N` / `Alt+A` to add a line). |
| **P1** | `ManualJournalViewModel.cs:229-236, 333`; live `07-manual-journal.png` | Fresh blank voucher immediately displays scary red error text: `"Line 1: pick an account. Line 2: pick an account. Line 3: pick an account."` before the user has typed anything. | Suppress per-line validation errors until a row is touched or `Post` is attempted; show quiet neutral hint (`"Pick an account to start"`) initially. |
| **P1** | `Views/ManualJournalPage.xaml:72-75`; live `07-manual-journal.png` | Uses WinUI 3-drum `DatePicker` (mouse/arrow-heavy, non-typeable) — biggest single speed bottleneck for voucher entry. | Replace with a fast text-based date input accepting `1-4`, `15/4/20`, `2020-04-15`, `+`/`-` day stepping, and `F2` focus shortcut (see §4). |
| **P1** | `Views/ManualJournalPage.xaml:135-169`; live inspect | Row `Account` button has no accessible name (`Button (unnamed)`), `Side` `ComboBox` has no header/name, and `ListItem` announces raw `"TheBook_App.ViewModels.JournalLineRow"`. | Add `AutomationProperties.Name` to row controls (e.g., `"Line 1 account"`, `"Line 1 side"`, `"Line 1 amount"`) and override `JournalLineRow.ToString()` or set `ListViewItem` accessible name. |
| **P1** | `Views/ManualJournalPage.xaml.cs:268-315` | Dead copy-pasted method `OnReverseRequested()` exists in `ManualJournalPage.xaml.cs` (unused). | Remove dead code (cleanup; note only, read-only audit). |
| **P2** | `Views/ManualJournalPage.xaml:229-243` | `Narration` `TextBox` has `BorderThickness="0"` inside a large card, making the editable surface visually indistinguishable from static text until clicked. Also `AcceptsReturn="True"` means `Enter` inserts newlines instead of moving/posting (fine with `Ctrl+Enter` to post, but needs inline hint). | Give subtle focus border/tint to `Narration` and hint `Ctrl+Enter to post` right beside it. |
| **P2** | `ManualJournalPage` footer / shortcuts | No auto-balance shortcut (`=` or `Ctrl+B` to fill remaining difference into current line's Amount + matching Dr/Cr side), no inline math evaluation (`1200+18%` or `500*3`). | Add `=`/`Alt+B` auto-balance and lightweight expression parsing in `OpeningBalanceAmount` / `AmountInput` on blur/Enter. |

### 2.6 Account Picker Dialog (`AccountPickerDialog`)

| Sev | Evidence | Issue | Concrete Fix |
|---|---|---|---|
| **P0** | `Views/Dialogs/AccountPickerDialog.xaml:13`; live `08-account-picker.png` | `MaxWidth="480"` is set directly on `<ContentDialog>`, causing the dialog to render **pinned hard-left over the nav rail** instead of centered! | Move width limit to `<ContentDialog.Resources><x:Double x:Key="ContentDialogMaxWidth">480</x:Double></ContentDialog.Resources>` (matching `CommandPaletteDialog.xaml:12-14`). |
| **P0** | `Views/Dialogs/AccountPickerDialog.xaml.cs:66-74`; live test | Pressing `Down` inside `SearchBox` does **not** move focus to `AccountList` (or move `SelectedIndex`), and `KeyDown` is used instead of `PreviewKeyDown` (risking race with `DefaultButton="Primary"`). | Keep focus in `SearchBox` and handle `PreviewKeyDown` for `Down`/`Up`/`Home`/`End`/`PageDown`/`PageUp` to drive `AccountList.SelectedIndex` + `ScrollIntoView`, and `Enter` to confirm immediately. (Same pattern works seamlessly for `CommandPaletteDialog`!) |
| **P2** | `Views/Dialogs/AccountPickerDialog.xaml:26-34` | Shows only `Code` and `Name`, no parent group or current balance hint (unlike Tally's right-side picker which shows current balance). | Add muted group name + optional balance column, plus an inline `"+ Create account"` action when zero results match. |

### 2.7 Daybook (`DaybookPage`)

| Sev | Evidence | Issue | Concrete Fix |
|---|---|---|---|
| **P1** | `ViewModels/ReportViewModelBase.cs:199`; live `05-daybook-alltime.png`, `17-daybook-dark.png` | Status text leaks raw min/max sentinel dates: `"400 vouchers 0001-01-01 to 9999-12-31"`. | Format `All Time` as `"400 vouchers (all dates)"` instead of emitting `DateOnly.MinValue` / `DateOnly.MaxValue`. |
| **P1** | `Views/DaybookPage.xaml:186-191`; live `05-daybook-alltime.png` | `ListView` has `SelectionMode="None"` and relies on a per-row `Button` (expand) + `HyperlinkButton` (open). No `Up`/`Down` cursor, no `Enter` to open voucher, no `Space`/`Right`/`Left` to expand/collapse, no `Ctrl+F` to focus Search, no `F2`/`Alt+F2` date/period shortcut. | Switch `ListView` to `SelectionMode="Single"` + `IsItemClickEnabled="True"` with `PreviewKeyDown`: `Up`/`Down` moves rows, `Enter` opens voucher, `Space`/`Right` expands, `Left` collapses, `Ctrl+F` focuses Search, `Alt+F2` focuses Period. Remember focused voucher ID when navigating back from `VoucherDetailPage`! |
| **P1** | Live `04-daybook-default.png` | Default `This Month` shows only `"No vouchers in this window."` with no date range displayed and no action button (`"Show All Time"` / `"Jump to latest entry"`), even when the book holds 400 vouchers. | Show the active date range in empty state plus one-key/one-click `"Show All Time"` and `"Show FY 2020–21"` (derived from max voucher date) actions. |
| **P1** | Live inspect output | Daybook `ListItem`s expose raw C# record `.ToString()` (`"DaybookVoucherRow { VoucherId = ..., Number = OP-2019-0001, ... }"`). | Add `AutomationProperties.Name` / override `ToString()` with clean summary text (`"2020-04-01, JV-2020-0001, Journal, 1,21,212.00"`). |
| **P1** | Live `05-daybook-alltime.png` | Most Tally-imported vouchers have empty `Narration`, leaving rows visually identical (`SL-2020-0001 | Sales | [blank] | 1 | 1,400.00`). | Fall back to principal ledger / counter-party account name (Tally `Particulars` style) when narration is blank. |
| **P2** | Live `05-daybook-alltime.png`, `17-daybook-dark.png` | Column headers (`Number`, `Type`, `Narration`, ...) float directly on paper without a hairline/tinted bar, and voucher links use Windows default blue. | Match `TreeTable` header bar (`SurfaceAltBrush` + bottom hairline) and theme voucher links with `TheBook.AccentInkBrush`. |

### 2.8 Ledger (`LedgerPage`)

| Sev | Evidence | Issue | Concrete Fix |
|---|---|---|---|
| **P1** | `Views/LedgerPage.xaml.cs:66-85`, `ViewModels/LedgerViewModel.cs:244-251`; live test + `09-ledger.png` | `Ctrl+F` focuses `AccountSearchBox` nicely, **but `Down` arrow does NOT move into `AccountSearchResultsList`**. Pressing `Enter` blindly loads `SearchResults[0]`, which for `"cash"` is the group **`G018 Cash-in-Hand`**, displaying an empty statement! | Rank active posting accounts ahead of groups in `AccountSearch` (or filter groups separately / label & skip them on `Enter`), AND handle `Down`/`Up` in `AccountSearchBox` `PreviewKeyDown` to select any match before `Enter` loads it and optionally moves focus to `StatementTable`. |
| **P1** | Live inspect | `AccountSearchResultsList` items announce raw C# record dump (`"LedgerAccountItem { Account = Account { Id = ... } }"`). | Override `ToString()` or bind `AutomationProperties.Name="{Binding Label}"`. |
| **P1** | `Views/LedgerPage.xaml:119-128`; live `09-ledger.png` | When a group is selected, `Opening:   Closing:` renders empty trailing colons. | Hide the `Opening`/`Closing` summary strip when no posting account is selected. |
| **P2** | `Views/LedgerPage.xaml` | No `F2` / `Alt+F2` date/period shortcut, no `Ctrl+E` export CSV shortcut, no statement row keyboard hint in footer. | Add `Alt+F2` (Period), `Ctrl+E` (Export CSV), and `Enter` on statement row → open voucher with `Esc` returning to the exact statement row. |

### 2.9 Reports Hub, Trial Balance, Profit & Loss, Balance Sheet & `TreeTable`

| Sev | Evidence | Issue | Concrete Fix |
|---|---|---|---|
| **P0/P1** | `Controls/TreeTable.xaml.cs:117-129`; live TB test | **`TreeTable` keyboard gap & focus loss:** no `Left`/`Right`/`Space` expand/collapse keys. Toggling a group reassigns `RowsList.ItemsSource`, wiping `SelectedIndex`, UIA RuntimeIds, and keyboard focus (verified live: expanding `G003` dropped focus onto `New entry`). | Keep a persistent `ObservableCollection<TreeTableRow>` (diff/update in place or restore `SelectedItem` + `ContainerFromItem(...).Focus(FocusState.Keyboard)` after refresh) and add `PreviewKeyDown`: `Right` expand, `Left` collapse (or jump to parent), `Space` toggle, `Enter` toggle group or drill into leaf ledger/voucher, `Ctrl+]`/`Ctrl+[` expand/collapse all. |
| **P1** | `ViewModels/TrialBalanceViewModel.cs:162`, `ProfitAndLossViewModel.cs:139`; live `10-trial-balance.png` | Same `0001-01-01 to 9999-12-31` raw sentinel date leak in report status text. | Share a single `FormatWindowLabel()` helper in `ReportViewModelBase` that prints `"All dates"` for `All Time`. |
| **P1** | Live inspect on `TrialBalancePage` | `TreeTable` rows announce raw `"TreeTableRow { Level = 0, IsGroup = True, ... }"`. | Override `TreeTableRow.ToString()` or set `AutomationProperties.Name` in `BuildRow` combining account label + amounts. |
| **P1** | `Views/TrialBalancePage.xaml:98-115`, `BalanceSheetPage.xaml:88-105`; code | Unbalanced red badge uses `Foreground="{ThemeResource TheBook.AccentForegroundBrush}"` on `Background="{ThemeResource TheBook.DangerBrush}"` — in Dark mode `#062E1F` dark green ink on `#F87171` light red is semantically wrong and lower-contrast/muddy. | Add dedicated `TheBook.DangerForegroundBrush` (`#FFFFFF` light / `#1A0505` or `#0F172A` dark) and `TheBook.SuccessForegroundBrush` tokens. |
| **P1** | `TrialBalancePage`, `ProfitAndLossPage`, `BalanceSheetPage`; code | No drill-down from `TrialBalance` / `ProfitAndLoss` / `BalanceSheet` account rows into `LedgerPage` (`Enter` does nothing on leaf rows — unlike Tally's iconic TB → Ledger → Voucher drill stack). | Wire `RowClicked` / `Enter` on leaf rows to navigate to `LedgerPage` for that account and date window; `Esc` pops back cleanly. |
| **P2** | `TrialBalancePage.xaml:48-51`, `ProfitAndLossPage.xaml`, `BalanceSheetPage.xaml`, `ReportsPage.xaml` | No shortcuts on `ReportsPage` (`T`/`P`/`B` or `1`/`2`/`3`), no `Ctrl+E` Export menu shortcut, no `Alt+F2` Period shortcut, `"All reports"` uses default blue `HyperlinkButton`, empty `ErrorText` reserves blank vertical line above table. | Collapse empty `ErrorText`, theme hyperlinks emerald, add `Ctrl+E`, `Alt+F2`, and numbered/lettered report hub rows (matching `HomePage`'s clean index-row aesthetic instead of bare links). |

### 2.10 Opening Balances (`OpeningBalancesPage`)

| Sev | Evidence | Issue | Concrete Fix |
|---|---|---|---|
| **P1** | `Views/OpeningBalancesPage.xaml:36-41`; live `11-opening-balances.png` | **Empty red-bordered box** renders permanently above the table even when `ErrorText` is empty (missing `Visibility` converter). | Bind `Visibility` to `HasError` / non-empty `ErrorText`. |
| **P1** | `Views/OpeningBalancesPage.xaml:57-97`; live `11-opening-balances.png` | `SelectionMode="None"` with 2 `TextBox`es per row = ~190 Tab stops for 95 posting accounts! No `Up`/`Down` arrow between rows, no `Enter` to advance, no `Ctrl+F` account search/filter, no `Ctrl+Enter` to post. | Add `Ctrl+F` filter (optionally `"Non-zero only"`), `Up`/`Down` + `Enter` cell traversal matching `ManualJournalPage`, and `Ctrl+Enter` post. |
| **P1** | Live `11-opening-balances.png` | When an opening voucher already exists (`OP-2019-0001`), Debit/Credit boxes remain editable-looking with no read-only styling and no direct link/button to open & reverse `OP-2019-0001`. Also `Show all accounts` button is enabled even when no focus filter is active. | Make inputs `IsReadOnly` (with subtle muted background) when locked, add an `"Open OP-2019-0001 →"` button, and hide/disable `Show all accounts` unless filtered to one account. |

### 2.11 Chart of Accounts (`ChartOfAccountsPage` + `AccountEditorDialog`)

| Sev | Evidence | Issue | Concrete Fix |
|---|---|---|---|
| **P1** | `Views/ChartOfAccountsPage.xaml`; live `12-coa.png` | **No search/filter box** for 126+ accounts, and **no keyboard shortcuts** for toolbar actions (`Add group`, `Add posting account`, `Edit`, `Deactivate`, `Set opening balance...`). Context menu exists on right-click only unless user knows `Shift+F10` / Menu key. | Add `Ctrl+F` account filter box (matching `LedgerPage`), bind `Insert`/`Ctrl+N` (add account), `Ctrl+Shift+N` (add group), `F2`/`Enter` (edit), `Delete` (deactivate), `Ctrl+O` (opening balance), and focus `AccountTree` on load. |
| **P1** | `Views/ChartOfAccountsPage.xaml:118`; live `12-coa.png` | Right-hand `"Selected account"` panel displays an empty box with an active-looking `Set opening balance...` button when nothing is selected; when selected, binds raw boolean `IsActive` (`"True"` / `"False"`). | Show empty-state hint (`"Select an account with ↑/↓"`) and disable action button when `SelectedAccount` is null; format `IsActive` as `"Active"` / `"Inactive"` badge. |
| **P2** | `Views/Dialogs/AccountEditorDialog.xaml` | No explicit initial focus on `CodeBox` / `NameBox` in `Opened` handler; `Code` vs `Name` order forces tabbing past `Code` when creating by name; no auto-suggested next code. | Auto-suggest next code for parent group and focus `NameBox` (or `CodeBox` when empty) on dialog open. |

### 2.12 Flows (`FlowLauncherPage`, `FlowDesignerPage`)

| Sev | Evidence | Issue | Concrete Fix |
|---|---|---|---|
| **P1** | `Views/FlowLauncherPage.xaml:26-120`; live `13-flows.png` | Hollow empty state: empty white cards (`Choose a flow`, `Inputs`, `Live preview`, `Recent runs`) with no guidance text; `Repeat last` button stays enabled with zero runs. No `Ctrl+F` to focus search, no `Enter` from search to move to inputs, no `Ctrl+Enter` to post. | Add friendly empty-state callout with `"Design a flow"` shortcut (`Ctrl+N`), disable `Repeat last` when no runs exist, and wire `Ctrl+F` / `Ctrl+Enter`. |
| **P1** | `Views/FlowDesignerPage.xaml:20`, `FlowDesignerPage.xaml.cs:30-35`; code | Hardcoded `MaxHeight="640"` initial cap (adjusted dynamically to `root.Size.Height - 125` on `Loaded`/`SizeChanged` — fragile magic offset). Nested `ScrollViewer`s (`RootScroll` → `Steps` `ScrollViewer` → `Sample preview` `ScrollViewer` → `Validation` `ListView`) trap mouse wheel and confuse keyboard scrolling. No `Ctrl+S` save shortcut, no dirty-state guard on `Esc`. | Replace fixed row heights + magic `- 125` with a proper `Grid` layout (`*` row + footer bar), add `Ctrl+S` save + dirty guard, and add `AccessKey`s / `Ctrl+Alt+V` validate. |
| **P2** | `Views/FlowLauncherPage.xaml:176-188`, `FlowDesignerPage.xaml` | `DatePicker` drums used for date variables; tiny `36px` remove buttons with icon-only glyphs and no `AutomationProperties.Name` in `FlowDesignerPage`. | Add `AutomationProperties.Name` on all icon-only remove buttons (`Remove variable`, `Remove step`, `Remove leg`) and swap `DatePicker` for typeable date control. |

### 2.13 Settings (`SettingsPage`) & Company Library (`CompanyLibraryPage`)

| Sev | Evidence | Issue | Concrete Fix |
|---|---|---|---|
| **P1** | `Views/SettingsPage.xaml:48-156`; live `14-settings.png` | When no book is open (`CommandCatalog` sets `RequiresBook: false`), book-only actions (`Backup`, `Share`, `Import`, `Export`, `Save name`) remain visible and clickable (no-op or unguarded in `Save name`). Locked `IsReadOnly` property boxes look visually almost identical to editable boxes. | Gate book-only sections on `IsBookOpen` (show `"Open a book to edit book settings"` hint), and visually distinguish locked fields with `SurfaceAltBrush` + lock icon badge. |
| **P1** | `Views/CompanyLibraryPage.xaml:36-74`; live `15-company-library.png` | `SelectionMode="None"` with 2 buttons (`Open`, `Remove from recent`) per row: no `Up`/`Down` arrow selection, no `Enter` to open selected book, no indicator showing **which book is currently open** (`Venkateshwara Traders`), no `Ctrl+N` Create / `Ctrl+F` filter. | Switch `ListView` to `SelectionMode="Single"` + `IsItemClickEnabled="True"` (`Enter` opens highlighted book, `Delete` prompts remove-from-recent), badge the active book (`"OPEN"` emerald pill), and focus the list on load. |
| **P2** | `Views/CreateBookDialog.cs`, `TallyImportDialog.cs`, `TallyExportDialog.cs`; code | Dialogs do not explicitly set initial focus on `Opened`; `CreateBookDialog` and `TallyImportDialog` use WinUI `DatePicker` drums; `TallyExportDialog` mapping list is a plain flat `TextBlock` rather than a searchable/scrollable table. | Set initial focus in `Opened` handlers, add typeable date input, and consider a clean `ListView` for export account mappings. |

---

## 3. Cross-Cutting Keyboard, Focus & Accessibility Issues

1. **System blue vs Utharam emerald accent bleed** — `NavigationView` active indicator, `HyperlinkButton`s, `TextBox` focus underline, `ListView` selected pill, and `ContentDialog` primary buttons all fall back to Windows default blue in both Light and Dark themes.
2. **Focus loss on navigation & list refreshes** — Command Palette nav and `Esc` back drop focus to the header's `New entry` button; `TreeTable` toggle resets `ItemsSource`, dropping focus and UIA identity. Need a unified navigation focus policy: *every page defines a primary focus target on entry, and `Back` restores the source row/item*.
3. **Raw C# `.ToString()` leaking to UI Automation / screen readers** — Observed live on `CommandPaletteDialog` (`AppCommand { ... }`), `DaybookPage` (`DaybookHeaderRow { ... }`, `DaybookVoucherRow { ... }`), `LedgerPage` (`LedgerAccountItem { ... }`), `TrialBalancePage` (`TreeTableRow { ... }`), and `ManualJournalPage` (`TheBook_App.ViewModels.JournalLineRow`). Every row template / record needs a clean `ToString()` or `AutomationProperties.Name`.
4. **WinUI `DatePicker` 3-drum picker everywhere** — Used in `ManualJournalPage`, `VoucherDetailPage` (Reverse dialog), `DateRangeFilter` (Custom), `BalanceSheetPage`, `FlowLauncherPage`, `CreateBookDialog`, and `TallyImportDialog`. It is the single biggest impediment to fast keyboard accounting.
5. **Dual-meaning `0001-01-01 to 9999-12-31` sentinel dates** — Leaked visibly in `Daybook` and `Trial Balance` (`ReportViewModelBase.cs:199` uses `DateOnly.MinValue` / `MaxValue` internally, then ViewModels print them raw).
6. **Inconsistent `Enter` / `Down` / `Up` contracts in search pickers** — `CommandPaletteDialog` handles `Down` (broken `Up`), `AccountPickerDialog` lacks `Down`/`Up` completely, `LedgerPage` search lacks `Down`/`Up`, `DaybookPage`/`FlowLauncherPage`/`OpeningBalancesPage`/`ChartOfAccountsPage` lack `Ctrl+F`.
7. **Incomplete shortcut discoverability** — Only 3 global hints in footer (`Alt+G`, `Ctrl+K`, `F4–F7`). No `F1` / `?` shortcut cheat-sheet overlay, no `AccessKey`s, no per-page hints integrated into the shell footer.
8. **Missing dirty-state protection** — `ManualJournalPage` and `FlowDesignerPage` silently discard edits on `Esc` or global nav accelerators.
9. **Empty-state & error-state chrome** — Empty red border on `OpeningBalancesPage`; premature red line errors on blank `ManualJournalPage`; blank `"Selected account"` panel on `ChartOfAccountsPage`; hollow empty cards on `FlowsPage`; unhelpful `"No vouchers in this window."` on `DaybookPage`.

---

## 4. Tally-Inspired Keyboard-First Redesign Recommendations

*(All recommendations keep Utharam emerald branding, left rail, titanium/paper surfaces, and WinUI 3 native feel.)*

### 4.1 Universal "Type-to-Filter" Inline Picker Control (`AccountComboPicker`)
Instead of opening a modal `AccountPickerDialog` on every voucher line (current flow: `Enter` → wait for modal → type → `Tab` → arrow → `Enter` = 6+ steps + modal context switch):
- Build a reusable WinUI control showing the selected `Code Name` inline inside the voucher grid row.
- Focusing the cell and typing **immediately filters** an attached floating dropdown (or right-side context panel — Tally's signature polymorphic picker!) displaying `Code`, `Name`, `Group`, and live `Current Balance`.
- `Down`/`Up` moves the highlight while keeping caret in the query; `Enter` selects and advances cleanly; `Esc` cancels edit without closing the whole voucher.
- **Impact:** Cuts voucher line account picking from ~6 keystrokes + modal flash to **2–3 keystrokes**.

### 4.2 Fast Keyboard Date Input (`SmartDateBox`)
Replace WinUI's 3-drum `DatePicker` across entry forms and report filters with a single compact `TextBox` styled with JetBrains Mono:
- Accepts `1-4`, `15/4`, `15-04-20`, `2020-04-15`, `t` (today), `+`/`-` (next/previous day), `Alt+Left`/`Alt+Right` (month step).
- Resolves partial dates against the active book's fiscal year (e.g., typing `1-4` in FY 2020–21 → `01 Apr 2020`).
- Shows a formatted readback hint (`Thu, 01 Apr 2020`) on focus/blur and keeps a subtle calendar button for mouse users.
- **Impact:** Replaces ~8–12 Tab/arrow/scroll interactions per date with **3–5 keystrokes**.

### 4.3 Fast Voucher Entry Workspace (`ManualJournalPage`)
Target keystroke budget for a standard 2-line balanced voucher (e.g., Rent paid by Bank, ₹50,000):
- **Today:** `F5` → click/Tab past Date drums (or skip) → `Enter` (modal) → type `rent` → `Enter` → *Shift+Tab to Side?* → type `50000` → `Enter` (skips Memo, lands on Line 2) → `Enter` (modal) → type `bob` → `Enter` → `Shift+Tab` → arrow `Credit` → `Tab` → type `50000` → `Tab` through Memo & Remove → `Ctrl+Enter`. (~22+ keystrokes + 2 modal popups + `Shift+Tab` gymnastics, and `Remove`/`Totals` clipped offscreen!)
- **Proposed target (~12 keystrokes, zero modals):**
  1. `F5` opens Payment draft (or switches current draft's type in place).
  2. Date defaults to last-used entry date (not always `Today` — huge Tally win when entering a batch of historical vouchers!). Press `F2` anytime to edit.
  3. Line 1 auto-focuses `Account` (`Dr` pre-selected) → type `rent` → `Enter` → `50000` → `Enter`.
  4. Line 2 auto-focuses `Account` (`Cr` **auto-flipped**!) → type `bob` → `Enter` → **amount auto-fills remaining `50000` (highlighted so typing overrides, `Enter` accepts!)**.
  5. `Enter` on empty Line 3 (or `Ctrl+Enter` anywhere) focuses `Narration` or posts directly.
- Additional speedups:
  - Support inline math in `Amount` (`1000+18%`, `250*4`, `12000-450`).
  - `=` or `Alt+B` auto-balances current line against running difference.
  - `D`/`C` hotkeys toggle Debit/Credit on `Side`.
  - `Ctrl+Delete` deletes current row (`Remove` button `IsTabStop="False"`).
  - Show live **current balance** of the highlighted account right below its picker row (emerald hint).
  - Keep a **single sticky footer** merging voucher shortcuts + shell hints (`F4–F7 Type   F2 Date   = Balance   Ctrl+D Dup   Ctrl+Del Del Line   Ctrl+Enter Post   Esc Back`).

### 4.4 True Keyboard Drill-Down Stack (Tally's Best Pattern)
Connect existing screens into one seamless `Enter` / `Esc` stack while keeping the left rail synced:
```
Balance Sheet / P&L / Trial Balance
   └── Enter on group: Expand/Collapse (Right/Left too)
   └── Enter on leaf account: Open LedgerPage (same period, focused on account)
          └── Enter on statement row: Open VoucherDetailPage (prev/next list = that statement!)
                 └── Enter on voucher line: Open that account's LedgerPage
                 └── Esc pops cleanly back to the EXACT prior row & scroll offset!
```
Add a lightweight navigation-focus history helper (storing `(PageType, selectedKey, scrollOffset)` per `BackStack` entry) so `Esc` ALWAYS returns focus to where you drilled from.

### 4.5 Polymorphic Command & Search Layer (`Alt+G` vs `Ctrl+K` vs `Ctrl+F`)
- **`Alt+G` / `Ctrl+K` (Go To):** Keep focus permanently in `SearchBox`; `Up`/`Down` moves highlight; `Enter` opens screen/action; add **recent screens** and **jump-to-account Ledger** right in Go To (type `"cash"` → `"Ledger: L010 Cash"`).
- **`Ctrl+F` (Find on current screen):** Uniformly supported on `Daybook`, `Ledger`, `Chart of Accounts`, `Opening Balances`, and `Flows` — clears on first `Esc`, returns to list on `Down`/`Enter`.
- **Global `F1` (or `?`) Cheat Sheet:** Lightweight themed overlay listing global + active-page shortcuts, dismissible with `Esc`.
- **Global `F2` / `Alt+F2` Date/Period Modal:** Minimal centered card (matching Utharam aesthetics) to adjust active date or period without hunting for a combo box.
- **Global `F3` Company Switcher:** Opens `CompanyLibraryPage` or a compact inline book-switcher overlay showing `"OPEN"` badge on the current book.

### 4.6 Emerald Focus & Brand Polish (WinUI 3 Resource Overrides)
- Keep high-contrast focus visibility (currently very crisp black in Light / white in Dark), optionally adopting a subtle Utharam emerald outer ring or crisp dual-ring token (`TheBook.FocusRingBrush`).
- Replace all Windows-default blue accents (selected nav indicator, hyperlinks, `TextBox` focus underline, `ListView` selection pill, `ContentDialog` primary button) with Utharam emerald tokens.
- Keep `ShellPage`'s single bottom footer bar dynamically driven by active page shortcut descriptors (`IShortcutHintProvider`), eliminating double-stacked footers on voucher pages.

---

## 5. Prioritized Implementation Roadmap

### Phase 1 — Quick Wins & P0 Fixes (~1–2 days)
1. **Fix voucher workspace right-edge clipping** (`ManualJournalPage.xaml`, `VoucherDetailPage.xaml`): constrain sheet width via `SizeChanged` (matching `HomePage.xaml.cs`).
2. **Fix `AccountPickerDialog` left-pinning & arrows** (`AccountPickerDialog.xaml/.cs`): move `MaxWidth="480"` into `ContentDialog.Resources`, switch to `PreviewKeyDown` handling `Down`/`Up`/`Enter`.
3. **Fix `CommandPaletteDialog` `Up` trap & height clipping** (`CommandPaletteDialog.xaml/.cs`): keep focus in `SearchBox` or skip group headers; enlarge `MaxHeight`.
4. **Fix `0001-01-01 to 9999-12-31` sentinel leak** (`ReportViewModelBase.cs`, `DaybookViewModel.cs`, `TrialBalanceViewModel.cs`, `ProfitAndLossViewModel.cs`).
5. **Fix `ThemeService` title bar colors & `SettingsPage` sync** (`ThemeService.cs`, `ShellPage.xaml.cs`, `SettingsPage.xaml.cs`).
6. **Hide empty red border on `OpeningBalancesPage`** and **suppress blank-form line errors on `ManualJournalPage`**.
7. **Remove dead `OnReverseRequested()`** from `ManualJournalPage.xaml.cs`.
8. **Override WinUI blue accent resources** with Utharam emerald in `Palette.xaml` / `App.xaml`.
9. **Add clean `ToString()` / `AutomationProperties.Name`** on `AppCommand`, `DaybookVoucherRow`, `DaybookHeaderRow`, `LedgerAccountItem`, `TreeTableRow`, `JournalLineRow`, and `HomePage` `CONTENTS` buttons.
10. **Add `IsDirty` prompt** on `ManualJournalPage` (`Esc`, `Cancel`, `F4–F7`).

### Phase 2 — Keyboard Parity Across Existing Screens (~3–4 days)
1. **Unified page focus landing & `BackStack` row restoration service** across `ShellPage`, `DaybookPage`, `LedgerPage`, `VoucherDetailPage`, `CompanyLibraryPage`.
2. **Keyboard-operable `TreeTable`**: persistent row collection/selection restore + `Right`/`Left`/`Space`/`Enter` + `Ctrl+]`/`Ctrl+[`.
3. **Daybook keyboard mode**: `SelectionMode="Single"`, `Up`/`Down`/`Enter`/`Space`/`Ctrl+F`/`Alt+F2`, empty-state `"Show All Time"` / active FY button, principal-account fallback when narration is blank.
4. **Ledger search polish**: `Down`/`Up` into results, rank posting accounts above groups, hide blank `Opening:/Closing:` for groups.
5. **Opening Balances & CoA keyboard ergonomics**: `Ctrl+F` search on both, CoA action shortcuts (`Insert`, `F2`, `Delete`, `Ctrl+O`), read-only styling + link to `OP-2019-0001` when locked, disable empty CoA `Set opening balance...` button.
6. **Company Library & Flows polish**: `SelectionMode="Single"` + `"OPEN"` badge + `Enter` to open in Company Library; Flows empty states + `Ctrl+F`/`Ctrl+Enter`; `FlowDesignerPage` `Ctrl+S` + remove nested `MaxHeight="640"` magic offset.
7. **Global shortcut polish**: `Alt+1`–`Alt+8` rail jumps, `F3` switcher, `F1`/`?` cheat sheet, `F2`/`Alt+F2` date/period, single dynamic shell footer.

### Phase 3 — Tally-Speed Entry & Drill-Down Rebuild (~1–2 weeks)
1. **`SmartDateBox`** replacing all 7 `DatePicker` drums.
2. **Inline `AccountComboPicker`** replacing modal `AccountPickerDialog` during voucher entry (with group + live balance display).
3. **Fast voucher draft mechanics**: sticky last-used date, `Dr`/`Cr` auto-flip, auto-fill remaining amount, `=` auto-balance, inline math parser, `F4–F7` in-place type switching, `Ctrl+Delete` row delete (`IsTabStop="False"` on `X`).
4. **Full drill-down stack**: TB / P&L / BS → Ledger → Voucher → Ledger with exact `Esc` restoration.
5. **Go To expansion**: search accounts directly from `Alt+G` (`"Ledger: L010 Cash"`), show recently visited screens, add actions (Theme toggle, Backup, Export Tally XML).
6. **Home FY awareness**: show latest active FY cue when current FY has zero entries, plus counter-party names + years in Recent Entries.

---

## Appendix: Verification Scope (Live vs Code-Inferred)

### Verified Live via WinApp CLI (`PID 10076`, `1920x1020` maximized, Light & Dark)
- **Home (`Light` & `Dark`):** initial load, `Tab` focus ring visibility, scrolled masthead vs top-of-page, title bar color mismatch, `"No narration"` rows, `FY 2026–27` `Revenue 0.00` summary, unnamed `CONTENTS` buttons.
- **Command Palette (`Alt+G` / `Ctrl+K`):** open/focus in `SearchBox`, `Down` → `ListItem "Home"`, `Up` trap on `Group "Book"`, failed typing while trapped, `day` + `Enter` focus loss to `New entry`, half-clipped `New contra` description, raw `AppCommand { ... }` UIA names, stray `Alt+G` `PopupHost` tooltip, blue WinUI accent bleed.
- **Daybook:** empty `This Month` state, switching to `All Time`, `"400 vouchers 0001-01-01 to 9999-12-31"` leak, blank narrations, blue voucher links, raw `DaybookVoucherRow`/`DaybookHeaderRow` UIA names, `Esc` return from Voucher Detail dropping focus to `New entry`.
- **Voucher Detail:** opening `JV-2020-0001`, `Down` row selection, `PgDn` to next voucher, right-edge clipping (`Previous`/`Next` `[offscreen]`, `MEMO` squished, focus rect overflowing card).
- **Manual Journal (`F7`, `Light` & `Dark`):** right-edge clipping (`Remove` `[offscreen]`, `TOTAL` clipped to `TOT`), premature 3-line red validation text, 3× `Debit` defaults, `DatePicker` drums, `Account` button unnamed, raw `JournalLineRow` UIA name, silent `Esc` exit with no dirty prompt.
- **Account Picker Dialog:** left-pinned positioning over rail, `Down` arrow trapped in `SearchBox`, `Esc` returning focus to line button, blue WinUI button/accent.
- **Ledger:** `Ctrl+F` focuses `SearchBox`, `Down` fails to enter results, `Enter` on `"cash"` selects `G018 Cash-in-Hand` group showing empty statement + blank `Opening: Closing:`, raw `LedgerAccountItem` UIA name.
- **Trial Balance:** `"126 rows 0001-01-01 to 9999-12-31"`, raw `TreeTableRow` UIA name, group toggle destroying RuntimeId and resetting focus to `New entry`, blue `"All reports"` link.
- **Opening Balances:** empty red error border, editable-looking locked fields with no link to `OP-2019-0001`, always-active `Show all accounts`.
- **Chart of Accounts:** no search box, empty `"Selected account"` panel with active-looking `Set opening balance...`, focus left on rail item.
- **Flows:** hollow empty-state cards, enabled `Repeat last` with no runs.
- **Settings:** locked fields visually similar to editable fields, theme toggle visual switch Light↔Dark verified.
- **Company Library:** no active-book badge, 2 buttons per row.
- **Reports hub (Dark):** blue/emerald contrast check, crisp focus ring.

### Inferred from Code Only (Not Driven Live)
- **Window at `1280x860`:** live app was already maximized at `1920x1020`; resizing wasn't done to preserve user's window state. (If `ManualJournalPage`/`VoucherDetailPage` clip at `1920x1020`, clipping at `1280x860` will be even worse.)
- **Posting / Reversing / Duplicating mutations:** skipped to avoid mutating `Venkateshwara Traders.ledger`.
- **Dialog keyboard flows not opened live:** `CreateBookDialog`, `TallyImportDialog`, `TallyExportDialog`, `AccountEditorDialog`, `Reverse` dialog (all inspected in C#/XAML).
- **Empty-book / no-book `SettingsPage` state** and **`F4–F7` during an active dirty draft** (inspected in `ShellPage.xaml.cs` and `SettingsPage.xaml.cs`).
- **`ProfitAndLossPage`, `BalanceSheetPage`, and `FlowDesignerPage`:** inspected in XAML/C# (not opened live; share `TreeTable` and `ReportViewModelBase` with `TrialBalancePage` and `DaybookPage`).
- **Dark-mode danger badge contrast** (`AccentForegroundBrush` on `DangerBrush` in `TrialBalancePage`/`BalanceSheetPage`): inferred from `Dark.xaml` hex values (`#062E1F` on `#F87171`), since the demo book is balanced.
