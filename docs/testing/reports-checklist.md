# Daybook, Ledger, Trial Balance — Manual Checklist

Date: 2026-12-02
Build: `dotnet build TheBook.sln` — 0 warnings, 0 errors; 192/192 tests pass
App: WinUI 3 unpackaged, driven with `winapp ui`; verified on Task11 Verify (FY starts April, books start 2026-04-01, USD, 2 decimals) and Task11 Large (1,050 journals + opening voucher)
Books seeded through the real posting path (`PostingService`/`StarterChartOfAccounts`)

- [x] Rail routes to real pages: Daybook, Ledger, and Reports each open their own screen through the single content frame; Reports opens the trial balance; rail selection and content stay in sync, and re-entering a screen rebuilds it from the saved preferences (no stacked handlers; view models are transient).
- [x] Daybook date presets: Today, This Week, This Month, This FY, All Time, Custom all resolve; default is This Month; All Time showed "8 vouchers 0001-01-01 to 9999-12-31"; This FY used the book's April fiscal start (2026-04-01 to 2027-03-31 on the trial balance); Custom reveals From/To pickers seeded with today when nothing was saved.
- [x] Daybook rows grouped by date with a day-totals row per date; opening voucher OP-2025-0001 (dated 2026-03-31, FY-2025 numbering) appears on its own date with 910.00/910.00 day totals.
- [x] Daybook type filter: Receipt shows exactly 1 voucher (RV-2026-0001); the status line names the type; All types restores the full list.
- [x] Daybook search: "BILL-77" narrows to PV-2026-0001 by reference; matching is case-insensitive over number, narration, and reference.
- [x] Daybook expandable lines: the chevron expands OP-2025-0001 into its five lines with natural Dr/Cr amounts and memos (1000 Cash 600.00 Dr; 1010 Bank 300.00 Dr; 1099 Legacy Asset 10.00 Dr; 1090 Accumulated Depreciation 100.00 Cr; 3000 Capital 810.00 Cr); the chevron rotates; collapse hides the lines.
- [x] Daybook voucher links: clicking JV/PV/RV/OP numbers opens the existing VoucherDetailPage with number, type, date, narration, reference, reversal status, and lines.
- [x] Ledger account tree lists groups and posting accounts, active and inactive ("Legacy Asset (inactive)" is selectable); selecting a group explains that groups have no postings; selecting a posting account loads its statement.
- [x] Ledger statement: opening balance, dated rows with type, number, narration, debit/credit magnitudes, running balance with Dr/Cr, and closing. Cash: opening 600.00 Dr, rows 600.00 → 550.00 → 547.00 Dr, closing 547.00 Dr — matches the vouchers (600 − 50 contra − 3 supplies).
- [x] Ledger row click opens the voucher detail page (verified with OP-2025-0001).
- [x] Trial balance Opening / Debit / Credit / Closing columns: Assets group shows 810.00 Dr opening, 120.00 Dr / 110.00 Cr period, 820.00 Dr closing; leaves carry their own values and group rows roll up descendants without double-counting (flattening contains exactly one row per report row — covered by tests).
- [x] Contra account: Accumulated Depreciation appears on the credit side (100.00 Cr) inside Assets and nets into the group rollup (810 − 10 = 800 natural; group closing 820.00 Dr shown on the debit side).
- [x] Inactive account: 1099 Legacy Asset (deactivated after posting) remains visible with its 10.00 Dr balance; totals stay balanced (910.00 Dr / 910.00 Cr opening, 155.00/155.00 period, 935.00/935.00 closing).
- [x] Balance badge: "Balanced" in success green on every verified window; totals row shows Opening / Period Dr / Period Cr / Closing pairs.
- [x] Expansion state persists per book in local app settings (not the .ledger file): expanding 1 Assets, navigating away and back (and across app restarts) keeps it expanded; date presets, type filter, and the selected ledger account restore the same way (report-preferences.json verified).
- [x] CSV export: FileSavePicker opens initialized with the window handle, suggests `trial-balance-<start>-to-<end>`, offers "CSV files" and "JSON files"; saved CSV has the expected header and signed amounts for group and leaf rows. No server or web view involved.
- [x] Dark mode: trial balance, ledger, and daybook render readable on the charcoal palette (group rows, sticky header, hint text, badge, and day-totals rows all themed; no pure black/white surfaces).
- [x] Sticky header: ledger and trial balance headers stay pinned while rows scroll (verified by scrolling the 1,050-row Cash ledger).
- [x] 1,000+ rows scroll: daybook with 1,051 vouchers grouped by date scrolls smoothly end to end (virtualized); ledger for Cash with 1,050 entries scrolls smoothly; trial balance over the same book reports 14,72,712.25 Dr / 14,72,712.25 Cr with "Balanced".
- [x] No crash and no data mutation during any flow; posted history untouched (reports are read-only).
