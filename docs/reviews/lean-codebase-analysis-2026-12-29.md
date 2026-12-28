# Lean Codebase Analysis — The Book

- **Date:** 2026-12-29
- **Branch:** `t3/critical-leanness-analysis-of-the-book` (base commit `9d4f0f3`)
- **Scope:** Full read-only audit of `src/` (7 projects, 230 files, 40,026 lines) and `tests/` (4 projects, 78 files, 14,124 lines)
- **Hard constraints honored:** No user-facing options, features, layouts, accounting invariants, or meaningful test coverage removed. Docs-only; no source, test, or `docs/ROADMAP.md` edits.

---

## Executive Verdict (One Page)

**Bottom line:** *The Book* is **not** a bloated codebase. For an offline WinUI 3 double-entry accounting app with Tally XML round-tripping, a flow engine, PDF/XLSX/CSV/JSON reporting, two full layouts (Utharam + Familiar Gateway/Dashboard), an OpenAI-compatible agent console, and a stdio MCP server, **40,026 lines of source** (~33,006 approx. code lines) and **14,124 lines of tests** is reasonably tight. There is **no hidden 30–40% fat layer** waiting to be deleted without cutting features.

That said, recent feature velocity (Tally import/export, Settings/BookSettings split, Dashboard/Home/Gateway, Ratios, Agent console/MCP) left **predictable copy-paste seams**—especially inside `TheBook.App` (58.2% of `src`) and `TheBook.Data.Tests` (41.0% of `tests`).

### Realistic Leanness Ranges (behavior-preserving)

| Scenario | `src/` Reduction (base: 40,026 LOC) | `tests/` Reduction (base: 14,124 LOC) | Combined (base: 54,150 LOC) | Verdict |
|---|---:|---:|---:|---|
| **Conservative** (dead code + verbatim duplication) | 800–1,400 LOC (**2.0%–3.5%**) | 800–1,200 LOC (**5.7%–8.5%**) | 1,600–2,600 LOC (**3.0%–4.8%**) | Do all of it. Zero architectural risk. |
| **Moderate** (recommended target: Tier 1 + Tier 2) | **1,600–2,400 LOC (4.0%–6.0%)** | **1,500–2,200 LOC (10.6%–15.6%)** | **3,100–4,600 LOC (5.7%–8.5%)** | **Sweet spot.** Cuts real duplication and makes future features cheaper. |
| **Aggressive** (incl. Tier 3 XAML/dialog/schema compression) | 2,800–4,200 LOC (**7.0%–10.5%**) | 2,400–3,200 LOC (**17.0%–22.7%**) | 5,200–7,400 LOC (**9.6%–13.7%**) | Diminishing returns; higher churn and risk of harming readability. |

### What Is Genuinely Worth Doing
1. **Fix the half-finished splits first:** Remove duplicated `BackupAsync` / `BuildTallyExportPlanAsync` / `ExportTallyAsync` delegates left in `SettingsViewModel`, delete obsolete `PlaceholderPage`, and decide whether `DebugTreeTablePage` still earns its keep.
2. **Eliminate verbatim micro-duplication across layers:** 6× `factor *= 10m` loops, 6× `FormatMinor`/`FormatMoney` wrappers, verbatim `NormalizeName`/`TrimToNull` between the two Tally planners, 3× `TryDelete` + atomic JSON store boilerplate across `AppSettingsStore`/`AgentSettingsStore`/`ReportPreferencesStore`, and duplicated `Pair`/`Balance` helpers between `ReportFormatting` and `ReportDocumentBuilder` (which also hides a latent `MagnitudeNumber` sign bug).
3. **Collapse the 3-way report boilerplate:** `TrialBalance`, `ProfitAndLoss`, and `BalanceSheet` repeat identical code-behind hooks, `TreeTable` expansion/persistence wiring, 12 copy-pasted `Export*Async` methods, and two near-identical stack-based tree builders.
4. **Extract thin shared helpers for paired screens:** `HomeViewModel` vs `DashboardViewModel` (balance badge, FY label, recent entry rows), `FlowDesignerViewModel` vs `FlowLauncherViewModel` (identical preview records + mapping loop), and `ShellPage`'s three parallel navigation tag switch statements.
5. **Shrink Tally test setup bloat:** `TallyExportXmlWriterTests.cs` averages **109.4 lines/test** (766 lines for 7 tests). A shared Tally test-book builder removes repetitive seeding without losing a single assertion.

### What Is **Not** Worth the Churn
- Rewriting `TallyXmlImportPlanner.cs` (1,097 LOC) or `TallyExportPlanner.cs` (1,072 LOC) to chase small line counts—their bulk is genuine Tally domain validation and mapping rules. Only extract shared helpers (`NormalizeName`, `TrimToNull`, `Pow10`, `FormatMinor`, `VoucherLabel`).
- Turning `RatioAnalysisService.cs` (679 LOC) into a reflective/dynamic formula engine—explicit methods keep accounting formulas auditable and readable.
- Touching the 45 WinUI system accent override keys in `Dark.xaml` / `Light.xaml`—they look "unreferenced" to static search, but they are required Utharam emerald guardrails.
- Compressing `TheBook.Contracts` (45 LOC) *just* to reduce project count—it's tiny, though it has no active polymorphic consumers today (flagged candidly below).
- Flattening `HomePage.xaml` / `DashboardPage.xaml` / `GatewayPage.xaml` or removing dual-layout chrome—those are deliberate product features.

