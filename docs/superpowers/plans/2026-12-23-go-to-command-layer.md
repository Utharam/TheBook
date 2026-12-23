# Go To Command Layer (Tally Workflow Slice 1) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add one command catalog and a searchable Go To palette (`Alt+G` / `Ctrl+K`) that launches the reports, screens and entry actions The Book already has, with visible keyboard hints and no Tally visual clone.

**Architecture:** A pure command model in `TheBook.Core` holds identities, labels, groups, keywords, availability and navigation targets. An app-layer dispatcher maps those identities to existing `ShellViewModel` routes. A `CommandPaletteDialog` presents grouped, live-filtered results; `ShellPage` owns the header trigger, global shortcuts and footer hint bar. No new search store, page or package is introduced.

**Tech Stack:** .NET 10, WinUI 3, CommunityToolkit.Mvvm, xUnit, `winapp` UI verification.

**Spec:** `docs/superpowers/specs/2026-12-23-tally-workflow-normalization-design.md`

**Status:** Proposed. No product behavior changes until this slice's scope is approved.

## Global Constraints

- Keep The Book's name, Utharam branding, emerald palette and left `NavigationView` rail. Tally color, yellow focus language and visual grading are explicitly out of scope (owner decision, 2026-12-23): use The Book's existing Utharam emerald focus visuals.
- Normalize vocabulary: Home, Book, Accounts / Chart of Accounts, Daybook, Reporting period. Avoid Gateway, Masters and Company in primary UI.
- Only bind commands that already exist. This slice does not add `F4`–`F9`, `F2`, `Alt+F2`, `F3`, `Alt+F3`, `Alt+F`, `Alt+2`, `F11` or `F12`.
- Current behavior must remain: posted vouchers are immutable, report math and export bytes do not change, Escape still backs out/prompts on Home, and dialogs own Escape.
- Keep the left rail as the primary navigation. The palette duplicates access, not replaces navigation.
- No new NuGet packages. No Tally files or settings are touched.
- Only commands that are available in the current state appear in the palette. No disabled dead ends.
- Use `C:\Program Files\dotnet\dotnet.exe` for build and test commands.

## Review Focus

| Failure mode / input | Expected behavior | Owning task |
|---|---|---|
| Palette opened with no book | Only Company library and Settings appear; book-dependent commands are absent | Task 1 (availability metadata), Task 4–5 runtime |
| Typing `bs`, `p&l`, `coa`, `day book`, `backup` with any case | Correct command is first; punctuation and aliases work | Task 1 |
| Palette opened while a dialog/exit prompt is open | No second dialog opens; current dialog keeps Escape | Task 4–5 runtime |
| Header at 1024–1280 width with a long book name | Trigger fits; no overlap; palette still reachable from footer/shortcut | Task 4–5 runtime |
| Duplicate IDs, targets or shortcuts in the catalog | Build/tests fail before UI sees them | Task 1 |

## File Structure

- `src/TheBook.Core/Commands/AppCommand.cs` — command enums and `AppCommand` / `GlobalShortcut` records.
- `src/TheBook.Core/Commands/CommandCatalog.cs` — the single list of command metadata, group names and global shortcuts.
- `src/TheBook.Core/Commands/CommandSearch.cs` — pure filtering and ranking.
- `tests/TheBook.Core.Tests/CommandCatalogTests.cs` — identity, target, availability and shortcut invariants.
- `tests/TheBook.Core.Tests/CommandSearchTests.cs` — aliases, case, punctuation, empty/no-match and ordering.
- `src/TheBook.App/Services/CommandDispatcher.cs` — availability and execution mapping to `ShellViewModel`.
- `src/TheBook.App/Views/Dialogs/CommandPaletteDialog.xaml(.cs)` — grouped, keyboard-first Go To dialog.
- `src/TheBook.App/Views/ShellPage.xaml(.cs)` — header trigger, `Alt+G` / `Ctrl+K`, footer hint bar, `CompanyLibrary` route.
- `src/TheBook.App/AppHost.cs` — register `CommandDispatcher`.
- `README.md` and `docs/testing/keyboard-palette-checklist.md` — user-facing keys and manual verification.

## Commands in Slice 1

