# The Book — v1 Design

**Status:** Approved for planning — v1 scope confirmed 2026-12-02  
**Date:** 2026-12-02  
**Working title:** The Book  
**Platform:** Native Windows desktop (WinUI 3 / Windows App SDK 2.7.0)  
**Audience:** The builder (human or AI) who will plan and implement v1  
**Reviews:** Grok 4.7 builder check — nothing important left; Gemini 4 Hydrogen design critique — incorporated.  
**Revision notes:** Corrected the trial-balance closing sign and opening-voucher boundary; switched numbering to per-prefix sequences; added `.lock` + `Pooling=False`; hard-locked book precision/currency/fiscal settings after the first voucher; tightened COA invariants; added flow-run snapshots and voucher detail; cut full-book JSON import, document tabs, and speculative interfaces; added the M0 tree-table spike. Windows App SDK 2.7.0 was verified against the stable channel; Hydrogen's claim that 2.7 does not exist was outdated.  
**Owner decision (2026-12-02):** Profit & Loss, Balance Sheet, and PDF/Excel report export are v1.1; v1 ships the trial balance with CSV/JSON export.  
**Owner addition (2026-12-02):** v1 includes explicit "Set opening balance" entry points — first-run prompt and COA account action — in addition to the batch Opening Balances screen. All use the same balanced opening-voucher editor.

---

## 1. Intent

The Book is a personal, offline, native Windows double-entry bookkeeping application. It is built for one person to run their own books, and it is also built for the pleasure of building it: a small, clean, understandable application rather than a feature-complete clone of an enterprise ERP.

The application should feel like a well-made desktop tool, not a web dashboard. It should open quickly, work without a network, keep data in a file the owner controls, and make repeated bookkeeping flows take seconds rather than minutes.

The central UX idea is the **flow designer**: a user-defined template for a repeatable bookkeeping event. A flow can contain multiple vouchers and multiple legs; some ledgers are fixed, some are variables; narrations are generated from placeholders. The user designs the flow once, then launches it with a few inputs.

## 2. Why this exists

- Commercial accounting software is expensive, cloud-bound, or unpleasant to use. This app is personal, free to run, and offline.
- The real operational bottleneck is not double-entry math. It is the repeated, semi-variable transaction: the same set of ledgers and narrations every month, with one or two values changing. Flow templates remove that repetition.
- The owner wants to own the data: a real SQLite file, not a subscription or a proprietary cloud.
- The project is intentionally a build-for-building project. Simplicity, craftsmanship, and a beautiful native interface matter as much as feature count.

## 3. Goals

1. A native, installable Windows application with no browser runtime, no Electron, no Tauri, and no local web server.
2. Strictly offline operation. No cloud, no telemetry, no account, no license server, no background network calls.
3. Single-user, multi-company books. One company is one portable book file.
4. A signed, single-column double-entry ledger with a zero-sum invariant.
5. A hierarchical chart of accounts with groups, posting accounts, and rollups.
6. A flow designer and launcher for arbitrary multi-step, multi-leg bookkeeping flows, with typed variables and narration tokens.
7. A daybook with a multi-date window, a ledger statement, and a trial balance with Opening / Debit / Credit / Closing columns.
8. CSV/JSON export, CSV import, plus book-file sharing by copying the file.
9. A distinctive, pleasant visual identity with first-class dark mode; light and system themes are also supported.
10. Documented architecture seams for future tax calculation, custom reports, invoice printing, and imports — without a plugin runtime in v1.
11. A free/open-source stack: no paid controls, no subscriptions, no Store dependency.

## 4. Non-goals for v1

- Cloud sync, LAN sync, concurrent multi-user editing, conflict resolution.
- Tax calculation, invoicing, inventory, payroll, bank feeds.
- Multi-currency conversion. Only the base currency is usable; the schema leaves a seam.
- Audit trails, user accounts, roles, permissions, approvals, e-signatures.
- A plugin marketplace, dynamic DLL loading, or a scripting engine.
- Mobile, web, macOS, or Linux.
- Telemetry, auto-update, onboarding funnels, mass-market polish.
- Editing or deleting posted vouchers. Corrections happen through reversals.
- Consolidated cross-company reports.
- Attachments, document scanning, OCR.

## 5. Anti-goals

- A dashboard of KPI cards, donut charts, and hero gradients.
- A web application wrapped in a desktop shell.
- A feature-complete Tally/FlowBook clone.
- A database that requires a server or a background service.
- Silent mutation of posted history.
- Proprietary file formats or cloud lock-in.
- Over-engineered sync/CRDT machinery for a single-user app.

## 6. Constraints

- **OS:** Windows 10 version 1809 (build 17763) or later; Windows 11 recommended. x64 and ARM64.
- **Runtime:** .NET 10 (LTS), C#, WinUI 3 via Windows App SDK 2.7.0 (stable 2026-11-17; pin and verify at implementation).
- **IDE:** Visual Studio 2026 with the WinUI application development workload; command-line builds must also work.
- **Storage:** SQLite, one file per company. `Microsoft.Data.Sqlite`; no server. The connection string uses `Pooling=False` so closing a book releases its file handle.
- **Money:** C# `decimal` at the edges, stored as 64-bit integer minor units at the book's precision (0–4 decimal places). No floating-point money anywhere.
- **Dates:** ISO `yyyy-MM-dd` for accounting dates, stored as text. Timestamps are ISO-8601 UTC.
- **IDs:** UUIDs (v7 where available), stored as text. Human-readable voucher numbers are separate.
- **Libraries:** free/open-source only. No Syncfusion, Telerik, DevExpress, or paid grid controls.
- **Packaging:** no Microsoft Store requirement. Recommendation: unpackaged, self-contained publish plus a per-user installer (Inno Setup or WiX). WinUI 3 does not support `PublishSingleFile`; ship a folder.
- **Offline:** the app must not require a network connection to start, open a book, post, or report.
- **Single writer:** one application instance per book file, enforced by an exclusive `.lock` sidecar held for the session. No concurrent edits.
- **Windows 10 UI:** do not depend on full custom title bar or title-bar color customization on Windows 10; the shell must degrade to a standard system title bar.

