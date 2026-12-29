# The Book

**A personal, offline, native double-entry accounting application for Windows.**  
**A [Utharam](https://utharam.in) product — built in house.**

The Book is a keyboard-friendly, file-based accounting workspace for one person
running their own books: one portable SQLite `.ledger` file per company, full
double-entry integrity, audit notes, reports, flows, imports/exports, optional
encryption, a read-only AI assistant and a read-only MCP server.

> Utharam does not have any relation with Tally or any other accounting software.
> The Book is fully developed in-house. We take inspiration from keyboard
> shortcuts only, to respect accountants and their muscle memory.

---

## Why The Book

- **Your books are yours** — no cloud, no subscription account, no telemetry.
  Every company is a single `.ledger` file you choose where to keep.
- **Accounting integrity first** — posted vouchers are immutable; corrections
  are reversals or new adjustments; every report reads from the same journal.
- **Keyboard-first, calm visuals** — Utharam's emerald/paper design with a
  Familiar layout that keeps Tally-style keyboard rhythm without copying Tally
  chrome or density.
- **Built for repeatable work** — the Flow engine turns recurring entries into
  reusable templates with variables, fixed/variable legs and atomic posting.
- **Private by design** — optional whole-book encryption with no backdoor,
  local-only settings, and read-only AI/MCP access that can never post entries.

## Current scope

The Book currently ships the core accounting workspace, reports, imports/exports,
security, Agent and MCP foundations. **Tags**, **banking + smart CSV import** and
the remaining **Reports** enhancements are the next phase; **Wealth Management**
is a planned later module with a "Coming Soon" provision on the Dashboard.

### What is included now

**Companies and files**

- Multi-company library; one `.ledger` SQLite file per company
- Company creation with base currency, decimal places, fiscal year start, books
  start date and default currency selection
- Company library recent list, open, create, import Tally XML, remove from recent
  (removing from the list never deletes the file)

**Double-entry core**

- Chart of accounts tree with groups, posting accounts, rollups and
  deactivation-with-history
- Signed single-column ledger: debit negative, credit positive, zero-sum enforced
- Typed entries: **Journal, Receipt, Payment, Contra, Sales and Purchase**
  (Sales/Purchase enabled via F11), plus opening balances
- Search-first account picker while writing an entry; ledger account search
- Opening balances post as a dedicated Opening voucher
- Posted vouchers are immutable; reversals are separate mirror vouchers
- **Flows** — reusable posting recipes with typed variables, multiple legs,
  fixed/variable accounts and amounts, narration tokens, repeat-last snapshots
  and atomic posting

**Reports and scrutiny**

- Home / Dashboard with live accounting equation, financial snapshot, six-month
  trend, largest ledgers, recent entries and workspace shortcuts
- Trial Balance with Opening / Debit / Credit / Closing, group rollups, contra
  and inactive balances
- Profit & Loss and Balance Sheet with drill-down to ledgers and synthetic
  earnings rows
- Ratio Analysis, Bill Outstanding, Cost Centre Summary
- Review scan for dormant accounts, stopped recurring items and sharp pattern
  changes; record an audit note or dismiss findings
- Report tools: F12 Configure, inline Find (`Ctrl+F`), sorting, period stepping
  (`[` / `]`), `Alt+F2` period focus, `Alt+F1` expand/collapse, saved views
  (`Ctrl+L`) and CSV/PDF/Excel exports
- Audit notes (`ATT-…`) and append-only audit event log; audit notes never affect
  balances

**Imports and exports**

- **CSV** import for chart of accounts and opening balances; CSV exports for
  reports
- **JSON** book export and Trial Balance JSON export
- **PDF and Excel (.xlsx)** exports for Trial Balance, Profit & Loss and Balance
  Sheet
- **TallyPrime XML import** — Masters + Transactions XML into a new `.ledger`
  book with review dialog and skipped-voucher report
- **TallyPrime XML export** — `Masters.xml` + `Transactions.xml` with mapping
  preview and existing-file protection

**Book features (F11)**

- Sales & Purchase, Forex, Cost Centres and Bill-wise flags are per-book and
  hide-only: turning a feature off never deletes masters or posted allocations
- Cost centre categories/centres and line allocations
- Bill-wise references, allocations and Bill Outstanding ageing
- Forex entry using inline currency prefixes (for example `USD 100`),
  auto-derived rates, bidirectional rate direction and currency filters on
  Ledger/Daybook
- Currencies page for enabling/disabling book currencies and adding custom codes

**Security and data safety**

- Optional **book encryption** after company creation or Tally import
- Provider: SQLCipher 4-compatible **AES-256** through SQLite3 Multiple Ciphers;
  the `.ledger` file, schema and indices are encrypted
- Per-book random 256-bit key wrapped in a `.ledger.auth` sidecar with
  PBKDF2-HMAC-SHA512 + AES-256-GCM
- Default `admin` profile; login prompt on opening protected books
- Enable protection later from **Book Settings → Security**
- No password is stored; **there is no backdoor or recovery key** — losing all
  profile passwords makes the book unrecoverable
- Backups and share copies remain encrypted and carry the sidecar
- CSV, JSON and Tally XML exports are plaintext by design

**AI assistant and MCP**

- **The Book Agent** — visible **Agent** header button or `Ctrl+K`; strictly
  read-only (never posts, edits or deletes)
- Works offline for local slash commands (`/help`, `/settings`, `/clear`,
  `/summary`, `/accounts`, `/tb`, `/pl`, `/bs`, `/daybook`, `/recent`)
- Free-text chat supports **OpenAI**, **Claude (Anthropic)**, **Google Gemini**
  and **OpenCode** presets with editable endpoints/models and API keys
- **MCP server** (`src/TheBook.Mcp`) — stdio JSON-RPC 2.0 MCP server exposing the
  same read-only tools to external MCP clients; see
  [docs/agent-mcp.md](docs/agent-mcp.md)
- Protected books work with the in-app Agent automatically; external MCP clients
  can pass `THEBOOK_BOOK_USER` / `THEBOOK_BOOK_PASSWORD` via environment

**Experience**

- Utharam (default) and Familiar (Tally-style keyboard rhythm, Gateway,
  Dashboard) layouts; per-user, never changes book data
- Light / dark / system themes
- **About The Book** full page with **Guide** (including the Flow engine, entries,
  reports, keyboard navigation, security and backups) and **Terms & conditions**
- About branding by Utharam (`utharam.in`)

---

## Download and install

### Option 1 — Download a release (recommended)

Once a release is published, download the latest Windows setup ZIP from the
repository's **Releases** page:

- `TheBook-1.1.0-setup.zip` — ZIP containing `TheBook-1.1.0-setup.exe`, this
  README and `LICENSE.md`
- `TheBook-1.1.0-setup.exe` — the standalone installer (also provided)

Requirements: **Windows 10/11 x64**. No .NET installation is needed — the
installer is a self-contained per-user install and requires no administrator
rights.

The installer places the app under `%LOCALAPPDATA%\Programs\Utharam\TheBook`,
creates Start-menu shortcut (optional desktop shortcut) and leaves books and app
state untouched on uninstall.

> The installer is currently unsigned. Windows SmartScreen may show an
> "Unrecognised app" warning for a new publisher; verify the SHA-256 checksum
> published with the release. Code signing is recommended before wide public
> distribution.

### Option 2 — Build and run from source

Prerequisites: **.NET 10 SDK**, Windows 10/11 x64, and optionally Inno Setup 6
for building the installer.

```powershell
dotnet build TheBook.sln
dotnet run --project src/TheBook.App/TheBook.App.csproj
```

### First run

1. Start on **Company Library**.
2. Click **Create book** (or **Import Tally XML…** to bring in an existing
   TallyPrime company).
3. After creation/import, The Book offers **Protect this book?** — add an
   `admin` password to encrypt, or choose **Not now** to keep it unencrypted.
4. Open the book; use the Starter Chart of Accounts, set opening balances and
   start writing entries.

---

## Using The Book

### Accounting model

- Every company is one balanced journal. A **voucher** has debit and credit lines
  on ledgers; the ledger sum is always zero.
- **Chart of accounts** holds groups and posting ledgers in a tree.
- **Opening balances** are posted through a dedicated Opening voucher.
- **Posted vouchers are immutable.** To fix a posted entry, reverse it or post a
  new adjustment; audit notes and the event log preserve the explanation.

### Flow engine

A **Flow** is a reusable posting recipe for a transaction you repeat:

- Designer defines legs, fixed or variable accounts/amounts and narration tokens
- Launching asks only for the variable answers, previews the balanced entry and
  posts all legs as one atomic voucher
- Repeat-last snapshots prefill previous answers
- Editing a Flow template affects future launches, never already-posted vouchers

### Tally XML import and export

**Import (Company Library → Import Tally XML…)**: create a new book from
TallyPrime **Masters** (`Ledgers` XML) and **Transactions** (all vouchers XML).
Review the suggested settings and any skipped-voucher report. Import is
accounting-only: inventory items, quantities, cost-centre allocations, bill-wise
references, bank instructions and foreign-currency detail are collapsed to ledger
amounts and noted in the review dialog. Existing books are never modified or
overwritten. See [docs/testing/tally-xml-import-checklist.md](docs/testing/tally-xml-import-checklist.md).

**Export (Book Settings → Export to Tally (XML)…)**: choose a folder and write
`Masters.xml` + `Transactions.xml`. The preview shows mappings, counts, warnings,
notes and errors; existing files are never overwritten. In TallyPrime, create a
fresh company with matching currency/decimal places/books start date, then import
Masters and Transactions in that order. This export is accounting-only (no
inventory, GST/e-way-bill, payroll, bill-wise, cost-centre, bank-reconciliation
or multi-currency detail). See [docs/testing/tally-xml-export-checklist.md](docs/testing/tally-xml-export-checklist.md).

### Keyboard shortcuts (highlights)

| Key | Action |
| --- | --- |
| `Esc` | Back / close; on Home or Gateway root prompts exit |
| `F1` | Shortcut sheet |
| `Alt+G` | Go To command palette (screens, ledgers, actions) |
| `Ctrl+K` | Open The Book Agent (read-only) |
| `F3` | Company library |
| `Alt+1`, `Alt+3` … `Alt+8` | Jump to Home, Daybook, Ledger, Reports, Opening Balances, Accounts, Settings |
| `Alt+2` | Copy the current transaction as a new Journal draft |
| `F4` / `F5` / `F6` / `F7` | New Contra / Payment / Receipt / Journal |
| `F8` / `F9` | New Sales / Purchase (when enabled; Familiar layout) |
| `F11` | Book features (Sales & Purchase, Forex, Cost Centres, Bill-wise) |
| `F12` | Configure report options |
| `Alt+F1` | Expand / collapse all report rows |
| `Alt+F2` | Focus period / as-of date |
| `Alt+C` / `Alt+B` | Cost centre / bill allocation on a journal line |
| `Alt+N` | Add audit note (Ledger, Voucher Detail, Daybook) |
| `Ctrl+F` | Find on reports / ledger / daybook / accounts / flows |
| `Ctrl+L` | Save report view (`Ctrl+L` on reports) |
| `Ctrl+E` | Report export |
| `Enter` | Open selected row / confirm picker |
| `Tab` / `Shift+Tab` | Move fields; in entry, `Enter`/`Tab` advance and `Shift+Enter`/`Shift+Tab` reverse |
| `[` / `]` | Step report period backward / forward |

The full shortcut sheet is available with `F1`.

---

## Data, privacy and security

The Book is **offline and local-first**. It does not connect to a server for
bookkeeping, analytics or sync. Network access is used only when you explicitly
send a chat to a configured AI provider or run a chosen MCP client.

### Where data lives

| Item | Location |
| --- | --- |
| Company books | The folder/file you choose (default `Documents\The Book`) |
| Book security sidecar (protected books) | `<book>.ledger.auth` beside the book |
| App state (theme, layout, recent books) | `%LOCALAPPDATA%\TheBook\settings.json` |
| Report preferences and saved views | `%LOCALAPPDATA%\TheBook\report-preferences.json` |
| Review scan dismissals | `%LOCALAPPDATA%\TheBook\review-dismissals.json` |
| Agent settings (provider, endpoint, model, API key) | `%LOCALAPPDATA%\TheBook\agent-settings.json` |
| Crash log | `%LOCALAPPDATA%\TheBook\crash.log` |

Backups and shared copies are ordinary files you save; there is no cloud or
sync. Keep backups of both `<book>.ledger` and `<book>.ledger.auth` for protected
books.

### Encryption boundary

Encryption protects a copied or stolen `.ledger` file at rest. It does not
protect an unlocked session, a keylogger, screen capture or plaintext exports.
The app never stores your password or a recovery key; losing every profile
password means the book cannot be recovered. Plaintext CSV/JSON/Tally exports
and unencrypted books are not protected by encryption.

### Privacy of AI and MCP features

- Agent settings and API keys live only on your PC in
  `%LOCALAPPDATA%\TheBook\agent-settings.json` (plain JSON, per-user).
- The Agent is read-only and never posts, edits or deletes.
- The MCP server opens books read-only, exposes no mutation tools and can be
  used while the desktop app has the same book open.
- For protected books, the in-app Agent uses the active session; external MCP
  clients need `THEBOOK_BOOK_USER` / `THEBOOK_BOOK_PASSWORD` environment values.

---

## The Book Agent (AI assistance)

Open the Agent with the **Agent** button in the header or `Ctrl+K`. The console
shows the current book and a green "Read-only book access — posts nothing"
banner. Local slash commands work without any API key; free-text chat uses the
provider selected in **Agent settings** (gear icon or `/settings`).

Supported providers:

| Provider | Default endpoint | Default model | Key environment fallback |
| --- | --- | --- | --- |
| OpenAI | `https://api.openai.com/v1` | `gpt-4o-mini` | `OPENAI_API_KEY` |
| Claude (Anthropic) | `https://api.anthropic.com/v1` | `claude-sonnet-4-6` | `ANTHROPIC_API_KEY` |
| Google Gemini | `https://generativelanguage.googleapis.com/v1beta/openai` | `gemini-3.5-flash` | `GEMINI_API_KEY` |
| OpenCode | `https://opencode.ai/inference/openai/v1` | `deepseek-v4.1-flash` | `OPENCODE_API_KEY` |

Endpoints and model names are editable; switching provider fills its defaults
and clears the key field for a new key. Settings precedence: saved non-empty
value → `THEBOOK_AGENT_PROVIDER` / `THEBOOK_AGENT_ENDPOINT` /
`THEBOOK_AGENT_MODEL` / `THEBOOK_AGENT_API_KEY` → provider key variable → preset
default. Localhost endpoints (`localhost`, `127.0.0.1`, `::1`) can run without
a key; remote providers require one. Keys are never echoed into chat text, the
transcript or error messages.

### MCP server

External agents can access the same read-only tools through the stdio MCP server
in `src/TheBook.Mcp`. Build it and point any MCP client at it:

```powershell
dotnet build src/TheBook.Mcp/TheBook.Mcp.csproj
```

```json
{
  "mcpServers": {
    "the-book": {
      "command": "dotnet",
      "args": [
        "C:\\path\\to\\TheBook\\src\\TheBook.Mcp\\bin\\Release\\net10.0\\TheBook.Mcp.dll",
        "--book",
        "C:\\Users\\you\\Documents\\The Book\\My Books.ledger"
      ]
    }
  }
}
```

Set `THEBOOK_BOOK` instead of `--book` if preferred. For encrypted books add
`THEBOOK_BOOK_USER` and `THEBOOK_BOOK_PASSWORD` to the client's environment.
Tools: `list_recent_books`, `book_summary`, `list_accounts`, `search_vouchers`,
`daybook`, `trial_balance`, `profit_and_loss`, `balance_sheet`,
`ledger_statement`. There are no posting, editing, deleting or settings tools.

Full protocol, schemas, argument/response conventions and encrypted-book setup:
[docs/agent-mcp.md](docs/agent-mcp.md).

---

## Build, test and package

### Build and run

```powershell
dotnet build TheBook.sln
dotnet run --project src/TheBook.App/TheBook.App.csproj
```

### Tests

```powershell
dotnet test TheBook.sln
```

Current suite: **1,025 tests** across Core, Data, Reports and Agent
(including read-only session, MCP protocol and agent client/tool-loop tests).

### Publish a self-contained app

```powershell
dotnet publish src/TheBook.App/TheBook.App.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=false
```

Output: `src/TheBook.App/bin/Release/net10.0-windows10.0.19041.0/win-x64/publish`.
Trimming is disabled because Dapper is reflection-based.

### Build the Windows installer

Install [Inno Setup 6](https://jrsoftware.org/isinfo.php), build the publish output
above, then compile:

```powershell
ISCC.exe installer/TheBook.iss
```

Output: `dist/TheBook-1.1.0-setup.exe` (per-user, no admin, no Store, no network).
The installer location is ignored by git; release artifacts should be uploaded
to **GitHub Releases**, not committed to the repository.

### Create the GitHub release ZIP

```powershell
Compress-Archive -Path `
  dist\TheBook-1.1.0-setup.exe, `
  README.md, `
  LICENSE.md `
  -DestinationPath dist\TheBook-1.1.0-setup.zip
Get-FileHash dist\TheBook-1.1.0-setup.zip -Algorithm SHA256
```

Create a GitHub Release (tag `v1.1.0`), attach `TheBook-1.1.0-setup.zip` (and
optionally the standalone `.exe` and a `SHA256SUMS.txt`), publish release notes,
then push the repository. GitHub Releases assets can be downloaded without a
GitHub account and can be up to 2 GB per file; the ~84 MB installer fits
comfortably.

**Before public release:** rebuild the installer from the final commit,
run the full test suite and a clean install/launch/uninstall smoke test, and
consider code-signing the installer so SmartScreen trusts the publisher.

---

## Project structure

```text
src/
  TheBook.Core/        Shared domain models, money, vouchers, commands, audit scan
  TheBook.Contracts/   Shared report/export contracts
  TheBook.Data/        SQLite sessions, migrations, repositories, security, import/export
  TheBook.Reports/     Trial Balance, P&L, Balance Sheet, ratios, dashboard reports
  TheBook.Agent/       Read-only tool catalog/host and OpenAI-compatible chat client
  TheBook.Mcp/         Stdio MCP JSON-RPC server (read-only)
  TheBook.App/         WinUI 3 desktop application
tests/
  TheBook.Core.Tests/   TheBook.Data.Tests/
  TheBook.Reports.Tests/ TheBook.Agent.Tests/
docs/
  agent-mcp.md, ROADMAP.md, design/, research/, testing/, superpowers/
installer/TheBook.iss  Inno Setup per-user installer script
```

---

## Known limitations and next phase

**Current boundaries**

- Windows x64 only; no cloud sync, mobile app or web version
- Accounting-only: no inventory/stock module
- Wealth Management is a Dashboard "Coming Soon" provision, not a working module
- No live market/broker data or trading execution
- Encryption has no password recovery; exports are plaintext
- Installer is not yet code-signed
- Live WinUI keyboard/regression smoke remains pending for some report changes

**Next phase queue**

1. **Reports** — comparatives, Auto-Column monthly/quarterly for P&L, scale
   factor, horizontal T-format, JSON exports for P&L/Balance Sheet
2. **Tags** — `#Tag` dimensions, exact tag filtering and tag mini-financials
3. **Banking + smart CSV import** — reconciliation, cleared flags and validated
   import
4. **Audit** — detailed UI/UX and codebase audit
5. Full multi-profile management, full Wealth Management module, Personalized
   Reports builder and remaining roadmap backlog

See [docs/ROADMAP.md](docs/ROADMAP.md) for the detailed roadmap.

---

## For reviewers and testers

You are welcome to review, test and report issues:

- **Security review:** encryption envelope (`BookSecurityStore`, `BookSession`),
  password handling, backup/share sidecar behavior and plaintext export boundary
- **Accounting review:** voucher balance invariants, opening balances, reversals,
  Flow posting, Tally XML round-trip and report tie-outs
- **UI/UX review:** keyboard-only paths, Utharam/Familiar layouts, focus
  restoration, About Guide and Terms, Agent console settings
- **AI/MCP review:** read-only guarantees, tool schemas, error handling and
  protected-book credential handling

Use a **new test book**, never a real confidential `.ledger` file, when sharing
screenshots or logs. API keys should be entered only in your local Agent
settings or environment; do not include them in issue reports.

---

## Licence and terms

The Book is **source-available** under the
[PolyForm Noncommercial License 1.0.0](LICENSE.md) — free for personal and
non-commercial use. Commercial use is not permitted without a separate licence.
This is not an OSI-approved open-source licence.

The full in-app **Terms & conditions** are available in **About The Book →
Terms & conditions**. In short: the software is provided "as is" without
warranties; you are responsible for your entries, backups and compliance;
encrypted books have no recovery key; plaintext exports are not encrypted; and
Utharam's liability is limited to the extent permitted by law.

For commercial licensing or other questions: [utharam.in](https://utharam.in).