| Group | Label | Target | Shortcut | Keywords |
|---|---|---|---|---|
| Book | Home | `Home` | — | home, gateway, start |
| Book | Company library | `CompanyLibrary` | — | books, companies, switch, open |
| Entries | New journal entry | `ManualJournal` | — | journal, entry, voucher, new |
| Entries | Flow launcher | `Flows` | — | flow, template, post |
| Reports | Balance Sheet | `BalanceSheet` | — | bs, balance, assets, liabilities, equity |
| Reports | Profit & Loss | `ProfitAndLoss` | — | p&l, pl, profit, loss, income |
| Reports | Trial Balance | `TrialBalance` | — | tb, trial, debit, credit |
| Reports | Daybook | `Daybook` | — | day book, daybook, vouchers |
| Reports | Ledger | `Ledger` | — | ledger, statement, account |
| Reports | All reports | `Reports` | — | reports, hub |
| Accounts | Chart of Accounts | `Accounts` | — | coa, accounts, masters, groups |
| Accounts | Opening Balances | `OpeningBalances` | — | opening, balances |
| Settings | Settings | `Settings` | — | preferences, theme, backup, import, export |

`Home`, `Company library` and `Settings` are the only commands available without a book; `Home` still requires a book because the page is book-specific. All other commands set `RequiresBook = true`.

Global shortcuts in the catalog: `Alt+G` → Go to, `Ctrl+K` → Commands (same palette).

## Task 1: Core command model, catalog and search

**Files:**
- Create: `src/TheBook.Core/Commands/AppCommand.cs`
- Create: `src/TheBook.Core/Commands/CommandCatalog.cs`
- Create: `src/TheBook.Core/Commands/CommandSearch.cs`
- Test: `tests/TheBook.Core.Tests/CommandCatalogTests.cs`
- Test: `tests/TheBook.Core.Tests/CommandSearchTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public enum CommandGroup { Book, Entries, Reports, Accounts, Settings }
  public enum CommandScope { Global, Home, Report, Entry, List, Picker, Modal }

  public sealed record AppCommand(
      string Id,
      string Label,
      string Description,
      CommandGroup Group,
      CommandScope Scope,
      string? Shortcut,
      IReadOnlyList<string> Keywords,
      bool RequiresBook,
      string Target);

  public sealed record GlobalShortcut(string Keys, string Label);

  public static class CommandCatalog
  {
      public static IReadOnlyList<AppCommand> All { get; }
      public static IReadOnlyList<GlobalShortcut> GlobalShortcuts { get; }
      public static string DisplayName(CommandGroup group);
  }

  public static class CommandSearch
  {
      public static IReadOnlyList<AppCommand> Filter(
          IReadOnlyList<AppCommand> commands,
          string? query);
  }
  ```
- Search ranks label exact/prefix first, then keyword exact/prefix, then label/keyword contains, then description contains; ties sort by group order (`Book, Entries, Reports, Accounts, Settings`) then label.
- Empty/whitespace query returns every command in group/label order.
- Keywords are case-insensitive; `p&l`, `pl`, `bs`, `coa`, `day book` must work.

- [ ] **Step 1: Write the failing catalog and search tests**

`CommandCatalogTests.cs`:
```csharp
using TheBook.Core.Commands;

public class CommandCatalogTests
{
    [Fact]
    public void Ids_are_unique()
    {
        Assert.Equal(CommandCatalog.All.Count, CommandCatalog.All.Select(c => c.Id).Distinct().Count());
    }

    [Fact]
    public void Labels_descriptions_and_keywords_are_present()
    {
        Assert.All(CommandCatalog.All, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Label));
            Assert.False(string.IsNullOrWhiteSpace(c.Description));
            Assert.NotEmpty(c.Keywords);
            Assert.False(string.IsNullOrWhiteSpace(c.Target));
        });
    }

    [Fact]
    public void Targets_are_known_shell_destinations()
    {
        var known = new[] { "Home", "CompanyLibrary", "ManualJournal", "Flows", "BalanceSheet",
            "ProfitAndLoss", "TrialBalance", "Daybook", "Ledger", "Reports", "Accounts",
            "OpeningBalances", "Settings" };
        Assert.All(CommandCatalog.All, c => Assert.Contains(c.Target, known));
    }

    [Fact]
    public void Global_shortcuts_cover_both_palette_keys()
    {
        Assert.Contains(CommandCatalog.GlobalShortcuts, s => s.Keys == "Alt+G");
        Assert.Contains(CommandCatalog.GlobalShortcuts, s => s.Keys == "Ctrl+K");
    }

    [Fact]
    public void Home_and_book_scoped_reports_require_a_book()
    {
        Assert.True(CommandCatalog.All.Single(c => c.Id == "book.home").RequiresBook);
        Assert.True(CommandCatalog.All.Single(c => c.Id == "report.balance-sheet").RequiresBook);
        Assert.False(CommandCatalog.All.Single(c => c.Id == "book.library").RequiresBook);
        Assert.False(CommandCatalog.All.Single(c => c.Id == "settings.settings").RequiresBook);
    }
}
```

