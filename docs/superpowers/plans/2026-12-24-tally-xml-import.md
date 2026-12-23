# Tally XML Import Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Import a TallyPrime company (Masters XML + Transactions XML) into a brand-new The Book `.ledger` file, preserving ledger balances while skipping non-accounting vouchers and reporting what was skipped.

**Architecture:** Read Tally XML through a streaming sanitizer that tolerates real Tally exports, map it with a pure planner into The Book accounts/opening/vouchers, then write the new book atomically through a new batch-posting primitive and a library "create from Tally" service. The Company Library gains an Import Tally XML flow with a review dialog.

**Tech Stack:** .NET 10, C# 14, WinUI 3, Dapper/Microsoft.Data.Sqlite, xUnit, existing `PostingService`/repositories, no new packages.

**Spec:** `docs/superpowers/specs/2026-12-24-tally-xml-import-design.md`

## Global Constraints

- Personal/offline native Windows app; one portable `.ledger` file per company.
- Product remains **The Book**, Utharam branding/emerald palette/left rail unchanged; never copy Tally UI/colours.
- Tally import is **new book only**; never modify an existing book.
- Import only posted accounting vouchers; skip non-accounting/unsupported types and report counts/reasons.
- Opening imbalance creates an explicit `Opening Difference` group + `Difference in Opening Balance` ledger.
- No new NuGet packages, no database schema migrations, no Tally export, no merge into existing books.
- Do not log or persist full Tally XML; keep large exports out of the repo.
- Preserve existing tests; keep Release build at 0 warnings / 0 errors.

## Review Focus

- Real Tally exports are not strict XML: invalid character references, raw control chars, UTF-16/UTF-8 BOMs.
- Multi-currency vouchers encode `AMOUNT` as a display expression with a base amount after the final `=`.
- Ledger names can carry CRLF and collide after trimming (`Rent` vs `Rent\r\n`).
- A bad supported voucher or missing ledger must abort the whole new-book import and leave no partial `.ledger` file.
- A chart/opening-only import (empty/all-skipped transactions, or zero openings) must still get a sensible start date and must not create a stray Opening voucher.

---

### Task 1: Tally XML source reader and sanitizer

**Files:**
- Create: `src/TheBook.Data/ImportExport/Tally/TallyXmlSourceModels.cs`
- Create: `src/TheBook.Data/ImportExport/Tally/TallyXmlSanitizingReader.cs`
- Create: `src/TheBook.Data/ImportExport/Tally/TallyXmlReader.cs`
- Create: `tests/TheBook.Data.Tests/TallyXmlReaderTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public sealed record TallyMasterExport(
      string? CompanyName,
      IReadOnlyList<TallyGroupRecord> Groups,
      IReadOnlyList<TallyLedgerRecord> Ledgers,
      string? BaseCurrencyCode,
      int? BaseCurrencyDecimals);

  public sealed record TallyGroupRecord(
      string RawName, string? ParentName, bool IsRevenue, bool IsDeemedPositive, bool IsDeleted);

  public sealed record TallyLedgerRecord(
      string RawName, string? ParentName, string? OpeningBalanceText, bool IsDeleted);

  public sealed record TallyVoucherExport(string? CompanyName, IReadOnlyList<TallyVoucherRecord> Vouchers);

  public sealed record TallyVoucherRecord(
      string TypeName, string VoucherNumber, string? DateText, string? Narration, string? Reference,
      bool IsOptional, bool IsVoid, bool IsDeleted, bool IsCancelled, bool IsOpeningBalance,
      IReadOnlyList<TallyLedgerLineRecord> LedgerLines);

  public sealed record TallyLedgerLineRecord(string LedgerName, string? AmountText);

  public static class TallyXmlReader
  {
      public static Task<TallyMasterExport> ReadMastersAsync(Stream xml, CancellationToken cancellationToken = default);
      public static Task<TallyVoucherExport> ReadTransactionsAsync(Stream xml, CancellationToken cancellationToken = default);
  }
  ```

- [ ] **Step 1: Write failing reader tests**

Create `TallyXmlReaderTests` with a helper encoding XML as UTF-16LE with BOM (`Encoding.Unicode.GetPreamble()` + bytes) and UTF-8 BOM. Include tests:

