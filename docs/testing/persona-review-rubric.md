# The Book — Pre-Release Persona Review Rubric

**Purpose.** A practical, three-persona pre-release review rubric for The Book
(WinUI 3, .NET 10, SQLite, Utharam emerald branding). One reviewer plays each
persona, works the checklist against a fresh build, records pass/fail per item,
captures evidence, and the team completes the sign-off table. The release ships
only with **zero open blocking items**.

**Scope.** Reviews the release per `docs/ROADMAP.md` (P1-1…P1-10; this rubric is
P1-11) plus the Familiar Layout F1 interaction shell. Grounded in `src/`,
`README.md`, and `docs/ROADMAP.md` — no behavior is asserted that isn't
implemented or roadmap-planned.

**How to use.** Check out the release build, run `dotnet build` and
`dotnet test`, then work each persona's list on a fresh book (delete test
`.ledger` files and `%LOCALAPPDATA%\TheBook\settings.json` first). Mark every
item `Pass`, `Fail`, or `N/A (not in scope this release)`. Attach evidence
(refs, logs, screenshots, SQL output) next to failures.

## Severities

| Severity | Meaning |
|---|---|
| **Blocking** | Release cannot ship with this open. Must be fixed and re-verified. |
| **Non-blocking** | Should be fixed; release may ship with it logged as a known issue. |

## Release scope note

Implemented in `src/` (verify live): zero-sum integer posting
(`amount_minor`, debit negative / credit positive), `VoucherValidator`,
`PostingService` (`BEGIN IMMEDIATE` / `Serializable`, rollback on failure),
mirror reversals (`REV-YYYY-####`, original flagged `is_reversed`), `SmartDateBox`,
inline `AccountComboPicker`, keyboard-operable `TreeTable`, TB/P&L/BS drill-down,
Tally XML import/export, SQLite backup API, JSON export, CSV export, Light/Dark/System
themes persisted in `%LOCALAPPDATA%\TheBook\settings.json`, one `.ledger` file per book.

Also implemented in `src/` (verify live): CSV formula-injection neutralization and
UTF-8 BOM on `.csv` exports (P1-7); actionable short-side voucher variance message
(P1-8); report correctness bundle (synthetic Balance Sheet rows route to P&L or
ignore, `Ctrl+E` export, empty error collapse, totals footer alignment, persisted
`Alt+F1` expand/collapse) (P1-6); pure `TheBook.Core.Audit` helpers for
`ATT-YYYY-####` numbering, audit-note validation and Review-scan heuristics;
Familiar Layout F1 (per-user layout toggle in Settings → Appearance, `LayoutService`
/ `LayoutProfile`, familiar Gateway home, layout-aware shortcut sheet/footer in
Utharam styling).

Roadmap-planned, **not yet in `src/`** (verify spec/inspection only until shipped):
audit notes/attestations persistence and UI (`audit_notes`, no ledger impact),
audit event log (`audit_events`), on-demand Review scan UI, closed-period
`lock_date`, Familiar feature normalization (F8/F9 Sales/Purchase entry, `F11`
Features, `F12` Configure, Forex, cost centres, bill-by-bill). Items drawn from
these are marked **‡**.

---

## 1. Accountant — books and figures

Blocking unless noted.

- [ ] **Zero-sum posting.** Every posted voucher's lines sum to exactly 0 minor
  units (debit negative, credit positive).
  - Pass: no voucher has a non-zero line sum; `VoucherValidator` rejects
    `< 2 lines`, zero-amount lines, unknown/inactive/group accounts, and
    non-zero sums before any write.
  - Verify: unit tests (`TheBook.Core.Tests` — `VoucherValidator`,
    `PostingService`); build; SQL probe
    `SELECT voucher_id, SUM(amount_minor) FROM voucher_lines GROUP BY voucher_id HAVING SUM(amount_minor) <> 0;` returns no rows.
  - Evidence: test names/results + SQL output.