`CommandSearchTests.cs`:
```csharp
using TheBook.Core.Commands;

public class CommandSearchTests
{
    [Theory]
    [InlineData("bs", "report.balance-sheet")]
    [InlineData("BS", "report.balance-sheet")]
    [InlineData("p&l", "report.profit-and-loss")]
    [InlineData("PL", "report.profit-and-loss")]
    [InlineData("coa", "accounts.chart")]
    [InlineData("day book", "report.daybook")]
    [InlineData("backup", "settings.settings")]
    [InlineData("journal", "entry.journal")]
    public void Alias_returns_the_expected_first_result(string query, string expectedId)
    {
        var results = CommandSearch.Filter(CommandCatalog.All, query);
        Assert.Equal(expectedId, results[0].Id);
    }

    [Fact]
    public void Empty_query_returns_every_command_in_group_order()
    {
        var results = CommandSearch.Filter(CommandCatalog.All, "  ");
        Assert.Equal(CommandCatalog.All.Count, results.Count);
        Assert.Equal("book.home", results[0].Id);
    }

    [Fact]
    public void No_match_returns_empty()
    {
        Assert.Empty(CommandSearch.Filter(CommandCatalog.All, "zzzz-no-such-command"));
    }
}
```

- [ ] **Step 2: Run the tests to confirm RED**

Run:
```powershell
& 'C:\Program Files\dotnet\dotnet.exe' test tests\TheBook.Core.Tests\TheBook.Core.Tests.csproj --filter "FullyQualifiedName~Command"
```
Expected: compile error for missing `TheBook.Core.Commands` types.

- [ ] **Step 3: Implement the command model, catalog and search**

Add the exact commands in the table above. Keep `Keywords` as arrays; use lower-case ASCII aliases plus natural words. `CommandCatalog.DisplayName` returns `Book`, `Entries`, `Reports`, `Accounts`, `Settings`. `GlobalShortcuts` is `[new("Alt+G", "Go to"), new("Ctrl+K", "Commands")]`.

`CommandSearch.Filter` normalizes query with `Trim().ToLowerInvariant()`; if empty, returns all commands sorted by `Group` then `Label`. For non-empty queries, score matches against label, keywords and description as specified. Never mutate the input.

- [ ] **Step 4: Run the tests to confirm GREEN**

Run the same filtered test command. Expected: all Command tests pass.

- [ ] **Step 5: Commit**

```powershell
git add src\TheBook.Core\Commands tests\TheBook.Core.Tests\CommandCatalogTests.cs tests\TheBook.Core.Tests\CommandSearchTests.cs
git commit -m "feat: add go-to command catalog and search"
```

## Task 2: App dispatcher and Company library route

**Files:**
- Create: `src/TheBook.App/Services/CommandDispatcher.cs`
- Modify: `src/TheBook.App/AppHost.cs` (register after `ShellViewModel`)
- Modify: `src/TheBook.App/Views/ShellPage.xaml.cs` (`ResolveDestination`, `OnCompanySwitcherClick`)

**Interfaces:**
- Consumes: `CommandCatalog`, `AppCommand`, `ShellViewModel` from Task 1.
- Produces:
  ```csharp
  public sealed class CommandDispatcher
  {
      public CommandDispatcher(ShellViewModel shell);
      public IReadOnlyList<AppCommand> AvailableCommands { get; }
      public bool CanExecute(AppCommand command);
      public void Execute(AppCommand command);
  }
  ```
- `AvailableCommands` is `CommandCatalog.All.Where(CanExecute).ToList()`.
- `CanExecute` is `!command.RequiresBook || shell.HasBook`.
- `Execute` maps `ManualJournal` to `shell.RequestManualJournal()` and every other target to `shell.RequestNavigation(command.Target)`. Guard with `CanExecute`.
- Add `"CompanyLibrary"` to `ShellPage.ResolveDestination` as `(typeof(CompanyLibraryPage), null)`. Change `OnCompanySwitcherClick` to `NavigateTo("CompanyLibrary")` so header and palette use the same path.

