# Tally XML Export — Manual Checklist

Manual verification for exporting a The Book company as `Masters.xml` and
`Transactions.xml` and importing them into a fresh TallyPrime company. Record
the date, build, and book used when the checklist is run.

Use a throwaway Tally company in temporary storage for the round-trip and
leave existing Tally companies, books, and app settings untouched.

## Settings entry and preview

- [ ] With a book open, **Settings** > **Export** shows **Export to Tally (XML)…** directly after the unchanged **Export book as JSON…** button, with a hint that it writes `Masters.xml` and `Transactions.xml` for TallyPrime (`Alt+O` > Masters, then `Alt+O` > Transactions) and that existing files are never overwritten.
- [ ] Clicking **Export to Tally (XML)…** while no book is open does nothing and shows no dialog.
- [ ] Clicking it with a book open shows a modal titled **Export to Tally XML** with the book name, books start date (`yyyy-MM-dd`), currency, decimal places, counts (custom groups to create, standard groups referenced, ledgers, opening balance ledgers), opening debit/credit totals, and `Vouchers to export: none` or a voucher total with per-type counts (Journal, Receipt, Payment, Contra, Sales, Purchase).
- [ ] The scrollable **Account mappings (n)** list shows one `Code BookName -> TallyName (Kind)` row per mapping, including `StandardGroup`, `CustomGroup`, and `Ledger` rows (for example `Office Costs -> Office Costs (CustomGroup)` and `Stationery -> Office Costs (Ledger)`); an empty book shows `No accounts to map.`
- [ ] Warnings appear only when needed: a non-INR currency or decimal places other than 2 shows the warning to create the Tally company with matching base currency and decimal places; INR with 2 decimals shows no warning.
- [ ] Notes list the fresh Tally company requirement with the book's books start date, that inactive accounts are still exported, and that inventory, GST/e-way-bill/e-invoice, payroll, bill-wise, cost-centre, bank-reconciliation, and foreign-currency detail is not present. A book spanning more than one fiscal year adds the multiple-fiscal-years note pointing to Tally's **Change Period**.
- [ ] Errors appear under `Errors (fix these in the book before exporting):` in danger styling (for example duplicate ledger names, a ledger or custom group colliding with a Tally standard group, duplicate custom groups, a group/ledger name collision, unbalanced or one-line vouchers, unknown accounts, or control characters). **Export** is disabled even after choosing a folder while errors exist; fixing the book and reopening the preview clears them.
- [ ] Mappings are display-only (no edit control); the dialog scrolls and **Cancel** closes it without writing files or changing any prior Settings InfoBar.

## Folder selection and file behavior

- [ ] **Choose folder...** opens the system **Select Folder** picker from inside the dialog.
- [ ] Cancelling the picker leaves `No folder chosen.` (or the previous selection) and **Export** disabled when no folder is selected; no folder error appears.
- [ ] Selecting a clean folder shows `Folder: <folder>`, `Masters file: <folder>\Masters.xml`, and `Transactions file: <folder>\Transactions.xml`, and enables **Export** when the plan has no errors.
- [ ] Selecting a folder where either `Masters.xml` or `Transactions.xml` already exists (file or directory of that name) shows `Masters.xml and Transactions.xml already exist in this folder. Choose another folder; existing files are never overwritten.` (naming only the existing file when one exists) and disables **Export**. Choosing a clean folder collapses the error and re-enables **Export**; the existing files stay byte-for-byte unchanged.
- [ ] With plan errors present, choosing a clean folder still leaves **Export** disabled.
- [ ] Clicking **Export** writes exactly `Masters.xml` and `Transactions.xml` to the chosen folder, closes the dialog, and shows the Settings Success InfoBar: `Exported Tally XML to <folder>. In TallyPrime, use Alt+O > Masters for Masters.xml, then Alt+O > Transactions for Transactions.xml.` No temporary files are left behind.
- [ ] Reopening the preview and choosing the same folder does not overwrite or alter the exported files; cancelling that dialog leaves the prior success InfoBar and files unchanged.
- [ ] If the destination fails (for example the folder disappears, is read-only, or a target is locked), Settings shows `The export failed: ...` as an Error InfoBar; no partial `Masters.xml`/`Transactions.xml` is left behind (atomic temp-write/cleanup).
- [ ] Existing JSON export, backup, share, and CSV import paths are unchanged.

## TallyPrime round-trip (disposable company only)

