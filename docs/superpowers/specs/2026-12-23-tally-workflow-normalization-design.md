# Normalized UI model for The Book (informed by TallyPrime)

Goal: keep The Book's own brand, visual design and flows, but give it a
**Tally-class keyboard workflow** without copying Tally's layout or its rough
edges. Tally compatibility is a data concern; this document is about the shell,
menus, commands, shortcuts and reusable UI elements.

Source observations: [TallyPrime observations](../../research/tally-prime/observations.md)
and the captures in [`docs/research/tally-prime/shots/`](../../research/tally-prime/shots/).

Status: proposed, 2026-12-23. Research and proposal only — no implementation
yet.

---

## 1. What to take, what to leave

### Take

* **A single command layer** that feeds menus, the command palette, context
  actions and keyboard shortcuts. One catalog, many presentations.
* **Go To / command palette** (`Alt+G`) with live filtering, grouped results
  (`Common Reports`, `Recent`, `Saved Views`) and context actions.
* **Global search** (`Alt+F`) that searches both **transactions and masters**,
  groups results, and shows *which field matched*.
* **Direct voucher hotkeys** (`F4`...`F9`) and fast **date/period/company**
  switches (`F2`, `Alt+F2`, `F3`/`Alt+F3`).
* **Yellow-warm focus state** applied consistently to menus, lists, grids,
  forms and reports. Every surface shows where input will go.
* **Right-hand context rail** that changes role by screen: quick actions on
  Home, account picker during entry, actions in overlays.
* **T-format reports** for Balance Sheet and P&L (two sides, shared centered
  header) and columnar reports for Trial Balance/Day Book.
* **Drill-down and back stack**: Enter opens a row; Esc returns through the
  previous report/screen; an "Opened reports" list in Go To.
* **Type-specific voucher surface** instead of six disconnected forms: one
  entry shell, voucher type tab, type-specific fields and accent tint.
* **Explicit empty states** and compact helper text (`Current balance` under
  the selected account).

### Leave behind

* The heterogeneous seven-way top menu bar (`Company / Data / Exchange / Go To /
  Import / Export / Share`). Replace it with The Book's own grouped command
  model (see §3).
* Hidden keyboard-only affordances with no visible fallback. Show shortcut
  hints in menus and a small contextual footer hint bar.
* `Esc` silently clearing a field before backing out. Use unambiguous rules:
  in an edited field, `Esc` reverts/cancels the field edit and keeps focus; a
  second `Esc` (or a visible Back/Cancel) leaves the screen. Show this in the
  footer.
* Text-only `Quit ? Yes or No` boxes with no button labels. Keep the fast `Y`/`N`
  keys, but render two visible buttons (`Quit` / `Stay`).
* Replacing the whole right rail with a menu for `Display More Reports` and
  losing the primary navigation context. Show sub-menus as grouped sections or
  a second-level panel while preserving a way back.
* GST/e-invoicing/banking/online/statutory chrome for The Book v1. Hide or
  omit commands that The Book does not implement rather than dead-ending.
* Dense monochrome-only iconless chrome where it hurts scanability on high-DPI
  screens. Keep Tally's text-first clarity but use The Book's typography and
  spacing.

---

## 2. Normalized shell architecture

```
AppShell
├─ AppHeader (brand, Book switcher, period/date context, Search, Launcher, overflow)
├─ Body
│  ├─ NavRail (The Book's existing destinations)
│  ├─ ScreenHeader (title, context, optional right actions)
│  └─ Workspace (one of the surfaces below)
└─ FooterHintBar (context keys: Enter Select · F2 Date · Alt+F2 Period · Esc Back)
OverlayLayer
├─ CommandPalette   (Go To equivalent)
├─ GlobalSearch     (Find equivalent)
├─ PickerOverlay    (account / company / master selection)
└─ Modal            (Change Date, Change Period, Confirm, small forms)
```

The Book already has an `AppHeader` (brand, book name, manual journal, company
library, theme toggle) and a left `NavigationView` rail. Keep those. Add:

1. a **search/command trigger** in the header (`Search or jump to…  Alt+G`),
2. a compact **context chip** showing the active period/date, clickable and
   bound to `Alt+F2` / `F2`,
3. a **FooterHintBar** so keyboard affordances are visible,
4. a shared **OverlayLayer** host for palette/search/pickers/modals.

---

## 3. Canonical command model