- [ ] **Step 1: Add the dispatcher and registration**
- [ ] **Step 2: Add the CompanyLibrary route and reuse it from the header**
- [ ] **Step 3: Build the app**

Run:
```powershell
& 'C:\Program Files\dotnet\dotnet.exe' build src\TheBook.App\TheBook.App.csproj -c Debug --nologo
```
Expected: build succeeds with 0 errors.

- [ ] **Step 4: Commit**

```powershell
git add src\TheBook.App\Services\CommandDispatcher.cs src\TheBook.App\AppHost.cs src\TheBook.App\Views\ShellPage.xaml.cs
git commit -m "feat: route go-to commands through the shell"
```

## Task 3: Command palette dialog

**Files:**
- Create: `src/TheBook.App/Views/Dialogs/CommandPaletteDialog.xaml`
- Create: `src/TheBook.App/Views/Dialogs/CommandPaletteDialog.xaml.cs`

**Interfaces:**
- Consumes: `AppCommand`, `CommandSearch`, `CommandCatalog.DisplayName`.
- Produces:
  ```csharp
  public sealed partial class CommandPaletteDialog : ContentDialog
  {
      public CommandPaletteDialog(IReadOnlyList<AppCommand> commands);
      public AppCommand? SelectedCommand { get; private set; }
  }
  ```

Requirements:
- ContentDialog title `Go to`, `CloseButtonText="Cancel"`, `MaxWidth="560"`.
- Search `TextBox` at top, placeholder `Type a report, screen, or action…`; focus it on `Opened` and select its text.
- A grouped `ListView` using a `CollectionViewSource` with `IsSourceGrouped=true`; group header shows `CommandCatalog.DisplayName(group)`. Row shows `Label`, `Description`, and optional `Shortcut` hint.
- Type filters live through `CommandSearch.Filter(_commands, query)`. Regroup results in group order; select and scroll to the first result. No results shows a quiet `No commands match.` line and hides selection.
- `Enter` executes the selected command; `Down` from search moves focus to the list; `Enter` on the list executes; double-click/`ItemClick` executes. Set `SelectedCommand`, then call `Hide()`. Mark key events handled so a ContentDialog default button cannot intercept Enter.
- `Esc` closes via ContentDialog, leaving `SelectedCommand` null. Do not execute on Escape.
- Do not mutate the command list. Empty/whitespace query shows all commands.

Suggested XAML skeleton:
```xml
<ContentDialog x:Class="TheBook_App.Views.Dialogs.CommandPaletteDialog"
               Title="Go to" CloseButtonText="Cancel" MaxWidth="560">
    <StackPanel MinWidth="480" Spacing="10">
        <TextBox x:Name="SearchBox" PlaceholderText="Type a report, screen, or action…"
                 TextChanged="OnSearchTextChanged" KeyDown="OnSearchBoxKeyDown" />
        <TextBlock x:Name="EmptyText" Text="No commands match." Visibility="Collapsed"
                   Style="{StaticResource TheBook.HintTextBlockStyle}" />
        <ListView x:Name="CommandList" Height="360" SelectionMode="Single"
                  IsItemClickEnabled="True" ItemClick="OnItemClick" KeyDown="OnListKeyDown">
            <ListView.GroupStyle>
                <GroupStyle>
                    <GroupStyle.HeaderTemplate>
                        <DataTemplate>
                            <TextBlock Text="{Binding Name}" FontWeight="SemiBold" />
                        </DataTemplate>
                    </GroupStyle.HeaderTemplate>
                </GroupStyle>
            </ListView.GroupStyle>
            <ListView.ItemTemplate>
                <DataTemplate>
                    <Grid ColumnSpacing="12">
                        <Grid.ColumnDefinitions>
                            <ColumnDefinition Width="*" />
                            <ColumnDefinition Width="Auto" />
                        </Grid.ColumnDefinitions>
                        <StackPanel>
                            <TextBlock Text="{Binding Label}" FontWeight="SemiBold" />
                            <TextBlock Text="{Binding Description}"
                                       Style="{StaticResource TheBook.HintTextBlockStyle}" />
                        </StackPanel>
                        <TextBlock Grid.Column="1" Text="{Binding Shortcut}" VerticalAlignment="Center" />
                    </Grid>
                </DataTemplate>
            </ListView.ItemTemplate>
        </ListView>
    </StackPanel>
</ContentDialog>
```

