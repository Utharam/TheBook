# Familiar Gateway, Dashboard, Book Settings & Agent/MCP — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Turn Familiar layout into a real Tally-style mnemonic Gateway with a graceful Dashboard and Ratio Analysis, move all book-scoped options into Book Settings, and add an in-app API agent console (`Ctrl+K`) plus a read-only MCP server.

**Architecture:** Keep one accounting core and one report layer. Add pure report services in `TheBook.Reports` (ratios/dashboard), a familiar menu model + Gateway page in `TheBook.App`, a dedicated `BookSettingsPage`, and new `TheBook.Agent` (shared read-only tools) + `TheBook.Mcp` (stdio JSON-RPC) projects. All UI uses existing Utharam emerald/paper tokens — never Tally colours or chrome.

**Tech Stack:** .NET 10, WinUI 3, SQLite/Dapper, CommunityToolkit.Mvvm, xUnit, System.Text.Json, stdio JSON-RPC (MCP).

**Spec:** `docs/design/familiar-layout-2026-12-29.md`, `docs/design/familiar-gateway-2026-12-29.md` (Gemini design doc), `docs/ROADMAP.md`.

## Global Constraints

- Utharam visual language only in every layout; never copy Tally blue/yellow chrome, density or look.
- Posted vouchers remain immutable; agent/MCP v1 is strictly read-only (no posting, no mutation).
- No inventory module, no Banking in the Gateway, no statutory/GST screens; Custom Reports is greyed out.
- Existing accounting logic and report figures must not change.
- Each task runs in its own worktree, commits, and reports SHA + exact test/build results.

## Decisions taken (2026-12-29, no user blocking questions)

### Familiar Gateway (Tally muscle-memory map, Utharam skin)

Root panel (`Gateway of The Book`):

- **MASTERS**: `C` Create → Chart of Accounts (create intent), `A` Alter → Chart of Accounts, `CH`art of Accounts (`H`) → Chart of Accounts
- **TRANSACTIONS**: `V` Vouchers → new entry (Manual journal draft, `F4`–`F7` switch types in place), Day Boo`K` (`K`) → Daybook
- **REPORTS**: `B` Balance Sheet, `P` Profit & Loss A/c, `R` Ratio Analysis, `D` Display More Reports, Dashb`O`ard (`O`) → Dashboard
- **`Q`uit** → shell exit prompt
- **Banking omitted**; **no UTILITIES section** in The Book v1.

