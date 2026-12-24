# Tally XML Export Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Export a The Book company as two TallyPrime-importable XML files (`Masters.xml`, `Transactions.xml`), with whole-book opening balances and vouchers, automatic Tally group mapping shown in a preview, and validation against a disposable Tally company.

**Architecture:** A pure export planner reads the book through existing Data services and produces a complete immutable plan (mappings, custom groups, ledgers, vouchers, warnings/errors). A writer serializes the plan to two Tally Data Exchange XML files without overwriting. Settings gains a preview dialog and folder picker; after writing, it shows Tally import instructions.

**Tech Stack:** .NET 10, C# 14, WinUI 3, Dapper/Microsoft.Data.Sqlite, `System.Xml`, xUnit, existing `AccountRepository`/`BookSession`, no new packages.

**Spec:** `docs/superpowers/specs/2026-12-24-tally-xml-export-design.md`

## Global Constraints

- Personal/offline native Windows app; one portable `.ledger` file per company.
- Product remains **The Book**, Utharam branding/emerald palette/left rail unchanged; no Tally UI copying.
- Two files: `Masters.xml` (All Masters) and `Transactions.xml` (Vouchers), entire book.
- Opening balance = signed sum of voucher lines dated before `BooksStartDate`; Opening vouchers are excluded from Transactions.
- Automatic group mapping + preview; no user-editable mapping in this slice.
- Never modify Tally data or settings from The Book; validation may use only a disposable Tally company in temp storage.
- No Tally JSON/Excel/CSV export, no selected-period export, no direct Tally API push, no inventory/GST/payroll/FX details.
- Do not overwrite existing output files; fail clearly if `Masters.xml` or `Transactions.xml` exists.
- No new NuGet packages, no database migrations, no changes to existing Tally import/JSON/CSV/PDF/Excel exports.
- Preserve existing tests; full suite green; Release build 0 warnings / 0 errors.

## Review Focus

- Name normalization/collisions and ordered keyword tie-breaks must classify every account deterministically.
- Amount scale/currency formatting must preserve exact Book balances across 0–4 decimals.
- Multi-year books must export all vouchers in one pass and validate in Tally with matching period.
- Opening-balance splitting must not include Opening vouchers in Transactions or drop reversals.
- Disposable Tally validation must leave existing Tally data/settings untouched and be discarded afterwards.

---

### Task 1: Export plan, group mapping, and validation

**Files:**
- Create: `src/TheBook.Data/ImportExport/Tally/TallyExportModels.cs`
- Create: `src/TheBook.Data/ImportExport/Tally/TallyExportPlanner.cs`
- Create: `tests/TheBook.Data.Tests/TallyExportPlannerTests.cs`

**Interfaces:**
- Consumes: existing `BookSession`, `AccountRepository.GetAllAsync`, `FiscalYear`, `Money`, and `TallyVoucherCount` from the Tally import models.
- Produces:
  ```csharp
  namespace TheBook.Data.ImportExport.Tally;

  public enum TallyMappingKind { StandardGroup, CustomGroup, Ledger }

  public sealed record TallyAccountMapping(
      string AccountCode,
      string BookName,
      bool IsGroup,
      TallyMappingKind Kind,
      string TallyName,
      string? TallyParent);

  public sealed record TallyExportGroup(string Name, string ParentName);

  public sealed record TallyExportLedger(
      string AccountCode,
      string Name,
      string ParentGroupName,
      long OpeningMinor);

  public sealed record TallyExportLine(string LedgerName, long AmountMinor);

  public sealed record TallyExportVoucher(
      VoucherType Type,
      string Number,
      DateOnly Date,
      string? Narration,
      string? Reference,
      IReadOnlyList<TallyExportLine> Lines);

  public sealed record TallyExportSummary(
      int CustomGroupCount,
      int StandardGroupCount,
      int LedgerCount,
      int OpeningLedgerCount,
      long OpeningDebitMinor,
      long OpeningCreditMinor,
      IReadOnlyList<TallyVoucherCount> VoucherCounts);

  public sealed record TallyExportPlan(
      string BookName,
      string Currency,
      int DecimalPlaces,
      DateOnly BooksStartDate,
      int FiscalYearStartMonth,
      IReadOnlyList<TallyAccountMapping> Mappings,
      IReadOnlyList<TallyExportGroup> CustomGroups,
      IReadOnlyList<TallyExportLedger> Ledgers,
      IReadOnlyList<TallyExportVoucher> Vouchers,
      TallyExportSummary Summary,
      IReadOnlyList<string> Warnings,
      IReadOnlyList<string> Notes,
      IReadOnlyList<string> Errors)
  {
      public bool HasErrors => Errors.Count > 0;
  }

  public static class TallyExportPlanner
  {
      public static Task<TallyExportPlan> BuildAsync(
          BookSession session,
          CancellationToken cancellationToken = default);
  }
  ```

