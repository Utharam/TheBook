# The Book

A personal, offline, native double-entry accounting application for Windows. **A [Utharam](https://utharam.in) product.**

The Book is built for one person to run their own books — and for the pleasure of building it. It is a WinUI 3 desktop app, not a web app in a shell. Each company is one portable SQLite `.ledger` file that you own.

## Stack

- .NET 10 / C#
- WinUI 3 / Windows App SDK 2.7.0
- SQLite (`Microsoft.Data.Sqlite.Core`, SQLite3 Multiple Ciphers, Dapper)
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
- TallyPrime XML export (`Masters.xml` + `Transactions.xml`) from Settings, with an automatic mapping preview and existing-file protection
- PDF and Excel (.xlsx) export for Trial Balance, Profit & Loss, and Balance Sheet
- Go to command palette (`Alt+G`); Agent console (`Ctrl+K`) with read-only book tools, offline slash commands, and optional OpenAI-compatible chat; typed-entry keys `F4`–`F7`; Esc back / Home exit prompt, Enter selection, Ctrl+F Ledger search
- Backup, share-a-copy, per-book report preferences
- Optional per-book encryption and login: after creating a book or importing Tally XML, add an admin profile; protected books prompt for the profile password when opened
- About The Book (Utharam attribution, independence statement and licence) from the Dashboard and Go To palette
- Light / dark / system themes, persisted in local app settings
- Per-user installer script (Inno Setup)

## Book security

Encryption is optional. After creating a company or importing Tally XML, The Book offers a **Protect this book?** prompt with a default `admin` profile; choosing **Not now** leaves the book unencrypted. An unencrypted open book can also be protected later from **Book Settings → Security**. Passwords are not stored and there is no backdoor or recovery key: losing all profile passwords makes the encrypted book unrecoverable.

Protected books are encrypted as a whole with SQLCipher-compatible AES-256 (`SQLite3 Multiple Ciphers`), using a random 256-bit book key. A small `<book>.ledger.auth` sidecar stores each profile's salt, KDF parameters and AES-256-GCM wrapped copy of that key; the same key design supports additional profiles later. Backups and share copies stay encrypted and include the sidecar. CSV, JSON and Tally XML exports remain plaintext by design, so handle them separately. The in-app Agent console uses the active session's profile credentials for its read-only checks.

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

Importing into or merging with an existing book is not supported in this version. The manual checklist is `docs/testing/tally-xml-import-checklist.md`.

## Tally XML export

You can send a The Book company to TallyPrime as two XML files from **Settings** > **Export**:

1. Click **Export to Tally (XML)…**. The preview shows the book name, books start date, currency, decimal places, counts (custom groups to create, standard groups referenced, ledgers, opening balance ledgers, opening debit/credit totals), vouchers by type, the automatic account mappings (`Code BookName -> TallyName (Kind)`), warnings, notes, and any errors.
2. **Choose folder…** opens the system folder picker. The dialog shows the two target files; **Export** stays disabled while errors exist, no folder is chosen, or either target already exists.
3. Click **Export**. The files are written as `Masters.xml` and `Transactions.xml` in the chosen folder (UTF-8 XML with an XML declaration), and Settings shows a success message with the folder and the Tally import steps. Existing files are never overwritten: if either target exists the dialog names it and disables Export, and the writer also refuses and writes neither.

Masters contains the custom groups (parent-first) and every ledger under its mapped Tally group with its opening balance (the signed sum of lines dated before the books start date; zero openings are omitted; Opening vouchers are not written to `Transactions.xml`). Transactions contains every non-opening voucher dated on or after the books start date, aggregated per account, with voucher types Journal, Receipt, Payment, Contra, Sales, and Purchase, narration, and reference copied from the book. A reversed Opening voucher (dated on or after the books start date) is written to `Transactions.xml` as a Journal with its negated lines, so Tally's Trial Balance matches The Book's Trial Balance after an opening correction; a non-reversed Opening voucher dated on or after the books start date is an export error. Built-in Tally groups are not emitted. The book's full history is exported in one file, including multiple fiscal years.

The mapping is automatic and read-only in this version: group names matching a Tally standard group are kept, the generic Assets/Liabilities/Equity/Revenue/Expenses roots are transparent, other groups become custom Tally groups under a mapped parent, and other ledgers map by their group/type and name hints (or the account-type default). Adjust the book's chart or names and reopen the preview to change a mapping. Warnings call out a non-INR currency or decimal places other than 2 (create the Tally company with the matching base currency and decimal places; Tally XML does not carry currency or scale), and a note calls out books spanning multiple fiscal years (use Tally's Change Period to view older years).