### Key Surprise / Honest Criticism
- **The single biggest maintenance risk isn't line count—it's *divergent drift* across parallel copies:** `BalanceSheetViewModel` never inherited from `ReportViewModelBase`, `SettingsViewModel` kept backup/Tally delegates after `BookSettingsViewModel` was created, `ReportDocumentBuilder.MagnitudeNumber` silently returns signed values instead of `Math.Abs`, `ShellPage.xaml.cs` keeps three separate destination-tag switch maps, and `"DebugTree"` is mapped unconditionally in `ResolveDestination` even though its rail entry is `#if DEBUG`.

---

## 1. Codebase Measurements (Reproducible Baseline)

### 1.1 File Counts & LOC by Project

All counts exclude `bin/`, `obj/`, `.git/`, `TestResults/`, `.vs/`, `packages/`, and `node_modules/`. Only `.cs`, `.xaml`, and `.sql` files are included.

| Bucket | Ext | Files | Physical Lines | Non-Blank | Comment-Only Lines | Approx. Code Lines | % of `src` / `tests` |
|---|---|---:|---:|---:|---:|---:|---:|
| `src\TheBook.App` | `.cs` | 72 | 17,551 | 15,031 | 960 | 14,071 | 43.8% |
| `src\TheBook.App` | `.xaml` | 37 | 5,742 | 5,440 | 65 | 5,375 | 14.3% |
| `src\TheBook.Data` | `.cs` | 34 | 7,645 | 6,693 | 381 | 6,312 | 19.1% |
| `src\TheBook.Data` | `.sql` | 1 | 92 | 85 | 0 | 85 | 0.2% |
| `src\TheBook.Core` | `.cs` | 45 | 3,444 | 2,984 | 363 | 2,621 | 8.6% |
| `src\TheBook.Reports` | `.cs` | 26 | 3,220 | 2,797 | 216 | 2,581 | 8.0% |
| `src\TheBook.Agent` | `.cs` | 11 | 1,861 | 1,688 | 104 | 1,584 | 4.6% |
| `src\TheBook.Mcp` | `.cs` | 2 | 426 | 375 | 19 | 356 | 1.1% |
| `src\TheBook.Contracts` | `.cs` | 2 | 45 | 35 | 14 | 21 | 0.1% |
| **`src` Subtotal** | **all** | **230** | **40,026** | **35,128** | **2,122** | **33,006** | **100.0%** |
| `tests\TheBook.Data.Tests` | `.cs` | 28 | 5,793 | 5,065 | 36 | 5,029 | 41.0% |
| `tests\TheBook.Core.Tests` | `.cs` | 28 | 3,381 | 2,853 | 49 | 2,804 | 23.9% |
| `tests\TheBook.Reports.Tests` | `.cs` | 16 | 3,193 | 2,807 | 23 | 2,784 | 22.6% |
| `tests\TheBook.Agent.Tests` | `.cs` | 6 | 1,757 | 1,517 | 11 | 1,506 | 12.4% |
| **`tests` Subtotal** | **`.cs`** | **78** | **14,124** | **12,242** | **119** | **12,123** | **100.0%** |
| **Grand Total** | **all** | **308** | **54,150** | **47,370** | **2,241** | **45,129** | — |

- **XAML vs C# split in `src/`:** C# is **34,192 lines (85.4%)**, XAML is **5,742 lines (14.3%)**, SQL is **92 lines (0.2%)**.
- **Test inventory:** 478 `[Fact]`, 42 `[Theory]`, 212 `[InlineData]`.
- **Files > 500 lines:** **21 total** (13 in `src`, 8 in `tests`).

### 1.2 `src\TheBook.App` Internal Breakdown

| Folder | Ext | Files | Lines |
|---|---|---:|---:|
| `(root)` | `.cs` | 3 | 228 |
| `(root)` | `.xaml` | 2 | 30 |
| `Controls` | `.cs` | 5 | 1,451 |
| `Controls` | `.xaml` | 5 | 228 |
| `Services` | `.cs` | 8 | 878 |
| `Themes` | `.xaml` | 4 | 301 |
| `ViewModels` | `.cs` | 24 | 8,337 |
| `Views` (incl. `Dialogs`) | `.cs` | 32 | 6,657 |
| `Views` (incl. `Dialogs`) | `.xaml` | 26 | 5,183 |

### 1.3 All Files > 500 Lines (13 `src`, 8 `tests`)