- [ ] **Step 1: Write failing planner tests**

Create `TallyExportPlannerTests : BookTest` with helper methods to insert accounts and post vouchers using existing repositories/`PostingService`. Cover:

```csharp
[Fact]
public async Task Maps_standard_custom_and_transparent_groups_and_ledgers()
{
    // Save book "Demo Books" (INR, 2 decimals, FY month 4, start 2026-04-01).
    // Groups: root "Assets" (transparent) with child "Cash" (ledger),
    // "Current Assets" (standard group) with "Bank" ledger,
    // "Bank Accounts" (standard) with "HDFC Bank" ledger,
    // root "Revenue" (transparent) with "Sales" ledger,
    // root "Expenses" (transparent) with "Direct Expenses" standard with "Rent" ledger,
    // root "Expenses" with custom group "Office Costs" under it, and "Stationery" ledger.
    // Assert Mappings omit transparent roots; standard rows have Kind=StandardGroup;
    // custom group emitted once with ParentName "Indirect Expenses"; no standard groups
    // in CustomGroups; ledgers resolve to Cash-in-Hand, Bank Accounts, Sales Accounts,
    // Direct Expenses, and Office Costs; CustomGroups parents before children.
}

[Fact]
public async Task Hint_order_handles_overlaps_and_fallbacks()
{
    // Ledgers directly under transparent roots: "Fixed Deposit" -> Deposits (Asset),
    // "Cash Deposit" -> Deposits (Asset), "Fixed Assets" -> Fixed Assets,
    // "Direct Sales" -> Sales Accounts, "Direct Purchase" -> Purchase Accounts,
    // "Secured Loan" -> Secured Loans, "Creditors" -> Sundry Creditors,
    // "GST Payable" -> Duties & Taxes, "Reserves" -> Reserves & Surplus,
    // "Other Income" -> Indirect Incomes, "Misc Expense" -> Indirect Expenses,
    // unknown Asset -> Current Assets, unknown Liability -> Current Liabilities.
}

[Fact]
public async Task Splits_opening_balances_from_transactions_and_keeps_reversals()
{
    // Opening voucher dated 2026-03-31 (Cash debit 500, Capital credit 500);
    // Journal dated 2026-04-02 (Cash debit 100, Sales credit 100); its reversal
    // dated 2026-04-03. Assert opening: Cash -50000, Capital +50000,
    // OpeningLedgerCount=2, debit/credit totals 50000 each; Vouchers has both
    // Journal + reversal and no Opening; counts keyed by VoucherType.
}

[Fact]
public async Task Aggregates_duplicate_ledger_lines_drops_zero_and_orders_vouchers()
{
    // Post/reposit a Journal with duplicate Cash lines and a zero net account line
    // (or insert via repository); assert exported voucher has one Cash line with
    // summed amount, zero-net line omitted, voucher order by Date then Number.
}

[Fact]
public async Task Reports_validation_errors_for_names_and_unbalanced_or_missing_items()
{
    // Duplicate ledger names case-insensitively, blank name/control char,
    // ledger colliding with standard/custom group name, custom group colliding with
    // standard group, ledger under incompatible standard group (type mismatch),
    // two Book groups mapping to the same standard group -> Errors; HasErrors true.
    // Also an Opening balance that does not sum to zero if reproducible via raw SQL.
}

[Fact]
public async Task Emits_currency_decimal_multiyear_and_inactive_notes()
{
    // Book USD 3 decimals, dates in two fiscal years, one inactive account ->
    // Warnings include currency/decimals note; Notes include multi-year, fresh Tally
    // company/BooksStartDate, inactive-account and non-ledger-detail messages.
    // INR 2-decimal single-year book has no currency warning.
}
```

