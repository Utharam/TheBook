# Tally XML Import into The Book

Date: 2026-12-24
Status: Approved 2026-12-24

## Intent

Bring an existing TallyPrime company into The Book as a new `.ledger` file by
importing Tally's own XML exports. This is a one-way import (Tally -> The
Book). The importer must produce books that reconcile to Tally's ledger
balances, while being honest about Tally data The Book does not model.

## Owner decisions (2026-12-24)

- **New book from XML**: import creates a fresh `.ledger` file. Existing books
  are never modified.
- **Skip and report**: import posted accounting vouchers; skip
  non-accounting/unsupported voucher types and show what was skipped.
- **Visible difference account**: when Tally opening balances do not sum to
  zero, add a visible `Difference in Opening Balance` account so the Opening
  voucher balances, and call it out in the import summary.
- Branding/UI stays Utharam emerald and The Book's existing shell; no Tally UI
  copying.

## Sources verified

- Official Tally sample data linked by Tally support:
  `https://mirror.tallysolutions.com/Downloads/sample_demo_data/TallyPrime_Demo.zip`
  (`Venkateshwara Traders`, 736 vouchers, 366 masters after migration).
- Official export docs:
  `https://help.tallysolutions.com/tally-prime/data-management/export-data-in-tally/`
  and `https://help.tallysolutions.com/sample-xml/`.
- Actual XML produced on 2026-12-23/24 from TallyPrime EDU:
  - Masters export in XML (Data Interchange), via Tally's XML API/export
    equivalent to Export > Masters > Ledgers.
  - Transactions export in XML (Data Interchange), via
    Export > Transactions > All Vouchers for `1-Apr-2020` to `31-Mar-2021`.
- The full local exports stay out of the repo (large/Tally-owned demo data);
  reduced fixtures are added for tests.

## Observed Tally export shape

- Files are UTF-16LE with BOM (UI export) or UTF-8 BOM (XML server output), and
  contain `<ENVELOPE><HEADER>...<BODY><IMPORTDATA><REQUESTDESC>...
  <REQUESTDATA><TALLYMESSAGE>...`.
- `REQUESTDESC/SVCURRENTCOMPANY` gives a company-name hint.
- Masters `TALLYMESSAGE` elements include `GROUP`, `LEDGER`, `CURRENCY`,
  `COMPANY`; inventory masters may also appear and are ignored.
- Transactions `TALLYMESSAGE` elements include `VOUCHER` and a trailing
  `COMPANY`; ignore anything other than `VOUCHER`.
- Real exports are not strictly valid XML 1.0:
  - `&#4;` numeric references appear in enum text (e.g. `&#4; Unknown`).
  - Raw `\x05` control characters appear inside `<STATKEY>`.
- Ledger/party names can contain trailing `\r\n`; the demo has both `Rent`
  and `Rent\r\n`.
- Multi-currency vouchers put a display expression in `AMOUNT`, for example
  `-$594.05 @ ₹ 59.9998/$ = -₹ 35642.88`. The base-currency amount is the
  signed number after the final `=`.
- Signed amounts: negative = debit, positive = credit. This matches The Book's
  `VoucherLineDraft` sign convention.
- Voucher ledger entries live in either:
  - direct `ALLLEDGERENTRIES.LIST` / `LEDGERENTRIES.LIST` children, or
  - `ACCOUNTINGALLOCATIONS.LIST` children inside
    `ALLINVENTORYENTRIES.LIST` / `INVENTORYENTRIES.LIST`.
  Combining both gives the full accounting picture for Sales/Purchase/Debit
  Note/Credit Note. Empty list elements appear and must be ignored.
- Tally voucher types in the sample:
  `Sales` (157), `Sales Order` (90), `Delivery Note` (87), `Receipt` (86),
  `Journal` (51), `Purchase` (45), `Payment` (43), `Receipt Note` (41),
  `Purchase Order` (39), `Debit Note` (23), `Credit Note` (17),
  `Rejections In` (15), `Rejections Out` (14), `Physical Stock` (13),
  `Stock Journal` (11), `Memorandum` (2), `Reversing Journal` (2).
- Optional vouchers (`ISOPTIONAL=Yes`), Memorandum, Reversing Journals,
  orders, delivery/receipt notes and stock/rejection vouchers are not posted
  accounting entries in Tally.
- Opening balances in the demo do not sum to zero: raw signed sum is
  `+1,587,483.00` (credit excess), which Tally presents as an opening
  difference.

## Input contract

The UI asks for two Tally XML files:

1. **Masters XML** (Export > Masters > Ledgers, XML Data Interchange).
2. **Transactions XML** (Export > Transactions > All Vouchers, XML Data
   Interchange).

Both are required for this slice. Empty voucher results are allowed (a chart +
opening only import), but a missing/invalid masters file is fatal.