| Lines | Ext | File | Assessment |
|---:|---|---|---|
| 1,097 | `.cs` | `src\TheBook.Data\ImportExport\Tally\TallyXmlImportPlanner.cs` | Mostly legitimate domain logic; extract shared helpers w/ ExportPlanner |
| 1,083 | `.cs` | `tests\TheBook.Data.Tests\TallyXmlImportPlannerTests.cs` | 19 tests (57.0 lines/test); repetitive XML/plan setup |
| 1,072 | `.cs` | `src\TheBook.Data\ImportExport\Tally\TallyExportPlanner.cs` | Mostly legitimate domain logic; extract shared helpers w/ ImportPlanner |
| 1,054 | `.cs` | `src\TheBook.App\Views\ShellPage.xaml.cs` | God-shell: nav maps, palette builder, dialogs, accelerators, theme, layout switch |
| 954 | `.cs` | `src\TheBook.App\ViewModels\FlowDesignerViewModel.cs` | Contains 3 row classes + preview records duplicated with Launcher |
| 898 | `.cs` | `tests\TheBook.Data.Tests\TallyExportPlannerTests.cs` | 14 tests (64.1 lines/test); repetitive book seeding |
| 833 | `.cs` | `src\TheBook.App\ViewModels\FlowLauncherViewModel.cs` | Duplicates preview records, mapping loop, and `FormatMinor` |
| 766 | `.cs` | `tests\TheBook.Data.Tests\TallyExportXmlWriterTests.cs` | **Worst test bloat:** 7 tests (**109.4 lines/test**) |
| 748 | `.cs` | `src\TheBook.App\ViewModels\ManualJournalViewModel.cs` | Complex draft editor; modest helper reuse (`FormatMinor`) |
| 728 | `.cs` | `src\TheBook.Agent\BookToolHost.cs` | Clear 9-tool dispatch; repeated response envelope boilerplate |
| 719 | `.cs` | `src\TheBook.App\Controls\TreeTable.xaml.cs` | Custom virtualized keyboard-first tree grid; keep intact |
| 679 | `.cs` | `src\TheBook.Reports\RatioAnalysisService.cs` | Very readable explicit ratios; minor `ToMajor` dup + metadata boilerplate |
| 652 | `.cs` | `tests\TheBook.Reports.Tests\RatioAnalysisTests.cs` | 11 tests (59.3 lines/test); repetitive report fixture construction |
| 605 | `.cs` | `src\TheBook.App\ViewModels\VoucherDetailViewModel.cs` | Reversal/edit/audit view model; modest `FormatMinor` dup |
| 563 | `.cs` | `tests\TheBook.Data.Tests\TallyXmlImporterTests.cs` | 10 tests (56.3 lines/test); repetitive temp-book & XML setup |
| 543 | `.xaml` | `src\TheBook.App\Views\HomePage.xaml` | Largest XAML file; intentional Utharam sheet layout |
| 542 | `.cs` | `tests\TheBook.Core.Tests\Audit\ReviewScanTests.cs` | **Tight:** 32 tests (16.9 lines/test) — benchmark for good density |
| 539 | `.cs` | `tests\TheBook.Agent.Tests\OpenAiAgentClientTests.cs` | 17 tests (31.7 lines/test); inline HTTP/temp setup |
| 539 | `.cs` | `tests\TheBook.Agent.Tests\BookToolHostTests.cs` | 18 tests (29.9 lines/test) |
| 529 | `.cs` | `src\TheBook.Agent\OpenAiAgentClient.cs` | Clean self-contained HTTP + tool loop |
| 504 | `.xaml` | `src\TheBook.App\Views\FlowDesignerPage.xaml` | Large form layout; candidate for row `DataTemplate` polish only |

---

## 2. Concrete Leanness Opportunities (Evidence-Backed)

Kind legend: `DEAD` dead/obsolete code · `DUP` duplication · `ABS` over-abstraction / unused interface · `CON` consolidation · `BLOAT` boilerplate/verbosity · `TEST` test duplication.

### 2.1 Tier 1 — Safe Mechanical Cleanup & Verbatim Duplication (Quick Wins)

