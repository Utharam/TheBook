# TallyPrime UI deep-dive (observed 2026-12-23)

Target: running **TallyPrime EDU**, installed build shown as `1.1.7.2.1`,
company `Sample Company` (period `1-Apr-26` to `31-Mar-27`, no vouchers).

The app is driven with keyboard input and full-window screenshots. Only the
screens referenced below are included in `shots/`; failed/duplicate automation
attempts (help/configure/F-key tests) are omitted.

## 1. Shell and permanent chrome

* **Top bar (dark)**: TallyPrime EDU brand at left; centred search trigger
  `Find details entered in masters and transactions. (Alt+F)`; menu labels:
  `K: Company`, `Y: Data`, `Z: Exchange`, `G: Go To`, `O: Import`, `E: Export`,
  `M: Share`. Mnemonic letters are underlined.
* **Second bar (light blue)**: active screen title at left, company name
  centered. Examples: `Gateway of Tally`, `Day Book`, `Balance Sheet`,
  `Profit & Loss A/c`, `Trial Balance`, `Accounting Voucher Creation`,
  `Change Date`, `Change Period`, `Chart of Accounts`, `Group Creation`,
  `Company Features Alteration`, `Find - Results`.
* **Body**: large left workspace plus an optional right context rail. Right
  rail is a grouped command menu on the home screen, a filtered picker during
  voucher entry, a report menu for `Display More Reports`, or an action list
  inside overlays.
* **Overlays** dim the workspace and are mostly keyboard-driven. There are no
  conventional window buttons in most overlays.

Evidence: `shots/00-current.png`, `shots/69-gateway.png`.

## 2. Gateway of Tally (home)

* Left: `CURRENT PERIOD` (1-Apr-26 to 31-Mar-27), `CURRENT DATE`
  (Wednesday, 1-Apr-2026), and a company table (`NAME OF COMPANY`,
  `DATE OF LAST ENTRY`) with `Sample Company | (Schedule Backup) | No Vouchers Entered`.
* Right rail titled `Gateway of Tally` with sections:
  * `MASTERS`: Create, Alter, Chart of Accounts
  * `TRANSACTIONS`: Vouchers, Day Book
  * `UTILITIES`: Banking
  * `REPORTS`: Balance Sheet, Profit & Loss A/c, Ratio Analysis,
    Display More Reports, Dashboard
  * `Quit`
* Selected item is yellow/orange; arrow keys move the rail focus. `Ctrl+Up`
  jumps to the first item of the current section (e.g. Balance Sheet in
  REPORTS), not the whole rail.
* `Display More Reports` replaces the right rail with its own panel
  (`shots/50-more-reports.png`):
  * `ACCOUNTING`: Trial Balance, Day Book, Cash Flow, Funds Flow,
    Account Books, Statistics
  * `STATUTORY`: GST Reports
  * `EXCEPTION`: Exception Reports, Analysis & Verification
  * `Quit`

Evidence: `shots/00-current.png`, `shots/27-after-down.png`,
`shots/50-more-reports.png`, `shots/57-gateway-check-period.png`.

## 3. Top menu drop-downs

Drop-downs use white panels, small uppercase group headings (muted blue), text
items with underlined mnemonics, shortcut hints on the right where available,
and `>` arrows for submenus. Focused row is yellow.

* **Company** (`Alt+K`, `shots/01-company-menu.png`):
  * Create, Alter, Change (`F3`), Select (`Alt+F3`), Shut (`Ctrl+F3`)
  * `ONLINE ACCESS`: Connect, Disconnect (disabled), Connectivity Status
    (disabled), Remote Access, Browser Access
  * `CONFIGURE`: Features (`F11`), Security, TallyVault, Online Access
* **Data** (`Alt+Y`, `shots/02-data-menu.png`):
  * `COMPANY DATA`: Backup & Restore `>`, Split `>`
  * `TROUBLESHOOTING`: Repair, Migrate, All Exceptions (disabled)
  * `CONFIGURE`: Configuration