```csharp
[Fact]
public async Task Reads_utf16_masters_with_crlf_names_currency_and_invalid_entities()
{
    // Masters XML: current company "Demo Co"; GROUP Current Assets (revenue No, deemed+ Yes);
    // CURRENCY MAILINGNAME INR, DECIMALPLACES 2;
    // LEDGER NAME="Rent &#13;&#10;" PARENT Indirect Expenses OPENINGBALANCE -100.00
    // plus a ledger with VATDEALERTYPE &#4; Unknown and ISDELETED No.
    var result = await TallyXmlReader.ReadMastersAsync(Utf16(mastersXml));
    Assert.Equal("Demo Co", result.CompanyName);
    Assert.Equal("INR", result.BaseCurrencyCode);
    Assert.Equal(2, result.BaseCurrencyDecimals);
    var rent = Assert.Single(result.Ledgers, l => l.RawName.StartsWith("Rent"));
    Assert.Equal("Rent \r\n", rent.RawName);
    Assert.Equal("Indirect Expenses", rent.ParentName);
    Assert.Equal("-100.00", rent.OpeningBalanceText);
}

[Fact]
public async Task Reads_utf8_transactions_with_invalid_entities_and_both_line_sources()
{
    // Transactions XML with raw \x05 inside <STATKEY> and &#4; Unknown;
    // payment voucher with ALLLEDGERENTRIES.LIST (two lines),
    // sales voucher with LEDGERENTRIES.LIST + ALLINVENTORYENTRIES.LIST/ACCOUNTINGALLOCATIONS.LIST,
    // and an empty LEDGERENTRIES.LIST element.
    var result = await TallyXmlReader.ReadTransactionsAsync(Utf8Bom(transactionsXml));
    Assert.Equal("Demo Co", result.CompanyName);
    Assert.Equal(2, result.Vouchers.Count);
    Assert.Equal("Payment", result.Vouchers[0].TypeName);
    Assert.Equal(2, result.Vouchers[0].LedgerLines.Count);
    Assert.Equal("Sales", result.Vouchers[1].TypeName);
    Assert.Equal(2, result.Vouchers[1].LedgerLines.Count); // direct + allocation
    Assert.Equal("-100.00", result.Vouchers[0].LedgerLines[0].AmountText);
}

[Fact]
public async Task Rejects_xml_that_is_not_a_tally_envelope()
{
    await Assert.ThrowsAsync<InvalidDataException>(
        () => TallyXmlReader.ReadMastersAsync(Utf8Bom("<ROOT />")));
}
```

- [ ] **Step 2: Run the tests and verify they fail**

Run: `dotnet test tests/TheBook.Data.Tests/TheBook.Data.Tests.csproj --filter TallyXmlReaderTests --nologo`
Expected: compile failure for missing Tally types/reader.

- [ ] **Step 3: Implement source models, sanitizer, and reader**

Implement:
- `TallyXmlSanitizingReader(TextReader inner)`: suppresses XML 1.0-invalid chars (`< 0x20` except tab/LF/CR, plus `\uFFFE`/`\uFFFF`) and invalid numeric references (`&#0;`–`&#8;`, `&#11;`, `&#12;`, `&#14;`–`&#31;`, including hex forms); passes valid `&#13;&#10;` through.
- `TallyXmlReader` uses `StreamReader(..., detectEncodingFromByteOrderMarks: true)`, the sanitizing reader, and `XmlReader` (`DtdProcessing.Ignore`, `XmlResolver = null`). Require root `ENVELOPE`, otherwise throw `InvalidDataException`.
- Read `REQUESTDESC/STATICVARIABLES/SVCURRENTCOMPANY` for `CompanyName`.
- Masters: read `GROUP`/`LEDGER` under `TALLYMESSAGE`; preserve raw `NAME` attributes; trim parent/opening/flags; parse yes/no flags (missing = false). First `CURRENCY` master supplies `BaseCurrencyCode` from `MAILINGNAME` (or `EXPANDEDSYMBOL`) and `BaseCurrencyDecimals` from `DECIMALPLACES`. Ignore inventory masters and `COMPANY`.
- Transactions: read `VOUCHER` under `TALLYMESSAGE`; trim scalar fields, preserve narration/reference/flags. Collect non-empty entries from direct `ALLLEDGERENTRIES.LIST` and `LEDGERENTRIES.LIST` (`LEDGERNAME`, `AMOUNT`), plus `ACCOUNTINGALLOCATIONS.LIST` inside `ALLINVENTORYENTRIES.LIST`/`INVENTORYENTRIES.LIST`. Keep raw ledger names. Ignore empty list elements and `COMPANY`.
- Keep parsing streaming per `TALLYMESSAGE` subtree; do not load the whole file into a DOM.