| # | Kind | Location(s) | What to Change | Est. LOC Saved | Risk | Effort | Verification |
|---:|---|---|---|---:|---|---|---|
| 1 | `DEAD` | `src\TheBook.App\Views\PlaceholderPage.xaml` (25) + `.xaml.cs` (32), `ShellPage.xaml.cs:333` | Remove obsolete M0 placeholder page ("used for Flows, Daybook, Ledger, Reports, and Settings until their milestones land" — all have landed). Route unknown tags to `Home` or fail fast in DEBUG. | 55–60 | Low | Trivial | Build App; grep `PlaceholderPage` = 0 |
| 2 | `DEAD` | `src\TheBook.App\Views\DebugTreeTablePage.xaml` (30) + `.xaml.cs` (94), `ShellPage.xaml.cs:38-46,308,332` | Confirm whether M0 synthetic 1,000-row spike is still needed. Note: `ResolveDestination` line 332 maps `"DebugTree"` unconditionally even though the rail item is `#if DEBUG`. Either remove or guard all 3 refs with `#if DEBUG`. | 120–130 (if removed) | Low | Trivial | Build Debug & Release App |
| 3 | `DEAD` | `src\TheBook.App\Themes\Tokens.xaml` | Remove unused keys with 0 consumers: `TheBook.Spacing.S`, `TheBook.Spacing.L`, `TheBook.TitleFontSize`. Review single-use `TheBook.Spacing.XS` (`BookSettingsPage.xaml`), `TheBook.SectionFontSize` & `TheBook.HintFontSize` (`FlowLauncherPage.xaml`). | 3–10 | Very Low | Trivial | Build App; verify visual pages |
| 4 | `DUP` | `src\TheBook.App\ViewModels\SettingsViewModel.cs:81-110`, `ShellPage.xaml.cs:701,720` | Remove leftover `BackupAsync`, `BuildTallyExportPlanAsync`, `ExportTallyAsync` delegates (comment admits they remain only because palette calls `SettingsViewModel`). Point `ShellPage` palette actions at `BookSettingsViewModel` (or a shared thin service). | 30–40 | Low | Small | Test Alt+G Backup & Tally XML export paths |
| 5 | `DUP` | `src\TheBook.Core\Money.cs:46`, `OpeningBalanceAmount.cs:37`, `TallyExportPlanner.cs:982`, `TallyXmlImportPlanner.cs:964`, `CsvFormatting.cs:26`, `RatioAnalysisService.cs:600` | Six separate `factor *= 10m` loops (plus `RatioAnalysisService.ToMajor` re-implementing `Money.ToMajor()`). Expose `Money.ScaleFactor(int)` (or `internal`/`public` helper in `TheBook.Core`) and reuse everywhere. | 35–45 | Very Low | Trivial | All 4 test projects |
| 6 | `DUP` | `FlowDesignerViewModel.cs:902`, `FlowLauncherViewModel.cs:829`, `ManualJournalViewModel.cs:739`, `OpeningBalancesViewModel.cs:360`, `VoucherDetailViewModel.cs:603`, `TallyExportDialog.cs:302` | Six copies of `FormatMinor`/`FormatMoney` wrapping `new Money(...).Format(CultureInfo.CurrentCulture)`. Reuse `ReportFormatting.Amount` (or a nullable-settings overload). | 25–35 | Very Low | Trivial | Build App |
| 7 | `DUP` | `TallyXmlImportPlanner.cs:948-1017` vs `TallyExportPlanner.cs:896-990` | `NormalizeName` (33 lines) and `TrimToNull` (11 lines) are **byte-for-byte identical**. `Pow10`, `FormatMinor`/`FormatMinorDecimal`, and `VoucherLabel` also overlap. Extract internal `TallyText` / `TallyFormatting` helper in `TheBook.Data\ImportExport\Tally`. | 65–85 | Low | Small | `TheBook.Data.Tests` (all Tally tests) |
| 8 | `DUP` | `BackupService.cs:70`, `ReportPreferencesStore.cs:184`, `ShareService.cs:54`, `AppSettingsStore.cs` (148), `AgentSettingsStore.cs` (273), `ReportPreferencesStore.cs` (200) | Three JSON stores duplicate `SemaphoreSlim` + temp-file + `File.Move(..., overwrite: true)` + `TryDelete` + `JsonSerializerOptions`. Extract `internal sealed class JsonFileStore<T>` and a shared `TryDelete`. Also unify `AgentConsoleViewModel.CompactJson` (`:68`) & `McpProtocolServer.JsonOptions` (`:20`) with `AgentJson.Options` (`AgentJson.cs:8`). | 160–220 | Low | Small–Med | `TheBook.Data.Tests` + `TheBook.Agent.Tests` |
| 9 | `DUP` | `ReportFormatting.cs:15-33` vs `ReportDocumentBuilder.cs:238-257` | `Pair(...)` is identical in both files and `Balance(...)` is near-identical. Move shared formatter helpers into `TheBook.Reports` or `TheBook.Core` (note: **incidental bug found** — `ReportDocumentBuilder.MagnitudeNumber` at line 222 returns signed `minor` instead of `Math.Abs(minor)`, identical to `AmountNumber` at line 217; verify intended Excel sign before unifying). | 25–35 | Low | Small | `TheBook.Reports.Tests` |
| 10 | `DUP` | `BalanceSheetPage.xaml.cs` (150), `ProfitAndLossPage.xaml.cs` (134), `TrialBalancePage.xaml.cs` (143), `RatioAnalysisPage.xaml.cs:59-72` | Extract shared helpers for: `OnAllReportsClick` (**4×** identical), `OnExportAccelerator` (**3×** identical), `OnToggleExpandAllAccelerator` (**3×**), `RestoreRememberedAccount` (**3×**), and `NavigateToLedger`. | 120–160 | Low | Small | Build App + smoke-test TB/PL/BS/Ratios navigation & Ctrl+E |

**Tier 1 Subtotal (`src/`):** **~633–820 LOC (1.6%–2.0% of `src`)**

### 2.2 Tier 2 — Structural Consolidation (Best ROI Beyond Quick Wins)

