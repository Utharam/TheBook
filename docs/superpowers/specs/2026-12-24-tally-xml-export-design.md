# Tally XML Export from The Book

Date: 2026-12-24
Status: Design for approval

## Intent

Let a user export a The Book company as Tally-importable XML, so the same
accounts, balances and vouchers can be brought into TallyPrime. This is a
one-way offline export (The Book -> Tally). It does not call Tally, change
Tally data, or replace The Book's `.ledger`.

## Owner decisions (2026-12-24)

- **Two XML files**: `Masters.xml` and `Transactions.xml`, imported in
  TallyPrime via `Alt+O > Masters` and then `Alt+O > Transactions`.
- **Entire book**: all accounts, opening balances, and all non-opening
  vouchers from `BooksStartDate` onward.
- **Automatic mapping with preview**: preserve recognized Tally group names;
  map other groups automatically and show the mapping/warnings before writing.
- **Disposable Tally validation**: validate generated XML by importing into a
  throwaway TallyPrime company in temp storage, leaving existing Tally data
  untouched.

## Tally import reference

- TallyPrime supports XML (Data Interchange) via `Alt+O > Masters` and then
  `Alt+O > Transactions`; masters must exist before transactions. TallyPrime
  7.0+ also supports JSON, but XML is selected for broader compatibility and
  because this repo already has Tally XML reference data.
- Official references:
  - `https://help.tallysolutions.com/import-data-from-xml-or-json/`
  - `https://help.tallysolutions.com/sample-xml/`
  - `https://help.tallysolutions.com/developer-reference/integration-capabilities/xml-integration`
- Master envelope (Tally Data Exchange shape):
  `<ENVELOPE><HEADER><TALLYREQUEST>Import Data</TALLYREQUEST></HEADER><BODY>`
  `<IMPORTDATA><REQUESTDESC><REPORTNAME>All Masters</REPORTNAME></REQUESTDESC>`
  `<REQUESTDATA><TALLYMESSAGE xmlns:UDF="TallyUDF">...</TALLYMESSAGE>`
  `</REQUESTDATA></IMPORTDATA></BODY></ENVELOPE>`.
  - `GROUP ACTION="Create"` with `NAME`, `PARENT`; only custom groups are
    emitted (built-in Tally groups already exist in every company).
  - `LEDGER ACTION="Create"` with `NAME`, `PARENT`, optional
    `OPENINGBALANCE` (negative = debit, positive = credit).
- Transaction envelope is the same shape with
  `REPORTNAME=Vouchers`, one `TALLYMESSAGE` per `VOUCHER`
  (`ACTION="Create"`, `VCHTYPE`, `OBJVIEW`). Required fields:
  - `DATE` as `yyyyMMdd`, `VOUCHERTYPENAME`, `VOUCHERNUMBER`.
  - Accounting vouchers: `ALLLEDGERENTRIES.LIST` with `LEDGERNAME`,
    `ISDEEMEDPOSITIVE` (`Yes` for debit, `No` for credit), and signed
    `AMOUNT` (negative debit, positive credit; lines sum to zero).
  - Voucher-mode Sales/Purchase (accounting only): `ISINVOICE=No`,
    `PERSISTEDVIEW=Accounting Voucher View`, `LEDGERENTRIES.LIST` entries.
    Exact accepted tags must be confirmed against installed TallyPrime.
- omit `SVCURRENTCOMPANY` so the user imports into the currently open Tally
  company; the import guide tells the user to create a fresh Tally company.
- Do not include inventory items, GST/e-way-bill/e-invoice details, payroll,
  bill-wise references, cost centres, bank reconciliation metadata, or
  multi-currency data: The Book only stores ledger lines.
- Output UTF-8 XML (no BOM) with an XML declaration; use an XML writer for
  escaping and no invalid XML characters.

## Export scope

- **Masters**: all accounts in The Book.
  - Built-in Tally groups are not emitted; custom groups are emitted
    parent-first.
  - Ledgers are emitted with unique names and mapped parent groups.
  - Opening balance per ledger = signed sum of all voucher lines dated
    before `BooksStartDate` (same rule as The Book reports; debit negative,
    credit positive). If zero, omit `<OPENINGBALANCE>`.
  - The Book's Opening voucher(s) are not written to `Transactions.xml`; a
    reversal of an Opening voucher (dated on/after `BooksStartDate`) is
    written as a `Journal` voucher with its negated lines.
- **Transactions**: every voucher dated on/after `BooksStartDate`, including
  reversals as ordinary vouchers, in stable date/number order.
  - Voucher type map: `Journal -> Journal`, `Receipt -> Receipt`,
    `Payment -> Payment`, `Contra -> Contra`, `Sales -> Sales`,
    `Purchase -> Purchase`.
  - `DATE` = `yyyyMMdd`; `VOUCHERNUMBER` = The Book number (e.g.
    `JV-2026-0001`); narration copied when nonblank; Book `Reference` copied
    to `REFERENCE` when nonblank.
  - Aggregate voucher lines by account (first-appearance order) before export;
    drop zero-net lines. Validate at least two non-zero lines and zero sum.
  - Lines referencing unknown accounts are a fatal preview error.