Everything interactive is a `Command` in one catalog:

```text
Command
  id             stable, e.g. voucher.create.payment, report.balance-sheet
  label          "Payment voucher" / "Balance Sheet"
  description    short helper (optional)
  group          Home | Entries | Reports | Masters | Data | Book | Settings | Help
  scope          global | home | report | entry | list | picker | modal
  shortcut       optional, context-scoped (e.g. F5, Alt+2)
  keywords       aliases for search (e.g. "BS", "P&L", "payment")
  action         route or command + arguments
  enabledWhen    e.g. hasBook, hasSelectedVoucher, hasUnsavedEntry
  destructive    bool (+ confirmation text)
  searchable     bool
```

Presentations of the same catalog:

| Presentation | Content |
|---|---|
| Top command buttons / overflow | Global groups (`Book`, `Data`, `Reports`, `Help`) |
| Home quick actions | `Entries` + `Reports` + `Masters` groups |
| Go To palette | all searchable commands + reports + saved views; context actions on the right |
| Screen context rail | commands filtered to `scope` |
| Keyboard dispatcher | commands filtered by active context and `shortcut` |
| Footer hint bar | first 3–5 shortcuts for the current context |

### Normalized command groups

| Normalized group | Commands (examples) | Tally origin |
|---|---|---|
| **Book** | Open book (`F3`), Change book (`Alt+F3`), Create book, Book properties, Close book, About | `Company` menu + top-left Company list |
| **Entries** | Contra (`F4`), Payment (`F5`), Receipt (`F6`), Journal (`F7`), Sales (`F8`), Purchase (`F9`), Opening balances | Gateway `Vouchers` + hotkeys |
| **Reports** | Home/Dashboard, Day Book, Ledger, Trial Balance, Balance Sheet, Profit & Loss, All reports, Saved views | Gateway `REPORTS` + `Display More Reports` |
| **Masters** | Chart of Accounts, New group, New account, Find account, Inactive accounts | Gateway `MASTERS` + `Chart of Accounts` |
| **Data** | Global search (`Alt+F`), Import, Export, Backup, Restore, Share copy, Print | Top bar Import/Export/Share + Data menu |
| **Settings** | Book features (`F11`), Preferences/Configure (`F12`), Date format, Categories | Company > Configure + Data > Configure |
| **Help** | Help (`F1`), Keyboard shortcuts, About | Help menu |