- [ ] **Step 1: Build the dialog and grouping model**
- [ ] **Step 2: Wire live filtering and keyboard execution**
- [ ] **Step 3: Build the app**

Run the Debug build command. Expected: 0 errors.

- [ ] **Step 4: Commit**

```powershell
git add src\TheBook.App\Views\Dialogs\CommandPaletteDialog.xaml src\TheBook.App\Views\Dialogs\CommandPaletteDialog.xaml.cs
git commit -m "feat: add command palette dialog"
```

## Task 4: Shell trigger, shortcuts and footer hints

**Files:**
- Modify: `src/TheBook.App/Views/ShellPage.xaml`
- Modify: `src/TheBook.App/Views/ShellPage.xaml.cs`

**Interfaces:**
- Consumes: `CommandDispatcher`, `CommandPaletteDialog`, `CommandCatalog.GlobalShortcuts`.
- Produces: header `CommandPaletteButton`; `Alt+G` and `Ctrl+K` accelerators; footer `FooterHintsText`; `OpenCommandPaletteAsync()`.

Requirements:
- Add `CommandPaletteButton` in the header column 3 (the column freed by the removed hint). Content: search icon + `Go to…`; tooltip `Go to a report or action (Alt+G)`. Click calls `OnCommandPaletteClick`.
- Add `Page.KeyboardAccelerators` for `Alt+G` and `Ctrl+K`, both invoking `OnCommandPaletteAccelerator`. `Alt+G` is the visible key; `Ctrl+K` is the alias.
- Add a third shell grid row for the footer hint bar, outside the NavigationView. A thin top rule, `SurfaceBrush` background, `FooterHintsText` small mono text built from `CommandCatalog.GlobalShortcuts` (for example `Alt+G  Go to    Ctrl+K  Commands`). It must stay visible with no book.
- Shell resolves `CommandDispatcher` from `AppHost.Services`. Add `_commandPaletteOpen`.
- `OpenCommandPaletteAsync`: if `_commandPaletteOpen` or `_exitDialogOpen` or any open `ContentDialog` popup exists, return. Show `new CommandPaletteDialog(_dispatcher.AvailableCommands) { XamlRoot = XamlRoot }`; after close, if `SelectedCommand` is set, call `_dispatcher.Execute(command)`. Always clear `_commandPaletteOpen` in `finally`.
- Extract the existing popup check from `OnShellKeyDown` into `private bool HasOpenContentDialog()` and use it from both Escape and palette opening, so `Alt+G` cannot open behind the account picker or exit prompt.
- Preserve Escape behavior: `OnShellKeyDown` still returns when a dialog is open; Home still prompts Exit/Stay; no new global capture of typing keys.
- If `Alt+G` does not reach WinUI on this Windows build, stop and report the exact behavior; do not silently ship only `Ctrl+K`.

- [ ] **Step 1: Add the header trigger and accelerator declarations**
- [ ] **Step 2: Add the footer bar and shortcut text**
- [ ] **Step 3: Add the palette open/execute flow and dialog guard**
- [ ] **Step 4: Verify palette opening with and without a book**
- [ ] **Step 5: Build the app**

Run the Debug build command. Expected: 0 errors.

- [ ] **Step 6: Commit**

```powershell
git add src\TheBook.App\Views\ShellPage.xaml src\TheBook.App\Views\ShellPage.xaml.cs
git commit -m "feat: add go-to trigger, shortcuts and hints"
```

## Task 5: Verification and documentation

**Files:**
- Modify: `README.md` (Keyboard section)
- Create: `docs/testing/keyboard-palette-checklist.md`
- Test: existing suites plus runtime checks.

Checklist to record:
- [ ] `Alt+G` opens Go To from Home, a report and Manual Journal; `Ctrl+K` opens the same dialog.
- [ ] Palette search: `bs` → Balance Sheet; `p&l` → Profit & Loss; `coa` → Chart of Accounts; `day book` → Daybook; no match shows empty state.
- [ ] Enter opens the highlighted command; Esc closes and executes nothing; repeated Enter does not open two dialogs.
- [ ] Header `Go to…` opens the palette; footer hint is visible; no header overlap at 1024 and 1280 widths.
- [ ] With no book: only Company library and Settings appear; book commands are absent.
- [ ] Palette while the account picker or Exit prompt is open does not open a second dialog.
- [ ] Existing Escape/back, Enter selection, Ctrl+F Ledger search, report export and manual journal flows still work.
- [ ] Full suite: `dotnet test TheBook.sln`; app build: `dotnet build src\TheBook.App\TheBook.App.csproj -c Debug`; both clean.
- [ ] Capture light and dark screenshots of the palette, header trigger and footer.