- [ ] **Step 4: Run the tests and verify they pass**

Run: `dotnet test tests/TheBook.Data.Tests/TheBook.Data.Tests.csproj --filter TallyXmlReaderTests --nologo`
Expected: all reader tests pass.

- [ ] **Step 5: Commit**

```bash
git add src/TheBook.Data/ImportExport/Tally tests/TheBook.Data.Tests/TallyXmlReaderTests.cs
git commit -m "feat: read and sanitize Tally XML exports"
```

---

### Task 2: Pure import planner, mapping, validation, and option defaults

**Files:**
- Create: `src/TheBook.Data/ImportExport/Tally/TallyImportModels.cs`
- Create: `src/TheBook.Data/ImportExport/Tally/TallyXmlImportPlanner.cs`
- Create: `tests/TheBook.Data.Tests/TallyXmlImportPlannerTests.cs`

**Interfaces:**
- Consumes Task 1 source records.
- Produces:
  ```csharp
  public sealed record TallyImportOptions(
      string BookName, string Currency, int DecimalPlaces, int FiscalYearStartMonth, DateOnly BooksStartDate);

  public sealed record TallyPlannedAccount(
      string Code, string Name, AccountType Type, bool IsGroup, string? ParentCode);

  public sealed record TallyPlannedOpeningLine(string AccountCode, DebitCredit Side, long AmountMinor);

  public sealed record TallyPlannedVoucherLine(string AccountCode, long AmountMinor);

  public sealed record TallyPlannedVoucher(
      VoucherType Type, DateOnly Date, string? Narration, string? Reference,
      IReadOnlyList<TallyPlannedVoucherLine> Lines);

  public sealed record TallyVoucherCount(VoucherType Type, int Count);
  public sealed record TallySkippedVoucherCount(string TallyType, string Reason, int Count);

  public sealed record TallyImportSummary(
      int GroupCount, int LedgerCount, int OpeningLineCount,
      long OpeningDifferenceMinor, DebitCredit? OpeningDifferenceSide,
      IReadOnlyList<TallyVoucherCount> ImportedVouchers,
      IReadOnlyList<TallySkippedVoucherCount> SkippedVouchers,
      IReadOnlyList<string> Notes);

  public sealed record TallyImportPlan(
      TallyImportOptions Options, string? TallyCompanyName,
      IReadOnlyList<TallyPlannedAccount> Accounts,
      IReadOnlyList<TallyPlannedOpeningLine> OpeningLines,
      IReadOnlyList<TallyPlannedVoucher> Vouchers,
      TallyImportSummary Summary, IReadOnlyList<string> Errors)
  {
      public bool HasErrors => Errors.Count > 0;
  }

  public static class TallyXmlImportPlanner
  {
      public static TallyImportOptions SuggestOptions(
          TallyMasterExport masters, TallyVoucherExport transactions, DateOnly? today = null);
      public static TallyImportPlan Plan(
          TallyMasterExport masters, TallyVoucherExport transactions, TallyImportOptions options);
  }
  ```

- [ ] **Step 1: Write failing planner tests**

Create `TallyXmlImportPlannerTests` constructing models directly (no XML). Include these tests:

```csharp
[Fact]
public void Maps_groups_ledgers_types_codes_and_disambiguates_duplicate_display_names()
{
    // Groups: Capital Account, Current Assets, Bank Accounts(parent Current Assets),
    // Sales Accounts, Purchase Accounts, Direct Expenses, Indirect Expenses,
    // plus custom "Sales Account - India" parent Capital Account.
    // Ledgers: Bank(parent Bank Accounts), "Rent" and "Rent \r\n" (parent Indirect Expenses),
    // a deleted ledger, and reserved parentless "Profit & Loss A/c" with no opening/use.
    // Assert: topological codes G001.., L001..; Capital/Sales Account - India = Equity;
    // Current Assets/Bank Accounts/Bank = Asset; Sales Accounts = Revenue;
    // Purchase Accounts/Direct Expenses/Indirect Expenses/Rent = Expense;
    // display names "Rent" and "Rent (2)"; deleted and unused P&L placeholder absent.
}

[Fact]
public void Maps_accounting_vouchers_preserves_reference_and_skips_non_accounting()
{
    // Payment #1 ref po1 (lines -100/+100), Receipt, Contra, Journal, Sales with
    // LEDGERENTRIES + inventory accounting allocation, Purchase, Debit Note -> Purchase,
    // Credit Note -> Sales, optional Payment, Sales Order, Memorandum, Reversing Journal,
    // and unknown "Custom". Assert line signs/amounts; Payment Reference "1 / po1";
    // imported counts by type; skipped counts/reasons include Optional/Non-accounting/
    // Unsupported; summary imported totals.
}

[Theory]
[InlineData("60.00", DebitCredit.Credit)]    // -100 cash + 60 loan = -40 => credit difference
[InlineData("140.00", DebitCredit.Debit)]    // -100 cash + 140 loan = +40 => debit difference
public void Adds_visible_difference_account_only_when_openings_are_unbalanced(
    string loanOpening, DebitCredit expectedSide)
{
    // Cash asset -100.00, Loan liability with supplied opening => signed sum ±40.
    // Assert OpeningLines includes the difference line for 4000 minor units; summary
    // OpeningDifferenceMinor == 4000; side matches; account type Asset for Debit and
    // Liability for Credit; notes mention the difference. Also assert a balanced
    // opening plan and a zero-opening plan add no difference account, and the
    // zero-opening plan has no OpeningLines.
}
// GroupCount/LedgerCount in the summary are final planned counts (including the
// injected Opening Difference group/ledger when present).

[Fact]
public void Parses_multicurrency_amount_as_base_currency_minor_units()
{
    // Amount "-$594.05 @ ₹ 59.9998/$ = -₹ 35642.88" with decimals 2 => -3564288.
    // Amount "$10.00 @ ₹ 80/$ = ₹ 800.00" => 80000.
}

[Fact]
public void Reports_invalid_supported_vouchers_and_missing_ledgers_as_errors()
{
    // Missing ledger, unbalanced lines, bad date, date before BooksStartDate.
    // Assert plan.HasErrors and each Error contains type/number and the relevant name/reason.
}

[Fact]
public void Suggests_settings_from_earliest_imported_voucher_then_any_voucher_then_fiscal_year()
{
    // (a) earlier skipped/optional voucher must not override earliest imported date;
    // (b) with no imported vouchers, earliest valid voucher date (even skipped) is used;
    // (c) empty transactions + INR + today 2026-12-24 => BooksStartDate 2026-04-01;
    //     non-INR -> month 1; company name/currency/decimals come from masters.
}
```

- [ ] **Step 2: Run the tests and verify they fail**

Run: `dotnet test tests/TheBook.Data.Tests/TheBook.Data.Tests.csproj --filter TallyXmlImportPlannerTests --nologo`
Expected: compile failure for missing planner/models.

- [ ] **Step 3: Implement the planner**