* **Exchange** (`Alt+Z`, `shots/03-exchange-menu.png`):
  * `GST`: All GST Options `>`
  * `BANKING`: Send Payments, Get Balance, All Banking Options `>`,
    Configure
* **Import** (`Alt+O`, `shots/05-import-menu.png`):
  * `COMPANY DATA`: Masters, Transactions
  * Exceptions (disabled)
  * Bank Details, Bank Statement
  * GST Returns
  * Manage `>`
  * Configuration
* **Export** (`Alt+E`, `shots/06-export-menu.png`):
  * `REPORTS`: Current (`Ctrl+E`, disabled when no current report),
    Others (highlighted)
  * GST Returns
  * `COMPANY DATA`: Masters, Transactions
  * Configuration
* **Share** (`Alt+M`, `shots/07-share-menu.png`; menu partly clipped at right):
  * `E-MAIL`: Current, Others, Logout S...
  * `WHATSAPP`: Current, Others
  * Manage Inbox
  * Configuration
* **Go To** (`Alt+G`) is a full overlay rather than a drop-down; see next
  section.
* **Help** (`F1`): menu was not captured cleanly; treat shortcut list from
  official docs as the source.

## 4. Go To overlay

Opened from anywhere with `Alt+G` (`shots/04-goto-menu.png`,
`shots/42-goto-open.png`).

* Small white card at top-centre: title `Go To` and a single text input.
* Larger panel below titled `List of Reports` (blue header) with grouped rows:
  * `Saved Views`: predefined views with metadata columns (e.g.
    `Bills Payable - GST (Predefined) Bills Payable (All Companies)`).
  * `Common Reports`: Dashboard, Balance Sheet, Profit & Loss A/c,
    Cash/Bank Book, Day Book, etc.
* Right-side context actions inside the panel:
  * From home: `Create Voucher`, `Create Master`, `Alter Master`,
    `Expand All`, `Show More`.
  * From inside a report: `Show Opened Reports` appears first, then the same
    actions.
* Typing filters the list live. Typing `Profit` showed only `Profit & Loss A/c`
  under Common Reports and Final Accounts Reports; the first `Enter`
  autocompleted the field to full `Profit & Loss A/c`, the next `Enter` opened
  it. Typing the full `Balance Sheet` and pressing `Enter` opened directly.
* This is the central searchable launcher of the app.

Evidence: `shots/04-goto-menu.png`, `shots/42-goto-open.png`,
`shots/43-goto-typed.png`, `shots/52-goto-from-tb.png`,
`shots/53-goto-profit.png`.

## 5. Global Find

* `Alt+F` replaces the top search area with an active search field over a
  dimmed workspace (`shots/65-find-bar.png`, `shots/66-find-cash.png`).
* `Enter` on `cash` opened `Find - Results` (`shots/67-find-cash-enter.png`):
  * Header: `Looked for: cash`.
  * `Transactions for 1-Apr-26`: table columns `Date`, `Particulars`,
    `Vch Type`, `Vch No.`, `Matches Found In`; empty state centered
    `No results found`.
  * `Masters`: table columns `Particulars`, `Master Type`, `Matches Found In`;
    rows `Cash-in-Hand | Group | Name`, `Cash | Ledger | Parent Group Name, Name`.
    First row highlighted.
* `Esc` from results closed the search; a further `Esc` on the home screen
  opened the `Quit ?` prompt.

## 6. Company switch (`F3`)

`shots/77-company-switcher.png`: active title `Change Company`; overlay card
with the same title and a highlighted field containing `Sample Company`; panel
`List of Companies` with right-side actions `Create Company`, `Alter Company`,
`Select Company`, `Shut Company` and a highlighted row
`Sample Company (100000)`.

## 7. Masters and Chart of Accounts