- [ ] **Step 1: Add README keyboard bullets for `Alt+G` and `Ctrl+K`**
- [ ] **Step 2: Write the manual checklist**
- [ ] **Step 3: Run full tests and Debug build**
- [ ] **Step 4: Run the runtime checklist with `winapp`**
- [ ] **Step 5: Commit**

```powershell
git add README.md docs\testing\keyboard-palette-checklist.md
git commit -m "docs: document go-to keyboard workflow"
```

## Next slices (not in this plan)

These need their own plans and approval before implementation:

1. **Direct typed entries (owner-approved scope, next after Slice 1)** — Journal, Receipt, Payment and Contra. **Memorandum is out**; Sales/Purchase remain flow templates for now. Existing `PostingService` already accepts all four types and numbers them JV/RV/PV/CV; no new posting rules or ledger schema are needed. The slice is mostly UI and shortcut plumbing:
   - Add a type selector (Journal, Receipt, Payment, Contra) to `ManualJournalPage`, defaulting to Journal; keep the balanced line editor.
   - Post with the selected `VoucherType`; keep the current duplicate path, which duplicates as Journal.
   - Add palette commands and `F7`/`F6`/`F5`/`F4` for Journal/Receipt/Payment/Contra. `F8`/`F9` Sales/Purchase and Memorandum stay unbound.
   - Rename the header/page action from `Manual journal` to `New entry` when the selector is in place; Home's `Write an entry` still opens Journal by default.
   - Verify posting, numbering, reversal, and the entry picker for each type; add/extend tests for the four prefixes and rendered/created types.
2. **Global search (`Alt+F`)** — new bounded search over the current book's vouchers and accounts, grouped Transactions/Accounts/Reports results with matched-field labels, navigation to voucher detail and Ledger account. Current book only; book switch is separate. New query service and tests; no change to report math.
3. **Keyboard help + book switch** — help generated from the catalog; `F3` to Company Library or a recent-book switcher. Do not bind `Alt+F3` file-open until an open-file path exists.
4. **Reporting period (`F2` / `Alt+F2`)** — requires a product decision: The Book currently persists filters per report; Tally treats period as global context. Do not introduce a global period as a side effect of a shortcut. Decide per-report vs shared period first; then implement the chip/modal.
5. **Lists, pickers and context rail** — keyboard selection in Chart of Accounts/Daybook, context picker rail, and search/filter parity.
6. **T-format reports** — a visual report redesign for Balance Sheet/P&L; separate design approval. The current single-column reports are tested and should not be replaced in the keyboard slice.

## Approval Gates

1. Approve Slice 1 scope (command catalog + Go To palette + header trigger + global shortcuts + footer hints; existing navigation actions only).
2. `F4`–`F7` typed entries are owner-approved for Slice 2; `F8`/`F9` (Sales/Purchase), Memorandum, `F2`/`Alt+F2`, `F3`, `Alt+F` and `Alt+2` remain out of Slice 1.
3. Confirm later search scope is current book only.
4. After approval, choose execution: subagent-driven (recommended for a UI shell change with independent tests) or native in-session.

Tally color/focus is not an open question: The Book's Utharam emerald palette and focus visuals stay.

## Self-Review

- **Spec coverage:** Slice 1 covers command catalog (§3), palette (§4.2), header trigger/footer hints (§2), and global keyboard entry points (§5). It intentionally excludes global search (§4.2 `Alt+F`), date/period/book switchers (§5), entry surface (§4.4/§6), lists/pickers (§4.3), T-format reports (§4.5) and help (§5/§7); those are named next slices.
- **Type consistency:** `AppCommand.Target` values are the strings in the table; `ShellPage.ResolveDestination` gains exactly `CompanyLibrary`; all other targets already exist. `CommandSearch.Filter` and `CommandCatalog.All` types match the dialog/dispatcher signatures.
- **Brand/behavior:** No product behavior is changed by this plan document. The plan keeps the left rail, existing report math/exports and current Escape ownership. The Utharam emerald palette and focus visuals are fixed; Tally color/focus is out of scope by owner decision.
- **Open questions:** None blocking Slice 1. `F4`–`F7` typed entries are owner-approved for Slice 2; Memorandum is out; Sales/Purchase (`F8`/`F9`) and the reporting-period model remain later decisions.