Rules to implement:
- Empty/missing `BookName`/`Currency`, invalid decimals (outside 0–4), fiscal month (outside 1–12) add errors.
- Groups: skip `IsDeleted`; topologically order parents before children; error on missing parent; types: `Capital Account` → Equity; otherwise flags (`IsRevenue && IsDeemedPositive` Expense, `IsRevenue` Revenue, `IsDeemedPositive` Asset, else Liability); child groups inherit parent type. Codes `G001`, `G002`, … in final order.
- Display name cleanup: trim, collapse CR/LF/repeated whitespace to single spaces; collision suffix ` (2)`, ` (3)`. Raw name → account map for voucher matching (exact raw first, normalized fallback).
- Ledgers: skip `IsDeleted`; skip parentless unused `Profit & Loss A/c` (no opening and no voucher reference); other missing parent is an error. Code `L001`, … in source order. Type = parent group type.
- Opening balances: parse amount (negative = Debit, positive = Credit) to minor units at `options.DecimalPlaces`; invalid text adds error. If signed sum non-zero, inject group `Opening Difference` (type Asset if sum > 0 else Liability) and ledger `Difference in Opening Balance`, code continuing the sequences; add balancing line on that side. Note in summary. If balanced/no openings, do not inject.
- Voucher types: map `Receipt`, `Payment`, `Contra`, `Journal`, `Sales`, `Purchase`; `Debit Note` → Purchase; `Credit Note` → Sales. Skip with reasons: Optional/Void/Deleted/Cancelled/Opening-balance flags; `Memorandum`, `Reversing Journal`, `Sales Order`, `Purchase Order`, `Delivery Note`, `Receipt Note`, `Rejections In`, `Rejections Out`, `Physical Stock`, `Stock Journal` → non-accounting; anything else → unsupported. Count skips by `(TallyType, Reason)`.
- For supported vouchers: parse `yyyyMMdd` date; enforce `>= options.BooksStartDate`; parse each ledger line amount (supports plain numeric and base-currency expression after final `=`); drop zero lines; missing ledger/invalid amount/<2 lines/non-zero sum add errors; compose `Reference` (`number` or `number / reference` when distinct), trim narration, map type. Preserve line order and amounts.
- `SuggestOptions`: company name from masters/transactions/fallback `Imported Tally Company`; currency from masters (fallback `INR`); decimals fallback 2; fiscal month 4 for INR else 1; start date = earliest imported supported voucher date, else earliest valid date of any voucher, else first day of current fiscal year from `today ?? DateOnly.FromDateTime(DateTime.Today)` and fiscal month.
- `Plan` should include counts/notes and deterministic ordering.

- [ ] **Step 4: Run the tests and verify they pass**

Run: `dotnet test tests/TheBook.Data.Tests/TheBook.Data.Tests.csproj --filter TallyXmlImportPlannerTests --nologo`
Expected: all planner tests pass.

- [ ] **Step 5: Commit**

```bash
git add src/TheBook.Data/ImportExport/Tally tests/TheBook.Data.Tests/TallyXmlImportPlannerTests.cs
git commit -m "feat: map Tally XML to book import plan"
```

---

### Task 3: Atomic persistence and new-book library service

**Files:**
- Create: `src/TheBook.Data/ImportExport/Tally/TallyXmlImporter.cs`
- Modify: `src/TheBook.Data/ImportExport/Tally/TallyImportModels.cs` (add `TallyImportResult`)
- Modify: `src/TheBook.Data/PostingService.cs`
- Modify: `src/TheBook.Data/CompanyLibraryService.cs`
- Create: `tests/TheBook.Data.Tests/TallyXmlImporterTests.cs`

**Interfaces:**
- Consumes Task 2 models/planner, existing `AccountRepository`, `VoucherRepository`, `SequenceRepository`, `PostingService`.
- Produces:
  ```csharp
  public sealed record TallyImportResult(
      bool Success, int AccountsImported, int VouchersImported, IReadOnlyList<string> Errors)
  {
      public static TallyImportResult Ok(int accounts, int vouchers);
      public static TallyImportResult Fail(IReadOnlyList<string> errors);
  }

  public sealed record ImportPostResult(
      bool Success, IReadOnlyList<Voucher> Vouchers, IReadOnlyList<string> Errors);

  // PostingService:
  public async Task<ImportPostResult> PostImportedInTransactionAsync(
      IReadOnlyList<VoucherDraft> drafts, SqliteTransaction tx, CancellationToken ct = default);

  // TallyXmlImporter:
  public static async Task<TallyImportResult> ImportAsync(
      BookSession session, TallyImportPlan plan, CancellationToken cancellationToken = default);

  // CompanyLibraryService:
  public async Task<BookSession> CreateFromTallyAsync(
      string path, BookSettings settings, TallyImportPlan plan, CancellationToken cancellationToken = default);
  ```

- [ ] **Step 1: Write failing importer/library tests**

Create `TallyXmlImporterTests` with small plans (built via planner or records). Include:

