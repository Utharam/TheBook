# Keyboard and Go To Palette — Manual Checklist

Manual verification for The Book's Go to command palette and typed-entry keys.
Record the date, build, and book used when the checklist is run.

## Go to palette

- [ ] The header shows the Go to trigger, and the footer hints show the palette keys (`Alt+G`, `Ctrl+K`).
- [ ] The footer hints are visible with no book open, and the header trigger does not overlap the book name at 1024 and 1280 widths.
- [ ] `Alt+G` opens the Go to palette from Home, a report, and the New entry page.
- [ ] `Ctrl+K` opens the same palette.
- [ ] Clicking the header Go to trigger opens the same palette.
- [ ] Live search: `bs` puts Balance Sheet first, `p&l` puts Profit & Loss first, `coa` puts Chart of Accounts first, and `day book` puts Daybook first.
- [ ] `Enter` opens the highlighted command.
- [ ] `Esc` closes the palette and opens nothing.
- [ ] A query with no matches shows the empty state and executes nothing.
- [ ] With no book open, only the commands that do not require a book appear (Company library and Settings); book-dependent commands are absent.

## Typed entry keys

- [ ] `F7` opens New entry with Journal selected.
- [ ] `F6` opens New entry with Receipt selected.
- [ ] `F5` opens New entry with Payment selected.
- [ ] `F4` opens New entry with Contra selected.
- [ ] The entry type selector on the New entry page shows the type chosen by each key.

## Posting and numbering

- [ ] A balanced Journal entry posts with a `JV-…` number.
- [ ] A balanced Receipt entry posts with an `RV-…` number.
- [ ] A balanced Payment entry posts with a `PV-…` number.
- [ ] A balanced Contra entry posts with a `CV-…` number.
- [ ] Each posted entry shows the matching type and number in the Daybook and on its voucher detail.

## Dialog guard and existing keys

- [ ] With the account picker open on New entry, `Alt+G` / `Ctrl+K` does not open a second dialog; the picker keeps `Esc`.
- [ ] With the Exit / Stay prompt open on Home, `Alt+G` / `Ctrl+K` does not open a second dialog.
- [ ] `Esc` goes back one screen; on the book home it opens the Exit / Stay prompt.
- [ ] `Ctrl+F` focuses the Ledger account search, and `Esc` clears the search first.
- [ ] `Enter` still activates the focused or selected row, and in account search picks the first match.

## Themes and screenshots

- [ ] Capture the palette, header trigger, and footer hints in the light theme.
- [ ] Capture the palette, header trigger, and footer hints in the dark theme.
- [ ] In both themes the hints are readable and focus uses The Book's existing Utharam emerald styling.

## Build and test

```powershell
dotnet build TheBook.sln
dotnet test TheBook.sln
dotnet run --project src/TheBook.App/TheBook.App.csproj
```

- [ ] Build succeeds with 0 errors.
- [ ] Test run passes.