- [ ] **Step 2: Run the tests and verify they fail**

Run: `dotnet test tests/TheBook.Data.Tests/TheBook.Data.Tests.csproj --filter TallyExportPlannerTests --nologo`
Expected: compile failure for missing export models/planner.

- [ ] **Step 3: Implement models and planner**

Implement:
- Embed the 28 Tally standard groups with canonical name/type/classification from the spec. Define normalization: trim, collapse whitespace (including CR/LF) to one space, case-insensitive comparison (punctuation preserved). Use trimmed original names for output; normalized keys for uniqueness/collisions.
- Build group mapping recursively/topologically:
  - standard group name+compatible type -> StandardGroup mapping, no emitted group; incompatible type -> error.
  - generic root `Assets/Liabilities/Equity/Revenue/Expenses` with matching type -> transparent (no mapping row/emitted group); children resolve independently.
  - other group -> CustomGroup; parent is parent context (standard/custom) or ordered type/name hint fallback; emit after parent.
  - ledger -> parent context (standard/custom) or ordered type/name hints; map to Ledger row; output name trimmed.
- Implement ordered whole-word/phrase hint matching exactly as specified in the design (tokenize on non-alphanumeric; keyword matches token or token+"s"; phrase matches consecutive tokens; singular/plural keywords listed).
- Validate: nonblank/no control chars; ledger names unique case-insensitively across ledgers and not colliding with standard/custom group names; custom group names unique and not colliding with standard/ledger names; all accounts resolve; duplicate canonical standard mappings error; opening sum must be zero (error if not); inactive accounts allowed with note.
- Load opening balances from all voucher lines with voucher date `< BooksStartDate` grouped by account (same sign as The Book: negative debit, positive credit); compute `OpeningLedgerCount`, `OpeningDebitMinor`, `OpeningCreditMinor` and per-ledger `OpeningMinor`.
- Load vouchers with date `>= BooksStartDate`, order by Date then Number; error on `Opening` voucher in range; aggregate lines per account in first-appearance order, drop zero sums; validate >=2 lines, zero sum, known account; map line amounts to ledger names; preserve narration/reference trimmed (blank -> null).
- Voucher counts ordered by `VoucherType` enum; `StandardGroupCount` = distinct standard group names used (mapping rows + parents of custom groups/ledgers); `CustomGroupCount` = CustomGroups.Count.
- Warnings/notes from spec: currency/decimals warning (non-INR or !=2), multi-year note using `FiscalYear.Label` across voucher dates, fresh-company/BooksStartDate, inactive accounts, detail-not-exported note. No file I/O.

- [ ] **Step 4: Run the tests and verify they pass**

Run: `dotnet test tests/TheBook.Data.Tests/TheBook.Data.Tests.csproj --filter TallyExportPlannerTests --nologo`
Expected: all planner tests pass.

- [ ] **Step 5: Commit**

```bash
git add src/TheBook.Data/ImportExport/Tally/TallyExportModels.cs src/TheBook.Data/ImportExport/Tally/TallyExportPlanner.cs tests/TheBook.Data.Tests/TallyExportPlannerTests.cs
git commit -m "feat: build Tally XML export plan"
```

---

### Task 2: Tally XML writer