- [ ] Record hashes/timestamps of the existing Tally data folder (`C:\Users\Public\TallyPrime\data\100000`), existing The Book files, and `%LOCALAPPDATA%\TheBook\settings.json` before testing. Create the throwaway Tally company only in a temporary data path (for example under `%TEMP%`) and confirm its files are created there.
- [ ] Export a disposable accounting-only book with Cash, Bank, Capital, Sales, Expenses, opening balances, and Journal/Receipt/Payment/Contra/Sales/Purchase vouchers (for example 1 custom group plus standard groups).
- [ ] Create the throwaway TallyPrime company matching the book's books start date, base currency (INR), and decimal places (2). Import `Masters.xml` via **Alt+O** > **Masters**, File Format **XML (Data Interchange)**; the result is `Import completed successfully.` with no exceptions.
- [ ] Import `Transactions.xml` via **Alt+O** > **Transactions**, File Format **XML (Data Interchange)**; the result is `Import completed successfully.` with no exceptions.
- [ ] Tally's Chart of Accounts shows the custom group under its mapped parent and every ledger under the expected Tally group (for example Cash under Cash-in-Hand, HDFC Bank under Bank Accounts, Supplier A under Sundry Creditors, GST Payable under Duties & Taxes, Stationery under Office Costs, Office Costs under Indirect Expenses).
- [ ] Tally's Day Book for the full period lists every voucher with the expected type, date, narration, and amount, including Sales and Purchase as accounting vouchers with the party and Sales/Purchases ledger lines.
- [ ] Tally's Trial Balance matches The Book Trial Balance for both group rollups and every ledger balance, and the grand total is balanced. The exported `Masters.xml`/`Transactions.xml` keep accepted accounting-voucher tags (`ISINVOICE=No`, `PERSISTEDVIEW=Accounting Voucher View`, `LEDGERENTRIES.LIST` for Sales/Purchase).
- [ ] The book's voucher number is written to `VOUCHERNUMBER` and its reference to `REFERENCE`. Tally may renumber vouchers on import because the default standard voucher types use Automatic numbering (Day Book shows 1, 2, 3...); if manual numbers are needed, configure the Tally voucher type numbering method. Narration and amounts remain as exported.
- [ ] For a two-fiscal-year book (`BooksStartDate` in an earlier year and vouchers in later years), a single `Transactions.xml` import accepts every voucher and the gateway's last-entry date reflects the later year. Use Tally **Alt+F2** (Change Period) to cover both years; the Trial Balance across the full range matches The Book's balances.
- [ ] TallyPrime Educational mode accepts vouchers only on the 1st, 2nd, or 31st of a month; other dates return `Voucher Date is missing` even though `DATE` is in the XML. Use allowed dates in the disposable smoke book (or licensed TallyPrime), not changes to the exporter's dates.
- [ ] After the test, restore Tally's config/settings files byte-for-byte if they were changed to point at the temp data path, confirm existing Tally accounting data (company/index/manager `.1800` files) is unchanged, close Tally, and delete the throwaway company/temp data. Note that Tally updates or removes its own runtime state/message `.TSF` files inside any company it opens.

## Accounting-only export scope

- [ ] Only ledger accounts, opening balances, and accounting voucher lines are exported; inventory items/quantities, GST/e-way-bill/e-invoice details, payroll, bill-wise references, cost centres, bank reconciliation metadata, and foreign-currency detail are absent.
- [ ] Opening vouchers are not written to `Transactions.xml`; pre-start line sums appear as ledger `OPENINGBALANCE` (negative debit, positive credit, omitted when zero), and `Transactions.xml` contains every non-opening voucher dated on or after `BooksStartDate` in stable date/number order.
- [ ] Reversals are exported as ordinary vouchers; inactive accounts are included; built-in Tally groups are not emitted; custom groups are emitted parent-first; duplicate account lines are aggregated and zero-net lines dropped.
- [ ] Non-INR or non-2-decimal books keep their exact book decimals (0–4) with invariant decimal points and no thousands separators; the preview warning reminds the user to match Tally's base currency and decimal places.

## Branding unchanged

- [ ] The Settings Export section, preview dialog, folder/collision messages, and Success/Error InfoBars use The Book's existing Utharam emerald styling in light and dark themes; no Tally colours, logos, or Tally-style menus are introduced.
- [ ] The left rail, header, book pages, and existing Settings sections look unchanged; UI preferences stay in `%LOCALAPPDATA%\TheBook`.
- [ ] Exporting does not modify the `.ledger` book or add books to recent; clean up disposable test books and restore app settings after the smoke.

## Disposable smoke reference (2026-12-25)

Verified with TallyPrime Education (build `1.1.7.2.1`) using throwaway companies in a temp data folder:
- Book A (INR, 2 decimals, fiscal year April, books start 2026-04-01; opening debit/credit 3,25,000.00; 8 vouchers — Journal 1, Receipt 1, Payment 3, Contra 1, Sales 1, Purchase 1) imported Masters then Transactions with `Import completed successfully`. Tally Trial Balance group-wise closing: Capital Account 2,85,000.00 Cr, Current Liabilities 52,000.00 Cr, Current Assets 3,46,000.00 Dr, Sales Accounts 40,000.00 Cr, Purchase Accounts 25,000.00 Dr, Direct Expenses 1,000.00 Dr, Indirect Expenses 5,000.00 Dr; grand total 3,77,000.00 each side. Ledger-wise: Cash 39,000.00 Dr, HDFC Bank 2,62,000.00 Dr, Customer A 45,000.00 Dr, Supplier A 42,000.00 Cr, GST Payable 10,000.00 Cr, Capital 2,85,000.00 Cr, Sales 40,000.00 Cr, Purchases 25,000.00 Dr, Freight In 1,000.00 Dr, Rent 3,000.00 Dr, Stationery 2,000.00 Dr — matching The Book Trial Balance.
- Book B (INR, 2 decimals, books start 2025-04-01; opening 1,00,000.00 Dr/Cr; 4 vouchers on 2025-04-01, 2025-05-01, 2026-04-01, 2027-01-31) imported in one `Transactions.xml` with `Import completed successfully`; Tally Trial Balance for 1-Apr-2025 to 31-Mar-2027: Bank 8,000.00 Dr, Capital 1,00,000.00 Cr, Cash 1,15,000.00 Dr, Rent 7,000.00 Dr, Sales 30,000.00 Cr; grand total 1,30,000.00 each side — matching The Book.
- UI smoke on a disposable USD/3-decimal book showed the summary, 10 mapping rows, warning, notes, folder picker cancel/select, existing-file collision refusal, and success InfoBar; a second book with duplicate ledger name and a Tally standard-group collision showed both errors in danger styling with Export disabled. App settings were restored and temp books removed.

## Build and test

```powershell
dotnet build src/TheBook.App/TheBook.App.csproj -c Release
dotnet test TheBook.sln
dotnet run --project src/TheBook.App/TheBook.App.csproj
```

- [ ] Release build succeeds with 0 warnings / 0 errors.
- [ ] Test run passes (364 tests: 188 Core, 124 Data, 52 Reports).