In TallyPrime, create a **fresh** company whose books start on the book's `BooksStartDate`, with matching base currency and decimal places, then import in order:

- `Alt+O` > **Masters**, File Format **XML (Data Interchange)**, `Masters.xml`.
- `Alt+O` > **Transactions**, File Format **XML (Data Interchange)**, `Transactions.xml`.

This export is accounting-only: ledger accounts, opening balances, and accounting voucher lines. Inventory items, quantities, GST/e-way-bill/e-invoice details, payroll, bill-wise references, cost centres, bank reconciliation metadata, and multi-currency detail are not exported; inactive accounts and reversals are included. Tally assigns voucher numbers according to each voucher type's numbering method (default Automatic), so imported vouchers may be renumbered even though the book's number is written to `VOUCHERNUMBER` and its reference to `REFERENCE`. TallyPrime Educational mode accepts vouchers only on the 1st, 2nd, or 31st of a month; licensed-mode date behavior was not tested here.

The manual checklist is `docs/testing/tally-xml-export-checklist.md`.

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

Current status: 1,018 tests passing (532 Core, 275 Data, 146 Reports, 65 Agent).

## Keyboard

- `Alt+G` — open the Go to command palette.
- `Ctrl+K` — open the Agent console (always read-only; posts nothing). `Esc` closes it, `Enter` sends.
- `F7` Journal, `F6` Receipt, `F5` Payment, `F4` Contra — open a new entry with that type selected.
- `Esc` — go back one screen. On the book home, it opens the Exit / Stay prompt.
- `Enter` — activate the focused or selected row. In account search, it picks the first match.
- `Ctrl+F` — focus the Ledger account search. `Esc` clears the search first.
- Settings → Appearance → Layout — switch between **Utharam** (default) and **Familiar** (Tally-style keyboard rhythm, including a Gateway-style home); per user, never changes book data.

On the New entry page, choose the entry type in the entry type selector, then use the account button: it opens the searchable account picker; type a code or name and press Enter.

### Agent console

`Ctrl+K` opens **The Book Agent**, a session-only transcript with a single-line input. It works with or without an open book and never posts, edits, or deletes anything.

Local slash commands run fully offline and need no API key: `/help`, `/settings`, `/clear`, `/summary`, `/accounts`, `/tb`, `/pl`, `/bs`, `/daybook`, and `/recent` (the same read-only tools as the MCP server). Tool output is pretty-printed JSON in a monospace block; tool errors are shown clearly.

Any other text is sent through the selected provider's OpenAI-compatible chat-completions endpoint with the read-only book tools bound as function calls. The **Agent** header button, `Ctrl+K`, or `/settings` opens the console and its settings panel. Providers are **OpenAI**, **Claude (Anthropic)**, **Google Gemini**, and **OpenCode**, each with editable endpoint/model defaults; switching provider fills that provider's defaults and clears the key box for a new key. Settings are saved per user in `%LOCALAPPDATA%\TheBook\agent-settings.json`; saved non-empty values win over `THEBOOK_AGENT_PROVIDER`, `THEBOOK_AGENT_ENDPOINT`, `THEBOOK_AGENT_MODEL`, and `THEBOOK_AGENT_API_KEY`, followed by provider variables `OPENAI_API_KEY`, `ANTHROPIC_API_KEY`, `GEMINI_API_KEY`, and `OPENCODE_API_KEY`, then the preset defaults. A key is optional for localhost / `127.0.0.1` / `::1` endpoints (Ollama, LM Studio) and required for remote endpoints. The key is never echoed into the transcript, status text, or error messages. See [docs/agent-mcp.md](docs/agent-mcp.md#in-app-agent-console-ctrlk) for details.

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
- Agent settings (endpoint, model, API key): `%LOCALAPPDATA%\TheBook\agent-settings.json`
- Crash log: `%LOCALAPPDATA%\TheBook\crash.log`
- Protected books also carry `<book>.ledger.auth` (profile salts and wrapped book key)
- Backups and shared copies are ordinary file copies; there is no cloud or sync

## Licence

The Book is source-available under the **PolyForm Noncommercial License 1.0.0** for personal and non-commercial use. Commercial use is not permitted without a separate licence. See [LICENSE.md](LICENSE.md).

## Later

A full status bar, full-book JSON import, document tabs, tax/invoicing modules, multi-currency, and sync are intentionally deferred. The Book remains offline and file-based.

The design and implementation plan live under `docs/superpowers/`.