## 7. Product principles

1. **The book is the file.** A company's entire state lives in one `.ledger` SQLite file. Copy the file, and you have shared the company.
2. **The ledger is the source of truth.** Every report is a query over vouchers and lines. No separate balance tables that can drift.
3. **Posted history is immutable.** Corrections are reversals. This keeps the ledger trustworthy and makes future sync tractable.
4. **Templates over screens.** The primary way to post is a flow template. Manual journal entry exists for one-offs.
5. **Density with calm.** Tables can be dense, but the surrounding layout is quiet. No dashboard clutter.
6. **Keyboard first, mouse friendly.** A command palette, tab order, and shortcuts for posting and navigation.
7. **Own the data.** A real SQLite file, open formats, visible export paths.
8. **No surprises.** Destructive actions confirm; money is exact; failures roll back whole flows.

## 8. v1 scope

### Included

- Company library: create, open, switch, close, recent books.
- One SQLite book file per company; multi-company in one installation.
- Chart of accounts tree: groups and posting accounts, add/edit/deactivate, starter COA.
- Opening balances: a first-run prompt, a COA "Set opening balance…" action, and a batch Opening Balances screen; all post one balanced opening voucher.
- Manual journal entry with N legs, validation, preview, post.
- Flow designer: variables, steps, legs, fixed/variable accounts, fixed/variable amounts, date bindings, narration tokens, preview, validation.
- Flow launcher: fill variables, preview all vouchers, post atomically, repeat last.
- Seeded sample flows: Cash Sale, Credit Sale, Receipt, Payment, Contra, Expense, General Journal.
- Voucher types: Opening, Journal, Receipt, Payment, Contra, Sales, Purchase (as labels for numbering and filtering; no inventory/tax logic).
- Daybook with date window, type filter, search, expandable lines.
- Ledger statement with opening, running balance, closing, date window.
- Trial balance with Opening / Debit / Credit / Closing, group rollups, balance indicator.
- Reversals: mirror-reverse a posted voucher; original remains.
- Voucher detail view: full metadata, lines, flow-run siblings, reversal link; reverse and duplicate-as-manual-journal actions.
- CSV/JSON export; CSV import for chart of accounts and opening balances; full-book JSON export (import is v1.1).
- Book sharing by copying the `.ledger` file; no merge, no sync.
- Light / dark / system theme, persisted; dark mode is first-class.
- Extension seams only for interfaces v1 actually implements; no plugin loader, no speculative empty interfaces.
- Virtualized tree-table control for daybook, ledger, and trial balance; spiked in M0.
- Automated tests for the core, flow engine, and reports.

### Explicitly later

- Profit & Loss and Balance Sheet reports (owner-confirmed v1.1; the trial balance is the v1 reporting priority).
- PDF and Excel export (owner-confirmed v1.1; CSV/JSON in v1).
- Full-book JSON import (v1.1; the `.ledger` file and CSV import cover v1 portability).
- Document tabs (v1.1; v1 uses one active view per navigation destination).
- Full command palette and status bar (v1.1; v1 ships the Ctrl+K placeholder and no status bar).
- Tax, invoicing, invoice printing.
- Multi-currency conversion.
- Sync, cloud, LAN.
- Plugin loading, custom report designer, report packs.
- Bank CSV import, reconciliation.
- Attachments, tags/cost centers, budgets, period locks.
- Consolidated multi-company reporting.

## 9. Domain model

### 9.1 Book (company)

A book represents one company and one set of books. It stores:

- identity: `id`, `name`, `legal_name` (optional);
- `base_currency` (ISO code);
- `decimal_places` (0–4);
- `fiscal_year_start_month` (1–12);
- `books_start_date` (the date the books begin);
- `created_at`.

All financial years live in the same book file. Reports use date ranges; there is no separate file per year.

`base_currency`, `decimal_places`, `fiscal_year_start_month`, and `books_start_date` are editable only before the first posted voucher. After that they are read-only: changing precision would silently rescale every stored amount, changing the fiscal-year start would invalidate existing voucher numbers, and changing the start date would move the opening boundary. `name` and `legal_name` remain editable.

### 9.2 Money

- Use a `Money` value object: `long MinorUnits`, `int Scale`, `string Currency`.
- The book's `decimal_places` determines the scale. Example: scale 2, `1234` = 12.34.
- Store `amount_minor` as SQLite `INTEGER`.
- Parse user input in major units, round only at the input boundary, and reject values that do not fit the scale.
- Never use `double` or `float` for money.
- The schema reserves `currency_code` and `fx_rate` (decimal text) on voucher lines for a future multi-currency migration; v1 writes the base currency and no rate.

### 9.3 Chart of accounts

- Account types: `Asset`, `Liability`, `Equity`, `Revenue`, `Expense`.
- `is_group = true` accounts are folders; they cannot receive postings.
- `is_group = false` accounts are posting accounts; they can receive postings.
- `parent_id` defines the tree. Codes are user-defined and unique within the book.
- Normal side is derived from type in exactly one place:
  - Asset, Expense → debit-normal.
  - Liability, Equity, Revenue → credit-normal.