```csharp
[Fact]
public async Task Imports_accounts_opening_and_vouchers_with_book_numbering()
{
    // New BookSession; plan with Cash asset (opening debit 500) + Capital (credit 500)
    // + one Journal (Cash Dr 25 / Sales Cr 25). ImportAsync => Success, accounts=3,
    // vouchers=2 (Opening + Journal); Opening date = BooksStartDate - 1; JV number;
    // account codes/types exist.
}

[Fact]
public async Task Imports_accounts_and_opening_with_no_transactions()
{
    // Plan from masters only / empty voucher export: imported book has accounts,
    // an Opening voucher only when OpeningLines exist, and no other vouchers.
    // A plan with zero OpeningLines posts no Opening voucher at all.
}

[Fact]
public async Task Invalid_supported_voucher_rolls_back_all_rows()
{
    // Plan with valid accounts and an unbalanced Journal draft constructed directly
    // (bypassing planner errors) => ImportAsync fails; zero accounts/vouchers remain.
}

[Fact]
public async Task Create_from_tally_creates_unseeded_book_and_tracks_recent()
{
    // CompanyLibraryService with temp settings store; CreateFromTallyAsync(path, settings, plan)
    // => book has no starter accounts/sample flows beyond planned rows, recent contains book.
}

[Fact]
public async Task Create_from_tally_removes_partial_file_when_import_fails_and_never_overwrites()
{
    // Failing plan => exception; File.Exists(path) false; recent empty.
    // Existing path => IOException before touching contents.
}
```

- [ ] **Step 2: Run the tests and verify they fail**

Run: `dotnet test tests/TheBook.Data.Tests/TheBook.Data.Tests.csproj --filter TallyXmlImporterTests --nologo`
Expected: compile failure for missing importer/service methods.

- [ ] **Step 3: Implement batch posting, importer, and library creation**

- `PostImportedInTransactionAsync`: load accounts once in the supplied transaction; ensure at most one Opening draft and reject if an opening already exists; validate every draft with `VoucherValidator.Validate(draft, accounts, session.Settings, isOpening: draft.Type == VoucherType.Opening)`; on any error return prefixed errors without inserting; otherwise insert all drafts with existing `InsertVoucherAsync(draft, isOpening, tx, ct)`; return vouchers. Do not commit/rollback (caller owns transaction).
- `TallyXmlImporter.ImportAsync`: if `plan.HasErrors` return `Fail(plan.Errors)`. Begin one serializable transaction; insert planned accounts via `AccountRepository.InsertAsync(account, tx)`, resolving `ParentCode` to the new IDs; build `VoucherDraft` list (Opening first when `OpeningLines.Count > 0`, dated `BooksStartDate.AddDays(-1)`, narration `"Opening balances"`, signed lines; then each planned voucher with mapped account IDs and signed amounts). Call `PostImportedInTransactionAsync`; rollback and return failure on errors; commit and return `Ok(plan.Accounts.Count, drafts.Count)`. Roll back on exceptions before rethrowing.
- `CompanyLibraryService.CreateFromTallyAsync`: refuse existing path with `IOException`; create `BookSession`; run importer; on failure dispose session, delete the new file, rethrow an `InvalidOperationException` with importer errors, do not track recent; on success track recent and return session. Ensure disposal/deletion also happens if tracking throws.
- Add no starter chart/sample flow seeding on this path.

- [ ] **Step 4: Run the tests and verify they pass**

Run: `dotnet test tests/TheBook.Data.Tests/TheBook.Data.Tests.csproj --filter TallyXmlImporterTests --nologo`
Expected: all importer/library tests pass.

- [ ] **Step 5: Run full Data tests and commit**

Run: `dotnet test tests/TheBook.Data.Tests/TheBook.Data.Tests.csproj --nologo`
Expected: all pass.

```bash
git add src/TheBook.Data tests/TheBook.Data.Tests/TallyXmlImporterTests.cs
git commit -m "feat: import Tally XML into a new book atomically"
```

---

### Task 4: Company Library import UI and review dialog

**Files:**
- Create: `src/TheBook.App/Views/TallyImportDialog.cs`
- Modify: `src/TheBook.App/Views/CompanyLibraryPage.xaml`
- Modify: `src/TheBook.App/Views/CompanyLibraryPage.xaml.cs`
- Modify: `src/TheBook.App/ViewModels/CompanyLibraryViewModel.cs`
- Modify: `src/TheBook.App/ViewModels/ShellViewModel.cs`

