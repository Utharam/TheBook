# The Book v1 — Release Checklist

Run every item against a **fresh book** (delete the test `.ledger` files and
`%LOCALAPPDATA%\TheBook\settings.json` first). Record the result per item.

Build and run:

```powershell
dotnet build src/TheBook.App/TheBook.App.csproj -p:Platform=x64
dotnet run --project src/TheBook.App --framework net10.0-windows10.0.19041.0
```

## 1. Companies and the shell

- [ ] The app launches with no book; the company library shows an empty recent list.
- [ ] Create two companies (e.g. Acme, Baker). Each appears in the recent list, newest first.
- [ ] Open Acme, switch to Baker from the header; the header book name follows the open book.
- [ ] With Acme open, opening Baker from the library closes Acme (no `.lock` file left over in Documents\The Book).

## 2. Book properties and the lock

- [ ] On a fresh book with **no vouchers**, Settings shows currency, decimal places, fiscal year start, and books start date as editable; saving changes works and the new values show.
- [ ] Post the first voucher (any flow or manual journal). Settings now shows those four properties read-only with the lock explanation; Save properties is disabled.
- [ ] Name and legal name remain editable and persist after closing and reopening the book.
- [ ] The lock survives closing and reopening the book.

## 3. Opening boundary

- [ ] The opening voucher date is exactly one day before the books start date; a second opening voucher is refused until the first is reversed.
- [ ] A non-opening voucher cannot be dated before the books start date.

## 4. Posting flows

- [ ] Run the **Cash Sale** sample flow with an amount; the daybook shows the vouchers, and the trial balance still balances.
- [ ] Run the same flow again; voucher numbers continue the sequence without gaps or duplicates.
- [ ] Reverse one posted voucher from Voucher detail; the reversal appears with the original marked reversed. Reversing the reversal is refused.

## 5. Reports

- [ ] Daybook, Ledger, and Trial balance agree on the posted amounts (CSV export of the trial balance matches the on-screen tree).

## 6. Appearance

- [ ] Theme Light / Dark / System each change the window immediately.
- [ ] Pick Dark, close the app, reopen: Dark is still applied (from `%LOCALAPPDATA%\TheBook\settings.json`).
- [ ] The book file itself contains no theme or UI state (UI state stays out of the `.ledger`).

## 7. Backup

- [ ] Settings → Backup saves a `.ledger` copy while the book is open.
- [ ] Close the app, open the backup copy from the company library: it opens and shows the same book name, accounts, and vouchers.

## 8. Share a copy

- [ ] Settings → Share a copy saves a copy to a new file; the original stays open afterwards (header still shows the original).
- [ ] The copy opens as its own book; editing one does not affect the other (no merge, no sync).
- [ ] Sharing leaves no `.lock` files behind.

## 9. CSV import

- [ ] Import a chart of accounts CSV (columns `code,name,type,parent,group,active`) on a book with no vouchers; accounts appear in Chart of Accounts with parents linked.
- [ ] Import a file with an unknown parent or duplicate code: the import is refused entirely and nothing was inserted.
- [ ] Import an opening balances CSV (columns `code,debit,credit`) that balances; one Opening voucher is posted with debit lines negative and credit lines positive.
- [ ] Import an unbalanced opening CSV: refused, no voucher posted.

## 10. JSON export

- [ ] Export the book as JSON; the file contains book settings, accounts, vouchers (with signed minor-unit lines), flow templates/runs, and number sequences.
- [ ] Export twice; the two files are byte-identical.
- [ ] No JSON import exists in this version (export only).

## 11. Installer and uninstall

- [ ] `dotnet publish src/TheBook.App/TheBook.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false` succeeds; the publish folder contains `TheBook.App.exe` and the Windows App SDK runtime files.
- [ ] Compile `installer/TheBook.iss` with Inno Setup 6 (`ISCC.exe installer/TheBook.iss`) into `dist/TheBook-1.0.0-setup.exe`.
- [ ] Installing requires no administrator rights and installs to `%LOCALAPPDATA%\Programs\TheBook`.
- [ ] Launch the installed app, create a book, post a voucher.
- [ ] Uninstall: the app files are removed; the book in Documents\The Book and `%LOCALAPPDATA%\TheBook` remain.

## 12. Data safety spot checks

- [ ] Kill the app process while a book is open; reopening works (the `.lock` is released by the OS).
- [ ] Opening the same book twice in parallel is refused with the "already open in another session" message.
