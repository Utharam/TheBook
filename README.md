# The Book

A personal, offline, native double-entry accounting application for Windows. **A [Utharam](https://utharam.in) product.**

The Book is built for one person to run their own books — and for the pleasure of building it. It is a WinUI 3 desktop app, not a web app in a shell. Each company is one portable SQLite `.ledger` file that you own.

## Stack

- .NET 10 / C#
- WinUI 3 / Windows App SDK 2.7.0
- SQLite (`Microsoft.Data.Sqlite`, Dapper)
- CommunityToolkit.Mvvm
- xUnit
- PDF/Excel report export (PDFsharp-MigraDoc 6.2.4 MIT, ClosedXML 0.105.1)
- Utharam brand system: emerald `#059669`, Plus Jakarta Sans, JetBrains Mono

## What v1.1 does

- Multi-company library; one `.ledger` SQLite file per company
- Book home: live accounting equation, report contents, recent entries, and one-click entry
- Chart of accounts tree with groups, posting accounts, rollups, and deactivation-with-history
- Signed single-column ledger: debit negative, credit positive, zero-sum enforced
- Typed entries for Journal, Receipt, Payment, and Contra, opening balances, immutable posted vouchers, mirror reversals
- Search-first account picker while writing an entry; Ledger account search
- Flow designer + launcher: typed variables, multi-step/multi-leg flows, fixed/variable accounts and amounts, narration tokens, atomic posting, repeat-last snapshots
- Daybook with date window, type filter, search, expandable lines
- Ledger statement with opening/running/closing balances
- Trial balance with Opening / Debit / Credit / Closing, group rollups, contra and inactive balances
- Profit & Loss and Balance Sheet reports, with a Reports hub
- CSV/JSON export and CSV import for chart of accounts / opening balances
- TallyPrime XML import (Masters + Transactions exports) into a new book, with a review dialog and skipped-voucher report
- PDF and Excel (.xlsx) export for Trial Balance, Profit & Loss, and Balance Sheet
- Go to command palette (`Alt+G` / `Ctrl+K`); typed-entry keys `F4`–`F7`; Esc back / Home exit prompt, Enter selection, Ctrl+F Ledger search
- Backup, share-a-copy, per-book report preferences
- Light / dark / system themes, persisted in local app settings
- Per-user installer script (Inno Setup)

## Tally XML import

You can bring an existing TallyPrime company in as a new `.ledger` book by exporting two XML files from Tally:

1. **Masters XML** — Export > Masters > Ledgers, in XML Data Interchange format.
2. **Transactions XML** — Export > Transactions > All Vouchers, in XML Data Interchange format, for the period you need.

In **Company Library**, click **Import Tally XML…**, pick the masters file, then the transactions file, and check the review dialog. Book name, currency (a recognized Tally currency — INR, `₹`, `Rs`, `Re`, rupee names, or a three-letter code such as USD/GBP/EUR — otherwise INR), decimal places, fiscal year start month (April for INR, January otherwise), and books start date (earliest imported voucher, else the earliest valid voucher in the file, else the start of the current fiscal year) are prefilled from the export and stay editable. The dialog shows the target `.ledger` path (updated as the Book name changes) and notes when the two files name different companies, using the masters name. Clicking **Import** revalidates with those values and only proceeds when there are no errors. Both files are required. The masters export must contain at least one usable Tally ledger; a masters file with no Tally ledgers (for example, a transactions export picked as masters or swapped files) is rejected. A valid transactions export with no vouchers (or in which every voucher is skipped) is accepted as a chart-and-openings-only import and noted in the dialog; a zero-byte or non-XML file is rejected.

What the import does:

- Creates a **new** `.ledger` book only. Existing books are never modified, an existing file is never overwritten, and a failure leaves no new file behind or recent entry. The imported book opens on Home directly; the starter-chart opening-balances prompt is not shown.
- Keeps Tally's group tree and ledgers with generated `G###` / `L###` codes, and reads UTF-16LE/BE and UTF-8 Tally exports (including Tally's invalid character references and raw control characters).
- When Tally has opening balances, posts one Opening voucher dated one day before the books start date; with no opening balances no Opening voucher is created. If Tally's opening balances do not sum to zero, it adds a visible `Opening Difference` group and a `Difference in Opening Balance` ledger so the Opening voucher balances, and the review dialog calls it out.
- Imports posted accounting voucher types `Sales`, `Purchase`, `Receipt`, `Payment`, `Contra`, and `Journal`; `Credit Note` is imported as Sales and `Debit Note` as Purchase. The Book assigns its own voucher numbers, copies narration, and keeps Tally's voucher number and reference as the voucher Reference.
- Skips and reports vouchers that are optional, void, deleted, cancelled, or opening-balance transactions, the non-accounting types (`Sales Order`, `Purchase Order`, `Delivery Note`, `Receipt Note`, `Rejections In`, `Rejections Out`, `Physical Stock`, `Stock Journal`, `Memorandum`, `Reversing Journal`), and unknown types. The review dialog lists the counts and reasons.
- Collapses non-ledger detail to ledger amounts: inventory items and quantities, bill allocations, bank instructions, cost centres, GST/e-way-bill metadata, and foreign-currency detail are not stored; the ledger amounts and tax ledger lines they produce are posted. The review dialog notes this.

Importing into or merging with an existing book, and Tally export, are not supported in this version. The manual checklist is `docs/testing/tally-xml-import-checklist.md`.

## Build

```powershell
dotnet build TheBook.sln
```

## Run

```powershell
dotnet run --project src/TheBook.App/TheBook.App.csproj
```

## Test

```powershell
dotnet test TheBook.sln
```

Current status: 352 tests passing (188 Core, 112 Data, 52 Reports).

## Keyboard

- `Alt+G` / `Ctrl+K` — open the Go to command palette.
- `F7` Journal, `F6` Receipt, `F5` Payment, `F4` Contra — open a new entry with that type selected.
- `Esc` — go back one screen. On the book home, it opens the Exit / Stay prompt.
- `Enter` — activate the focused or selected row. In account search, it picks the first match.
- `Ctrl+F` — focus the Ledger account search. `Esc` clears the search first.

On the New entry page, choose the entry type in the entry type selector, then use the account button: it opens the searchable account picker; type a code or name and press Enter.

## Publish

```powershell
dotnet publish src/TheBook.App/TheBook.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false
```

This produces a self-contained folder under `src/TheBook.App/bin/Release/net10.0-windows10.0.19041.0/win-x64/publish`. Trimming is disabled because Dapper is reflection-based.

## Installer

`installer/TheBook.iss` is an Inno Setup 6 per-user installer script (no admin, no Store, no network). Compile it with:

```powershell
ISCC.exe installer/TheBook.iss
```

The per-user installer has been built and the install / launch / uninstall walkthrough verified on Windows. The setup is produced at `dist/TheBook-1.1.0-setup.exe`. It installs under `%LOCALAPPDATA%\Programs\Utharam\TheBook` and leaves books and app state untouched on uninstall.

## Data

- Company books: the `.ledger` file you choose (default `Documents\The Book`)
- App state: `%LOCALAPPDATA%\TheBook\settings.json`
- Report preferences: `%LOCALAPPDATA%\TheBook\report-preferences.json`
- Crash log: `%LOCALAPPDATA%\TheBook\crash.log`
- Backups and shared copies are ordinary file copies; there is no cloud or sync

## Later

A full status bar, full-book JSON import, document tabs, tax/invoicing modules, multi-currency, and sync are intentionally deferred. The Book remains offline and file-based.

The design and implementation plan live under `docs/superpowers/`.
