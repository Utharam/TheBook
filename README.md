# The Book

A personal, offline, native double-entry accounting application for Windows.

The Book is built for one person to run their own books — and for the pleasure of building it. It is a WinUI 3 desktop app, not a web app in a shell. Each company is one portable SQLite `.ledger` file that you own.

## Stack

- .NET 10 / C#
- WinUI 3 / Windows App SDK 2.7.0
- SQLite (`Microsoft.Data.Sqlite`, Dapper)
- CommunityToolkit.Mvvm
- xUnit
- PDF/Excel report export (PDFsharp-MigraDoc 6.2.4 MIT, ClosedXML 0.105.1)

## What v1 does

- Multi-company library; one `.ledger` SQLite file per company
- Chart of accounts tree with groups, posting accounts, rollups, and deactivation-with-history
- Signed single-column ledger: debit negative, credit positive, zero-sum enforced
- Manual journal, opening balances, immutable posted vouchers, mirror reversals
- Flow designer + launcher: typed variables, multi-step/multi-leg flows, fixed/variable accounts and amounts, narration tokens, atomic posting, repeat-last snapshots
- Daybook with date window, type filter, search, expandable lines
- Ledger statement with opening/running/closing balances
- Trial balance with Opening / Debit / Credit / Closing, group rollups, contra and inactive balances
- CSV/JSON export and CSV import for chart of accounts / opening balances
- PDF and Excel (.xlsx) export for Trial Balance, Profit & Loss, and Balance Sheet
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

Current status: 263 tests passing (146 Core, 67 Data, 50 Reports).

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

The publish output is verified; the install/launch/uninstall walkthrough is pending Inno Setup on the build machine.

## Data

- Company books: the `.ledger` file you choose (default `Documents\The Book`)
- App state: `%LOCALAPPDATA%\TheBook\settings.json`
- Report preferences: `%LOCALAPPDATA%\TheBook\report-preferences.json`
- Crash log: `%LOCALAPPDATA%\TheBook\crash.log`
- Backups and shared copies are ordinary file copies; there is no cloud or sync

## v1.1 and later

Profit & Loss and Balance Sheet reports, full command palette and status bar, tax/invoicing modules, multi-currency, and sync are intentionally deferred.

The design and implementation plan live under `docs/superpowers/`.