* **Master Creation** = searchable overlay over a panel `List of Masters`
  (`shots/59-create-menu.png`):
  * Right actions: `Change Company`, `Show More`.
  * `Accounting Masters`: Group (selected), Ledger, Currency, Voucher Type
  * `Statutory Masters`: GST Registration, GST Classification
  * `Statutory Details`: Company GST Details, PAN/CIN Details
* **Chart of Accounts** (`shots/62-chart-of-accounts.png`):
  * Search field prefilled `Ledgers`; panel `List of Masters`; actions
    `Change Company`, `Show Inactive`.
  * `Accounting Masters`: Groups, Ledgers (selected), Voucher Types,
    Currencies, Budgets, Scenarios.
  * Selecting Ledgers opened `List of Ledgers` (`shots/63-ledgers-list.png`):
    * Title bar: `Chart of Accounts`; page heading `List of Ledgers`.
    * Two top-level section headings: **Assets**, **Liabilities**.
    * Under Assets: Current Assets (selected) with nested Bank Accounts,
      Cash-in-Hand, Deposits (Asset), Loans & Advances (Asset), Stock-in-Hand,
      Sundry Debtors; then Fixed Assets, Investments, Misc. Expenses (ASSET).
    * Under Liabilities: Branch / Divisions, Capital Account (child
      Reserves & Surplus), Current Liabilities (children Duties & Taxes,
      Provisions, Sundry Creditors), Loans (Liability) (children Bank OD A/c,
      Secured Loans, Unsecured Loans), Suspense A/c, Profit & Loss A/c.
    * Group rows are bold; ledger rows are indented and italic (`Cash`).
      Section headings are bold with underlines. Selected row is yellow.
* **Group Creation form** (`shots/60-group-creation.png`):
  * Title bar `Group Creation`, company centered.
  * Label/value rows on white: `Name` (active yellow field), `(alias)` in
    italics, `Under : Capital Account`.
  * Lower option rows: `Group behaves like a sub-ledger : No`,
    `Nett Debit/Credit Balances for Reporting : No`,
    `Used for calculation (for example: taxes, discounts) : No`,
    `Method to allocate when used in purchase invoice : * Not Applicable`.
  * Horizontal rules separate identity, hierarchy and behaviour sections.

## 8. Voucher entry (Accounting Voucher Creation)

`shots/39-vouchers-menu.png`, `shots/70-voucher-from-menu.png`,
`shots/71-voucher-then-f8.png`, `shots/72-contra-voucher.png`,
`shots/73-receipt-voucher.png`, `shots/75-purchase-voucher.png`.

* Top bar: `Accounting Voucher Creation`; company centered.
* Voucher header: blue tab showing voucher type, voucher number immediately to
  its right (`Payment No. 1`, `Contra No. 1`, `Receipt No. 1`, `Sales No. 1`,
  `Purchase No. 1`).
* The rest of the canvas has a subtle type-specific background tint (Payment
  white, Receipt pale blue, Sales pale cream, Purchase pale pink, Contra
  white).
* First field differs by voucher type:
  * Payment / Receipt / Contra: `Account`, with `Current balance` helper directly
    below.
  * Sales: `Party A/c name`, with `Current balance` helper below.
  * Purchase: `Supplier Invoice No.` first, then `Date` on the same line,
    then `Party A/c name` / `Current balance`.
* Below the header block is a horizontal rule and a table head: `Particulars`
  (Purchase also shows `Rate` at the right).
* When the first field is focused, a right-side picker opens headed
  `List of Ledger Accounts` with matching entries (`Cash` highlighted).
* Inside the voucher screen `F4` → Contra, `F6` → Receipt, `F8` → Sales,
  `F9` → Purchase all switched the same screen template in place.
  (`F7` triggered the Windows Start/AI Apps overlay in the automation
  environment; that is an automation quirk, not a Tally UI state.)
* `Ctrl+Q` closed the voucher screen back to the Gateway without saving.

## 9. Reports

* **Day Book** (`shots/28-open-vouchers.png`, `shots/37-maximized-daybook.png`):
  page heading `Day Book`, table head `Date`, `Particulars`, `Vch Type`,
  `Vch No.`; empty table when no vouchers.
