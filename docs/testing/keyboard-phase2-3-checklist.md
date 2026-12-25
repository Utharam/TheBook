# Keyboard-First Phase 2–3 — Parity & Tally-Speed Build (Verified)

Date: 2026-12-26
Build: `dotnet build TheBook.sln -c Release` — 0 warnings, 0 errors
Tests: `dotnet test TheBook.sln` — 401 passed (214 Core, 134 Data, 53 Reports)
App: WinUI 3, driven with `winapp ui` / `winapp ui send-keys` at 1280x860
Book: `Venkateshwara Traders.ledger` (400 vouchers; no data or preferences changed after the run)

## Phase 2 — Keyboard parity

- [x] **Focus landing / restoration** — `IFocusLanding` invoked by the shell on navigation. Home lands on `Write an entry`; Daybook/Ledger/Trial Balance/P&L/Balance Sheet/Opening Balances/Chart of Accounts/Flows/Flow Designer/Company Library focus their primary control. `NavigationFocus` remembers Daybook voucher rows, Ledger rows, report accounts, voucher line index and returns focus on `Esc`:
  - Ledger row → voucher → `Esc` returns to the same statement row (live: JV-2020-0011 second row).
  - Voucher line → ledger → `Esc` returns to the same voucher line (live: JV-2020-0011 line 2, Bank of Baroda).
  - Trial Balance account → ledger → `Esc` returns to the same report row, auto-expanding collapsed ancestors (live: L010 Cash).
