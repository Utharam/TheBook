# Manual Journal, Voucher Detail, Reversal — Manual Checklist

Date: 2026-12-02
Build: `dotnet build TheBook.sln` — 0 warnings, 0 errors
App: WinUI 3 unpackaged, Windows 11 build 26100, driven with `winapp ui`
Book: `Task10 Verify.ledger` (books start 2026-01-01, USD, 2 decimals)

- [x] "Manual journal" appears in the shell header and as "New manual journal" on the Flows placeholder; both reach the same entry page through the single content frame (rail selection cleared, no tabs).
- [x] A fresh entry shows three blank rows; Post is disabled with "Line 1: pick an account…" until lines are valid; difference reads "No amounts entered".
- [x] The account picker lists the book's posting accounts with code and name ("7 of 7 posting accounts"), filters by code or name ("sales" → "1 of 7"), and refuses Select with no selection (dialog stays open, app unaffected).
- [x] Totals update live: Cash Dr 600 shows "600.00 excess Dr" and Post disabled; switching the side to Credit flips to "600.00 excess Cr"; Dr 1,100 / Cr 1,100 shows "0.00 — balanced" and Post enabled.
- [x] Posted a 3-leg journal (Cash Dr 1,100; Expenses Cr 500; Sales Cr 600) as `JV-2026-0001`; on success the app navigates to the voucher detail showing number, type Journal, date, narration, reference, "Not reversed", and every line with natural Dr/Cr amounts (no negative numbers anywhere).
- [x] "Reverse..." asks for date and narration; confirming posts `REV-2026-0001`, the detail refreshes to "Reversed" with a "Reversed by REV-2026-0001" link, and the Reverse button becomes disabled (a second reversal is refused).
- [x] The reversal voucher's detail shows "Reversal of JV-2026-0001" with a link back to the original; its own Reverse button is disabled; lines are inverted (Cash Cr 1,100; Expenses Dr 500; Sales Dr 600).
- [x] "Duplicate as journal" pre-fills a new manual journal: today's date (not the original's), the original narration/reference, and the same lines; the status reads "Duplicating voucher JV-2026-0001 — review the draft before posting." and nothing is posted until Post is pressed (verified against the database: no new voucher).
- [x] The previously crashing sequence (open picker → cancel with no selection → open again) no longer crashes; only one picker can be open at a time.
- [x] SQLite check after two posted journals and two reversals: `is_reversed` set on the originals, `is_reversal` and `reversal_of_id` set on the reversals, and every account sums to zero across voucher_lines.
- [x] No crash during any flow; the app stayed responsive throughout.