**Files:**
- Create: `src/TheBook.Data/ImportExport/Tally/TallyExportXmlWriter.cs`
- Modify: `src/TheBook.Data/ImportExport/Tally/TallyExportModels.cs` (add `TallyExportFileResult` if not in Task 1)
- Create: `tests/TheBook.Data.Tests/TallyExportXmlWriterTests.cs`

**Interfaces:**
- Consumes Task 1 `TallyExportPlan` and models.
- Produces:
  ```csharp
  public sealed record TallyExportFileResult(string MastersPath, string TransactionsPath);

  public static class TallyExportXmlWriter
  {
      public const string MastersFileName = "Masters.xml";
      public const string TransactionsFileName = "Transactions.xml";

      public static Task<TallyExportFileResult> WriteAsync(
          TallyExportPlan plan,
          string folder,
          CancellationToken cancellationToken = default);
  }
  ```

- [ ] **Step 1: Write failing writer tests**

Create `TallyExportXmlWriterTests : BookTest`. Build plans via planner on small temp books; write into temp directories. Include:

```csharp
[Fact]
public async Task Writes_masters_and_transactions_with_tally_envelopes()
{
    // Master/txn files exist, XML declaration UTF-8; Masters REPORTNAME=All Masters
    // with GROUP/LEDGER elements (ACTIONS Create, NAME/PARENT/OPENINGBALANCE);
    // Transactions REPORTNAME=Vouchers; Opening voucher absent; No SVCURRENTCOMPANY.
}

[Fact]
public async Task Writes_signs_dates_types_and_decimals_correctly()
{
    // INR 2-decimal: Journal uses ALLLEDGERENTRIES.LIST with debit negative/
    // ISDEEMEDPOSITIVE Yes and credit positive/No; DATE yyyyMMdd; VOUCHERNUMBER,
    // NARRATION, REFERENCE; Sales/Purchase use ISINVOICE=No,
    // PERSISTEDVIEW=Accounting Voucher View, LEDGERENTRIES.LIST.
    // A separate 0-decimal and 4-decimal plan formats amounts exactly.
}

[Fact]
public async Task Escapes_xml_metacharacters_and_refuses_existing_files()
{
    // Name/narration/reference with &, <, >, quotes round-trip through XDocument.
    // Existing Masters.xml or Transactions.xml -> IOException and neither file
    // is overwritten; one existing target leaves no new sibling created.
}

[Fact]
public async Task Refuses_error_plans_and_cleans_up_partial_output()
{
    // plan.HasErrors => InvalidOperationException, no files.
    // Missing folder => DirectoryNotFoundException.
    // Pre-existing directory named Transactions.xml (or target path conflict)
    // => IOException and no Masters.xml left behind.
}
```

- [ ] **Step 2: Run the tests and verify they fail**

Run: `dotnet test tests/TheBook.Data.Tests/TheBook.Data.Tests.csproj --filter TallyExportXmlWriterTests --nologo`
Expected: compile failure for missing writer/models.

- [ ] **Step 3: Implement writer**

- Validate `plan`/`folder`, `plan.HasErrors` throws `InvalidOperationException`; create destination only if existing directory (`DirectoryNotFoundException`/`ArgumentException` clear).
- Refuse if `Masters.xml` or `Transactions.xml` already exists as file or directory -> `IOException("... already exists")` before writing anything.
- Write each XML to a temporary file in the destination, then move into place only after both writes succeed; on exception delete temp/partial files and rethrow.
- Use `XmlWriter` with UTF-8/indent, XML declaration; handle arbitrary text escaping.
- Masters tree: `ENVELOPE/HEADER/TALLYREQUEST=Import Data`, `BODY/IMPORTDATA/REQUESTDESC/REPORTNAME=All Masters`, `REQUESTDATA`, one `TALLYMESSAGE xmlns:UDF="TallyUDF"` containing `GROUP NAME="..." ACTION="Create"` + `<NAME>` + `<PARENT>`, then ledgers `LEDGER NAME="..." ACTION="Create"` + `<NAME>`/`<PARENT>` + optional `<OPENINGBALANCE>` if nonzero. Do not emit `SVCURRENTCOMPANY`.
- Transactions tree: `REPORTNAME=Vouchers`; for each voucher `TALLYMESSAGE` with `VOUCHER VCHTYPE/ACTION="Create"/OBJVIEW="Accounting Voucher View"`, `DATE` yyyyMMdd, `VOUCHERTYPENAME`, `VOUCHERNUMBER`, optional `REFERENCE`, optional `NARRATION`, `PERSISTEDVIEW`; for Sales/Purchase add `ISINVOICE=No`, then `LEDGERENTRIES.LIST`; other types use `ALLLEDGERENTRIES.LIST`; each line has `LEDGERNAME`, `ISDEEMEDPOSITIVE` (`Yes` if amount<0 else `No`), `AMOUNT`.
- Format minor units using `Money` or exact integer arithmetic at `plan.DecimalPlaces` with invariant `.` and no group separators; negative debit/positive credit.