| # | Kind | Location(s) | What to Change | Est. LOC Saved | Risk | Effort | Verification |
|---:|---|---|---|---:|---|---|---|
| 11 | `DUP` | `TrialBalanceViewModel.cs:245-375` (131), `BalanceSheetViewModel.cs:303-393` (91), `ProfitAndLossViewModel.cs:218-311` (94), `DaybookViewModel.cs:293-310`, `LedgerViewModel.cs:464-481` | **12 copy-pasted export methods** (`ExportCsvAsync`/`ExportExcelAsync`/`ExportPdfAsync`/`ExportJsonAsync`) share identical session checks, try/catch, suggested-filename formatting, and `ReportExport` calls. Extract a shared helper on `ReportViewModelBase` / `ReportExport`. | 220–290 | Low | Medium | Build App + manual CSV/XLSX/PDF/JSON export check |
| 12 | `CON` | `BalanceSheetViewModel.cs` (393), `ProfitAndLossViewModel.cs` (311), `TrialBalanceViewModel.cs` (376) | Add `TreeReportViewModelBase` (for `Roots`, `RowAccounts`, `TreeRowsChanged`, `ToggleGroup`, `SetAllExpanded`, `PersistExpansion`) and move `BalanceSheetViewModel` onto `ReportViewModelBase` so it stops duplicating `_suppressReload`, `_ready`, `_reloadGeneration`, `ErrorText`, `StatusText`, and `HasBook`. | 200–270 | Med | Medium | Build App + expansion persistence check |
| 13 | `DUP` | `HomeViewModel.cs` (304) vs `DashboardViewModel.cs` (322) | Both duplicate `UpdateBalanceState`, `FiscalYearTextFor`, `HomeRecentEntry` mapping loop, and 8+ shared badge/header observable properties. Extract a thin shared helper (`BookSnapshotHeader` / `BalanceStateFormatter`) while keeping both pages and layouts completely distinct. | 90–120 | Low | Small–Med | Build App + check Utharam Home & Familiar Dashboard |
| 14 | `DUP` | `FlowDesignerViewModel.cs:312-323,870-898` vs `FlowLauncherViewModel.cs:141-151,708-732` | `DesignerPreviewLine`/`DesignerPreviewVoucher` and `LauncherPreviewLine`/`LauncherPreviewVoucher` are **identical records**, and their preview-mapping loops duplicate each other. Merge into shared `FlowPreviewLine` / `FlowPreviewVoucher` + builder helper. | 75–105 | Low | Small | Build App + verify Flow Designer & Launcher preview |
| 15 | `DUP` | `FinancialStatementTreeBuilder.cs` (171) vs `TrialBalanceTreeBuilder.cs` (129) | Both implement the exact same ~60-line stack-based hierarchy builder (`_stack`, `_roots`, level-skip validation, `Attach`, `Materialize`, `TreeNode`). Extract one internal generic `ReportTreeBuilder.Build<TRow>(...)` parameterized by cell projection. | 75–95 | Low | Small | `TheBook.Reports.Tests` (`TrialBalanceTreeBuilderTests`, `BalanceSheetTests`, `ProfitAndLossTests`) |
| 16 | `DUP` | `DashboardService.cs:33-42` vs `RatioAnalysisService.cs` | The 3 totals-based ratios (`NetProfitPercent`, `DebtToEquity`, `ReturnOnEquityPercent`) are computed independently in both services (with slightly different guard rules: `== 0` in `DashboardService` vs `<= 0` in `RatioAnalysisService`!). Share a pure helper so Dashboard and Ratios never disagree on negative equity/revenue. | 30–50 | Low–Med | Small | `DashboardTests` + `RatioAnalysisTests` (verify negative-denominator semantics) |
| 17 | `CON` | `ShellPage.xaml.cs:294-335,663-685,741-754,956-1010` | Unify the 3 parallel destination tables (`RailTagForPage`, `ResolveDestination`, `DestinationLabel`) into one typed array/record table. Move `BuildPaletteCommandsAsync` and dialog builders (`ShowExitPromptAsync`, `ShowShortcutCheatSheetAsync`, `ShowMessageAsync`) out of `ShellPage` into focused helpers (`ShellPaletteBuilder`, `ShellDialogs`). | 120–180 | Med | Medium | Build App + full navigation/palette/shortcut smoke check |

**Tier 2 Subtotal (`src/`):** **~810–1,110 LOC (2.0%–2.8% of `src`)**

### 2.3 Tier 3 — Aggressive / Architectural Choices (Higher Churn, Lower Priority)