- [x] **TreeTable keyboard grid** — persistent `ObservableCollection<TreeTableRow>` bound once, Up/Down/Home/End/PgUp/PgDn row movement, Right/Left expand/collapse or parent, Space/Enter toggle group / activate leaf, Ctrl+] expand all, Ctrl+[ collapse all; focus and selection survive refreshes.
- [x] **Daybook** — `SelectionMode=Single` row cursor, Up/Down/Home/End/PgUp/PgDn, Enter opens voucher, Space/Right expands, Left collapses; Ctrl+F focuses Search; Alt+F2 focuses Period; focus restores on row after returning from a voucher.
  - Empty state shows the active window (`No vouchers 2026-12-01 to 2026-12-31.`) with `Show all time` and `Show this fiscal year` buttons; `Show all time` reloads to `400 vouchers · all dates` and focuses the first voucher row (live).
  - Blank narration falls back to principal account names (e.g. `Opening balances`, `Recurrent Rent expenses`); clean row UIA names (`JV-2020-0002 · Journal · Recurrent Rent expenses`).
- [x] **Ledger** — posting accounts rank ahead of groups in search (Enter on `cash` opens L010 Cash, not the group); Enter in search opens the first result and focuses the statement table; Down/Up enter the results list; Escape returns to search; summary strip hides for groups; `Ctrl+E` export, `Alt+F2` period; row focus restored after opening a voucher. Empty statement lands on account search instead of a dead control.
- [x] **Reports drill-down** — Trial Balance / Profit & Loss / Balance Sheet leaf rows drill to Ledger with the report's window (Balance Sheet uses books start → as-of date); `Esc` returns to the report account; TreeTable rows have clean UIA names.
- [x] **Opening Balances** — `Ctrl+F` account filter (`baroda` narrows to L008 Bank of Baroda), focused-account shortcut shows only that account until `Show all accounts`, no error box when clean; existing `OP-2019-0001` shows `Open OP-2019-0001`; locked inputs are read-only with muted opacity; Up/Down same column, Enter next row, `Ctrl+Enter` post.
- [x] **Chart of Accounts** — `Ctrl+F` filter with a flat matching-account list (Down/Enter selects), focus lands on the tree, `Insert`/`Ctrl+N` opens Add account with Code focused (live), `Ctrl+Shift+N` Add group, `Enter`/`F2` Edit, `Delete` Deactivate, `Ctrl+O` Opening balances; empty selection shows a guidance hint and disables `Set opening balance...`; active state reads `Active` / `Inactive`.
- [x] **Company Library** — `SelectionMode=Single` + item click/Enter opens, `Delete` asks before removing from recent, `Ctrl+N` create; `OPEN` badge on the current book; focus lands on the first book; clean row UIA name (`Venkateshwara Traders · currently open`); per-row buttons are out of the Tab order.
- [x] **Flows** — Ctrl+F focuses search; Ctrl+N designs; Ctrl+Enter posts; `Enter` in search moves to the first input; empty-state guidance when there are no templates; `Repeat last` disabled when no runs exist (live); Flow Designer: Ctrl+S saves, dirty-state `Discard unsaved flow?` guard on Esc/navigation (live), remove buttons named, initial focus in Name, hard-coded MaxHeight removed.
- [x] **Global shortcuts** — `Alt+1…8` rail destinations (Home, Flows, Daybook, Ledger, Reports, Opening Balances, Chart of Accounts, Settings), `F3` Company library, `F1` shortcut cheat sheet (live), `Alt+F2` focuses the active page's date/period (`This FY` dropdown opened live on Trial Balance), one dynamic shell footer replacing per-page duplicate footer hints.
- [x] **Reports hub** — `T` Trial Balance, `P` Profit & Loss, `B` Balance Sheet; focus lands on Trial balance.

## Phase 3 — Tally-speed entry & polish

- [x] **SmartDateBox** replaces all WinUI drum DatePickers (Manual Journal, voucher Reverse dialog, DateRangeFilter From/To, Balance Sheet as-of, Flow Launcher date inputs, Create Book, Tally Import). Accepts `1-4`, `15/4/20`, `2020-04-15`, `20200415`, `25 Dec`, `t`, `+`/`-`/`+3`; tested live: F2 → type `1-4-20` → Enter shows `01 Apr 2020`; Esc with unchanged text bubbles to the dirty guard, Esc while editing reverts.
- [x] **Inline AccountComboPicker** — voucher rows use a type-to-filter AutoSuggestBox showing code/name, group, and live closing balance; focus opens all accounts; relevance ranks name/code prefix and word matches ahead of contains (`rent` ranks L053 Rent first over L029 Current A/c); Enter/click chooses and focus advances to Amount; no modal dialog. (Old AccountPickerDialog retained for Flow inputs.)
- [x] **Fast voucher mechanics** — initial rows Debit/Credit/Debit; selecting an account auto-fills the balancing side/amount when an imbalance exists (live: Dr 50,000 then Bank of Baroda auto-filled Credit 50,000); spare untouched rows no longer block Post (button enabled without deleting row 3); inline expressions (`25000*2` → `50,000.00`) live; `=` auto-balance and `D`/`C` side hotkeys; `Ctrl+Delete`/`Ctrl+Backspace` removes the focused line; Remove button skipped by Tab; `F4–F7` switches voucher type in place preserving lines (live: New Journal → New Contra); `F2` jumps to Date; sticky last-posted entry date per book; Ctrl+Enter posts or reveals validation.
- [x] **Drill-down stack** — TB/P&L/BS → Ledger → Voucher with exact Esc return; voucher line Enter → account Ledger All Time → Esc back to the same line (live).
- [x] **Go To expansion** — account jump commands (`L053` → `Ledger: L053 Rent`), recent screens, and actions: Toggle theme, Back up book…, Export Tally XML…; account jump verified live (landed on Ledger with focus on first statement row).
- [x] **Home FY awareness** — shows `No entries in Fiscal year 2026–27 · latest entry 31 Mar 2021` with `Open daybook`; recent dates include years when not current (`31 Mar 2021`) and use account-name narration fallback.

## Notes / not exercised live to avoid mutating the demo book
- Actual posting of a new manual voucher, Save/Duplicate/Deactivate of a flow, and the file-picker actions (Backup / Tally export) were not confirmed to completion; their dialogs/commands exist and the posting path is unchanged from Phase 1 verification.
- `=`/`D`/`C`/`Ctrl+Delete` share the same balance/remove helpers verified through auto-fill and Remove line; the physical `=`/`Ctrl+Delete` key paths were not separately driven.
