# Tally XML Import — Manual Checklist

Manual verification for importing a TallyPrime company into The Book from
Masters XML + Transactions XML. Record the date, build, and book used when the
checklist is run.

The local service-level smoke check of the official `TallyPrime_Demo` export
(`Venkateshwara Traders`) is recorded at the bottom as expected values.

## Pick the two files

- [ ] Company Library shows **Import Tally XML…** beside **Create book** and **Refresh**, with the existing app styling.
- [ ] Clicking it opens the system file picker (system default title, starting in Documents) filtered to `.xml` for the masters file; cancelling stops before either file is read, with no review dialog, error, or new book.
- [ ] After choosing a masters file, the same `.xml` picker opens again for the transactions file; cancelling stops before either file is read, with no review dialog, error, or new book.
- [ ] Tally UI XML export (typically UTF-16LE with BOM) and Tally XML server/API output (typically UTF-8 with BOM) both load; both are XML Data Interchange exports.

## Review dialog

- [ ] The dialog titled **Import Tally XML** lists both file names, the Tally company, groups, ledgers, opening balance lines, opening difference (or `none`), vouchers to import by type with a total, skipped vouchers by Tally type and reason with a total, and the notes.
- [ ] The dialog shows the target `.ledger` path (`File: …`), which updates as the Book name is edited.
- [ ] Book name, currency, decimal places, fiscal year start month, and books start date are prefilled (INR defaults to an April fiscal year and the earliest imported voucher date) and are editable. Recognized Tally currencies (INR, `₹`, `Rs`/`Re`, rupee names, or three-letter codes like USD/GBP/EUR) are prefilled uppercased; unrecognized or symbol-only values fall back to `INR` with an April fiscal year.
- [ ] When the masters and transactions exports name different companies (ignoring case and outer spaces), the notes call out the mismatch with both names and say the masters name is used; the import still proceeds.
- [ ] Changing those values and clicking **Import** rebuilds the plan with the edited settings, refreshes the summary and notes for the rebuilt plan, and makes the new book's settings match what was confirmed.
- [ ] Setting the books start date after an imported voucher or before `1900-01-01` adds a validation error, keeps the dialog open, and creates nothing.
- [ ] **Cancel** closes the dialog without creating a book or touching recent books.
- [ ] While a Tally import is loading files, showing the dialog, or saving, the **Import Tally XML…** button is disabled and clicking again does not start a second picker/import flow.

## Errors on bad files and bad data

- [ ] After picking both files, choosing one that is not a Tally `ENVELOPE` export (zero-byte, arbitrary XML, or text renamed `.xml`) shows the `Could not import Tally XML` error dialog and creates no book.
- [ ] A valid `ENVELOPE` masters file with no usable Tally ledgers (for example the transactions export picked as masters, or the two real exports swapped) shows `The masters file contains no Tally ledgers to import. Choose the Tally Masters XML export.` in the dialog; Import stays open and creates no book.
- [ ] A valid transactions export with no `VOUCHER` elements is accepted and the notes say the transactions file contains no vouchers; an empty-masters error is not shown.
- [ ] A masters file with a ledger whose parent group is missing shows that error in the dialog; Import stays open and nothing is written.
- [ ] A supported voucher that references a ledger not in the masters, has fewer than two non-zero lines, does not sum to zero, has a bad date or an invalid amount, or is dated before the books start date shows the error(s) in the dialog naming the voucher type, number, and date (or `unknown date`), plus the offending ledger/value; Import stays open and nothing is written.
- [ ] An unknown voucher type name is skipped and listed with the reason `(Unsupported)`, not treated as a fatal error.
- [ ] Opening balance values with more decimal places than the book supports are reported as errors rather than rounded.
- [ ] A zero-amount voucher line with a missing/blank ledger name is dropped without an error when the voucher's remaining lines balance; a non-zero line with a missing ledger still errors.

## Successful import

