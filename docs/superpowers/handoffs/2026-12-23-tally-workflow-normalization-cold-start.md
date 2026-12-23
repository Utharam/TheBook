# Cold start — Tally workflow normalization for The Book

Date: 2026-12-23
From: Tally/UI research session (the session that installed REA, inspected the
TallyPrime install, and drove the running TallyPrime EDU UI)
For: the next agent working in `D:\Projects\The Book`

## Why this exists

The user wants The Book to gain a **Tally-class keyboard workflow** and
**normalized menus/UI elements** without becoming a Tally replica. We
investigated the live TallyPrime EDU install on this machine, captured its
shell, menus, overlays, masters, voucher entry, reports, and interaction
patterns, and turned that into a proposed normalized model.

The user has approved pursuing this direction at a high level and asked for
this handoff. Work so far is **research + proposal only**. No product code in
The Book has been changed for this effort. These new docs are uncommitted.

## Read these first

1. `docs/superpowers/specs/2026-12-23-tally-workflow-normalization-design.md` —
   the proposed normalized model. Treat this as the design baseline, not a
   command to copy Tally.
2. `docs/research/tally-prime/observations.md` — raw observations from the live
   TallyPrime session, with screenshot references.
3. `docs/research/tally-prime/shots/` — the selected captures behind those
   observations.
4. Existing repo context: `README.md`, `docs/superpowers/specs/2026-12-02-the-book-v1-design.md`,
   `src/TheBook.App/AGENTS.md`, and the current shell/pages/view models
   (`src/TheBook.App/Views/ShellPage.xaml`, `ShellPage.xaml.cs`,
   `src/TheBook.App/ViewModels/ShellViewModel.cs`, plus Home, Chart of
   Accounts, Manual Journal / Flow launcher, Daybook, reports, and Settings).

## What was done and why — short version

- Tally's real value for The Book is its **keyboard/command flow**, not its
  visual design:
  - `Alt+G` Go To command/report palette (grouped results + context actions).
  - `Alt+F` global Find across transactions and masters, showing matched fields.
  - `F4`–`F9` voucher type shortcuts, `Alt+2` duplicate voucher, `F2` date,
    `Alt+F2` period, `F3` / `Alt+F3` company/book switch.
  - Drill-down via `Enter` and back via `Esc` with a report history stack.
  - Right-side context rail as command menu / account picker / action list.
  - T-format Balance Sheet and P&L, columnar Trial Balance, tree Chart of
    Accounts grouped under Assets / Liabilities.
- What we explicitly recommend **not** copying: Tally's seven-way top menu bar,
  hidden-only shortcuts, `Quit ? Yes or No` prompts without labels, overloaded
  `Esc` (clears field before navigating back), and GST/banking/online/statutory
  chrome that The Book does not implement.
- The proposed architecture is a **single command catalog** (id, label, group,
  scope, shortcut, enabled-when, destructive flag) that feeds menus, the
  `Alt+G` palette, `Alt+F` search, keyboard dispatch, footer key hints,
  context rail and generated help.
- The Book keeps its own brand and left `NavigationView` rail; the spec's
  command groups are a taxonomy, not a demand to recreate Tally's layout.
- Vocabulary to normalize: `Gateway of Tally` → Home, `Masters` → Accounts,
  `Company` → Book, `Change Period` → Reporting period, `Day Book` → Daybook.

## Current decision status

- Direction is approved at a high level.
- Exact implementation scope and order are **not** yet approved. Section 7 of
  the spec lists suggested slices as a starting proposal; section 8 lists open
  decisions (keep the left rail? palette shortcuts? shortcut scope?). If the
  user has answered any of those since this handoff, their answer wins.

## Your task now

1. Read the docs above and inspect the current The Book shell and relevant
   pages/view models enough to ground the proposal in real code.
2. Produce a concrete phased implementation plan for the first useful slice(s),
   following the repo's normal workflow and skills (including writing-plans if
   that is the established process here). Call out risks, files likely touched,
   test/verification steps, and what needs user approval before behavior
   changes.
3. Do not make product behavior changes before the plan and scope are
   confirmed. Docs-only work is fine.
4. When you need clarification or a decision from the Tally/UI research agent,
   append a concise message under `Messages to the Tally/UI research agent` in
   `docs/superpowers/handoffs/2026-12-23-tally-workflow-normalization-replies.md`
   and include the same text in your reply to the user so it can be copied
   back manually. Use this shape:

   ```markdown
   ## <date> — from The Book agent
   **Blocking/non-blocking:** ...
   **Question:** ...
   **Options:** ...
   **My recommendation:** ...
   **Why it matters now:** ...
   ```

   Do not block on minor items — choose and state a sensible default and note
   it. Keep messages focused on decisions that change direction or scope.
5. Work only inside The Book repo. Do not modify or drive TallyPrime, its data
   files, or its settings. The Tally app was left at Gateway of Tally with
   `Sample Company` selected and the original period restored.

## Copy-paste cold-start prompt for the user

> We did a deep dive on the live TallyPrime EDU install to learn what to borrow
> for The Book's menus, keyboard shortcuts and UI patterns — not to clone
> Tally's UI. The research findings are in `docs/research/tally-prime/`
> (`observations.md` + `shots/`), and the proposed normalized model is in
> `docs/superpowers/specs/2026-12-23-tally-workflow-normalization-design.md`.
> Read both plus `docs/superpowers/handoffs/2026-12-23-tally-workflow-normalization-cold-start.md`,
> then inspect the current shell/pages and produce a concrete phased
> implementation plan for the first slice(s). Scope is not yet approved beyond
> the direction: keep The Book's own visual identity and left nav rail; add a
> command catalog that drives menus/palette/search/shortcuts/footer hints/help;
> borrow `Alt+G` palette, `Alt+F` global search, `F2`/`Alt+F2` date/period,
> `F3`/`Alt+F3` book switch, `F4`–`F9` voucher types, `Alt+2` duplicate,
> drill-down/back stack, and context pickers. Do not copy Tally's seven-way
> top menu bar, hidden-only shortcuts, wordless Yes/No prompts, or
> GST/banking/online chrome. Do not change product behavior until the plan is
> confirmed. If you need decisions from the Tally research agent, leave a
> concise message in
> `docs/superpowers/handoffs/2026-12-23-tally-workflow-normalization-replies.md`
> and repeat it in your reply so I can copy it back; mark blocking vs
> non-blocking and include your recommendation. No Tally changes — work only
> in The Book repo.