- [ ] **Step 4: Run the tests and verify they pass**

Run: `dotnet test tests/TheBook.Data.Tests/TheBook.Data.Tests.csproj --filter TallyExportXmlWriterTests --nologo`
Expected: all writer tests pass.

- [ ] **Step 5: Run full Data tests and commit**

Run: `dotnet test tests/TheBook.Data.Tests/TheBook.Data.Tests.csproj --nologo`

```bash
git add src/TheBook.Data/ImportExport/Tally/TallyExportXmlWriter.cs src/TheBook.Data/ImportExport/Tally/TallyExportModels.cs tests/TheBook.Data.Tests/TallyExportXmlWriterTests.cs
git commit -m "feat: write Tally XML export files"
```

---

### Task 3: Settings export preview, folder picker, and wiring

**Files:**
- Create: `src/TheBook.App/Views/TallyExportDialog.cs`
- Modify: `src/TheBook.App/Services/FileDialogs.cs`
- Modify: `src/TheBook.App/Views/SettingsPage.xaml`
- Modify: `src/TheBook.App/Views/SettingsPage.xaml.cs`
- Modify: `src/TheBook.App/ViewModels/SettingsViewModel.cs`

**Interfaces:**
- Consumes Task 1 planner and Task 2 writer/models.
- Produces:
  ```csharp
  // FileDialogs:
  public static async Task<string?> PickFolderAsync();

  // SettingsViewModel:
  public async Task<TallyExportPlan> BuildTallyExportPlanAsync();
  public async Task ExportTallyAsync(TallyExportPlan plan, string folder);

  // TallyExportDialog:
  public sealed class TallyExportDialog : ContentDialog
  {
      public TallyExportDialog(TallyExportPlan plan);
      public string? SelectedFolder { get; }
  }
  ```

- [ ] **Step 1: Implement folder picker and dialog**

- Add `FileDialogs.PickFolderAsync` using `Windows.Storage.Pickers.FolderPicker`, initialize with window handle, add `"*"` to `FileTypeFilter`, return selected folder path or null.
- Build `TallyExportDialog` like `TallyImportDialog`: header `Export to Tally XML`, summary of book name/start/currency/decimals, counts and voucher counts, scrollable mapping list (`Code BookName -> TallyName (Kind)`), warnings/notes/errors, selected folder text, `Choose folder...` button, primary `Export` disabled until no errors, a folder is selected, and neither `Masters.xml` nor `Transactions.xml` exists there. On folder selection, update folder text, target-file check/error, and primary enabled state. Cancel returns non-primary. Show target paths.
- Primary click closes; caller writes files.

- [ ] **Step 2: Wire Settings**