The importer must auto-detect UTF-16LE/BE and UTF-8 BOM encodings, sanitize
invalid XML characters/numeric references before parsing, and reject files
that are not Tally `ENVELOPE` data. Parse one `TALLYMESSAGE` at a time with
`XmlReader` and discard irrelevant nested data promptly so large exports do not
require holding the raw XML in memory.

## Mapping design

### Chart of accounts

- Preserve Tally's group hierarchy, including custom groups.
- Determine each account's `AccountType` top-down:
  - predefined root groups:
    - `Capital Account` -> `Equity`;
    - groups with `ISREVENUE=Yes` and `ISDEEMEDPOSITIVE=Yes` -> `Expense`
      (`Purchase Accounts`, `Direct Expenses`, `Indirect Expenses`);
    - groups with `ISREVENUE=Yes` and `ISDEEMEDPOSITIVE=No` -> `Revenue`
      (`Sales Accounts`, `Direct Incomes`, `Indirect Incomes`);
    - groups with `ISDEEMEDPOSITIVE=Yes` and not revenue -> `Asset`
      (`Current Assets`, `Fixed Assets`, `Investments`,
      `Misc. Expenses (ASSET)`, etc.);
    - remaining predefined liability groups (`Current Liabilities`,
      `Loans (Liability)`, `Branch / Divisions`, `Suspense A/c`) -> `Liability`.
  - child groups inherit their parent group's type, guaranteeing The Book's
    "child type must equal parent group type" invariant even when Tally's
    custom-group flags are odd (e.g. `Sales Account - India` under Capital).
  - unknown root groups infer from flags as above, defaulting to `Liability`.
- Ledgers inherit their parent group's type. An unknown parent is a fatal
  validation error naming the ledger.
- Trim/normalize display names (`\r`, `\n`, repeated whitespace, outer spaces).
  If two accounts would share the same display name after normalization, both
  are imported and later duplicates get a deterministic ` (2)`, ` (3)` suffix.
  Raw Tally names are kept in the mapping so voucher ledger references resolve
  unambiguously (first exact raw name, then normalized name).
- Tally has no ledger codes, so generate deterministic unique codes:
  `G####` for groups and `L####` for ledgers, preserving Tally's top-down
  order. Codes are shown in The Book as normal account codes.
- Skip the reserved, parentless `Profit & Loss A/c` placeholder when it is
  unused (no opening balance and no voucher references). Any other invalid or
  missing-parent ledger is a fatal error.

### Opening balances

- Read `OPENINGBALANCE` from each ledger master. Tally sign: negative = debit,
  positive = credit; blank/zero is ignored.
- Add opening lines to one Opening voucher dated
  `BookSettings.BooksStartDate - 1 day`.
- If the signed opening sum is non-zero, add:
  - a root group `Opening Difference` with type `Asset` when the sum is
    positive (credit excess -> needs a debit balance), or `Liability` when the
    sum is negative (debit excess -> needs a credit balance), and
  - a posting ledger `Difference in Opening Balance` under it for the
    balancing side.
  The import summary marks this as an adjustment.
- If no opening lines remain, skip the Opening voucher.
- Existing `OpeningBalanceBuilder`/`PostingService` validation remains the
  source of truth.

### Vouchers

Map Tally voucher type names (trimmed, case-insensitive) as follows:

| Tally type | The Book type |
|---|---|
| `Receipt` | `Receipt` |
| `Payment` | `Payment` |
| `Contra` | `Contra` |
| `Journal` | `Journal` |
| `Sales` | `Sales` |
| `Purchase` | `Purchase` |
| `Debit Note` | `Purchase` |
| `Credit Note` | `Sales` |

Skip and report by type/reason:

- `ISOPTIONAL=Yes`, `ISVOID=Yes`, `ISDELETED=Yes`, `ISCANCELLED=Yes`,
  `ISOPBALTRANSACTION=Yes`;
- `Memorandum`, `Reversing Journal` (not posted to regular books);
- orders/stock/logistics: `Sales Order`, `Purchase Order`, `Delivery Note`,
  `Receipt Note`, `Rejections In`, `Rejections Out`, `Physical Stock`,
  `Stock Journal` (ledger lines not posted by Tally);
- any unknown voucher type (reported, not guessed).

For each supported voucher:

- Date = `DATE` parsed as `yyyyMMdd`; must be valid and on/after
  `BooksStartDate`.
- Collect non-empty ledger entries from direct `ALLLEDGERENTRIES.LIST` /
  `LEDGERENTRIES.LIST` plus `ACCOUNTINGALLOCATIONS.LIST` under inventory
  entries. Drop zero-amount entries after validating they are zero.
- Parse numeric `AMOUNT`; for display expressions parse the signed base-currency
  number after the final `=`. Convert to minor units at `BookSettings`
  decimals and reject values beyond precision.
- Resolve each `LEDGERNAME` to an imported account; missing account is a fatal
  error naming voucher type/number/date and ledger.
