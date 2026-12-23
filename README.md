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
- PDF and Excel (.xlsx) export for Trial Balance, Profit & Loss, and Balance Sheet
- Go to command palette (`Alt+G` / `Ctrl+K`); typed-entry keys `F4`–`F7`; Esc back / Home exit prompt, Enter selection, Ctrl+F Ledger search
- Backup, share-a-copy, per-book report preferences
- Light / dark / system themes, persisted in local app settings
- Per-user installer script (Inno Setup)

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

Current status: 307 tests passing (188 Core, 67 Data, 52 Reports).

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