- [ ] **Posted vouchers immutable.** No `UPDATE`/`DELETE` of posted
  `vouchers`/`voucher_lines`; correction is a mirror reversal only.
  - Pass: code inspection shows no write path mutating posted lines; reversal
    inserts a new `REV-` voucher with negated lines and marks the original
    `is_reversed = 1`; a reversal cannot be reversed, and an already-reversed
    voucher refuses.
  - Verify: inspection of `PostingService.ReverseAsync` +
    `VoucherRepository`; live smoke: post a voucher, reverse it, confirm TB net
    unchanged and reversal number sequence `REV-YYYY-####`.
  - Evidence: code refs + before/after reversal Trial Balance totals.

- [ ] **Reversal behavior (dates and sequence).** Reversal dated on or after
  books start date; reversal of opening voucher allowed only via the opening
  flow; single reversal per voucher enforced (partial unique index
  `ux_vouchers_reversal`).
  - Pass: `ReverseAsync` rejects pre-start dates, double reversals, and
    `long.MinValue` lines with clear messages.
  - Verify: unit tests matrix + live smoke on each rejection case.
  - Evidence: error messages captured.

- [ ] **Reports tie out.** Trial Balance Debit total = Credit total; P&L net
  income bridges to Balance Sheet equity; Daybook = Ledger = TB for the same
  period; CSV export matches the on-screen tree exactly.
  - Pass: no row mis-sums; synthetic earnings rows route to P&L or are ignored,
    never open a bogus Ledger.
  - Verify: unit tests (`TheBook.Reports.Tests`); live smoke CSV diff vs screen
    for TB/P&L/BS on the same period.
  - Evidence: report totals + CSV diff result.