- Require at least two non-zero lines and a zero sum per voucher. Do not
  attempt to fix unbalanced vouchers.
- Tally `VOUCHERNUMBER` and `REFERENCE` are preserved in The Book's
  `Reference`: `<voucher number>` or `<voucher number> / <reference>` when a
  distinct reference exists. The Book allocates its own `RV-/PV-/CV-/JV-/SL-/PU-`
  number through `VoucherNumbering`.
- `NARRATION` is copied trimmed; blank becomes null.
- Inventory item quantities, bill allocations, bank instructions, cost
  centres, GST/e-way-bill metadata and foreign-currency detail are not stored;
  their ledger amounts/tax ledger lines are preserved. The summary states this.
- Skip opening-balance transactions if Tally brings them as vouchers (covered
  by the opening master data).

## Write flow (atomic new book)

1. Parse both files into a compact import plan and validate everything
   (accounts, openings, vouchers, dates, ledger refs, balances).
2. Show a review dialog with prefilled book settings and the dry-run summary.
3. On confirm, compute the new book path using the existing company-library
   naming rule. Create the book **without** starter accounts/sample flows.
4. Write groups/accounts, the Opening voucher (if any), and vouchers inside
   one transaction. Extend `PostingService` with a batch/import entry point
   that reuses existing validation and numbering rather than duplicating
   insert logic.
5. If anything fails, roll back and delete the newly created `.ledger` file;
   existing books are untouched. On success, add it to recent books and open
   it.

Prefilled book settings (user-editable before import):

- Name: `REQUESTDESC/SVCURRENTCOMPANY` (fallback `Imported Tally Company`).
- Currency: Tally base currency symbol/code when recognized (e.g. `INR`),
  otherwise `INR`; decimal places from the currency master (default 2).
- Books start date default, in order:
  1. earliest date among **imported supported vouchers**;
  2. if none, earliest valid voucher date in the Transactions XML (including
     skipped vouchers, so a chart/opening-only import still aligns with the
     exported period);
  3. if the Transactions XML is empty, the first day of the current fiscal
     year computed from today and the selected fiscal-year-start month.
  The value is editable in the review dialog. Validation rejects any imported
  voucher dated before the chosen books start date; skipped vouchers do not
  affect that validation.
- Fiscal year start month: 4 for INR, otherwise 1 (default), editable.
- Validation rejects any voucher date before the chosen books start date.

## UI

- Add `Import Tally XML...` next to `Create book` on Company Library.
- Pick Masters XML, then Transactions XML; gather parse/validation into a
  `Tally Import` dialog.
- Dialog shows editable book settings, import counts by voucher type, skipped
  counts/reasons, opening difference warning, and notes about dropped
  non-ledger detail. Disable Import when fatal errors exist and list errors.
- On success, navigate into the new book like a normal created book.
- Keep existing Settings CSV imports unchanged; no Tally export or merge
  into an existing book in this slice.

## Components

- `src/TheBook.Data/ImportExport/Tally/`:
  - XML sanitizer + streaming `TallyXmlReader` (masters and transactions).
  - Import model/plan and validation/mapping.
  - `TallyXmlImporter` for new-book import orchestration.
- `PostingService` batch/import primitive using the existing transaction,
  validation, numbering, and repository code.
- `CompanyLibraryService` path/method for creating an unseeded imported book
  and adding it to recent books.
- App: Company Library button/handler, import dialog, summary view model.
- Tests/fixtures under `tests/TheBook.Data.Tests/` using small authentic-shape
  XML fixtures, plus a local large-export smoke check outside the repo.

## Non-goals

- Tally export from The Book.
- Importing into or merging with an existing book.
- Duplicate detection or re-import of a previously imported book.
- Recreating Tally UI, colours, groups UI, or top menu.
- Inventory valuation, stock item masters, bill-wise tracking, cost centres,
  bank reconciliation details, e-invoice/e-way bill data, or FX revaluation.
- Changing Tally data or Tally settings.
- New NuGet packages or schema migrations unless implementation proves a
  stored import note is necessary (not expected).

## Verification

- Unit/data tests:
  - framing/encoding/controls/invalid refs;
  - group type/hierarchy/code/name behavior;
  - opening balances + difference account side and date;
  - each supported voucher mapping and skip reason;
  - inventory allocation + GST ledger lines + multi-currency base amount;
  - duplicate display names, missing ledger, unbalanced voucher, bad dates;
  - atomic cleanup on failure;
  - reference/narration preservation and book numbering.
- Local smoke:
  - Import the full downloaded demo export into a temp book.
  - Expect 30 Tally groups + 94 non-special ledgers + Opening Difference
    group/ledger, 1 Opening voucher (with difference), and 399 posted
    accounting vouchers; 337 skipped (including 26 optional and the
    non-accounting/inventory types).
  - Verify a few ledger balances and Day Book rows in the app; confirm
    screenshots/theme untouched.
- Run all test projects and a clean Release build; update docs/checklist.
