# Agent tools and MCP server (read-only v1)

The Book ships a small read-only tool layer and a stdio
[Model Context Protocol](https://modelcontextprotocol.io) (MCP) server so local
agents and MCP clients can inspect a `.ledger` book. There are **no mutation,
posting, or settings tools** in v1; posted vouchers stay immutable.

- `src/TheBook.Agent` (`TheBook.Agent`) — the tool catalog (names, descriptions,
  JSON Schemas), the `BookToolHost` argument validator/executor, the read-only
  `BookSession.OpenReadOnlyAsync` access path, and the OpenAI-compatible chat
  client (`OpenAiAgentClient`) used by the in-app Agent console.
- `src/TheBook.Mcp` (`TheBook.Mcp`) — a console app that speaks newline-delimited
  JSON-RPC 2.0 MCP over stdio using `TheBook.Agent`.
- `tests/TheBook.Agent.Tests` — xUnit tests for the read-only session, every
  tool, argument errors, recent-books parsing, the MCP protocol, and the chat
  client/tool-call loop with a scripted HTTP handler.

Read-only access opens SQLite in `Mode=ReadOnly` with `PRAGMA query_only=ON`. It
does **not** take or delete `book.ledger.lock` and does not change the journal
mode, so the MCP server can read a book while The Book desktop app has the same
book open and locked. Each tool call opens and disposes its own read-only
connection, so it always sees the latest committed data.

## Build, test, and run

```powershell
dotnet build src/TheBook.Mcp/TheBook.Mcp.csproj
dotnet test tests/TheBook.Agent.Tests/TheBook.Agent.Tests.csproj --nologo
```

Run the stdio server with a book path:

```powershell
dotnet run --project src/TheBook.Mcp/TheBook.Mcp.csproj -- --book "C:\Users\you\Books\My Books.ledger"
```

`--book=<path>` is also accepted. If `--book` is omitted, the `THEBOOK_BOOK`
environment variable is used. With neither set, the server still starts:
`list_recent_books` works, and every other tool returns a tool error explaining
how to select a book.

For an **encrypted (protected) book**, set `THEBOOK_BOOK_PASSWORD` (and optional
`THEBOOK_BOOK_USER`, default `admin`) in the MCP client's environment. These
environment variables are used only by the read-only server; passwords are
never accepted as command-line arguments. A protected book without the password
returns a tool error and the server prints a stderr hint. The desktop app's
in-app Agent console unlocks a protected book from the active login session
automatically.

Stdout carries **only** compact JSON-RPC message lines (one per line, `\n`
terminated). Diagnostics and the startup line go to stderr. `--help` prints
usage and exits without starting the server.

## In-app Agent console (Agent button / `Ctrl+K`)

The desktop app opens **The Book Agent** with the **Agent** header button or `Ctrl+K`
in either layout (`Alt+G` still opens the Go to command palette). The console is
strictly read-only — the header says "Read-only book access — posts nothing" — and it
never posts, edits, or deletes vouchers or accounts. Its transcript and chat
history live only for that dialog session and are discarded on close or
`/clear`. The current book's name and path are shown in the header; the tool
host is rebuilt from the open book path at send time if the book changes.

### Offline slash commands

These run locally without an API key:

| Command | Tool / action |
| --- | --- |
| `/help` | Lists the local commands and configuration hint. |
| `/settings` | Toggles the in-console settings panel (also the gear button). |
| `/clear` | Clears the session transcript and conversation history. |
| `/summary` | `book_summary` |
| `/accounts` | `list_accounts` |
| `/tb` | `trial_balance` |
| `/pl` | `profit_and_loss` |
| `/bs` | `balance_sheet` |
| `/daybook` | `daybook` |
| `/recent` | `list_recent_books` (works without an open book) |

Tool results appear as pretty-printed JSON in a monospace block; tool errors
(for example no book open) appear as clear error entries. Unknown `/commands`
show the `/help` hint. The console opens and `/help`, `/settings`, `/clear`,
and `/recent` work even when no book is open.

### Free-text chat configuration

Any non-slash text is sent to the selected provider's OpenAI-compatible
chat-completions endpoint with the same nine read-only tools exposed as function
tools (`tool_choice: "auto"`). Supported providers are **OpenAI**, **Claude
(Anthropic)**, **Google Gemini**, and **OpenCode**; endpoints and model names
stay editable in Agent settings. The client:

- POSTs to `{endpoint}/chat/completions`, trimming trailing slashes; an endpoint
  that already ends in `/chat/completions` is used as-is.
- Sends `Authorization: Bearer <key>` only when an API key is set, plus
  `Content-Type: application/json`, `model`, `messages`, `tools`, and
  `tool_choice: "auto"`.
- Runs a read-only tool loop: it executes requested tools through
  `BookToolHost.ExecuteAsync`, sends each result back as a `role: "tool"`
  message with the matching `tool_call_id`, and marks failures (unknown tool,
  host errors, malformed JSON arguments, invalid schema arguments) with
  `isError: true` so the model can recover instead of crashing the console.
- Stops after at most **6 tool rounds** per user message and returns the final
  answer together with the list of tool calls made. Cancelling (closing the
  dialog) cancels the HTTP request.
- Never includes the API key in messages, transcript entries, status text, or
  errors. HTTP failures include the status code and a redacted body snippet of
  at most 500 characters.

Configuration is edited with `/settings` or the gear button. Choosing a provider
fills that provider's editable default endpoint and model and clears the key box
so a key for the previous provider is not sent to the new one:

| Provider | Default endpoint | Default model | Key environment variable |
| --- | --- | --- | --- |
| OpenAI | `https://api.openai.com/v1` | `gpt-4o-mini` | `OPENAI_API_KEY` |
| Claude (Anthropic) | `https://api.anthropic.com/v1` | `claude-sonnet-4-6` | `ANTHROPIC_API_KEY` |
| Google Gemini | `https://generativelanguage.googleapis.com/v1beta/openai` | `gemini-3.5-flash` | `GEMINI_API_KEY` |
| OpenCode | `https://opencode.ai/inference/openai/v1` | `deepseek-v4.1-flash` | `OPENCODE_API_KEY` |

Saved in `%LOCALAPPDATA%\TheBook\agent-settings.json` (plain JSON, per user):
provider, endpoint, model and optional API key. Precedence is per field: a saved
**non-empty** value wins over `THEBOOK_AGENT_PROVIDER`, `THEBOOK_AGENT_ENDPOINT`,
`THEBOOK_AGENT_MODEL`, or `THEBOOK_AGENT_API_KEY`; those environment variables
win over the provider-specific key variable above; then the preset default
applies. Blank saved fields fall back accordingly. The settings panel shows the
effective provider, endpoint and model and only whether a key is set ("saved",
"environment", or "not set") — never the key itself. Saving writes the file
atomically under a lock; a missing, corrupt, or unreadable file falls back to
unset settings, and unknown JSON fields are ignored. The file is never stored in
the `.ledger` book.

An API key is **required for remote endpoints** and **optional for local
endpoints** (`localhost`, `*.localhost`, `127.0.0.0/8`, or `::1`). For example,
Ollama or LM Studio can run without a key:

```powershell
$env:THEBOOK_AGENT_ENDPOINT = "http://localhost:11434/v1"
$env:THEBOOK_AGENT_MODEL = "llama3.2"
# No THEBOOK_AGENT_API_KEY needed for localhost.
```

If a remote endpoint has no key (or the endpoint is not a valid http/https
URL), the console shows an actionable setup message pointing at `/settings`
and does not crash; offline slash commands keep working.

The chat client can also be used directly:

```csharp
var store = new AgentSettingsStore(AgentSettingsStore.DefaultFilePath);
var client = new OpenAiAgentClient(await store.ResolveAsync());
await using var tools = new BookToolHost(bookPath);
var result = await client.SendAsync(
    [new AgentChatMessage("user", "What is my cash balance?")],
    tools);
Console.WriteLine(result.Reply);
```

## Example MCP client configuration

A typical stdio MCP client entry (paths adjusted to your checkout and book):

```json
{
  "mcpServers": {
    "the-book": {
      "command": "dotnet",
      "args": [
        "run",
        "--project",
        "C:\\Users\\you\\src\\TheBook\\src\\TheBook.Mcp\\TheBook.Mcp.csproj",
        "--",
        "--book",
        "C:\\Users\\you\\Documents\\The Book\\My Books.ledger"
      ]
    }
  }
}
```

To avoid a build on every launch, build once and point the client at the built
assembly instead:

```json
{
  "mcpServers": {
    "the-book": {
      "command": "dotnet",
      "args": [
        "C:\\Users\\you\\src\\TheBook\\src\\TheBook.Mcp\\bin\\Release\\net10.0\\TheBook.Mcp.dll",
        "--book",
        "C:\\Users\\you\\Documents\\The Book\\My Books.ledger"
      ]
    }
  }
}
```

For an encrypted book, add its profile password (and optional profile name) to
the MCP client's environment block instead of the args:

```json
"env": {
  "THEBOOK_BOOK_USER": "admin",
  "THEBOOK_BOOK_PASSWORD": "your-profile-password"
}
```

The server is strictly read-only in v1: exposed tools are `list_recent_books`,
`book_summary`, `list_accounts`, `search_vouchers`, `daybook`, `trial_balance`,
`profit_and_loss`, `balance_sheet`, and `ledger_statement`. There are no posting,
edit, delete, or settings tools.

## Protocol

The server implements JSON-RPC 2.0 over newline-delimited JSON:

| Method | Result |
| --- | --- |
| `initialize` | `{ protocolVersion, capabilities: { tools: {} }, serverInfo: { name: "thebook-mcp", version } }`. `protocolVersion` echoes the client's requested version, or `2024-11-05` when absent. |
| `notifications/initialized` | Notification (no `id`): no reply. |
| `ping` | `{}` |
| `tools/list` | `{ tools: [{ name, description, inputSchema }] }` from `ToolCatalog`. |
| `tools/call` | `{ content: [{ type: "text", text: "<JSON>" }], isError: <bool> }`. |

Errors use standard codes: `-32700` parse error (id `null`), `-32600` invalid
request, `-32601` unknown method, `-32602` invalid params (including malformed
`tools/call` params or an unknown tool name), `-32603` internal error.
Notifications (messages without an `id`) never receive a response.

For `tools/call`, the tool's own failures (unknown argument, wrong type, bad
date, unknown account, missing book file, schema-version mismatch, etc.) are
**not** JSON-RPC errors: they return `isError: true` with text
`{"error":"<clear message>"}`. Structurally invalid `tools/call` params and
unknown tool names return `-32602`.