| # | Kind | Location(s) | What to Change | Est. LOC Saved | Risk | Effort | Notes |
|---:|---|---|---|---:|---|---|---|
| 18 | `ABS` | `src\TheBook.Contracts\` (2 files, 45 LOC), `CsvImportProvider.cs` (55) | **Zero call sites** consume `IReportRenderer<T>` or `IReportFileRenderer<T>` polymorphically—every caller does `new Csv*Renderer().Render(...)`. `IImportProvider` has 1 impl (`CsvImportProvider`), used solely as a `private static readonly` field inside `CsvImporter.cs:25`. Keep only if external plugin contracts are planned; otherwise fold `ReportRenderContext` into `TheBook.Reports` and inline `CsvImportProvider` into `CsvImporter`. | 35–65 | Low | Small | Low LOC win; purely removes unused indirection |
| 19 | `BLOAT` | `CreateBookDialog.cs` (140), `TallyExportDialog.cs` (304), `TallyImportDialog.cs` (282) | Three code-only C# dialogs (726 LOC) duplicate form-row layout and `BookSettings` validation (`_decimalsBox.Value is < 0 or > 4` appears verbatim in both `CreateBookDialog.cs:120` and `TallyImportDialog.cs:144`). Share a `BookSettingsFields` validator/control. | 180–280 | Med | Medium | App manual UI verification for all 3 dialogs |
| 20 | `BLOAT` | `ToolCatalog.cs` (275), `BookToolHost.cs` (728), `RatioAnalysisService.cs` (679) | In `ToolCatalog.cs`, the `from`/`to` JSON Schema block is copy-pasted **5 times**; in `BookToolHost.cs`, the `{ from, to, currency, decimalPlaces }` envelope repeats across handlers; in `RatioAnalysisService.cs`, repetitive `NeedsClassification`/`Unavailable` call boilerplate could use descriptors. | 220–340 | Med | Medium | `TheBook.Agent.Tests` + `RatioAnalysisTests` |
| 21 | `BLOAT` | `HomePage.xaml` (543), `FlowDesignerPage.xaml` (504), `VoucherDetailPage.xaml` (410), `FlowLauncherPage.xaml` (388), `DashboardPage.xaml` (333) | Factor repeated card/row/filter headers into shared `DataTemplate`s or styles. Preserve all visual layouts, spacing, and typography. | 400–700 | Med–High | Large | Visual regression check in Light & Dark, both layouts |

### 2.4 Test-Project Bloat & Consolidation (`tests/`, 14,124 LOC)

Test density varies hugely across the repo (average **27.2 lines per `[Fact]`/`[Theory]`** across 520 test methods, or 19.3 counting each `[InlineData]` row):

| File | Lines | Tests | Lines/Test | Why It's Heavy |
|---|---:|---:|---:|---|
| `tests\TheBook.Data.Tests\TallyExportXmlWriterTests.cs` | 766 | 7 | **109.4** | Inline `AddGroupAsync` / `AddLedgerAsync` / `PostAsync` setup repeated per test |
| `tests\TheBook.Data.Tests\TallyExportPlannerTests.cs` | 898 | 14 | **64.1** | Same starter-book & voucher setup duplicated in 14 tests |
| `tests\TheBook.Data.Tests\TallyXmlReaderTests.cs` | 312 | 5 | **62.4** | Large inline XML fixtures |
| `tests\TheBook.Reports.Tests\RatioAnalysisTests.cs` | 652 | 11 | **59.3** | Hand-built `BalanceSheetReport`/`ProfitAndLossReport` rows repeated |
| `tests\TheBook.Data.Tests\TallyXmlImportPlannerTests.cs` | 1,083 | 19 | **57.0** | Verbose XML record construction |
| `tests\TheBook.Data.Tests\TallyXmlImporterTests.cs` | 563 | 10 | **56.3** | Inline temp-dir + SQLite book setup (11 hits) |
| *Benchmark:* `tests\TheBook.Core.Tests\Audit\ReviewScanTests.cs` | 542 | 32 | **16.9** | Tight helpers + crisp assertions |

Six separate test-base/fixture files already exist across 4 projects (**584 LOC** total):
- `ToolTestBase.cs` (179), `FlowFixture.cs` (131), `FlowTestBase.cs` (104), `ReportTestBase.cs` (88), `BookTest.cs` (41), `PostingTestBase.cs` (41).

Yet inline `Path.GetTempPath` / `BookSession.CreateAsync` / `TempBook` setup still shows up heavily in `TallyExportXmlWriterTests` (25 hits), `TallyExportPlannerTests` (16), `OpenAiAgentClientTests` (14), `BackupShareTests` (12), `McpProtocolServerTests` (12), and `TallyXmlImporterTests` (11).

- **Action (`TEST`):** Extract a shared `TallyTestBookBuilder` for the 4 Tally test files, a `RatioTestReportBuilder` for `RatioAnalysisTests`, and verify `TempBook()`/`TempDirectory()` reuse across `Agent.Tests` and `Data.Tests`. **Keep every assertion and every edge case intact.**
- **Estimated test LOC reduction:** **800–1,200 LOC (conservative)**, **1,500–2,200 LOC (moderate)**, **2,400–3,200 LOC (aggressive)**.

---

## 3. "Do Not Touch" List (Looks Like Fat, Actually Load-Bearing)

1. **All 45 WinUI system accent override keys in `Dark.xaml` and `Light.xaml` (90 definitions total):** Static grep flags keys like `SystemAccentColor*`, `AccentFillColor*`, `AccentButton*`, `HyperlinkButton*`, `NavigationViewItem*`, `ListViewItem*`, and `TextControlBorderBrush*` as "0 references." They are consumed internally by WinUI control templates and are **mandatory Utharam emerald visual guardrails** preventing Windows blue fallbacks.
2. **Double-entry & immutability core (`PostingService.cs`, `VoucherValidator.cs`, `Money.cs`, `Migrations/001_initial.sql`, `MigrationRunner.cs`, `BookFileLock.cs`):** Every line here defends accounting invariants (integer minor units, zero-sum checks, `Int128` overflow safety in `VoucherValidator`, reversal-only edits, `.lock` single-writer guard, atomic SQLite backup verification in `BackupService.cs`).
3. **Dual-layout architecture (`LayoutProfile.cs`, `LayoutService.cs`, `FamiliarGatewayMenu.cs`, `FamiliarGatewayViewModel.cs`, `HomePage` vs `DashboardPage`, `GatewayPage`):** Looks like overlapping home screens, but Utharam and Familiar (Tally-style mnemonic Gateway + Dashboard) are distinct user-facing layouts. Share *logic*, never collapse the *screens*.
4. **`SettingsPage` / `BookSettingsPage` split:** Intentionally separates per-user `%LOCALAPPDATA%\TheBook\settings.json` state from `.ledger` book-scoped settings (including locked core properties after the first voucher). Only remove the leftover duplicated delegates inside `SettingsViewModel`.
5. **CSV formula neutralization & UTF-8 BOM encoding (`CsvFormatting.cs`):** Looks like extra wrapping around simple string building, but protects spreadsheet users from formula injection and broken `₹`/Unicode rendering in Excel.
6. **Agent read-only boundary (`BookToolHost.cs` opening `BookSession.OpenReadOnlyAsync` per call, `ToolArgs.cs` strict unknown-arg rejection, `OpenAiAgentClient.cs` key redaction & round cap):** Security/integrity guarantees; do not weaken for brevity.
7. **`TreeTable.xaml.cs` (719 LOC) & `INavigationGuard` / `IFocusLanding` / `IShortcutHints` / `IPeriodFocus`:** Keyboard-first navigation contracts across WinUI pages. Every interface has 4–20 real `src` references.
8. **All 520 invariant tests** (especially `CsvSafetyTests.cs`, `ReviewScanTests.cs`, `AuditNoteValidatorTests.cs`, `ReadOnlySessionTests.cs`, `TallyExportOpeningReversalTests.cs`, `VoucherValidatorTests.cs`, `ReversalTests.cs`): Refactor fixture *setup*, never delete test *cases*.
9. **`TheBook.App\Views\Converters.cs` (34 LOC):** All 3 converters (`BoolToVisibilityConverter`, `InverseBoolToVisibilityConverter`, `ExpandedToChevronConverter`) are actively referenced in XAML (low reference count ≠ dead).

---

## 4. Prioritized Refactoring Roadmap

### Phase 1 — Quick Wins (1–2 small PRs, ~630–820 `src` LOC + ~200 test LOC)
- Delete `PlaceholderPage` (+ confirm/gate `DebugTreeTablePage`).
- Prune 3 unused `Tokens.xaml` keys (`Spacing.S`, `Spacing.L`, `TitleFontSize`).
- Remove `SettingsViewModel` backup/Tally delegates and wire `ShellPage` palette actions to `BookSettingsViewModel`.
- Centralize `Money.ScaleFactor`, `ReportFormatting.Amount` (replacing 6× `FormatMinor`), and `TallyText`/`TallyFormatting` (`NormalizeName`, `TrimToNull`, `Pow10`, `FormatMinor`, `VoucherLabel`).
- Extract `JsonFileStore<T>` + `TryDelete` for the 3 JSON stores and reuse `AgentJson.Options`.
- Share `Pair`/`Balance` between `ReportFormatting` and `ReportDocumentBuilder` (explicitly decide on `MagnitudeNumber` sign behavior first).
- **Acceptance criteria:** Zero behavior/UI change; `dotnet test` passes across all 4 test projects; Debug + Release builds of `TheBook.App` succeed; Alt+G Backup & Tally XML export smoke-tested.

### Phase 2 — Report & ViewModel Consolidation (2–3 PRs, ~810–1,110 `src` LOC)
- Extract shared report export helper across `TrialBalance`, `BalanceSheet`, `ProfitAndLoss`, `Daybook`, and `Ledger` ViewModels.
- Extract shared `OnAllReportsClick` / `OnExportAccelerator` / `RestoreRememberedAccount` report-page helper.
- Introduce `TreeReportViewModelBase` and move `BalanceSheetViewModel` onto `ReportViewModelBase`.
- Merge `FinancialStatementTreeBuilder` and `TrialBalanceTreeBuilder` onto one internal stack-based tree builder.
- Share `FlowPreviewLine`/`FlowPreviewVoucher` + builder between `FlowDesignerViewModel` and `FlowLauncherViewModel`.
- Share `BalanceState`/FY label/recent-entry helpers between `HomeViewModel` and `DashboardViewModel`, and share the 3 ratio formulas between `DashboardService` and `RatioAnalysisService`.
- Unify `ShellPage`'s 3 destination tables and extract `ShellPaletteBuilder` / `ShellDialogs`.
- **Acceptance criteria:** Both Utharam and Familiar layouts behave identically; report tree expansion persistence and CSV/XLSX/PDF/JSON exports verified; `dotnet test` passes with zero lost assertions.

### Phase 3 — Test Setup Cleanup (1–2 PRs, ~1,500–2,200 `tests` LOC)
- Add `TallyTestBookBuilder` for `TallyExportXmlWriterTests`, `TallyExportPlannerTests`, `TallyXmlImporterTests`, `TallyXmlImportPlannerTests`.
- Add `RatioTestReportBuilder` for `RatioAnalysisTests`.
- Reuse `BookTest` / temp-dir fixtures across remaining tests.
- **Acceptance criteria:** Same `[Fact]`/`[Theory]`/`[InlineData]` count (≥ 478 / 42 / 212) and all 4 test suites green.

### Phase 4 — Optional (Only If Desired)
- Decide fate of `TheBook.Contracts` / `IImportProvider`.
- Extract shared `BookSettingsFields` validator for `CreateBookDialog`, `TallyImportDialog`, and `BookSettingsViewModel`.
- Factor `ToolCatalog.cs` repeated date schema fragment and `BookToolHost.cs` response envelope helper.
- Opportunistically trim repeated XAML card/filter headers only when already touching those pages.

### Recommended Verification Suite After Each Phase
```powershell
dotnet test TheBook.sln
dotnet build src\TheBook.App\TheBook.App.csproj -c Debug
dotnet build src\TheBook.App\TheBook.App.csproj -c Release
```
(No GUI automation or Tally launch required for Phases 1 & 3; run a quick manual smoke check for Phase 2 navigation, report exports, and Alt+G commands.)

---

## 5. Exact Measurement Commands Used

All metrics in Section 1 can be reproduced from the repository root with Windows PowerShell 5.1:

```powershell
# 1. File counts, physical lines, non-blank, comment-only, and approx code lines
$root = (Get-Location).Path
$files = Get-ChildItem -Path $root\src, $root\tests -Recurse -File | Where-Object {
  $_.FullName -notmatch '\\(\.git|bin|obj|TestResults|\.vs)\\' -and $_.Extension -in '.cs','.xaml','.sql'
}
$rows = foreach ($f in $files) {
  $rel = $f.FullName.Substring($root.Length + 1)
  $parts = $rel -split '\\'
  $bucket = "$($parts[0])\$($parts[1])"
  $lines = Get-Content -LiteralPath $f.FullName
  $nonBlank = ($lines | Where-Object { $_ -match '\S' }).Count
  $comments = if ($f.Extension -eq '.cs') { ($lines | Where-Object { $_ -match '^\s*//' }).Count }
              elseif ($f.Extension -eq '.xaml') { ($lines | Where-Object { $_ -match '^\s*<!--' }).Count }
              else { ($lines | Where-Object { $_ -match '^\s*--' }).Count }
  [PSCustomObject]@{ Bucket = $bucket; Ext = $f.Extension; Lines = $lines.Count; NonBlank = $nonBlank; Comments = $comments; ApproxCode = ($nonBlank - $comments); Rel = $rel }
}
$rows | Group-Object Bucket, Ext | ForEach-Object {
  [PSCustomObject]@{
    Group = $_.Name; Files = $_.Count
    Lines = ($_.Group | Measure-Object Lines -Sum).Sum
    NonBlank = ($_.Group | Measure-Object NonBlank -Sum).Sum
    Comments = ($_.Group | Measure-Object Comments -Sum).Sum
    ApproxCode = ($_.Group | Measure-Object ApproxCode -Sum).Sum
  }
} | Sort-Object Group | Format-Table -AutoSize

