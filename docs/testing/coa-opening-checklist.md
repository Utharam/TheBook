# Chart of Accounts and Opening Balances — Manual Checklist

Date: 2026-12-02
Build: `dotnet build TheBook.sln` — 0 warnings, 0 errors
App: WinUI 3 unpackaged, Windows 11 build 26100

- [x] Create a company; the starter COA is seeded with Assets, Liabilities, Equity, Revenue, Expenses and the posting ledgers `1000 Cash`, `1010 Bank`, `1100 Accounts Receivable`, `2000 Accounts Payable`, `3000 Capital`, `4000 Sales`, `5000 Expenses`.
- [x] First-run prompt offers "Set opening balances" / "Not now"; "Not now" leaves the app usable and does not re-prompt on reopen.
- [x] COA tree expands and shows the seeded accounts; add group `1200 Fixed Assets`, add posting account `1210 Equipment`, edit its name.
- [x] Duplicate code `1000` is refused inline; the editor stays open.
- [x] Posting accounts are never offered as parents; a child under a posting account is rejected.
- [x] Cycle and parent/type mismatch are rejected by `CoatTree.Validate`.
- [x] Deactivating `1000 Cash` is refused because voucher lines reference it; deactivating an unreferenced account succeeds and persists.
- [x] Deactivating a group with active children is refused.
- [x] The first-run prompt, the rail item, and the COA "Set opening balance..." action all reach the same batch editor; the account action highlights the account.
- [x] Debit 1000 / credit 900 shows a 100.00 excess Dr and disables Post; credit 1000 shows balanced and enables Post.
- [x] Posting creates one `OP-2025-0001` voucher dated one day before the books start; reopening shows the existing-voucher message with prefilled rows and Post disabled.
- [x] Trial balance shows Cash Opening −100000 and Capital Opening +100000, zero period activity, balanced totals.
- [x] Single content frame, no tabs; no crash during these flows.