`D` → **Display More Reports** panel (title/panel sits on top of the previous path, like Tally's stacked panel):

- **ACCOUNTING**: `T` Trial Balance, `D` Day Book, `A` Account Books
- **CUSTOM REPORTS**: `C` Custom Reports — greyed out, disabled placeholder (`Personalized Reports` coming later)
- **`Q`uit** → back to Gateway

`A` → **Account Books** panel:

- **SUMMARY**: `L` Ledger (opens Ledger screen with account search), `B` Cash/Bank Book(s) (mapped to Ledger for v1 if no filter; listed as available only when implemented)
- **REGISTERS**: map the available voucher types to Daybook type filter when supported (`ConTra`, `Payment`, `Receipt`, `Sales`, `Purchase`, `Journal` registers); omit `Debit Note`, `Credit Note`, `Voucher Clarification` for now.
- **`Q`uit** → back to Display More Reports.

Interaction rules:

- Mnemonic letters are rendered **bold** (and case-emphasised exactly as Tally: `CHart of Accounts`, `Day BooK`, `DashbOard`), using Utharam ink/emerald accent.
- Letter keys are case-insensitive and only active when no text input has focus and no Ctrl/Alt modifier is held.
- `Esc` pops one panel in the chain; on root Gateway, `Esc`/`Q` opens the shell exit prompt.
- Arrow keys move the visible selection; `Enter` activates it — the mouse also works.
- The **F1 shortcut sheet** and footer hints list the Familiar mnemonic map.
- `F4`–`F7` remain global voucher keys. `F8`/`F9`/`F11`/`F12` stay planned F2 metadata (not dead accelerators).

### Dashboard & landing

- New `DashboardPage` in **Familiar** layout is the **default landing screen when a book opens** and when `Home`/`Alt+1` is chosen.
- Utharam `HomePage` stays as today (its old Familiar grouped sheet is removed/retired).
- Dashboard cards (no inventory):
  - book header (name, period/as-of, balance badge)
  - financial snapshot: Assets, Liabilities, Equity; Revenue, Expenses, Net Profit
  - 6-month Revenue/Expenses trend (simple Utharam bars, no chart dependency)
  - top 5 ledgers by closing balance
  - ratios snapshot (3 available ratios; link to full Ratio Analysis)
  - recent entries (latest 5) with drill-down to voucher
- `O` on Gateway opens Dashboard; `Esc` on Dashboard goes back to Gateway (shell back stack).

### Ratio Analysis — graceful, transparent

- New `RatioAnalysisService` in `TheBook.Reports` returns ordered `RatioItem` cards. Each has Title, ValueText or unavailable state, Formula, Explanation and a status/reason. Never show meaningless `0.00 : 1` walls.
- Always computable from report totals: **Net Profit %**, **Expense Ratio (%)**, **Debt-to-Equity** (Total Liabilities / Equity), **Return on Equity %** (Net Profit / Equity). Unavailable when denominator is zero → shows "Not available — <reason>".
- Classification-dependent ratios are computed only when the book's chart exposes recognizable Tally-like groups/ancestors: **Current Ratio** (Current Assets / Current Liabilities), **Quick Ratio** (Current Assets − Stock-in-Hand / Current Liabilities), **Working Capital**, **Receivable Days**, **Payable Days**, **Gross Profit %** (needs Sales/Purchase or Direct Income/Expense classification). Otherwise show them in a muted "Needs more detail" section with reason, not a bogus number.
- No inventory ratios (Inventory Turnover etc.).
- Accessible via Gateway `R` and Reports page; period/as-of defaults to fiscal year to date; Utharam cards with formula captions.

### Book Settings

- New `BookSettingsPage` + `BookSettingsViewModel` under the shell route `BookSettings` (rail stays on `Settings` or null; `Alt+8` still opens app Settings, which links to Book Settings).
- Move every **book-scoped** option out of `SettingsPage` into `BookSettingsPage`: book identity (name/legal name), book properties (currency, decimal places, fiscal year start, books start date), Backup, Share a copy, Import (CSV accounts/opening), Export (JSON/Tally XML), book file path.
- `SettingsPage` keeps only per-user/app options: Appearance (Theme, Layout), a clear "Book Settings" link/section when a book is open, and (future) Agent configuration. Helper copy explains what is stored per book vs per user.
- No schema changes in this pass.

### Agent CLI & MCP

- `TheBook.Agent` class library (new project): read-only book tool catalog (JSON schemas + descriptions) and executor over a read-only SQLite book session. Tools v1: `list_recent_books` (from settings.json), `book_summary`, `list_accounts`, `search_vouchers`, `daybook`, `trial_balance`, `profit_and_loss`, `balance_sheet`, `ledger_statement`. No mutation tools.
- `TheBook.Mcp` console app (new project): stdio MCP JSON-RPC server (`initialize`, `notifications/initialized`, `tools/list`, `tools/call`, `ping`) using `TheBook.Agent`; launch with `--book <path>` or `THEBOOK_BOOK`; read-only so it can read while The Book is open.
- In-app **Agent Console** invoked by `Ctrl+K` in both layouts:
  - CLI-style transcript/input overlay; local slash commands work offline (`/help`, `/tb`, `/pl`, `/bs`, `/ratios` once merged, `/accounts`, `/daybook`, `/settings`).
  - Free-text chat calls an OpenAI-compatible chat-completions API with function/tool calling bound to the read-only `TheBook.Agent` tools.
  - API config: endpoint (default `https://api.openai.com/v1`), API key, model; stored per-user in `settings.json`; env fallbacks `THEBOOK_AGENT_API_KEY`, `THEBOOK_AGENT_ENDPOINT`, `THEBOOK_AGENT_MODEL`. Missing key shows a clear setup hint, not an error wall.
  - `Ctrl+K` moves from command palette to Agent Console; `Alt+G` remains the command palette. F1 sheet/footer and README updated.
- **Decisions:** read-only v1 (write/post stays in app until permission/confirmation design); OpenAI-compatible API only for v1 (covers OpenAI, OpenRouter, local Ollama/LM Studio endpoints); MCP transport = stdio only for v1.

## Task Decomposition

- **Task 1 (Muse):** Familiar Gateway menu/page + Shell routing/default Dashboard landing + `DashboardPage/ViewModel` + `DashboardService` + tests + LayoutProfile/F1/footer updates + retire old familiar home sheet. Routes: `Gateway`, `Dashboard`; `Ratios` route left for integration.
- **Task 2 (DeepSeek):** `RatioAnalysisService` + models + tests (Reports), `RatioAnalysisPage` + `RatioAnalysisViewModel`, Reports hub link; gateway route wired by integration.
- **Task 3 (DeepSeek):** `TheBook.Agent` + `TheBook.Mcp` projects, read-only session access, MCP protocol tests, solution wiring, usage doc.
- **Task 4 (Free model / Wave 1):** `BookSettingsPage` + `BookSettingsViewModel` + slim `SettingsPage`/`SettingsViewModel` with link; no ShellPage/AppHost edits.
- **Task 5 (Wave 2):** Integration wiring (`Ratios`, `BookSettings`, `Agent Console`) + Agent Console UI/service/tests + Settings agent config; full tests/Release build/live smoke.

## Verification

- Unit tests for every pure service (ratios, dashboard, tool catalog, MCP protocol).
- Full `dotnet test TheBook.sln --nologo` and `dotnet build TheBook.sln -c Release --nologo` after each merge.
- Live smoke on Venkateshwara Traders: familiar Gateway mnemonics/chains (`B`, `P`, `D`→`A`→`L`), Dashboard landing, Ratio Analysis cards, Book Settings link, Ctrl+K Agent Console offline commands; restore prefs/theme/backups afterwards.
