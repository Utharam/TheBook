using System.Text.Json.Nodes;

namespace TheBook.Agent;

/// <summary>
/// The fixed v1 catalog of read-only book tools. Schemas are plain JSON Schema
/// objects suitable for MCP <c>tools/list</c> and OpenAI-compatible function
/// calling. No mutation or posting tool exists in v1.
/// </summary>
public static class ToolCatalog
{
    public const string ListRecentBooks = "list_recent_books";
    public const string BookSummary = "book_summary";
    public const string ListAccounts = "list_accounts";
    public const string SearchVouchers = "search_vouchers";
    public const string Daybook = "daybook";
    public const string TrialBalance = "trial_balance";
    public const string ProfitAndLoss = "profit_and_loss";
    public const string BalanceSheet = "balance_sheet";
    public const string LedgerStatement = "ledger_statement";

    private static readonly IReadOnlyList<ToolDefinition> ToolList =
    [
        new(
            ListRecentBooks,
            "List recently opened books recorded in the user's The Book settings.json. " +
            "Works without an open book. Read-only.",
            Schema(
                """
                {
                  "type": "object",
                  "properties": {},
                  "additionalProperties": false
                }
                """)),
        new(
            BookSummary,
            "Summarize the open book: name, legal name, currency, decimal places, fiscal year, " +
            "books start date, account and voucher counts, and key totals as of today. " +
            "Amounts are integer minor units.",
            Schema(
                """
                {
                  "type": "object",
                  "properties": {},
                  "additionalProperties": false
                }
                """)),
        new(
            ListAccounts,
            "List accounts in the chart of accounts ordered by code. Groups are included; " +
            "use isGroup to tell posting accounts from structural groups.",
            Schema(
                """
                {
                  "type": "object",
                  "properties": {
                    "type": {
                      "type": "string",
                      "enum": ["Asset", "Liability", "Equity", "Revenue", "Expense"],
                      "description": "Optional account type filter."
                    },
                    "includeInactive": {
                      "type": "boolean",
                      "description": "Include inactive accounts (default false)."
                    }
                  },
                  "additionalProperties": false
                }
                """)),
        new(
            SearchVouchers,
            "Search posted vouchers by optional date range (inclusive), account, voucher type, and " +
            "case-insensitive text. Text matches voucher number, narration, reference, line memo, " +
            "and account code or name. Results are ordered by date, number.",
            Schema(
                """
                {
                  "type": "object",
                  "properties": {
                    "from": {
                      "type": "string",
                      "format": "date",
                      "pattern": "^\\d{4}-\\d{2}-\\d{2}$",
                      "description": "Inclusive start date (ISO yyyy-MM-dd). Defaults to the current fiscal year start."
                    },
                    "to": {
                      "type": "string",
                      "format": "date",
                      "pattern": "^\\d{4}-\\d{2}-\\d{2}$",
                      "description": "Inclusive end date (ISO yyyy-MM-dd). Defaults to today."
                    },
                    "account": {
                      "type": "string",
                      "description": "Only vouchers with a line on this posting account. Accepts account id (GUID), code, or exact name."
                    },
                    "type": {
                      "type": "string",
                      "enum": ["Opening", "Journal", "Receipt", "Payment", "Contra", "Sales", "Purchase"],
                      "description": "Optional voucher type filter."
                    },
                    "text": {
                      "type": "string",
                      "description": "Optional case-insensitive substring to match against voucher and account text."
                    },
                    "limit": {
                      "type": "integer",
                      "minimum": 1,
                      "maximum": 500,
                      "description": "Maximum vouchers to return (default 50)."
                    }
                  },
                  "additionalProperties": false
                }
                """)),
        new(
            Daybook,
            "List posted vouchers with their lines in an inclusive date window, optionally filtered " +
            "by voucher type. Ordered by date, number. From defaults to the current fiscal year " +
            "start and to defaults to today.",
            Schema(
                """
                {
                  "type": "object",
                  "properties": {
                    "from": {
                      "type": "string",
                      "format": "date",
                      "pattern": "^\\d{4}-\\d{2}-\\d{2}$",
                      "description": "Inclusive start date (ISO yyyy-MM-dd). Defaults to the current fiscal year start."
                    },
                    "to": {
                      "type": "string",
                      "format": "date",
                      "pattern": "^\\d{4}-\\d{2}-\\d{2}$",
                      "description": "Inclusive end date (ISO yyyy-MM-dd). Defaults to today."
                    },
                    "type": {
                      "type": "string",
                      "enum": ["Opening", "Journal", "Receipt", "Payment", "Contra", "Sales", "Purchase"],
                      "description": "Optional voucher type filter."
                    }
                  },
                  "additionalProperties": false
                }
                """)),
        new(
            TrialBalance,
            "Build the trial balance for an inclusive period: opening, period debit/credit, and " +
            "closing signed minor units per account plus balanced totals. From defaults to the " +
            "current fiscal year start and to defaults to today.",
            Schema(
                """
                {
                  "type": "object",
                  "properties": {
                    "from": {
                      "type": "string",
                      "format": "date",
                      "pattern": "^\\d{4}-\\d{2}-\\d{2}$",
                      "description": "Inclusive start date (ISO yyyy-MM-dd). Defaults to the current fiscal year start."
                    },
                    "to": {
                      "type": "string",
                      "format": "date",
                      "pattern": "^\\d{4}-\\d{2}-\\d{2}$",
                      "description": "Inclusive end date (ISO yyyy-MM-dd). Defaults to today."
                    }
                  },
                  "additionalProperties": false
                }
                """)),
        new(
            ProfitAndLoss,
            "Build the profit and loss for an inclusive period: revenue and expense rows in chart " +
            "order with natural-positive minor amounts, plus revenue, expenses, and net profit totals. " +
            "From defaults to the current fiscal year start and to defaults to today.",
            Schema(
                """
                {
                  "type": "object",
                  "properties": {
                    "from": {
                      "type": "string",
                      "format": "date",
                      "pattern": "^\\d{4}-\\d{2}-\\d{2}$",
                      "description": "Inclusive start date (ISO yyyy-MM-dd). Defaults to the current fiscal year start."
                    },
                    "to": {
                      "type": "string",
                      "format": "date",
                      "pattern": "^\\d{4}-\\d{2}-\\d{2}$",
                      "description": "Inclusive end date (ISO yyyy-MM-dd). Defaults to today."
                    }
                  },
                  "additionalProperties": false
                }
                """)),
        new(
            BalanceSheet,
            "Build the balance sheet as of a date: asset, liability, and equity rows in chart order " +
            "with natural-positive minor amounts (including synthetic retained earnings rows), plus totals.",
            Schema(
                """
                {
                  "type": "object",
                  "properties": {
                    "asOf": {
                      "type": "string",
                      "format": "date",
                      "pattern": "^\\d{4}-\\d{2}-\\d{2}$",
                      "description": "As-of date (ISO yyyy-MM-dd). Defaults to today."
                    }
                  },
                  "additionalProperties": false
                }
                """)),
        new(
            LedgerStatement,
            "Get an account ledger statement for an inclusive period: opening balance, dated lines " +
            "with positive debit/credit and signed running balances, and closing balance. " +
            "Provide exactly one of accountId or account. From defaults to the current fiscal year " +
            "start and to defaults to today.",
            Schema(
                """
                {
                  "type": "object",
                  "properties": {
                    "accountId": {
                      "type": "string",
                      "description": "Posting account id (GUID). Provide either accountId or account."
                    },
                    "account": {
                      "type": "string",
                      "description": "Posting account code, exact name, or id. Provide either accountId or account."
                    },
                    "from": {
                      "type": "string",
                      "format": "date",
                      "pattern": "^\\d{4}-\\d{2}-\\d{2}$",
                      "description": "Inclusive start date (ISO yyyy-MM-dd). Defaults to the current fiscal year start."
                    },
                    "to": {
                      "type": "string",
                      "format": "date",
                      "pattern": "^\\d{4}-\\d{2}-\\d{2}$",
                      "description": "Inclusive end date (ISO yyyy-MM-dd). Defaults to today."
                    }
                  },
                  "additionalProperties": false
                }
                """)),
    ];

    /// <summary>All tools in catalog order.</summary>
    public static IReadOnlyList<ToolDefinition> Tools => ToolList;

    /// <summary>Finds a tool by exact name; lookup is case-sensitive.</summary>
    public static bool TryGet(string? name, out ToolDefinition definition)
    {
        foreach (var tool in ToolList)
        {
            if (string.Equals(tool.Name, name, StringComparison.Ordinal))
            {
                definition = tool;
                return true;
            }
        }

        definition = null!;
        return false;
    }

    private static JsonObject Schema(string json) => JsonNode.Parse(json)!.AsObject();
}
