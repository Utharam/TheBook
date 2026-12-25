# Voucher Workspace Manually Verified Checklist

Date: 2026-12-25
Build: `dotnet build TheBook.sln -c Release` - 0 warnings, 0 errors
Tests: `dotnet test TheBook.sln` - 375 passed (188 Core, 134 Data, 53 Reports)
App: WinUI 3 unpackaged, driven with `winapp ui` / `winapp ui send-keys`
Book: `Venkateshwara Traders.ledger` (400 Tally-imported vouchers, FY 2020-21; window 1280x860)

## Posted voucher view (VoucherDetailPage)

- [x] Opening `SL-2020-0001` from Daybook shows header metadata (kicker, number, POSTED badge, date, reference, status), the previous/next cluster with position (`5 / 400`), context label (`Daybook`) and `PgUp / PgDn` hint.
- [x] Ledger sheet has ACCOUNT / DEBIT / CREDIT / MEMO columns with spacing; first line selected in emerald; TOTAL row shows Balanced and matching debit/credit totals.
- [x] Narration card sits at the bottom of the sheet; sticky footer shows key hints plus `Reverse...` and `Duplicate as Journal`.
- [x] Up/Down moves row selection and keyboard focus; Home/End selects the first/last line.
- [x] PageDown advances to `SL-2020-0002` (`6 / 400`); PageUp returns to `SL-2020-0001` (`5 / 400`); focus lands on the first line of each voucher.
- [x] At the first voucher (`OP-2019-0001`, `1 / 400`) Previous is disabled and repeated PageUp stays put.
- [x] Esc returns to Daybook; Daybook navigation context is preserved.
- [x] Filtered Daybook search `SL-2020-0001` opens the voucher with `1 / 1`, context `Daybook`, and both arrows disabled.
- [x] Ledger statement (Express Stores) row click opens `SL-2020-0001` with `1 / 18`, context `Ledger - Express Stores`; PageDown opens `SL-2020-0024` (`2 / 18`) in the same context.
- [x] `Reverse...` opens the date/narration dialog; Esc cancels without changing status.
- [x] `Duplicate as Journal` opens the draft editor prefilled with the source lines, narration and reference, and the duplicating status line; Cancel returns to the posted voucher.
- [x] Layout verified in Light and Dark themes.
- [x] At 1280x860 the sheet fills the 1180px content column and centres under the header; longer vouchers scroll the body while the footer stays fixed.

## Draft editor (ManualJournalPage)

- [x] `New entry` opens `New Journal` with the EDIT badge, entry type, date, reference, three blank rows, live balance, narration card at the bottom and a sticky footer (hints, Add line, Cancel, disabled Post).
- [x] Switching the entry type to Receipt changes the title to `New Receipt`.
- [x] On open, focus is on row 1 Account; Enter (or click) opens the account picker.
- [x] Picker search filters (`express` -> `L024 Express Stores`) and Enter confirms; focus moves to the row's Amount field.
- [x] Typing `1000` updates totals and balance to `1,000.00 excess Dr`; Enter moves to row 2 Account; row 2 picker sets Express Stores.
- [x] Shift+Tab reaches the Side ComboBox; Enter opens it, Down picks Credit, Enter commits; Tab moves to Amount; typing `1000` shows `0.00 - balanced` and enables Post once the unused third row is removed.
- [x] Removing the third line returns focus to the nearest row Account cell and enables `Post`.
- [x] Narration and reference edits persist to the posted voucher; Ctrl+Enter posts and navigates to the posted view (`JV-2026-0001`, POSTED, Balanced, both lines, narration, reference).
- [x] `Cancel` from a duplicated draft returns to the previous voucher view.
- [x] Test journal `JV-2026-0001` and its `JV` FY2026 sequence row were removed from the demo book after verification; `PRAGMA integrity_check` returned `ok` and voucher count is back to 400.