**Interfaces:**
- Consumes Task 1 reader, Task 2 planner/models, Task 3 library method.
- Produces:
  ```csharp
  // CompanyLibraryViewModel:
  public async Task ImportTallyAsync(TallyImportPlan plan);

  // ShellViewModel:
  public async Task ImportTallyBookAsync(string path, BookSettings settings, TallyImportPlan plan);

  // TallyImportDialog:
  public sealed class TallyImportDialog : ContentDialog
  {
      public TallyImportDialog(
          TallyImportOptions initialOptions,
          TallyImportPlan initialPlan,
          Func<TallyImportOptions, TallyImportPlan> buildPlan,
          string mastersPath,
          string transactionsPath);
      public TallyImportPlan? Plan { get; }
  }
  ```

- [ ] **Step 1: Implement the review dialog**

Build programmatically like `CreateBookDialog`: fields for book name, currency, decimal places, fiscal year start month, books start date; summary text block; error text block. Prefill settings from `initialOptions`. Show file names, company, counts of groups/ledgers/opening lines/vouchers by type, skipped voucher counts/reasons, notes, and any initial plan errors. In `PrimaryButtonClick`, build `TallyImportOptions` from controls, call `_buildPlan(options)`, cancel and show `plan.Errors` if `plan.HasErrors`, otherwise set `Plan = plan`. Default/Cancel button behavior matches existing dialogs; include only the emerald/default app styling.

- [ ] **Step 2: Wire the Company Library**

- Add `Import Tally XML…` button beside `Create book`/`Refresh` in `CompanyLibraryPage.xaml`.
- Handler `OnImportTallyClick`: pick Masters XML (`FileDialogs.PickOpenAsync("Tally masters XML", ".xml")`), then Transactions XML (`"Tally transactions XML"`); if either canceled return. Read both via `TallyXmlReader`, call `SuggestOptions` and `TallyXmlImportPlanner.Plan`, show `TallyImportDialog`; if `dialog.Plan` is non-null, call `_viewModel.ImportTallyAsync(dialog.Plan)`. Catch exceptions and show the existing error dialog `"Could not import Tally XML"`.
- `CompanyLibraryViewModel.ImportTallyAsync`: compute path with `ComputeBookPath(plan.Options.BookName)`, create parent directory, build `BookSettings` from `plan.Options`, call `_shell.ImportTallyBookAsync`.
- `ShellViewModel.ImportTallyBookAsync`: call `_library.CreateFromTallyAsync`, set `IsNewlyCreated = true`, and `SwapSessionAsync` just like `CreateBookAsync`.

- [ ] **Step 3: Build the app**

Run: `dotnet build src/TheBook.App/TheBook.App.csproj -c Release --nologo`
Expected: 0 warnings / 0 errors.

- [ ] **Step 4: Commit**

```bash
git add src/TheBook.App
git commit -m "feat: add Tally XML import to the company library"
```

---

### Task 5: Docs, full verification, and real-sample smoke check

**Files:**
- Modify: `README.md`
- Create: `docs/testing/tally-xml-import-checklist.md`
- Modify (if counts/status need it): `README.md`

- [ ] **Step 1: Update README and checklist**

Document the two-file Tally export workflow and Company Library import, including skipped non-accounting vouchers, opening difference handling, and the fact that inventory/bill/GST detail is collapsed to ledger amounts. Add a manual checklist covering: pick files, review dialog, errors on malformed/unbalanced files, successful new book, existing book untouched, failed import cleanup, branding unchanged, and the sample export expectations:
`30 Tally groups + Opening Difference group`, `94 ledgers + Difference in Opening Balance ledger`, `1 Opening voucher`, `399 imported vouchers`, `337 skipped vouchers` (including 26 optional).

- [ ] **Step 2: Run full solution tests**

Run: `dotnet test TheBook.sln --nologo`
Expected: all tests pass.

- [ ] **Step 3: Run clean Release build**

Run: `dotnet build src/TheBook.App/TheBook.App.csproj -c Release --nologo`
Expected: 0 warnings / 0 errors.

- [ ] **Step 4: Smoke-check with the official Tally demo export**

Using the full local `TallyPrime_Demo` export kept in temp (not committed): create a temp book through the new importer path and verify:
- accounts/groups counts and opening difference match the sample expectations above;
- Opening voucher dated one day before the demo start date;
- imported voucher counts by mapped type and skip counts;
- Day Book, Trial Balance, and a ledger with a multipart voucher render;
- existing books and app branding untouched.

- [ ] **Step 5: Commit**

```bash
git add README.md docs/testing/tally-xml-import-checklist.md
git commit -m "docs: document Tally XML import"
```