* **Balance Sheet** (`shots/44-balance-sheet.png`): two-column T-format;
  left header `Liabilities`, right header `Assets`; company name and
  `as at 1-Apr-26` centered above each column; rows on left: Capital Account
  (selected), Loans (Liability), Current Liabilities, Profit & Loss A/c with
  indented `Opening Balance` and italic `Current Period`; thin underline
  under the amount column; right side begins Current Assets.
* **Profit & Loss A/c** (`shots/55-profit-loss-screen.png`): two-column
  T-format with `Particulars` on both sides; company name and `For 1-Apr-26`
  centered; selected row `Nett Profit` italic/bold.
* **Trial Balance** (`shots/51-trial-balance.png`): columnar report with
  `Particulars` at left and right-side column headers (`Debit`, etc. clipped at
  screen edge); empty body for the sample company.
* **Navigation**: `Esc` from Profit & Loss returned to Trial Balance (the
  previous report), and another `Esc` returned to Gateway. Go To from inside a
  report adds `Show Opened Reports`, confirming a report history/stack.

## 10. Modals and settings

* **Change Date** (`shots/30-daybook-f2.png`): dimmed workspace; small centered
  white card titled `Change Date` with one date field (`1-4-2026`).
  `Esc` cleared the field rather than closing the dialog; restoring the same
  value and `Enter` accepted it and returned to the report.
* **Change Period** (`shots/33-daybook-altf2.png`): small centered white card
  titled `Change Period`, fields `From` and `To`; From focused yellow.
* **Quit confirmation** (`shots/09-after-help-esc.png`,
  `shots/68-gateway-after-search.png`): large centered white card,
  `Quit ?` in the middle and `Yes or No` at the bottom; background dimmed.
* **Company Features Alteration** (`F11`, `shots/11-features.png`):
  * Title bar `Company Features Alteration`, company centered.
  * Centered card header `Company: Sample Company`, horizontal rule,
    `Show more features : No`.
  * Two columns: left `Accounting` (Maintain Accounts Yes, Enable Bill-wise
    entry No) and `Inventory` (Maintain Inventory No, Integrate Accounts with
    Inventory No, greyed); right `Taxation` (Enable GST Yes,
    Set/Alter Company GST Rate and Other Details No, Enable TDS No).
  * Focused value is yellow; dependent fields are greyed.
  * In our automation, `F12` on the home screen did not open Configure; no
    reliable Configure capture was obtained.

## 11. Interaction observations that matter for normalization

1. **Everything is keyboard-first and text-labelled**, with underscore
   mnemonics and shortcut hints embedded in labels. There are almost no icons.
2. **Two search models coexist**:
   * `Go To` = command/report launcher (navigate to destinations and context
     actions).
   * `Find` = content search across transactions and masters with structured
     results and matched-field columns.
3. **Right rail is polymorphic**: home command groups, picker list on entry
   screens, reports menu in `Display More Reports`, actions list inside overlays.
4. **Yellow focus rectangle** is the universal selection language across
   menus, lists, forms, reports and overlays.
5. **Forms and reports are shown as surfaces**, not separate dialogs; the same
   voucher surface reconfigures by voucher type, the same list surface hosts
   masters and pickers.
6. **Modals are minimal and in-place**; typed letter choices (`Y`/`N`)
   replace buttons. `Esc` is overloaded: clears a field in edit mode, backs out
   of a screen when no field is being edited, opens Quit at the root.
7. **Report navigation keeps a back stack**; Go To exposes opened reports.
8. **Empty states are explicit**: either a clear table header with no rows or a
   centered `No results found`.
9. **Visual hierarchy is flat and sparse**: dark top chrome, blue header bars,
   pale-blue panels, white surfaces, yellow focus, thin grey rules, italic for
   derived/secondary rows, bold for group/section rows.
10. **Date/period and company are first-class global context** shown in the
    header/home summary and changed via dedicated shortcuts/modals.