> Note: The Book's current rail has `Home, Flows, Daybook, Ledger, Reports,
> Opening Balances, Chart of Accounts, Settings`. Those remain the primary
> navigation destinations. The groups above are the **command taxonomy**, not a
> proposal to replace the rail.

### Naming normalization

| Tally term | Use in The Book | Avoid |
|---|---|---|
| Gateway of Tally | **Home** / Book Home | "Gateway" |
| Masters | **Accounts** (or "Chart of Accounts") in navigation; `Masters` only as a command group if needed | calling both "Masters" and "Chart of Accounts" on the same screen |
| Vouchers | **Entries** for the act of creating; **Voucher** for the saved record | "Accounting Voucher Creation" |
| Day Book | **Daybook** (match The Book's existing spelling) | mixing "Day Book" and "Daybook" |
| Profit & Loss A/c | **Profit & Loss** (A/c optional in formal report header) | P&L page titled "Profit & Loss A/c" while nav says "Profit & Loss" |
| Balance Sheet | **Balance Sheet** | — |
| Trial Balance | **Trial Balance** | — |
| Under (group) | **Parent group** | "Under" in labels |
| Group behaves like a sub-ledger | omit unless needed | exposing Tally-specific behaviour flags |
| Change Period | **Reporting period** (`From`/`To`) | bare "Change Period" |
| Change Date | **Date** / **As at** depending on context | ambiguous "Change Date" in reports |
| Company | **Book** (The Book's domain term) | "Company" in primary UI; keep "Company" only in Tally XML/import labels |
| Go To | **Go to** (palette) | "Go To" as button without explaining it searches |
| Find | **Search** (global) | two overlapping "Find" labels |

---

## 4. Reusable UI elements (component vocabulary)

### 4.1 Shell

**AppHeader**
* Brand, Book name/switcher, period chip, search field/trigger, Go to/command
  trigger, primary action ("New entry"), overflow (`Data`, `Settings`, `Help`).
* Keyboard: `Alt+F` focus search, `Alt+G` open palette, `F3` quick book
  switcher, `Alt+F3` open book picker.

**ScreenHeader**
* Left: screen title; center/right: book + period context; right: screen-level
  actions. Avoid repeating the book name in every title; one consistent place.

**FooterHintBar**
* Shows compact key hints: e.g. Home `F4-F9 New entry · Alt+G Go to · Alt+F Search · F2 Date · Alt+F2 Period`;
  entry `Ctrl+Enter Save · Esc Back · Alt+C Calculator`; report `Enter Open · F2 Date · Alt+F2 Period · Esc Back`.
* Always mirrors the active command context; no hidden-only shortcuts.

### 4.2 Command and search

**CommandPalette** (Go To equivalent)
* Input at top; grouped results below (`Recent`, `Reports`, `Entries`,
  `Accounts`, `All reports`); optional context-actions column on the right.
* Each row: icon? (optional), label, group, shortcut hint, optional secondary
  metadata (`Saved`, `Default`, period).
* `Enter` executes; `Esc` closes; `Tab` / `Right` moves focus to action column
  if present.
* Also serves as "open report" list; keep a `Recent` / `Opened reports` section
  instead of Tally's hidden `Show Opened Reports` action.
* Shortcut: `Alt+G` (Tally classic) and `Ctrl+K` as a modern alias if desired.

**GlobalSearchResults**
* Initiated by typing in the header search or `Alt+F`.
* Sections:
  * `Transactions` — columns Date, Particulars/Narration, Type, Number,
    Matched field.
  * `Accounts` — columns Name, Type (`Group`/`Account`), Parent, Matched field.
  * `Reports` — matching report names.
* Empty state: `No results for “…”` plus suggested scopes/filters.
* Selecting a row opens the voucher/account/report; result rows can show
  matched text highlight (use The Book's colors, not Tally's plain table).

### 4.3 Lists and tree views

**ListSurface**
* Search/filter field at top, optional right-side actions (`New`, `Show
  inactive`), grouped category headings, row selection.
* Used for master type lists (if retained), saved views, reports hub.

**TreeList**
* Account hierarchy with top-level type sections, collapsible groups, indented
  leaves, bold group rows, italic derived rows (only where meaningful, e.g.
  computed or inactive?), selected row highlight, keyboard Up/Down/Left/Right/
  Enter/Alt+Enter (expand/collapse).
* The Book's existing Chart of Accounts tree is close; add section headings,
  search filter, `Show inactive`, and keyboard focus/selection states that
  match the rest of the app.

**ContextPicker** (right-side or inline)
* Searchable list of candidates for a field (accounts, books, saved views);
  selected row highlight; `Enter` chooses; `Esc` closes; typing filters;
  `Current balance`-style helper under the field.

**DataTable**
* Sortable/selectable rows, multi-row header support (group headings above
  columns if needed), empty-state row/section, keyboard row navigation.
* Used for Trial Balance, Daybook, Ledger, search results.

### 4.4 Entry surface

**EntrySurface** (unified voucher form)
* Top: type tab/segmented control (Contra/F5 etc.), voucher number, date chip.
* For type-specific fields:
  * Payment/Receipt/Contra: Account first; helper line (current balance).
  * Sales: Party A/c first; then invoice/reference fields as configured.
  * Purchase: Supplier invoice no./date first, then Party.
* Line area: `Particulars` table (Account, Debit/Credit or signed amount,
  Memo/Narration) with row focus and direct cell editing.
* Right rail (optional): account picker or entry helper; hide when not needed
  or on narrow windows.
* Totals bar: debit/credit or zero-sum indicator, Save/Post primary action,
  `Esc` back with explicit discard confirmation if dirty.
* Voucher type switching in place (`F4`–`F9`) when creating a new entry; when
  editing an existing voucher, switching type should require an explicit
  change action.
* Accent tint only on the header chip/left border, not the entire page; keep
  The Book's light/dark themes intact.

### 4.5 Reports

**ReportSurface**
* Header: report title, book, period/as-at chip, right-side actions (Export,
  Print, Filter, Configure).
* Variants:
  * `TFormatReport` for Balance Sheet and Profit & Loss: two halves with
    centered headers, subtotal/total rows, expandable group rows, selection
    highlight, drill-down via Enter.
  * `ColumnarReport` for Trial Balance / Ledger: right-aligned numeric columns,
    opening/debit/credit/closing (or running balance), expandable groups.
  * `ListReport` for Daybook: date/particulars/type/number/amount, search,
    voucher drill-down.
* Shared: row selection, `Enter` opens details, `Esc` backs out through a
  report stack, empty state with clear "no data for this period" message and
  action ("Change period", "New entry").

### 4.6 Forms and modals

**MasterForm / FieldForm**
* Label-left/field-right or The Book's existing form layout; consistent
  focus highlight; helper text under fields; section rules; disabled dependent
  fields visually muted with reason; Save/Cancel buttons (plus `Ctrl+Enter`/`Esc`).

**SettingsSurface** (Features equivalent)
* Group settings in two columns/cards (e.g. Accounting, Entries, Reports,
  Regional, Data) using toggles/Yes-No fields with clear labels; dependent
  toggles disabled; no "Show more features" hidden mode — use progressive
  disclosure sections if needed.

**Modals**
* `DatePickerModal`: single date field; `Enter` apply; `Esc` cancel without
  clearing the value (clear field with `Delete`/clear button instead).
* `PeriodRangeModal`: From / To with presets (This month, This quarter, FY,
  custom); validation; apply/cancel.
* `ConfirmModal`: clear title, one-sentence consequence, destructive button
  label (`Delete voucher`, `Quit without saving`) + `Cancel`; optional `Y`/`N`
  keys for speed.
* `BookSwitcherModal`: current book search + list of recent books + actions
  (`Open another book…`, `Create book`, `Close book`).

---

## 5. Keyboard model (Tally-compatible core)

Keep The Book's current shortcuts working (`Esc` back,
`Enter` activate, `Ctrl+F` ledger search) and add these **scoped** shortcuts.
Only bind what exists; hide unbound hints.

### Global / home
| Key | Action | Notes |
|---|---|---|
| `Alt+G` | Open command palette (Go to) | primary launcher |
| `Alt+F` | Focus global search | searches transactions + accounts + reports |
| `F2` | Change date / as-at date | in reports: change report date; in entry: change voucher date |
| `Alt+F2` | Change reporting period | From/To modal |
| `F3` | Switch book | quick switcher |
| `Alt+F3` | Open another book | file picker / library |
| `F1` | Help / keyboard shortcuts | context-sensitive help |
| `F11` | Book features/settings | |
| `F12` | Preferences/configure | |
| `Ctrl+Q` | Close current screen / home | never silently discards dirty edits |
| `Ctrl+P` / `Ctrl+E` | Print / Export current view | |
| `Ctrl+N` / `Alt+C` | Calculator | optional |

### Entry
| Key | Action |
|---|---|
| `F4` `F5` `F6` `F7` `F8` `F9` | New Contra, Payment, Receipt, Journal, Sales, Purchase |
| `Alt+F5` / `Alt+F6` | Debit Note / Credit Note only if implemented; otherwise omit |
| `Ctrl+Enter` / `Ctrl+A` | Save/post (enabled when valid) |
| `Esc` | First reverts current cell edit; when form is clean, closes entry |
| `Alt+2` | Duplicate selected voucher (from daybook/report) |
| `Alt+D` / `Alt+X` | Delete / cancel voucher (confirmation) |
| `Ctrl+D` | Remove current line |
| `Alt+C` | Calculator / quick-create account from picker |
| `Alt+R` | Recall previous narration for same account (if implemented) |
| `Ctrl+T` | Post-dated (if implemented) |
| `F10` | Toggle list of vouchers/masters; otherwise omit |

### Reports and lists
| Key | Action |
|---|---|
| `Up`/`Down`, `PgUp`/`PgDn`, `Home`/`End` | Move selection |
| `Left`/`Right` | Collapse/expand group tree; move columns in tables |
| `Alt+Enter` | Expand/collapse all under selection |
| `Enter` | Open selected voucher/account/report |
| `Alt+2` | Duplicate selected voucher (creates new entry prefilled) |
| `Alt+D` / `Alt+X` | Delete / cancel selected voucher |
| `Alt+C` / `Alt+A` / `Alt+D` / `Alt+N` | Add / alter / delete / auto-repeat column (if report columns are customizable) |
| `Ctrl+F` | Filter within list/report |
| `Ctrl+H` or `F5` | Toggle detail/condensed or report view (pick one and show in footer) |
| `Ctrl+P` / `Ctrl+E` | Print / export report |
| `Esc` | Back one step in report stack |

### Scope rules
* Shortcuts are resolved by **active context** (modal > picker > entry > report
  > list > home). No global capture of typing keys.
* When a modal/palette is open, only its keys work; `Esc` closes it.
* Display the active context's hints in the footer, and list every shortcut
  in a searchable "Keyboard shortcuts" help screen.
* Never let `Esc` both edit/clear and navigate ambiguously. Rule:
  **cell edit → cancel cell edit; clean form → back/cancel; dirty form → confirm.**

---

## 6. Flow normalization

### Home
`Home` shows book summary + period/date + recent entries + quick actions:
`New entry` (with F4–F9 shortcuts shown in a menu or inline keycaps),
`Go to…`, `Search`, `Reports → Balance Sheet / P&L / Daybook / Trial Balance`,
`Accounts → Chart of Accounts`, `Data → Import / Export / Backup`.
The right rail is optional; on wide screens it can present grouped commands,
but the same commands are always reachable via the palette.

### Open a report / master
`Alt+G` → type → Enter. Typing in search filters immediately; selecting a
group opens the report; if the typed text exactly matches a name, one Enter
opens it. A right-side action column mirrors Tally's Go To `Create Voucher`,
`Create Master`, `Alter Master`, `Opened reports`.

### Change date / period
Both `F2` and `Alt+F2` open small centered modals with the current values
prefilled. Applying the same values is a no-op. `Esc` cancels the dialog
without changing the field; a clear button clears an input. Period is shown
as a clickable chip in the report header; date as-of the same.

### Create a voucher
From Home or any screen: `F4`–`F9` open the entry surface with the chosen
type; otherwise use `New entry` → type. Entry opens with the first meaningful
field focused and its picker available. Type switch hotkeys work only on new
entries. On save, return to the previous screen and show a subtle success
status with an `Open` action; errors stay inline.

### Duplicate a voucher
In Daybook/report select a row → `Alt+2` opens the entry surface prefilled
with the same lines, today's date (or active report date), next number, and
focus on the first editable/variable field so the user can adjust. Saving
creates a new voucher; editing an existing voucher uses an explicit `Edit`
action, never a hotkey that silently overwrites.

### Drill-down and back
Reports are rows into vouchers/accounts; `Enter` opens details; `Esc` pops
the navigation stack. Opened reports appear in the palette under `Recent /
Opened`, with close and pin/reorder if useful.

---

## 7. Suggested implementation slices

1. **Command catalog + keyboard dispatcher**: introduce a command registry
   and context stack in the App layer; generate footer hints and shortcut
   bindings from it. No visual redesign yet.
2. **Global search + Go To palette**: add `Alt+F` search overlay/results and
   `Alt+G` palette. Reuse existing view models/repositories; no new storage.
3. **Date/period/book switcher**: `F2`/`Alt+F2` modals, `F3`/`Alt+F3` book
   switcher; period/date chip in header.
4. **Entry surface**: unify `ManualJournalPage` / `FlowLauncherPage` (and
   `VoucherDetailPage` for open/duplicate) behind one entry template with
   `F4`–`F9` type selection; add `Alt+2` duplicate from Daybook/reports.
5. **Lists and pickers**: add context picker rail to entry fields, keyboard
   navigation/selection and `Show inactive` to Chart of Accounts; align
   list/tree visuals.
6. **Reports**: add drill-down/back stack, `Enter` open, T-format titles and
   period chip; keep existing PDF/XLSX/CSV export hooks.
7. **Keyboard shortcuts help screen** generated from the command catalog so
   documentation cannot drift.

---

## 8. Open decisions for The Book

* Should the top-level navigation remain the current left `NavigationView`
  rail (recommended for The Book's identity), or add a compact Tally-like
  command bar? Recommendation: keep the rail; add header search + "Go to"
  button and Home quick-command cards.
* Which command palette shortcut: `Alt+G` (Tally muscle memory) alone, or both
  `Alt+G` and `Ctrl+K`? Recommendation: support both, show `Alt+G` in help.
* Do we keep Tally's `F10`/`Ctrl+F`/customizable report-column keys, or only
  the high-value core (voucher hotkeys, date/period, duplicate, delete,
  search, back)? Recommendation: high-value core first; add report
  customization only if The Book actually supports configurable columns.