- A Book with no vouchers exports masters and opening balances only; a Book
  with no openings emits no opening balances. The export still works.

## Tally group mapping

Embed Tally's 28 standard groups and their account-type classification:
- Asset: `Current Assets`, `Fixed Assets`, `Investments`,
  `Misc. Expenses (ASSET)`, `Bank Accounts`, `Cash-in-Hand`,
  `Deposits (Asset)`, `Loans & Advances (Asset)`, `Stock-in-Hand`,
  `Sundry Debtors`.
- Liability: `Current Liabilities`, `Loans (Liability)`,
  `Branch / Divisions`, `Suspense A/c`, `Bank OD A/c`, `Duties & Taxes`,
  `Provisions`, `Secured Loans`, `Sundry Creditors`, `Unsecured Loans`.
- Equity: `Capital Account`, `Reserves & Surplus`.
- Revenue: `Sales Accounts`, `Direct Incomes`, `Indirect Incomes`.
- Expense: `Purchase Accounts`, `Direct Expenses`, `Indirect Expenses`.

Automatic mapping, evaluated top-down:

1. A Book group whose normalized name matches a Tally standard group with a
   compatible `AccountType` is that standard group (not emitted). If the name
   matched but the type is incompatible, report a preview error.
2. Generic The Book root groups (`Assets`, `Liabilities`, `Equity`,
   `Revenue`, `Expenses`) are transparent containers: not emitted; their
   children map by their own type/name or standard-group match.
3. Any other Book group is a custom Tally group, emitted under its mapped
   parent (or, for a root, under the type fallback below). Custom groups keep
   topological parent-first order.
4. Ledger default parent:
   - if its Book parent resolves to a standard/custom group, use that group;
   - if the parent is transparent/none, map by the ledger's account type and
     the ordered name-hint lists below (first match wins; else type fallback).
   - custom-group children inherit that custom group (grouping is preserved).
5. For custom group parent fallback, use the same ordered type/name hints on
   the group name (group name first; default fallback per type).

Validation/preview rules:
- Non-blank, unique account names across ledgers (case-insensitive) and
  distinct from Tally standard/custom group names; no control characters.
- No duplicate custom group names; custom groups cannot reuse a standard Tally
  group name.
- Every ledger resolves to a Tally parent; every voucher line resolves to a
  ledger; all vouchers are balanced and non-empty after aggregation.
- Preview lists errors, warnings/notes, group/ledger mappings, opening
  balance count/total, and voucher counts by type. Export is blocked while
  errors exist.
- Name normalization: trim outer whitespace, collapse runs of whitespace
  (including CR/LF) to one space, and compare case-insensitively. Standard
  group matching keeps punctuation exactly (`Misc. Expenses (ASSET)`,
  `Bank OD A/c`, `Loans & Advances (Asset)` are not punctuation-normalized).
  Exported names use the trimmed original spelling (internal spacing and
  punctuation preserved). Uniqueness checks use the normalized key.
- Hint matching is case-insensitive on whole words/phrases only: tokenize the
  normalized name on non-alphanumeric separators; keyword `X` matches a token
  equal to `X` or `X + "s"`; a phrase matches consecutive tokens. First match
  in the ordered list below wins. Tests pin overlap cases:
  `Fixed Deposit -> Deposits (Asset)`, `Cash Deposit -> Deposits (Asset)`,
  `Fixed Assets -> Fixed Assets`, `Direct Sales -> Sales Accounts`,
  `Direct Purchase -> Purchase Accounts`, `Secured Loan -> Secured Loans`.
  - Asset order: (`fixed deposit`, `term deposit`, `deposit`) -> Deposits
    (Asset); `cash` -> Cash-in-Hand; `bank` -> Bank Accounts;
    (`receivable`, `debtor`) -> Sundry Debtors; (`stock`, `inventory`) ->
    Stock-in-Hand; (`advance`, `loan`) -> Loans & Advances (Asset);
    `investment` -> Investments; (`fixed asset`, `furniture`, `building`,
    `vehicle`, `equipment`, `computer`, `machinery`, `plant`) -> Fixed
    Assets; else Current Assets.
  - Liability order: `bank od` -> Bank OD A/c; `secured loan` -> Secured
    Loans; `unsecured loan` -> Unsecured Loans; (`duty`, `duties`, `tax`,
    `taxes`, `gst`) -> Duties & Taxes; (`creditor`, `payable`) -> Sundry
    Creditors; `provision` -> Provisions; `loan` -> Loans (Liability); else
    Current Liabilities.
  - Equity: (`reserve`, `surplus`) -> Reserves & Surplus; else Capital
    Account.
  - Revenue: `sales` -> Sales Accounts; `direct` -> Direct Incomes; else
    Indirect Incomes.
  - Expense: `purchase` -> Purchase Accounts; `direct` -> Direct Expenses;
    else Indirect Expenses.