- Natural display flips the signed balance for debit-normal accounts. A contra balance (e.g., accumulated depreciation) appears as a negative natural balance or on the opposite side in reports; it must not be silently made positive.
- A posting account cannot be a parent. Only group accounts may have children.
- A child account's type must match its parent group's type; root groups establish the type. Mixed-type subtrees are rejected.
- Moving an account must reject cycles (itself or any descendant).
- Deactivation (`is_active = 0`) is preferred over deletion. An account referenced by any voucher cannot be deleted.
- Rollups sum the signed balances of descendant posting accounts before determining the Dr/Cr side, so contra accounts net correctly. Group rows are for display; totals come from leaves only.

### 9.4 Vouchers and lines

- A voucher has: `id`, `type`, `number`, `date`, `narration`, `reference`, `flow_run_id` (nullable), `reversal_of_id` (nullable), `is_reversal`, `is_reversed`, `created_at`.
- A voucher line has: `id`, `voucher_id`, `account_id`, `amount_minor` (signed), `memo` (optional), `sort_order`, and the reserved currency/FX columns.
- **Sign convention:** debit = negative, credit = positive. The sum of `amount_minor` across a voucher's lines must be exactly zero.
- The UI never shows the sign as `+`/`-`; it shows debit/credit columns or a natural balance with a Dr/Cr marker.
- A voucher must have at least two lines and at least one debit and one credit.
- All amount inputs are positive. Debit/credit is expressed by the line side, never by a negative input. Zero-amount lines are rejected.
- Posted vouchers are immutable. No update or delete path exists in the application.
- Reversal creates a new voucher with inverted lines, `reversal_of_id` set, sets the original's `is_reversed` flag, and leaves the original's lines untouched. A reversal cannot itself be reversed, and a voucher can be reversed at most once.

### 9.5 Opening balances

- Opening balances are a special voucher of type `Opening`, dated one day before `books_start_date`.
- This places it strictly before the first day of the books, so a trial balance starting on `books_start_date` shows it in the Opening column rather than in period activity.
- The Opening voucher is the only voucher allowed before `books_start_date`. All other vouchers must be dated on or after `books_start_date`.
- It must balance like any other voucher.
- The Opening Balances screen lists posting accounts with debit/credit inputs and a live difference; posting is blocked until the difference is zero.
- Only one non-reversed Opening voucher may exist. To change opening balances later, reverse the existing opening voucher and post a new one.
- Entry points: a first-run prompt after company creation, a "Set opening balance…" action on a posting account in the COA, and the Opening Balances screen. All open the same batch editor; the account shortcut filters/highlights that account. The batch must balance before posting.
- Trial balance Opening is simply the sum of all lines dated before the report start. No separate opening-balance table is needed.

### 9.6 Voucher types and numbering

- Types: `Opening`, `Journal`, `Receipt`, `Payment`, `Contra`, `Sales`, `Purchase`.
- In v1, type is metadata for numbering, daybook filtering, and report grouping. No type-specific inventory, tax, or party validation is implemented; templates encode the real rules.
- Numbers are per number prefix and fiscal year. Default prefixes:

  | Type | Prefix | Example |
  |---|---|---|
  | Opening | `OP` | `OP-2026-0001` |
  | Journal | `JV` | `JV-2026-0001` |
  | Receipt | `RV` | `RV-2026-0001` |
  | Payment | `PV` | `PV-2026-0001` |
  | Contra | `CV` | `CV-2026-0001` |
  | Sales | `SL` | `SL-2026-0001` |
  | Purchase | `PU` | `PU-2026-0001` |
  | Reversal | `REV` | `REV-2026-0001` |

- A reversal preserves the original voucher's type for filtering, but draws its number from the single `REV` sequence, so two different original types cannot both produce `REV-2026-0001`.
- Voucher numbers are globally unique within the book.
- Number allocation happens inside the posting transaction, backed by a `number_sequences(prefix, fiscal_year)` table.

### 9.7 Fiscal year and dates

