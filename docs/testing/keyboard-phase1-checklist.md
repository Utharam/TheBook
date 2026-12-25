# Keyboard-First Phase 1 — Quick Wins & P0 Fixes (Verified)

Date: 2026-12-25
Build: `dotnet build TheBook.sln -c Release` — 0 warnings, 0 errors
Tests: `dotnet test TheBook.sln` — 378 passed (191 Core, 134 Data, 53 Reports)
App: WinUI 3, driven with `winapp ui` / `winapp ui send-keys` at maximized 1920x1020 (125% DPI)
Book: `Venkateshwara Traders.ledger` (400 vouchers; no data changed; prefs/theme restored)

## Fixed and verified live

- [x] **Voucher sheet width at maximized size** — `VoucherDetailPage` and `ManualJournalPage` now size their sheet explicitly (min 320, max 1180, minus the 48px page padding) on `Loaded`/`SizeChanged`.
  - Voucher view: Previous/Next pager visible (`2 / 400`), ACCOUNT/DEBIT/CREDIT/MEMO separated, narration and footer aligned with the sheet, focus outline inside the card.
  - Draft: Remove line (`X`) column visible on all three rows; TOTAL DEBIT / TOTAL CREDIT fully visible; narration and footer integrated; no clipping in Light.
- [x] **Account picker dialog** — moved `MaxWidth="480"` into `ContentDialog.Resources` (`ContentDialogMaxWidth`). Dialog is centered (content x=697 on a 1920px window, not pinned over the rail).
- [x] **Account picker keyboard** — focus stays in `SearchBox`; Down moves selection from Alfa Provisions to Anup and Co, Enter confirms and focus lands on the row's Amount field. Up/Home/End/PageUp/PageDown are handled the same way; Tab still reaches the list for direct navigation.
- [x] **Command palette** — `Down`, `Up`, typing `day`, and `Enter` keep focus and caret in `SearchBox`; Up no longer lands on a group header; query filters to Daybook and Enter navigates. List maximum height raised from 360 to 480 (rows/description no longer clipped). List item UIA names are clean (`Home`, `Company library`, `Daybook`, ...) instead of `AppCommand { ... }`.
- [x] **Sentinel dates** — Daybook `All Time` reads `400 vouchers · all dates`; Trial Balance reads `126 rows · all dates`; P&L period text uses the same helper (`DatePresets.FormatWindow`). No `0001-01-01` / `9999-12-31` visible.
- [x] **Theme title bar + sync** — title bar uses theme paper/ink/surface-alt tokens (`#FBFBFA`/`#0F172A`, `#090D14`/`#F8FAFC`). Changing the theme in Settings immediately updates the shell `Theme: Dark` / `Theme: System` label via `ThemeService.ThemeChanged`.
- [x] **Emerald WinUI accent overrides** — Light/Dark resource dictionaries override WinUI accent brushes (accent fill/text, accent button, hyperlinks, NavigationView selection pill/indicator, ListView selection, TextControl focus border). Live checks: active rail item is emerald soft with emerald text/indicator; `Open daybook →` link is emerald; `Save name` accent button in Dark has emerald fill with dark ink.
- [x] **Opening Balances** — empty red-bordered error box is collapsed when `ErrorText` is empty (`HasError` + converter); page opens cleanly showing the existing-voucher hint and table.
- [x] **Blank draft validation** — a fresh New Journal shows no red line errors; `0.00` totals and disabled Post remain. After touching row 1 (picked Anup and Co with no amount), only `Line 1: enter a positive amount.` appears. Ctrl+Enter on an invalid draft calls `RevealValidationErrors()` to show all line errors.
- [x] **Dirty draft guard** — `ManualJournalPage` implements `INavigationGuard`; `IsDirty` tracks type/date/reference/narration/row edits, add/remove line, and duplicated drafts; cleared on successful post and on fresh open.
  - Esc on a dirty draft opens `Discard draft?` with default `Keep editing`; Enter keeps the draft and restores focus.
  - F4 on a dirty draft opens the same prompt.
  - Cancel on a dirty draft opens the prompt; Discard returns to the previous voucher.
  - Clicking Daybook in the rail prompts; Keep editing leaves the draft open and clears the rail selection back to no item for the editor.
- [x] **Accessible names** — `AppCommand`, `DaybookHeaderRow`, `DaybookVoucherRow`, `LedgerAccountItem`, `TreeTableRow`, and `JournalLineRow` override `ToString()`; Home `CONTENTS` buttons are named `Balance sheet`, `Profit & loss`, `Trial balance`; ManualJournal row controls expose `Account`/`Side`/`Amount`/`Memo` names and the header exposes `Entry type`/`Date`/`Reference`/`Narration`. Verified on Trial Balance (`G001 Branch / Divisions — — — —`), ManualJournal (`L002 Anup and Co · Debit · `), and Home buttons.
- [x] **Dead code** — removed unused `OnReverseRequested()` from `ManualJournalPage.xaml.cs`.

## Test-only state restored
- Theme: `System`; Daybook preset: `This Month`; Trial Balance preset: `This FY`; Ledger account selection cleared; Ledger preset unchanged (`All Time`).
- Demo book: 400 vouchers, `PRAGMA integrity_check` = `ok`; stale `.lock` removed after closing.

## Not in Phase 1 (audit Phases 2–3)
- Phase 2: persistent focus landing/restoration, TreeTable arrow/expand keys, Daybook/Company Library/Opening Balances/CoA keyboard modes, global F1/F2/F3/Alt+1–8, single dynamic footer.
- Phase 3: SmartDateBox, inline AccountComboPicker with balances, Dr/Cr auto-flip + auto-fill remainder, inline math, full drill-down stack.