- `SettingsPage.xaml`: add `Export to Tally (XML)…` button + short hint under Export, keeping JSON export unchanged.
- `SettingsPage.xaml.cs`: add `OnExportTallyClick` using `FileDialogs`/view-model:
  - if not book open return;
  - `plan = await _viewModel.BuildTallyExportPlanAsync()`;
  - show `new TallyExportDialog(plan) { XamlRoot = XamlRoot }`;
  - if result Primary and `SelectedFolder` non-null, `await _viewModel.ExportTallyAsync(plan, folder)`;
  - catch exceptions: set `_viewModel.StatusText = $"The export failed: {exception.Message}"`, `HasError = true`, call `ShowStatus()`.
- `SettingsViewModel` methods: `BuildTallyExportPlanAsync` calls `RequireSession()` + `TallyExportPlanner.BuildAsync`; `ExportTallyAsync` calls `TallyExportXmlWriter.WriteAsync` and `Succeed($"Exported Tally XML to {folder}. In TallyPrime, use Alt+O > Masters for Masters.xml, then Alt+O > Transactions for Transactions.xml.")`.

- [ ] **Step 3: Build the app**

Run: `dotnet build src/TheBook.App/TheBook.App.csproj -c Release --nologo`
Expected: 0 warnings / 0 errors.

- [ ] **Step 4: Commit**

```bash
git add src/TheBook.App
git commit -m "feat: add Tally XML export to settings"
```

---

### Task 4: Disposable Tally round-trip, docs, and full verification

**Files:**
- Modify: `README.md`
- Create: `docs/testing/tally-xml-export-checklist.md`

- [ ] **Step 1: Update docs and checklist**

Document the Tally XML export workflow in README: Settings > Export > Export to Tally (XML)…, mapping preview, choose folder, output names, then in TallyPrime `Alt+O > Masters` (`Masters.xml`) and `Alt+O > Transactions` (`Transactions.xml`), fresh company matching `BooksStartDate`/currency/decimals, accounting-only limitations, and no overwrite behavior. Create `docs/testing/tally-xml-export-checklist.md` covering preview mapping/warnings/errors, folder/cancel/existing-file behavior, success InfoBar, Tally import round-trip, multi-year, existing Tally data untouched, and branding. Preserve README UTF-8 punctuation; update test count after full run.

- [ ] **Step 2: Full tests and Release build**

Run: `dotnet test TheBook.sln --nologo`
Run: `dotnet build src/TheBook.App/TheBook.App.csproj -c Release --nologo`
Expected: all tests pass and build 0 warnings / 0 errors.

- [ ] **Step 3: Validate generated XML in a disposable TallyPrime company**

Using temp-only data (e.g. `%LOCALAPPDATA%\Temp\...` and Tally `Select Company > Specify Path` / temp data path; never write to `C:\Users\Public\TallyPrime\data\100000` or the existing Sample Company), create a throwaway Tally company whose books start/currency/decimals match the test book. Record hashes/timestamps of existing Tally data before and after.

Generate exports for:
- a small accounting-only The Book book with Cash, Bank, Capital, Sales, Expenses, Journal/Receipt/Payment/Contra/Sales/Purchase and opening balances; and
- a two-fiscal-year book to confirm a single Transactions.xml import covers multiple years.

Import `Masters.xml` then `Transactions.xml` via TallyPrime `Alt+O`; confirm no import exceptions; verify Tally Trial Balance for both test books matches The Book Trial Balance (account balances/opening/closing), and confirm existing Tally data/settings are unchanged. Discard temp company/folders afterwards.

If Tally rejects Sales/Purchase accounting-voucher XML tags or multi-year dates, adjust `TallyExportXmlWriter`/planner (and tests) to the accepted Tally shape and rerun tests + rounds until import succeeds; do not alter existing Tally company data.

- [ ] **Step 4: Manual UI smoke**

Launch the app with a disposable The Book book/temp settings; confirm Settings export button, preview mapping/counts/warnings/errors, folder choose/cancel, existing-file refusal, success InfoBar with instructions; confirm no Tally UI styling/branding change; remove temp book and restore app settings after.

- [ ] **Step 5: Commit docs**

```bash
git add README.md docs/testing/tally-xml-export-checklist.md
git commit -m "docs: document Tally XML export"
```