- The fiscal year starts on the first day of `fiscal_year_start_month` and ends the day before that month in the next year.
- Voucher numbers use the fiscal-year label (e.g., an April year-end entity's March 2026 voucher is in FY 2025).
- Accounting dates are local calendar dates; no time zone conversion.
- Only the Opening voucher may be dated before `books_start_date`; every other voucher must be on or after it.
- Date ranges are inclusive at both ends for daybook, ledger, and trial balance period columns.

## 10. Flow designer and launcher

### 10.1 Concept

A **flow** is an ordered set of **steps**. A step becomes one voucher. A step has N **legs** (lines). Each leg binds an account, a side, and an amount. Accounts and amounts may be fixed at design time or supplied at run time through typed variables.

This is a generalization of FlowBook's flow templates: arbitrary steps and legs, typed variables, per-leg amounts, and narration tokens.

### 10.2 Variables

Variable types:

- `account` — resolves to a posting account. Constraints: optional account type, optional parent group, leaf-only, active-only.
- `text` — free text, single-line or multiline.
- `date` — calendar date.
- `money` — amount in major units, stored as minor units at the book's scale.

Each variable has a stable key, label, type, required flag, optional default, and optional help text. Keys are unique within the flow and use `[a-zA-Z][a-zA-Z0-9_-]*`.

Account, date, and money variables used by any leg are always required. The optional flag applies only to text variables used solely in narration. Money inputs must be strictly positive.

The same variable can be reused across steps. In the cash-sale example, `[party]` is the same debtor account in both vouchers.

### 10.3 Steps and legs

Each step has:

- a voucher type (for numbering and filtering);
- a date binding: a `date` variable (v1 does not support formulas or date offsets);
- an optional narration template;
- an optional reference template;
- two or more legs.

Each leg has:

- an account binding: a fixed account ID or an `account` variable;
- a side: debit or credit;
- an amount binding: a `money` variable or a fixed positive amount in integer minor units;
- an optional memo template.

At run time, every step must balance exactly. The whole flow posts in one SQLite transaction; if any step fails validation or persistence, nothing is posted. Negative or zero amounts are rejected; the side, not the sign, determines debit/credit.

### 10.4 Narration tokens

Narration and memo templates use `[key]` tokens. Tokens share the variable namespace.

- `[party]` renders the selected account's display name.
- `[inv-no]` renders text.
- `[inv-date]` renders the date in the book's display format.
- `[amount]` renders the formatted money amount.

The designer provides token autocomplete. Only defined variable keys are substituted. Unknown bracketed text is left literal and shown as a warning, so a narration containing `[NEFT]` is allowed; `[[` renders a literal `[`. Malformed template syntax blocks saving. There is no expression language in v1.

### 10.5 Example: Cash Sale

```text
Flow: Cash Sale
Variables:
  party      Account (Asset, leaf, active)
  inv-no     Text
  inv-date   Date
  amount     Money

Step 1 — Journal, date [inv-date]
  Dr [party]   [amount]
  Cr Sales     [amount]
  Narration: Being amount receivable towards cash sales vide invoice no [inv-no] dated [inv-date]

Step 2 — Receipt, date [inv-date]
  Dr Cash      [amount]
  Cr [party]   [amount]
  Narration: Being amount received towards cash sales vide invoice no [inv-no] dated [inv-date]
```

A credit sale is the same flow with step 2 removed. A split or a later receipt is a different flow with additional money or date variables. Cash sale and credit sale remain separate templates; conditions are out of v1.

### 10.6 Template definition sketch

```json
{
  "version": 1,
  "name": "Cash Sale",
  "category": "Sales",
  "description": "Receivable entry followed by cash receipt.",
  "variables": [
    { "key": "party", "label": "Party", "type": "account", "required": true,
      "accountType": "Asset", "leafOnly": true, "activeOnly": true },
    { "key": "inv-no", "label": "Invoice No", "type": "text", "required": true },
    { "key": "inv-date", "label": "Invoice Date", "type": "date", "required": true },
    { "key": "amount", "label": "Amount", "type": "money", "required": true }
  ],
  "steps": [
    {
      "type": "Journal",
      "date": { "kind": "variable", "key": "inv-date" },
      "narration": "Being amount receivable towards cash sales vide invoice no [inv-no] dated [inv-date]",
      "reference": "[inv-no]",
      "lines": [
        { "account": { "kind": "variable", "key": "party" }, "side": "debit",
          "amount": { "kind": "variable", "key": "amount" } },
        { "account": { "kind": "fixed", "accountId": "<sales-account-id>" }, "side": "credit",
          "amount": { "kind": "variable", "key": "amount" } }
      ]
    },
    {
      "type": "Receipt",
      "date": { "kind": "variable", "key": "inv-date" },
      "narration": "Being amount received towards cash sales vide invoice no [inv-no] dated [inv-date]",
      "reference": "[inv-no]",
      "lines": [
        { "account": { "kind": "fixed", "accountId": "<cash-account-id>" }, "side": "debit",
          "amount": { "kind": "variable", "key": "amount" } },
        { "account": { "kind": "variable", "key": "party" }, "side": "credit",
          "amount": { "kind": "variable", "key": "amount" } }
      ]
    }
  ]
}
```

Fixed accounts are stored by account ID within the book. Cross-book template packs that reference accounts by code are a later feature. Fixed amounts use `{ "kind": "fixed", "minorUnits": <integer> }`; JSON floating-point amounts are never used.

### 10.7 Designer behavior

- Create, edit, duplicate, and deactivate templates. Hard delete only when no flow run references the template.
- Add/remove steps and legs.
- Bind fixed accounts through an account picker; bind variable accounts by naming an account variable.
- Bind amounts to money variables or fixed amounts.
- Bind each step date to a date variable.
- Edit narration/reference/memo templates with token autocomplete.
- Preview every step with sample values; show debit/credit totals and balance status.
- Validation panel: duplicate keys, missing bindings, inactive fixed accounts, fewer than two legs, no debit or credit, malformed tokens, structurally impossible amounts.
- Unknown narration tokens are warnings, not save blockers.
- Saving is allowed with a warning if the sample values do not balance; posting is always blocked unless the real values balance.
- Editing a template never rewrites past vouchers. Each flow run stores a snapshot of the template definition and inputs.

### 10.8 Launcher behavior

- Template list with search, categories, recent templates, and recent runs.
- Variable form in definition order. Account pickers offer search, tree navigation, and create-on-the-fly. A newly created account must satisfy the variable's type/parent/leaf constraints and is selected immediately.
- Fixed accounts that were deactivated or deleted after template creation block posting with a clear message.
- Live preview of every voucher with lines, Dr/Cr, amounts, and narrations.
- Post button disabled until all required variables are valid and every step balances.
- Posting creates a `flow_runs` row (including `template_snapshot_json`), then all vouchers and lines atomically. A success state offers "View in daybook" and "Post again."
- "Repeat last" reuses the stored snapshot and inputs, validates that referenced accounts still exist and are active, and shows what needs fixing before posting.
- Keyboard: Tab through fields; Ctrl+Enter posts; Esc cancels.

### 10.9 Sample templates

Seed each new book with editable examples:

- Cash Sale (Journal + Receipt)
- Credit Sale (Journal)
- Receipt
- Payment
- Contra
- Expense
- General Journal

They demonstrate the model; they are not a fixed catalog.

## 11. Reports and views

### 11.1 Company library

- Recent `.ledger` files with display name, path, last opened.
- Create company: name, base currency, decimal places, fiscal-year start month, books start date, starter COA option.
- Open, switch, remove from recent (does not delete the file), reveal in Explorer.
- One book open at a time in v1. Multiple app windows are out of scope.

### 11.2 Daybook

- Date window with From/To and presets: Today, This Week, This Month, This FY, All Time, Custom.
- Filters: voucher type, text search.
- Rows grouped by date; columns: type, number, narration, debit total, credit total.
- Expand a voucher to see its lines; click through to the ledger.
- New Flow and Manual Journal actions.

### 11.3 Ledger

- Account tree on the left; statement on the right.
- Date window; opening balance; transaction rows; running balance; closing balance.
- Columns: date, type, number, narration/reference, debit, credit, balance with Dr/Cr.
- Click a row to open the voucher.
- Export CSV/JSON.

### 11.4 Trial balance

- Date window.
- Columns: Account (code + name), Opening, Debit, Credit, Closing.
- Opening and Closing carry a Dr/Cr marker. Group rows roll up descendants; leaf rows show their own values.
- Totals: opening debit = opening credit, period debit = period credit, closing debit = closing credit.
- A clear "balanced / out of balance" indicator.
- Expand/collapse groups; persist expansion in local app settings, not in the book file.
- Include inactive accounts whenever their opening, period, or closing balance is non-zero; filtering to active accounts would make the report fail to balance.
- Export CSV/JSON. Print/PDF later.

Trial balance math:

- Opening signed = sum of lines dated before the period start.
- Period debit = sum of absolute negative amounts in the period.
- Period credit = sum of positive amounts in the period.
- Period net = period credit − period debit (equivalently, the sum of signed amounts in the period).
- Closing signed = opening + period net (equivalently, opening − period debit + period credit).
- Group rows sum the signed opening, period, and closing balances of descendant leaves before determining the Dr/Cr side, so contra accounts net correctly and `opening − debit + credit = closing` holds on group rows.
- Natural display = signed for credit-normal accounts, negated for debit-normal accounts.
- If the natural balance is negative, show the opposite Dr/Cr side rather than a minus sign.

### 11.5 Chart of accounts

- Tree with groups and posting accounts; expand/collapse.
- Add group, add posting account, edit, deactivate.
- Context action "Set opening balance…" opens the batch editor focused on the account.
- Account code, name, type, parent, description.
- Code uniqueness and cycle prevention.
- Starter chart of accounts: a simple, editable set of common groups and ledgers (Assets, Liabilities, Equity, Revenue, Expenses). Exact contents are a builder call.

### 11.6 Settings

- Theme: Light / Dark / System.
- Book properties: name and legal name are editable. Currency, decimal places, fiscal-year start, and books start date are editable only before the first posted voucher; afterwards they are read-only and explain why.
- UI state (theme, recent books, expansion, window layout) is stored in local app settings, not in the book file.
- Backup and export actions.
- About/version.

## 12. Import, export, sharing

### 12.1 Book sharing

- One company = one `.ledger` file.
- Opening a book acquires an exclusive OS lock on a `<book>.lock` sidecar and holds it for the session. A second instance that tries to open the same book is refused with a clear message. The lock is released on normal close and cleaned up after a crash.
- The connection string uses `Pooling=False`. `Microsoft.Data.Sqlite` pools connections by default and keeps the database file handle open even after `Close()`; disabling pooling makes copy, switch, and backup deterministic. If pooling is ever enabled, call `SqliteConnection.ClearPool`/`ClearAllPools` before touching the file.
- "Share a copy" closes the write connection, releases the `.lock`, copies the file to a user-chosen location, and reopens the book afterwards.
- The recipient opens the file in their own copy of the app. If they edit it, it is their copy. There is no merge and no sync.
- The app uses SQLite `journal_mode = DELETE` (single writer, one file) to avoid `-wal`/`-shm` sidecar confusion when copying. If WAL is used, checkpoint and close before copying.
- The app refuses to open a book whose schema version is newer than the installed app, with an upgrade message.

### 12.2 Full-book JSON export

- Export all book data to a versioned JSON file: book metadata, accounts, vouchers, lines, templates, flow runs.
- V1 exports; it does not import full-book JSON. The `.ledger` file is the full-book import path, and CSV covers COA/opening import.
- JSON is for inspection and future interchange, not the primary working format. Account and voucher UUIDs are preserved in the export.

### 12.3 CSV

- Export: trial balance, daybook, ledger, chart of accounts.
- Import: chart of accounts and opening balances in v1.
- CSV is UTF-8, with a header row and stable column names.
- Voucher CSV import is later.

### 12.4 PDF and Excel

- Deferred to v1.1. The report layer exposes renderer seams so PDF/XLSX can be added without changing report logic.
- Use free libraries only (e.g., PDFsharp/MigraDoc for PDF; ClosedXML or the Open XML SDK for XLSX), or Windows print-to-PDF.
- No paid reporting controls.

## 13. Extension seams

V1 is a modular monolith. There is no plugin loader and no dynamic assembly loading. The `TheBook.Contracts` assembly contains only the interfaces v1 actually implements:

- `IReportRenderer` — renders report data to CSV or JSON. PDF/XLSX renderers are added later behind the same interface.
- `IImportProvider` — parses an external CSV file (chart of accounts, opening balances) into import rows.

Future seams are documented but not coded as empty interfaces:

- Tax calculation: a posting hook that receives a voucher draft and returns proposed tax lines or validation errors.
- Custom reports: a report provider that returns a report definition/data set.
- Invoice/document printing: a renderer that receives a document model and produces PDF/HTML.

Rules:

- Contracts live in `TheBook.Contracts` and must not reference UI or SQLite types.
- Implementations are registered through dependency injection at startup.
- No extension can mutate posted vouchers; extensions return proposals that the posting service validates and writes.
- A new interface is added only when a second implementation exists or the feature is about to be built. When that happens, a plugin host can be extracted; the contracts are the stable boundary.

## 14. UI and visual direction

### 14.1 Principles

- **A desktop workspace, not a dashboard.** No KPI cards, no hero section, no card grid on the home screen.
- **The flow launcher is home.** When a book is open, the default surface is the flow launcher with recent templates and runs.
- **Density with calm.** Dense tables, quiet chrome, clear hierarchy, generous margins around documents.
- **Book-like, not skeuomorphic.** Warm paper tones, ink-like text, a single accent, fine rules. No faux leather, textures, or page-turn animations.
- **Keyboard first.** Command palette, tab order, shortcuts, visible focus.
- **Dark mode is designed, not inverted.** Warm off-white text on deep charcoal, not pure black on pure white.

### 14.2 Shell

- Standard system title bar on Windows 10. On Windows 11, optionally extend into the title bar only when `AppWindowTitleBar.IsCustomizationSupported()` is true; fall back to the system title bar otherwise. Do not rely on title-bar color customization on Windows 10.
- In-app command header below the title bar: app/book name, company switcher, command palette hint, theme toggle.
- Left navigation rail: Flows, Daybook, Ledger, Reports, Chart of Accounts, Settings.
- Single content frame per navigation destination. No document `TabView` in v1; preserve filter and scroll state per destination.
- Status bar: book currency, fiscal year, balanced indicator, last backup time.
- Optional right inspector for context (account details, validation).
- Command palette (Ctrl+K) for navigation, creating flows, opening books, and running templates.

### 14.3 Key screens

- **Company library:** recent books, create/open; a calm list, not a dashboard.
- **Flow launcher:** template list on the left, run form and preview on the right; recent runs below or in a side panel.
- **Flow designer:** variables panel, step canvas, preview/validation panel. Each step is a card with a lines table. Add step/leg actions are explicit.
- **Daybook:** full-width table, date window, type filter, grouped by date, expandable rows.
- **Voucher detail:** full metadata, lines, related vouchers from the same flow run, reversal status/link; actions to reverse, duplicate as a manual journal, copy reference. Opens as a page or right-side drawer.
- **Ledger:** account tree + statement table; sticky header; running balance.
- **Trial balance:** full-width tree table with Opening / Debit / Credit / Closing; group rows; totals; balance badge.
- **Tree table:** one reusable virtualized control with shared column widths, sticky headers, group rows, and right-aligned tabular numbers. Spike it in M0 before building the reports.
- **COA:** tree editor with an inspector; inline add/edit.
- **Opening balances:** table of posting accounts with Dr/Cr inputs and a live difference.
- **Settings:** theme, book properties, backup/export.

### 14.4 Visual tokens (starting point; validate with mockups)

Light:

- Surface base: `#F6F1E7` (warm paper)
- Surface raised: `#FBF7EF`
- Surface sunken: `#EDE5D6`
- Text primary: `#211D17`
- Text secondary: `#6B6255`
- Border subtle: `#D8CDBA`
- Accent: `#1F6F5C` (deep jade)
- Danger: `#A63D2F` (vermilion)
- Warning: `#B7791F`
- Success: `#2F7D5A`

Dark:

- Surface base: `#141311`
- Surface raised: `#1C1A17`
- Surface sunken: `#0F0E0C`
- Text primary: `#EDE6D8`
- Text secondary: `#B8AD9B`
- Border subtle: `#3A352D`
- Accent: `#6FBFA5`
- Danger: `#E07A5F`
- Warning: `#D8A657`
- Success: `#7BC49B`

Typography:

- UI: Segoe UI Variable Text (system).
- Display/book titles: Georgia or Cambria (system serif), used sparingly.
- Amounts: Cascadia Mono or Consolas with tabular figures, right-aligned.
- Base size 14px; table text 13px; report titles 20–24px.

Spacing and shape:

- 4px base scale; 8/12/16/24/32.
- 4px radius for controls; 8px for overlays; avoid pill-shaped cards.
- 1px borders; shadows only for flyouts/dialogs.
- 150ms ease-out motion; respect reduced motion.

### 14.5 What to avoid

- KPI cards, donut charts, sparklines on the home screen.
- Gradients, glassmorphism, oversized hero typography.
- Emoji as icons.
- Pure black `#000` or pure white `#FFF` as large surfaces.
- Modal-first workflows for routine posting.
- Nesting cards inside cards.

### 14.6 Accessibility

- WCAG AA contrast for text and controls.
- Visible focus rings; full keyboard navigation.
- Screen-reader names for tables, rows, and form fields.
- Scalable text; no fixed-height text clipping.
- Reduced-motion support.

## 15. Architecture

### 15.1 Stack

- .NET 10, C#.
- WinUI 3 / Windows App SDK 2.7.0 (pin the verified NuGet version).
- CommunityToolkit.Mvvm for MVVM source generators.
- Microsoft.Extensions.DependencyInjection for composition.
- Microsoft.Data.Sqlite + Dapper for data access; explicit SQL, no EF Core.
- System.Text.Json for template definitions and import/export.
- xUnit for tests.
- Free libraries only.
- V1 ships with `PublishTrimmed=false` and `PublishAot=false`; reflection-based Dapper is not trimming-safe. Revisit Dapper.AOT or raw readers only if AOT becomes a goal.

### 15.2 Solution layout

```
TheBook.sln
src/
  TheBook.App/          WinUI 3 views, view models, navigation, theme, DI
  TheBook.Core/         Money, accounts, vouchers, validation, posting, flow engine
  TheBook.Data/         SQLite connection, repositories, migrations, unit of work
  TheBook.Reports/      Daybook, ledger, trial balance queries; CSV/JSON renderers
  TheBook.Contracts/    Extension interfaces, shared DTOs
tests/
  TheBook.Core.Tests/
  TheBook.Data.Tests/
  TheBook.Reports.Tests/
```

- `TheBook.Core` has no UI or SQLite references.
- The posting service owns the transaction boundary.
- Report queries live in `TheBook.Reports` and read through the data layer.

### 15.3 Data access

- One SQLite connection per open book; connection string `Pooling=False`; `PRAGMA foreign_keys = ON`, `journal_mode = DELETE`, `busy_timeout = 5000`.
- An exclusive `<book>.lock` sidecar is held for the session; it is the single-writer guard, because a SQLite `DELETE`-mode connection does not hold an OS lock until a statement runs.
- Migrations are embedded SQL scripts applied in a transaction; a backup is taken before migration.
- Repositories use parameterized SQL only. No string-concatenated SQL.
- Posting uses `BEGIN IMMEDIATE` and a single transaction for the entire flow.
- The schema version is stored in `schema_migrations` and/or `PRAGMA user_version`. If the file's version is newer than the app's, opening fails with an upgrade message.
- Before any file copy, backup, or book switch, release the lock and (if pooling is ever enabled) clear the pool.

### 15.4 MVVM and services

- Views are thin; view models hold state and commands.
- Services: `IBookSession`, `ICompanyLibrary`, `IAccountService`, `IPostingService`, `IFlowTemplateService`, `IFlowRunService`, `IReportService`, `IThemeService`, `IDialogService`, `INavigationService`, `IBackupService`.
- No service locator; constructor injection.
- `IThemeService` propagates theme changes to the root element, title bar, ContentDialogs, flyouts, and popups explicitly; changing `RequestedTheme` alone does not re-theme every host.
- Global exception handler logs and shows a friendly dialog.

### 15.5 Packaging

- Recommendation: unpackaged, self-contained publish (`dotnet publish -r win-x64 --self-contained`) with the Windows App SDK self-contained deployment; ship it with a per-user installer (Inno Setup or WiX). WinUI 3 does not support `PublishSingleFile`, so the output is a folder with many files.
- No Store, no admin, no license server.
- MSIX is a fallback if package identity becomes necessary; signing and sideloading friction are the reasons to avoid it for v1.
- Build x64 first; add ARM64 if feasible.
- V1 does not trim or AOT-compile; reflection-based Dapper requires it.

### 15.6 Testing

- Unit tests: Money parsing/formatting/arithmetic, signed ledger, normal-side display, voucher validation, reversal, trial balance math (including the sign of closing), fiscal-year labels, flow token interpolation, template validation, opening-date boundary.
- Integration tests: temp SQLite file, migrations, post a flow atomically, rollback on failure, numbering sequences, template snapshot/repeat, CSV/JSON export, book copy, second-instance lock refusal, newer-schema refusal.
- Golden tests: trial balance with opening, period debits/credits, closing; contra account; group rollups; inactive account with a non-zero balance.
- UI: manual checklist for theme, keyboard, empty states, high-DPI, and the tree-table control. Automated UI tests are optional.
- M0 includes a spike of the virtualized tree-table control (shared column widths, sticky headers, group rows, right-aligned numbers) before M1 depends on it.
- Every bug fix gets a regression test.

## 16. Data schema (high level)

- `book` — one row: id, name, legal_name, base_currency, decimal_places, fiscal_year_start_month, books_start_date, created_at.
- `accounts` — id, parent_id, code, name, type, is_group, is_active, description, sort_order, created_at, updated_at.
- `vouchers` — id, type, number, date, narration, reference, flow_run_id, reversal_of_id, is_reversal, is_reversed, created_at.
- `voucher_lines` — id, voucher_id, account_id, amount_minor, memo, sort_order, currency_code, fx_rate.
- `flow_templates` — id, name, category, description, definition_json, is_active, created_at, updated_at.
- `flow_runs` — id, template_id, template_snapshot_json, inputs_json, created_at.
- `number_sequences` — prefix, fiscal_year, next_value; primary key (prefix, fiscal_year).
- `schema_migrations` — version, applied_at.

Indexes: accounts(parent_id), accounts(code); vouchers(date), vouchers(number) unique, vouchers(flow_run_id); voucher_lines(voucher_id), voucher_lines(account_id); flow_runs(template_id).

Constraints:

- `accounts.code` unique.
- `vouchers.number` unique.
- `vouchers.reversal_of_id` unique where not null (a voucher can be reversed at most once).
- At most one non-reversed Opening voucher: unique partial index on `vouchers(type)` where `type = 'Opening' and is_reversed = 0`.
- `voucher_lines.amount_minor != 0`.
- Foreign keys on.
- Posted vouchers are immutable at the application layer; no update/delete APIs. The only permitted mutation is setting `is_reversed` on the original inside the reversal transaction.

## 17. Milestones

### M0 — Walking skeleton

- Solution, projects, DI, theme tokens, shell, company library.
- Create/open a `.ledger` file; migrations run; `.lock` sidecar and `Pooling=False` verified.
- M0 spike of the virtualized tree-table control (shared column widths, sticky headers, group rows, right-aligned numbers).
- Standard system title bar on Windows 10; optional Windows 11 title-bar extension gated on `IsCustomizationSupported()`.
- Empty states with a clear first action.

### M1 — Ledger core

- COA tree and starter COA.
- Opening balances.
- Manual journal entry and posting service.
- Daybook, ledger, trial balance with opening/debit/credit/closing.
- Reversals and voucher detail (reverse, duplicate as manual journal).
- Core and integration tests.

### M2 — Flow engine

- Template definition, validation, persistence.
- Flow designer and launcher.
- Atomic multi-voucher posting and flow runs, including template snapshots.
- Seeded sample flows.
- Flow engine tests, including rollback and repeat-last.

### M3 — Portability and multi-company

- Company library polish; create/switch/close.
- CSV/JSON export; COA/opening CSV import; full-book JSON export (no import).
- Share-a-copy, second-instance lock, backup.
- Round-trip and file-lock tests.

### M4 — Finish

- Visual polish, dark mode, keyboard, accessibility.
- Performance pass on large daybooks/ledgers (virtualized tables).
- Packaging, installer, first-run experience.
- Final test pass and documentation.

## 18. Acceptance criteria

1. Create two companies; each has its own `.ledger` file; data is isolated; switching works.
2. A second app instance cannot open a book that is already open; the first instance keeps working.
3. Build a COA tree with groups and posting accounts; group rollups are correct; group accounts cannot be posted to; a posting account cannot have children; a child type must match its parent group.
4. Open opening balances from the first-run prompt and from a COA account's "Set opening balance…" action; both use the same editor. Enter a balanced opening; on a trial balance starting at `books_start_date`, the Opening voucher appears in the Opening column, not in period activity.
5. Post a manual journal; it appears in daybook, ledger, and trial balance with correct Dr/Cr and natural balances.
6. Design the Cash Sale flow with one account variable and narration tokens; post it; exactly two vouchers are created atomically; daybook shows both; ledger and trial balance reflect both.
7. Make a flow fail validation on step 2; no voucher from that run is persisted.
8. Open voucher detail; reverse a voucher; the original remains with `is_reversed`, the reversal is linked, and net balances return to the pre-voucher state. A second reversal is refused.
9. Trial balance with a date range shows correct Opening, Debit, Credit, Closing; totals balance; a contra account and an inactive account with a non-zero balance are handled correctly.
10. Edit a flow template after a run; "Repeat last" uses the stored snapshot and inputs, and refuses to post if a referenced account is inactive.
11. Export CSV/JSON; open a copied `.ledger` file from another folder; all data is intact.
12. CSV COA/opening import into a new book matches the source.
13. Dark and light themes are complete and persisted; no dashboard-style home screen; the app opens to the flow launcher.
14. Core, data, and report tests pass, including the trial-balance sign regression and the file-lock test.

## 19. Risks and mitigations

| Risk | Mitigation |
|---|---|
| WinUI 3 tooling/packaging friction | M0 spike; pin Windows App SDK 2.7.0/.NET 10; unpackaged self-contained folder + per-user installer; test install early. |
| No built-in WinUI 3 tree table / DataGrid | M0 spike of a custom virtualized tree table; do not leave it to M4. |
| Windows 10 title-bar limitations | Use the standard system title bar on Windows 10; gate any Windows 11 customization on `IsCustomizationSupported()`. |
| Flow designer UI becomes too complex | Start with a form-based designer; validate the JSON model with tests; add visual polish after the engine works. |
| Aesthetic misses the mark | Produce mockups before XAML; use semantic tokens; iterate on the shell and trial balance early. |
| Scope creep into tax/invoices/sync | Keep non-goals visible; documented seams for later; no plugin loader in v1. |
| Money/rounding bugs | Integer minor units; a single Money type; property tests for parse/format/arithmetic; no floats. |
| Data loss/corruption | SQLite transactions; immutable posted vouchers; pre-migration backups; share-a-copy lock release. |
| Single-file SQLite copied while open | `.lock` sidecar; `Pooling=False`; DELETE journal mode; checkpoint/release before copy. |
| Report performance on large books | Indexed queries; virtualized tables; aggregate in SQL where possible; measure with a seeded large book. |
| Paid-library temptation | Free/open-source only; custom table control if needed. |
| Newer schema opened by older app | Version guard with a clear upgrade message; pre-migration backup. |

## 20. Open calls for the builder

These are intentionally left to the builder; none should change the product's shape without asking:

- Final app name and file extension (working title: The Book; working extension: `.ledger`).
- Exact starter chart of accounts.
- Whether account codes are required or auto-suggested.
- Packaging: unpackaged self-contained + Inno Setup vs. WiX vs. MSIX sideload (recommendation: unpackaged).
- P&L/Balance Sheet report design (v1.1; owner-confirmed later).
- PDF/XLSX library choice (v1.1; owner-confirmed later).
- Whether full-book JSON import joins v1.1.
- Whether manual journal entries can be saved as drafts.
- Whether tags/cost centers, attachments, or period locks enter v1 (currently no).
- Visual mockup direction and final palette/typography.
- Tree-table control: custom virtualized control vs. a free grid library, decided by the M0 spike.
- Voucher detail presentation: page vs. right-side drawer.

## 21. What the builder should not do

- Do not add cloud sync, LAN sync, or a server.
- Do not add user accounts, roles, or approvals.
- Do not allow editing or deleting posted vouchers; the only mutation is the reversal flag.
- Do not introduce floating-point money.
- Do not add a plugin loader, dynamic assembly loading, or speculative empty interfaces in v1.
- Do not add document tabs in v1.
- Do not turn the home screen into a dashboard.
- Do not add tax, invoicing, inventory, or multi-currency conversion.
- Do not rely on a custom title bar or title-bar colors on Windows 10.
- Do not make the app depend on network access at runtime.

---

*This document is the v1 contract. Implementation begins only after the owner approves it and the independent reviews are resolved.*