- [ ] **Period / date semantics.** Opening voucher dated exactly
  `BooksStartDate − 1`, numbered `OP-…`, narrated "Opening balances"; no
  non-opening voucher dated before `BooksStartDate`; report windows show
  formatted dates, never raw `0001-01-01` / `9999-12-31` sentinels ("All
  Time" prints as "All dates").
  - Pass: `VoucherValidator` opening/date rules hold; report status text clean
    in Light and Dark.
  - Verify: unit tests + live smoke on `OpeningBalancesPage`, `DaybookPage`,
    `TrialBalancePage`.
  - Evidence: screen text per page.

- [ ] **Audit notes do not affect figures ‡.** `audit_notes` has no
  `journal_lines`; TB/P&L/BS read `voucher_lines` only; adding an audit note
  changes no report total; notes appear on Ledger timeline / voucher view /
  Daybook (Notes filter) / Settings Audit Log.
  - Pass: report totals identical before/after adding a note.
  - Verify: schema inspection (`audit_notes` has no amount/line columns);
    report-service unit tests; live smoke add note → refresh reports → totals
    unchanged.
  - Evidence: schema excerpt + before/after totals.

- [ ] **Import / export integrity.** Tally XML import creates a new book only
  (existing books untouched), review dialog shows voucher counts/types and skip
  reasons, TB balances after import; CSV account/opening import is atomic (all
  or nothing, unbalanced refused); JSON export is byte-identical across runs;
  export never overwrites an existing target file.
  - Pass: review-dialog counts match the imported book; `TallyPrime_Demo`
    expectations per `docs/testing/tally-xml-import-checklist.md` and
    `tally-xml-export-checklist.md`.
  - Verify: those checklists + unit tests (`JsonExporter`, import validators);
    live smoke two byte-compare JSON exports.
  - Evidence: review dialog values + `fc` / file hash of two exports.

- [ ] **Backup / restore.** Settings → Backup saves a `.ledger` copy while the
  book is open; the copy opens with the same book name, accounts, and vouchers;
  destination differs from source; no `.lock` left behind.
  - Pass: backup round-trip preserves book contents.
  - Verify: live smoke (`docs/testing/release-checklist.md` §7) + open backup
    from Company Library.
  - Evidence: opened backup copy contents.

Non-blocking:

- [ ] **Actionable variance message.** Unbalanced voucher names magnitude and
  short side, e.g. "Credits are short by 1,000.00 — add to a Credit line or
  reduce Debit." (roadmap P1-8).
  - Verify: `VoucherValidator`/`ManualJournalViewModel` message tests + live
    smoke post attempt.
  - Evidence: message text.

---

## 2. Code Guardian — code and data

Blocking unless noted.

- [ ] **Layering / invariants.** `TheBook.Core` = pure domain
  (`VoucherValidator`, `FiscalYear`, `VoucherNumbering`, `Int128` minor-unit
  math — no floating-point money), no UI or SQLite references. `TheBook.Data` =
  SQLite access + atomic `PostingService`. `TheBook.Reports` = read-only
  services. `TheBook.App` = UI only, no business math.
  - Pass: project references flow Core ← Data ← Reports/App; Core has no
    `Microsoft.Data.Sqlite` or WinUI references; no `Math.Round`/float money in
    Core or Data.
  - Verify: project-file reference inspection; grep `Microsoft.Data.Sqlite` and
    `WinUI` in `TheBook.Core` (expect none); grep `double`/`decimal` money math
    in Core/Data.
  - Evidence: project reference list + grep output (none).

- [ ] **Transactions / atomicity.** Every write path runs inside a single
  `BEGIN IMMEDIATE` (`Serializable`) transaction: validate → allocate number →
  insert → commit; validation happens before the write transaction opens; any
  `SqliteException` rolls back and returns a translated error, no partial
  writes (e.g. read-only target folder leaves no partial `.ledger`).
  - Pass: `PostingService` (manual, opening, flow, import-in-transaction) all
    commit/rollback together; `PostImportedInTransactionAsync` leaves caller to
    commit/rollback and writes nothing on validation failure.
  - Verify: code inspection of `PostingService`; live smoke: point backup/import
    at a read-only folder → error dialog, no partial file.
  - Evidence: code refs + error dialog text.

- [ ] **SQL / migrations / backward compatibility.** Schema changes are
  additive migrations; old `report-preferences.json` / `settings.json` shapes
  are tolerated with defaults; opening a book written by a newer app version is
  refused or handled gracefully, never silently corrupted.
  - Pass: migration files exist for each schema version; preferences reader
    falls back to defaults for missing keys.
  - Verify: inspection of migration/preferences code; live smoke read old
    preferences JSON with a missing key.
  - Evidence: migration file list + preferences defaults.

- [ ] **Input validation.** All entry points validate (manual journal, opening
  balances, flow, Tally/CSV import): account exists and is posting-active,
  dates valid and within bounds, amounts finite/in range, every voucher sums to
  zero. CSV formula-injection neutralization (`= + - @ \t \r` cell starts) and
  UTF-8 BOM on `.csv` exports (P1-7, implemented).
  - Pass: `CsvFormatting` escapes formula triggers; BOM written so `₹` and
    non-ASCII open correctly in Excel.
  - Verify: unit tests (`CsvFormatting` escaping/BOM); live smoke export a
    narration beginning with `=` and inspect the file.
  - Evidence: test cases + exported file head/hex.

- [ ] **No mutation of posted data.** No parameterized or ad-hoc
  `UPDATE`/`DELETE` on posted vouchers except reversal flags set inside the
  same transaction as the reversal insert.
  - Pass: `VoucherRepository` exposes only insert + `SetReversedAsync` flip;
    reversals insert new rows, never edit originals.
  - Verify: code inspection of repository write methods.
  - Evidence: repository method list.

- [ ] **CSV / export safety.** Export dialog disables `Export` while errors
  exist, no folder chosen, or either target already exists; writer refuses and
  writes neither file; import of zero-byte / arbitrary XML / text-renamed-`.xml`
  is refused with a named error and creates no book.
  - Pass: existing-file protection verified; malformed import refused cleanly.
  - Verify: `tally-xml-export-checklist.md` + `tally-xml-import-checklist.md`;
    live smoke both.
  - Evidence: dialog states + error dialog.

- [ ] **Tests and build warnings.** `dotnet test TheBook.sln` — every test
  passes, none skipped without reason; `dotnet build TheBook.sln -c Release` —
  0 warnings, 0 errors; no test mutations left in `Venkateshwara Traders.ledger`;
  theme and report preferences restored after runs.
  - Verify: run both commands; record counts.
  - Evidence: test summary line + build log.

- [ ] **Error handling.** No raw exceptions or stack traces reach the UI;
  `SqliteException` caught and translated (`ux_vouchers_opening` /
  `ux_vouchers_reversal` → clear messages); WinUI `ContentDialog` only — no
  `window.alert`/`confirm` patterns.
  - Pass: every failure path shows an actionable message.
  - Verify: inspection of `PostingService.DatabaseError` + dialogs; live smoke
    failure cases.
  - Evidence: message samples.

- [ ] **No secrets / no network.** No connection strings with credentials, no
  API keys, no `http://` / `https://` calls in app code; offline, file-based
  only (books + state on local disk; backups are ordinary file copies).
  - Pass: grep for `http`, `apiKey`, `Secret`, `ConnectionString` returns only
  unrelated hits (e.g. documentation strings) or none.
  - Verify: grep `src/` and `tests/`.
  - Evidence: grep output.

Non-blocking:

- [ ] **Closed-period `lock_date` guard ‡.** Blocks posting/reversal on or
  before the lock date with a clear message; audit-note dates gated too (when
  shipped, roadmap P3-3).
  - Verify: `VoucherValidator` / `PostingService.ReverseAsync` inspection;
    live smoke post before lock date.

---

## 3. First-time User — clarity and safety

Blocking unless noted.

- [ ] **Onboarding and clarity.** First launch with no book shows an empty
  company library with a clear primary action ("Create book"); creating a book
  opens it directly on Home; book name / currency / decimal places / fiscal year
  start / books start date are labeled and editable before the first voucher,
  then locked after posting with an explanation.
  - Pass: no blank or unexplained panels; lock explanation visible post-first
  voucher.
  - Verify: live smoke fresh book → create → open → post first voucher → check
    Settings lock.
  - Evidence: steps taken + Settings screenshot/text.

- [ ] **Empty states.** Every empty screen has a plain-language hint ("what
  this screen is for") plus exactly one primary action: Daybook "Show All Time"
  / "Jump to latest FY", Chart of Accounts "Select an account", Flows "Design a
  flow". No hollow blank cards; no permanently visible empty red error box
  (`OpeningBalancesPage` error border bound to non-empty error text).
  - Pass: each page's empty state tested empty.
  - Verify: live smoke each page with no data + inspection of `Visibility`
    bindings.
  - Evidence: per-page empty-state note.

- [ ] **Keyboard discoverability (F1).** `F1` (or `?`) opens a themed shortcut
  cheat-sheet overlay listing global + active-page shortcuts, dismissible with
  `Esc`; `Alt+G`/`Ctrl+K` command palette; `F4`–F7 entry keys shown as hints;
  `F12` Configure on reports; shortcuts resolve through a central layout/
  shortcut service, not hard-coded per page.
  - Pass: pressing each documented key produces its action; F1 overlay appears
  and clears with `Esc`.
  - Verify: live smoke press `F1`, `Alt+G`, `F4`–`F7`, `F12`, `Ctrl+F`,
  `Ctrl+E`, `Alt+F2`, `[`/`]` where applicable.
  - Evidence: keys tested + results.

- [ ] **Focus restoration.** Entering a page lands focus on primary content,
  not the rail item; `Esc` from `VoucherDetailPage` returns focus to the exact
  Daybook/Ledger row and scroll offset; drill-down stack TB/P&L/BS → Ledger →
  Voucher → Ledger pops cleanly with `Esc`.
  - Pass: no focus dumped on the top-bar "New entry" button after navigation.
  - Verify: live smoke drill-down stack; `Esc` returns to prior row.
  - Evidence: navigation path + focus result.

- [ ] **Error copy is actionable.** Validation errors name what and where
  ("Line 2: pick an account", "Credits are short by 1,000.00") and appear when
  a row is touched or `Post` is attempted — never red error text on a blank,
  untouched form. Messages suggest the fix.
  - Pass: blank `ManualJournalPage` shows a neutral hint; unbalanced post shows
  the short-side message.
  - Verify: live smoke blank form + unbalanced post attempt.
  - Evidence: message text before and after.

- [ ] **Theme and contrast.** Light / Dark / System switch immediately and
  persist across restart (`settings.json`); Utharam emerald accents — no system
  blue on nav indicator, hyperlinks, `TextBox` focus underline, `ListView`
  selection pill, or dialog buttons; focus rings visible in both themes; the
  "Unbalanced" danger badge uses a proper foreground token on its background.
  - Pass: all three themes applied and persisted; book file contains no theme
  or UI state.
  - Verify: live smoke toggle themes, restart, re-open; inspect `Palette.xaml`
  / `App.xaml` accent overrides.
  - Evidence: theme results + palette refs.

- [ ] **Familiar Layout visual guardrail.** The Familiar toggle (Settings →
  Appearance) changes interaction only (keyboard rhythm, gateway home sheet,
  layout-aware footer/shortcut sheet; F4–F7 live — F8/F9/F11/F12 are planned F2
  and must not appear as dead keys), rendered entirely in Utharam visual
  language — no Tally blue/yellow chrome, colors, or density; switching layout
  changes no accounting data or reports.
  - Pass: Utharam emerald/paper surfaces and typography win in both layouts;
  reports byte-identical across layouts.
  - Verify: inspection of layout toggle + screenshots side by side; run same
  reports in both layouts and compare totals.
  - Evidence: toggle location + visual note + report comparison.

- [ ] **Data safety / undo clarity.** Exit prompt offers `Y`/`N` mnemonics;
  dirty draft prompts "Discard draft? (Y/N)" on `Esc`, Cancel, rail nav, and
  `F4`–`F7` (or `F4`–F7 switch type in place preserving lines); reversal
  communicates "cannot be undone — re-enter to correct"; backup is an ordinary
  file copy, no cloud/sync.
  - Pass: dialogs understood without training; destructive actions require
  confirmation.
  - Verify: live smoke dirty-draft `Esc` + exit + reversal.
  - Evidence: dialog texts captured.

---

## Final sign-off

Complete after all three personas finish. The release ships only with **zero
open blocking items** across all personas.

| Persona | Blocking open | Non-blocking open | Result | Reviewer | Date |
|---|---|---|---|---|---|
| Accountant | | | Pass / Fail | | |
| Code Guardian | | | Pass / Fail | | |
| First-time User | | | Pass / Fail | | |
| **Overall** | **0 required** | — | **Ship / Hold** | | |

**Release decision:** ____________________  **Date:** __________

---

## How to run verification

```powershell
dotnet build TheBook.sln -c Release
dotnet test TheBook.sln
# live smoke:
dotnet run --project src/TheBook.App/TheBook.App.csproj
```

House bar: build 0 warnings / 0 errors; all tests pass (record the count —
`tests/TheBook.Core.Tests`, `tests/TheBook.Data.Tests`,
`tests/TheBook.Reports.Tests`); run against a fresh book with
`%LOCALAPPDATA%\TheBook\settings.json` deleted first.

## Evidence to capture

Per failed item: check name, persona, severity, actual vs expected result,
steps to reproduce, code reference (`src/…cs:line`), and a screenshot or log
where the failure is visual. Store evidence next to this rubric in
`docs/testing/` (e.g. `persona-review-rubric-<date>-evidence/`) and reference
it in the sign-off table. Restore theme and report preferences after runs; do
not mutate `Venkateshwara Traders.ledger`.