- [ ] A valid import creates a new `.ledger` file under `Documents\The Book` named after the confirmed Book name (defaults to the Tally company name), opens it directly on Home, and adds it to recent books; the starter-chart `Set opening balances?` prompt does not appear. An existing same-named file gets the ` (2)` suffix instead of being overwritten.
- [ ] The new book has no starter chart of accounts and no sample flows — only the imported groups, ledgers, the Opening voucher (when there are opening lines), and the imported vouchers.
- [ ] The Opening voucher is dated one day before the books start date, numbered `OP-…`, narrated `Opening balances`, and sums to zero.
- [ ] When Tally's opening balances do not sum to zero, the book has an `Opening Difference` group and a `Difference in Opening Balance` ledger under it, the Opening voucher carries the balancing line, and the review dialog called out the difference.
- [ ] Imported vouchers show The Book's own numbers (`SL-…`, `PU-…`, `RV-…`, `PV-…`, `CV-…`, `JV-…`), the Tally narration, and a Reference of the Tally voucher number (or `number / reference` when the reference differs).
- [ ] Day Book lists the imported vouchers for the period; Trial Balance balances (opening, debit, credit, closing), including the `Difference in Opening Balance` row; a ledger with a multipart voucher shows every line.
- [ ] A chart-and-openings-only import (a transactions file with no vouchers, or all vouchers skipped) creates the accounts and Opening voucher only; with zero opening balances it creates no Opening voucher.
- [ ] Settings' existing CSV import is unchanged.

## Existing books untouched

- [ ] With another book already present, importing Tally XML leaves that book's file byte-for-byte unchanged (same contents, accounts, vouchers, settings) and does not reopen or modify it.
- [ ] After the import, the previously open book still opens from the library with the same contents.
- [ ] Importing again with the same company name creates a separate new file; the earlier imported book is unchanged.
- [ ] Removing the imported book from recent never deletes its `.ledger` file.

## Failed import cleanup

- [ ] If writing the new book fails (for example the target folder is read-only or the new file is locked while saving), the error dialog appears, no partial `.ledger` file is left behind, and the recent list is unchanged.
- [ ] A failed import leaves any already-open book usable.

## Branding unchanged

- [ ] The Company Library button, review dialog, fields, and error text use The Book's existing Utharam emerald styling in light and dark themes; no Tally colours, logos, or Tally-style menus appear.
- [ ] The left rail, header, and book pages look the same as before the import; no Tally UI is copied.
- [ ] The `.ledger` file contains only book data; UI preferences stay in `%LOCALAPPDATA%\TheBook`.

## Sample export expectations

Official `TallyPrime_Demo` sample company `Venkateshwara Traders`, Masters XML
(XML server/API output, UTF-8 BOM) + Transactions XML (Tally UI export, UTF-16LE
BOM, 1-Apr-2020 to 31-Mar-2021, 736 vouchers). The full exports stay outside
the repo.

- [ ] Review dialog shows `Groups: 31` (30 Tally groups + `Opening Difference`) and `Ledgers: 95` (94 Tally ledgers + `Difference in Opening Balance`).
- [ ] Review dialog shows an opening difference with `Debit` and `(a balancing ledger will be added)` instead of `none`; the amount is culture-formatted (1,587,483.00 in en-US, 15,87,483.00 in en-IN; `158748300` minor units), and the note confirms the added `Difference in Opening Balance` ledger under `Opening Difference`.
- [ ] Chart of Accounts shows the `Opening Difference` group and the `Difference in Opening Balance` ledger under it.
- [ ] The new book has 1 Opening voucher dated 31-Mar-2020 (one day before 1-Apr-2020), numbered `OP-2019-0001`, with 51 lines summing to zero and a `Difference in Opening Balance` debit line of `-158748300` minor units (1,587,483.00; displayed amounts follow the local culture).
- [ ] 399 imported vouchers: Journal 51, Receipt 86, Payment 43, Sales 153, Purchase 66.
- [ ] 337 skipped vouchers, including 26 optional: `Sales (Optional)` 21, `Purchase (Optional)` 2, `Delivery Note (Optional)` 2, `Sales Order (Optional)` 1; and non-accounting `Sales Order` 89, `Delivery Note` 85, `Receipt Note` 41, `Purchase Order` 39, `Rejections In` 15, `Rejections Out` 14, `Physical Stock` 13, `Stock Journal` 11, `Memorandum` 2, `Reversing Journal` 2.
- [ ] The book stores 126 accounts (31 groups, 95 ledgers), 0 flow templates, and 400 vouchers (399 imported + 1 Opening); no voucher is unbalanced.
- [ ] Day Book for 1-Apr-2020 to 31-Mar-2021 shows 399 entries; Trial Balance is balanced with 126 rows; a multipart voucher renders, e.g. Sales `SL-2020-0050` on 16-Jul-2020 (reference `41`, 8 lines including IGST) in the `Sales Export` ledger.

## Build and test

```powershell
dotnet build src/TheBook.App/TheBook.App.csproj -c Release
dotnet test TheBook.sln
dotnet run --project src/TheBook.App/TheBook.App.csproj
```

- [ ] Release build succeeds with 0 warnings / 0 errors.
- [ ] Test run passes (352 tests: 188 Core, 112 Data, 52 Reports).
