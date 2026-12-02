# M0 Shell Checklist (manual)

Verified 2026-12-02 against `TheBook.App` (WinUI 3, Windows App SDK 2.7.0,
`WindowsPackageType=None`, `WindowsAppSDKSelfContained=true`), on
Windows 11 build 26100, using UI automation (WinApp CLI) and screenshots.
Repeat this list when the shell changes.

## Launch and shell

- [x] App launches with no crash and shows the standard system title bar
      (Minimize / Maximize / Close drawn by the system).
- [x] Command header below the title bar shows: app name ("The Book"),
      book/company name ("No book open" until a book is open), company
      switcher button, "Ctrl+K for commands" hint, theme toggle.
- [x] Left NavigationView rail shows: Flows, Daybook, Ledger, Reports,
      Chart of Accounts, Settings, and a footer "Debug: Tree table" item.
- [x] Placeholder pages open for each rail item; content frame is a single
      Frame; no TabView anywhere.

## Company library

- [x] "Create book" opens a dialog capturing name, currency, decimal places,
      fiscal year start month, and books start date, with a live file path
      preview under `Documents\The Book\<name>.ledger`.
- [x] Validation: empty name or currency cancels the close (error shown);
      decimals limited to 0–4; FY start month limited to 1–12.
- [x] Creating a book produces one `.ledger` file, switches the header book
      name, navigates to Flows, and records the book as recent.
- [x] Recent list persists across app restarts (`%LOCALAPPDATA%\TheBook\recent-books.json`).
- [x] Opening a recent book re-opens its session and keeps the list single-entry
      per book.
- [x] "Remove from recent" removes the entry from the list but does NOT delete
      the `.ledger` file (verified: store empty, file still on disk).

## Theme

- [x] Theme toggle cycles Light → Dark → System → Light; label shows current.
- [x] Light: warm paper background, ink text, jade accent.
- [x] Dark: deep charcoal background, warm off-white text, jade accent.
- [x] System follows the OS theme (default on launch).
- [x] Theme change updates the root, navigation rail, placeholder pages, and
      dialogs (create-book dialog, command palette dialog); on Windows 11 the
      title bar caption buttons follow too (customization supported). On
      Windows 10 the standard system title bar is left to the OS.
- [x] Accent text uses the deepened jade (`#1E6B4F` on paper light) so text
      contrast passes WCAG AA; jade fills pair with near-white text.

## Debug tree table (M0 spike)

- [x] Debug page behind the rail footer, not the production report UI.
- [x] 1,000 synthetic rows (20 groups × 7 subgroups × 6 leaves).
- [x] Sticky header: stays visible while scrolling, follows horizontal offset.
- [x] Shared column widths between header and rows (Account 180, Description *,
      Debit 110, Credit 110, Balance 130).
- [x] Numbers (Debit/Credit/Balance) right-aligned.
- [x] Group rows: chevron + bold label; chevron click and row click both toggle;
      expansion preserves vertical scroll position.
- [x] Virtualization: ListView + ItemsStackPanel; scrolling from top to
      Group 20 (the last row) is smooth; no lag on expand/collapse.
- [x] Keyboard focus visible on list rows and dialog buttons; text contrast
      passes WCAG AA in both themes (light ink on charcoal, ink on paper).

## Commands

- [x] Ctrl+K opens the command palette placeholder dialog.