- Currency/decimals are not carried in the XML. Format every amount using the
  Book's exact `DecimalPlaces` (0–4) and invariant decimal point, with no
  thousands separators. Preview always shows the Book currency and decimal
  places, and adds a non-blocking warning when `Currency != INR` or
  `DecimalPlaces != 2`: create the Tally company with matching base currency
  and decimal places; otherwise Tally may store/display amounts differently.
- The export always includes all vouchers regardless of how many fiscal years
  they span, in chronological order. If they span more than one fiscal year
  (using `FiscalYearStartMonth`), add a non-blocking note: create the Tally
  company with books starting at `BooksStartDate` and use Tally's Change
  Period to view older years. The disposable-Tally smoke test includes a
  two-fiscal-year book to prove the single import works.
- Notes also explain that Tally import should target a fresh company with
  books starting on the Book's `BooksStartDate`, that inactive accounts are
  still exported, and that inventory/GST/bill/cost-centre/FX detail is not
  present.
- The user can see the automatic mapping but cannot edit it in this slice;
  they can adjust in The Book and reopen the preview.

## Output files and destination

- User chooses an existing/new folder from the preview (folder picker).
- Write exactly `Masters.xml` and `Transactions.xml` in that folder.
- If either target file already exists, fail with a clear message and write
  neither; never overwrite silently. (User can choose another folder.)
- Show a success message with the folder and the two Tally import steps.

## UI flow

- Settings > Export gets a new button `Export to Tally (XML)…` beside the
  existing `Export book as JSON…`.
- Clicking builds the export plan and opens `TallyExportDialog`:
  - Book name/start date/currency summary;
  - counts (groups to create, standard groups referenced, ledgers, opening
    lines, vouchers by type);
  - scrollable automatic mapping list;
  - warnings/errors;
  - `Choose folder…` button showing the selected folder;
  - Export button enabled only when there are no errors and a folder is
    selected.
- On success, close the dialog and show the Settings success InfoBar with the
  output folder and import instructions. Cancel does nothing.

## Components

- `src/TheBook.Data/ImportExport/Tally/TallyExportModels.cs`: export plan,
  mapping rows, summary, errors/warnings, result.
- `TallyExportPlanner.cs`: read BookSession accounts/vouchers/lines, build the
  pure export plan and mapping/validation.
- `TallyExportXmlWriter.cs`: write `Masters.xml` and `Transactions.xml` with
  `XmlWriter`; refuse existing files; atomic-ish write (write both only after
  all checks; clean up partial new files on failure).
- `src/TheBook.Contracts` not needed; UI depends on Data models as it already
  does for import.
- App: `FileDialogs.PickFolderAsync` using `FolderPicker`; Settings export
  button/handler; `TallyExportDialog.cs` (ContentDialog built in code like
  `TallyImportDialog`); Settings view-model `ExportForTallyAsync` helper or
  direct planner/writer calls.

## Non-goals

- Tally JSON/Excel/CSV export.
- Selected-period export or opening-balance carry-forward across periods.
- Direct Tally HTTP/API push.
- Inventory, GST returns/e-invoice/e-way bill, payroll, bill-wise tracking,
  cost centres, bank reconciliation, multi-currency.
- Merging/overwriting an existing Tally company, duplicate-master handling,
  or editing Tally settings/data from The Book.
- User-editable mapping in this slice (automatic mapping + preview only).
- Changing existing JSON/CSV/PDF/Excel exports or Tally import.
- New NuGet packages or database migrations.

## Verification

- Unit/data tests with temp books:
  - standard vs custom group mapping, transparent roots, name heuristics,
    unsupported type/name collision errors, duplicate ledger names, empty
    books, no-opening books, inactive accounts;
  - opening balances computed from pre-start lines, Opening vouchers excluded
    from Transactions, reversals included, dates/types/numbers/references/
    narration, duplicate-line aggregation, zero-line drop, unbalanced/unknown
    account errors;
  - XML output structure, escaping/control chars, amounts/signs/`ISDEEMEDPOSITIVE`,
    `REPORTNAME`, envelopes, stable ordering, file collision behavior.
- TallyPrime round-trip smoke (disposable temp company only):
  - export a small test book (and ideally the imported demo data) into temp,
    create a throwaway Tally company in temp storage, import Masters.xml then
    Transactions.xml, confirm no exceptions, verify Trial Balance matches The
    Book and discard the temp data folder;
  - verify existing Tally data/books/settings remain untouched.
- Full solution tests and clean Release build; manual checklist for Settings
  button, preview, folder selection, cancel, errors, overwrite refusal, and
  success instructions. Keep Utharam branding/left rail unchanged.