## Argument conventions

- `arguments` must be a JSON object (or omitted/null for tools with no required
  arguments). Unknown argument names are rejected with a clear error, and every
  tool schema sets `additionalProperties: false`.
- Dates are ISO `yyyy-MM-dd` strings. Invalid dates or ranges where `from > to`
  are rejected.
- Voucher types: `Opening`, `Journal`, `Receipt`, `Payment`, `Contra`, `Sales`,
  `Purchase`. Account types: `Asset`, `Liability`, `Equity`, `Revenue`,
  `Expense`. Enum values are accepted case-insensitively and returned in
  canonical case.
- Where `from`/`to` are optional, the default period is the current fiscal year
  start (using the book's `fiscalYearStartMonth`) through today. `asOf` defaults
  to today. `search_vouchers` defaults to a limit of 50 (range 1–500).
- Account references in `ledger_statement` are exactly one of `accountId`
  (GUID) or `account` (account code, exact case-insensitive name, or GUID).
  `search_vouchers.account` accepts the same forms. Group accounts are rejected
  for ledger and account filters because only posting (non-group) accounts have
  ledger lines.

## Response conventions

Every successful tool result is a JSON object. Shapes are stable and simple:

- Dates: `yyyy-MM-dd` strings. Timestamps (`lastOpened`): ISO 8601 UTC with
  offset, e.g. `2026-02-01T12:30:00.0000000+00:00`.
- IDs: standard hyphenated GUID strings (`Guid.ToString("D")`). Input GUIDs may
  use any .NET GUID format accepted by `Guid.TryParse`.
- Amounts: **integer minor units** (major amount × 10^`decimalPlaces`), never
  floating point. Financial/report responses include the book's `currency` and
  `decimalPlaces` so callers can format them (for example `123456` at 2 decimal
  places is `1234.56`).
- Balance signs follow the report layer:
  - Trial balance rows and ledger statement balances: signed, **negative =
    debit, positive = credit**. Trial balance `openingMinor`/`closingMinor` and
    ledger `openingMinor`/`closingMinor`/`runningMinor` are signed.
  - Trial balance period `debitMinor`/`creditMinor` are positive magnitudes.
  - Voucher lines carry signed `amountMinor` (negative debit, positive credit)
    plus positive `debitMinor`/`creditMinor`; voucher entries also carry
    positive `debitMinor`/`creditMinor` totals.
  - Profit & loss and balance sheet `amountMinor` and totals are natural
    positive (revenue credit minus debit, expense debit minus credit, assets
    debit, liabilities/equity credit). A loss makes net profit negative.
- Optional values that are absent are serialized as `null`.

## Tools (v1)

All tools are read-only. `book_summary`, `list_accounts`, `search_vouchers`,
`daybook`, `trial_balance`, `profit_and_loss`, `balance_sheet`, and
`ledger_statement` require a configured book path; `list_recent_books` does not.

### `list_recent_books`

No arguments. Reads the user's `%LOCALAPPDATA%\TheBook\settings.json` safely
(missing, corrupt, or legacy files fall back to an empty list; a locked or
unreadable file also yields an empty list) and orders entries by `lastOpened`
newest first.

```json
{
  "settingsPath": "C:\\Users\\you\\AppData\\Local\\TheBook\\settings.json",
  "count": 1,
  "books": [
    {
      "path": "C:\\Users\\you\\Books\\My Books.ledger",
      "name": "My Books",
      "lastOpened": "2026-02-01T12:30:00.0000000+00:00",
      "exists": true
    }
  ]
}
```

### `book_summary`

No arguments. Identity and core settings, account/voucher counts, current
fiscal year, and headline amounts as of today. `counts.accounts` counts all
accounts (active and inactive); `counts.vouchers` counts all posted vouchers.

```json
{
  "name": "My Books",
  "legalName": null,
  "currency": "INR",
  "decimalPlaces": 2,
  "fiscalYearStartMonth": 4,
  "booksStartDate": "2026-04-01",
  "asOf": "2026-04-30",
  "fiscalYear": { "start": "2026-04-01", "end": "2027-03-31" },
  "counts": { "accounts": 6, "vouchers": 4 },
  "totals": {
    "assetsMinor": 63000,
    "liabilitiesMinor": 0,
    "equityMinor": 63000,
    "revenueMinor": 13000,
    "expensesMinor": 0,
    "netProfitMinor": 13000,
    "balanceSheetBalanced": true
  }
}
```

### `list_accounts`

Optional arguments: `type` (account type filter), `includeInactive` (boolean,
default `false`). Returns accounts ordered by code, groups included.

```json
{
  "count": 2,
  "accounts": [
    {
      "id": "…",
      "parentId": null,
      "code": "4000",
      "name": "Sales",
      "type": "Revenue",
      "isGroup": false,
      "isActive": true,
      "description": null
    }
  ]
}
```

### `search_vouchers`

Optional arguments: `from`, `to`, `account` (id/code/exact name), `type`,
`text` (case-insensitive match over number, narration, reference, line memo,
account code, and account name), `limit` (1–500, default 50). Results are
ordered by date, number; `count` is returned rows and `totalMatches` is the
match count before `limit`.

```json
{
  "from": "2026-04-01",
  "to": "2026-04-30",
  "currency": "INR",
  "decimalPlaces": 2,
  "type": null,
  "account": null,
  "text": null,
  "count": 1,
  "totalMatches": 1,
  "vouchers": [
    {
      "id": "…",
      "type": "Journal",
      "number": "JV-2026-0001",
      "date": "2026-04-15",
      "narration": "Cash sale",
      "reference": "INV-1",
      "debitMinor": 10000,
      "creditMinor": 10000,
      "lines": [
        {
          "id": "…",
          "accountId": "…",
          "accountCode": "1000",
          "accountName": "Cash",
          "amountMinor": -10000,
          "debitMinor": 10000,
          "creditMinor": 0,
          "memo": null
        }
      ]
    }
  ]
}
```

### `daybook`

Optional arguments: `from`, `to`, `type`. Same voucher shape as
`search_vouchers`, without `totalMatches` or the `account`/`text` filters.

```json
{
  "from": "2026-04-01",
  "to": "2026-04-30",
  "currency": "INR",
  "decimalPlaces": 2,
  "type": null,
  "count": 2,
  "vouchers": [ /* voucher objects as above */ ]
}
```

### `trial_balance`

Optional arguments: `from`, `to`.

```json
{
  "from": "2026-04-01",
  "to": "2026-04-30",
  "currency": "INR",
  "decimalPlaces": 2,
  "rows": [
    {
      "accountId": "…",
      "parentId": null,
      "code": "1000",
      "name": "Cash",
      "type": "Asset",
      "isGroup": false,
      "level": 0,
      "openingMinor": -50000,
      "debitMinor": 13000,
      "creditMinor": 0,
      "closingMinor": -63000
    }
  ],
  "totals": {
    "openingDebitMinor": 50000,
    "openingCreditMinor": 50000,
    "debitMinor": 13000,
    "creditMinor": 13000,
    "closingDebitMinor": 63000,
    "closingCreditMinor": 63000,
    "isBalanced": true
  }
}
```

### `profit_and_loss`

Optional arguments: `from`, `to`.

```json
{
  "from": "2026-04-01",
  "to": "2026-04-30",
  "currency": "INR",
  "decimalPlaces": 2,
  "rows": [
    {
      "accountId": "…",
      "parentId": "…",
      "code": "4000",
      "name": "Sales",
      "type": "Revenue",
      "isGroup": false,
      "level": 1,
      "amountMinor": 13000
    }
  ],
  "totals": {
    "revenueMinor": 13000,
    "expensesMinor": 0,
    "netProfitMinor": 13000
  }
}
```

### `balance_sheet`

Optional argument: `asOf`.

```json
{
  "asOf": "2026-04-30",
  "currency": "INR",
  "decimalPlaces": 2,
  "rows": [
    {
      "section": "Assets",
      "accountId": "…",
      "parentId": null,
      "code": "1000",
      "name": "Cash",
      "type": "Asset",
      "isGroup": false,
      "level": 1,
      "amountMinor": 63000,
      "isSynthetic": false
    }
  ],
  "totals": {
    "assetsMinor": 63000,
    "liabilitiesMinor": 0,
    "equityMinor": 63000,
    "isBalanced": true
  }
}
```

Synthetic retained-earnings rows are included in the `Equity` section with
`"isSynthetic": true` and empty `code`.

### `ledger_statement`

Required: exactly one of `accountId` or `account` (code, exact name, or id).
Optional arguments: `from`, `to`.

```json
{
  "account": {
    "id": "…",
    "parentId": null,
    "code": "1000",
    "name": "Cash",
    "type": "Asset"
  },
  "from": "2026-04-01",
  "to": "2026-04-30",
  "currency": "INR",
  "decimalPlaces": 2,
  "openingMinor": -50000,
  "lines": [
    {
      "voucherId": "…",
      "date": "2026-04-15",
      "type": "Journal",
      "number": "JV-2026-0001",
      "narration": "Cash sale",
      "reference": "INV-1",
      "debitMinor": 10000,
      "creditMinor": 0,
      "runningMinor": -60000
    }
  ],
  "closingMinor": -63000
}
```