# 2. Largest files (> 500 lines)
$rows | Where-Object { $_.Lines -gt 500 } | Sort-Object Lines -Descending | Format-Table Lines, Ext, Rel -AutoSize

# 3. Duplicated helper probes
$src = Get-ChildItem "$root\src" -Recurse -File -Filter *.cs | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' }
$src | Select-String -Pattern 'factor \*= 10|Math\.Pow\(10'
$src | Select-String -Pattern 'TryDelete\('
$src | Select-String -Pattern 'new JsonSerializerOptions|JsonSerializerOptions\s+\w+\s*='
$src | Select-String -Pattern 'FormatMinor\(|FormatMoney\('

# 4. Test density probe
$testFiles = Get-ChildItem "$root\tests" -Recurse -File -Filter *.cs | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' }
"Fact=$((($testFiles | Select-String '^\s*\[Fact').Count)) Theory=$((($testFiles | Select-String '^\s*\[Theory').Count)) InlineData=$((($testFiles | Select-String '^\s*\[InlineData').Count))"
$testFiles | Sort-Object { (Get-Content $_.FullName).Count } -Descending | Select-Object -First 10 | ForEach-Object {
  $lines = (Get-Content $_.FullName).Count
  $t = (Select-String -Path $_.FullName -Pattern '^\s*\[(Fact|Theory)').Count
  "{0,4} lines  {1,3} tests  ({2:N1} lines/test)  {3}" -f $lines, $t, $(if($t -gt 0){$lines/$t}else{0}), $_.FullName.Substring($root.Length+1)
}
```
