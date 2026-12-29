namespace TheBook.Core.Commands;

/// <summary>
/// The single list of command metadata used by the Go To palette and the
/// keyboard dispatcher. Commands are listed in group order, then in the order
/// they should appear within a group.
/// </summary>
public static class CommandCatalog
{
    public static IReadOnlyList<AppCommand> All { get; } =
    [
        new("book.home", "Home", "Start here for quick actions",
            CommandGroup.Book, CommandScope.Global, null,
            ["home", "gateway", "start"], RequiresBook: true, "Home"),
        new("book.library", "Company library", "Open or switch books",
            CommandGroup.Book, CommandScope.Global, null,
            ["books", "companies", "switch", "open"], RequiresBook: false, "CompanyLibrary"),
        new("book.features", "Book features", "Turn Sales & Purchase, Forex, Cost Centres and Bill-wise on or off for this book (F11); flags only hide entry UI and never change posted data",
            CommandGroup.Book, CommandScope.Global, "F11",
            ["features", "f11", "forex", "fx", "sales", "purchase", "bill", "bill-wise", "settings"], RequiresBook: true, "Features"),

        new("entry.journal", "New journal entry", "Post a manual journal voucher",
            CommandGroup.Entries, CommandScope.Entry, "F7",
            ["journal", "entry", "voucher", "new"], RequiresBook: true, "ManualJournal"),
        new("entry.receipt", "New receipt", "Record money received",
            CommandGroup.Entries, CommandScope.Entry, "F6",
            ["receipt", "money received", "in", "new"], RequiresBook: true, "ManualJournal"),
        new("entry.payment", "New payment", "Record money paid out",
            CommandGroup.Entries, CommandScope.Entry, "F5",
            ["payment", "money paid", "out", "new"], RequiresBook: true, "ManualJournal"),
        new("entry.contra", "New contra", "Transfer between cash and bank",
            CommandGroup.Entries, CommandScope.Entry, "F4",
            ["contra", "transfer", "cash", "bank", "new"], RequiresBook: true, "ManualJournal"),
        // F8/F9 are live global keys in the Familiar layout only; the palette
        // commands exist in both layouts and always open the entry screen.
        new("entry.sales", "New sales", "Record a sale (accounting only, no inventory or GST)",
            CommandGroup.Entries, CommandScope.Entry, "F8",
            ["sales", "sale", "revenue", "invoice", "new"], RequiresBook: true, "ManualJournal"),
        new("entry.purchase", "New purchase", "Record a purchase (accounting only, no inventory or GST)",
            CommandGroup.Entries, CommandScope.Entry, "F9",
            ["purchase", "buy", "expense", "new"], RequiresBook: true, "ManualJournal"),
        new("entry.flows", "Flow launcher", "Start a guided entry flow",
            CommandGroup.Entries, CommandScope.Entry, null,
            ["flow", "template", "post"], RequiresBook: true, "Flows"),

        new("report.balance-sheet", "Balance Sheet", "Assets, liabilities and equity",
            CommandGroup.Reports, CommandScope.Report, null,
            ["bs", "balance", "assets", "liabilities", "equity"], RequiresBook: true, "BalanceSheet"),
        new("report.profit-and-loss", "Profit & Loss", "Income and expenses",
            CommandGroup.Reports, CommandScope.Report, null,
            ["p&l", "pl", "profit", "loss", "income"], RequiresBook: true, "ProfitAndLoss"),
        new("report.trial-balance", "Trial Balance", "Debits and credits by account",
            CommandGroup.Reports, CommandScope.Report, null,
            ["tb", "trial", "debit", "credit"], RequiresBook: true, "TrialBalance"),
        new("report.daybook", "Daybook", "Browse vouchers by date",
            CommandGroup.Reports, CommandScope.Report, null,
            ["day book", "daybook", "vouchers"], RequiresBook: true, "Daybook"),
        new("report.ledger", "Ledger", "Account statement and entries",
            CommandGroup.Reports, CommandScope.Report, null,
            ["ledger", "statement", "account"], RequiresBook: true, "Ledger"),
        new("report.all", "All reports", "Browse every report",
            CommandGroup.Reports, CommandScope.Report, null,
            ["reports", "hub"], RequiresBook: true, "Reports"),
        new("reports.costcentres", "Cost Centre Summary", "Allocated, unallocated and total amounts per cost centre; ties out to the period total",
            CommandGroup.Reports, CommandScope.Report, null,
            ["cost centre", "cost centres", "cc", "allocation", "unallocated"], RequiresBook: true, "CostCentreReport"),
        new("reports.billoutstanding", "Bill Outstanding", "Receivables, payables and ageing buckets per bill; ties out to bill-wise ledger balances",
            CommandGroup.Reports, CommandScope.Report, null,
            ["bill", "bills", "outstanding", "ageing", "aging", "receivables", "payables", "due", "overdue"], RequiresBook: true, "BillOutstanding"),

        new("accounts.chart", "Chart of Accounts", "Groups and accounts",
            CommandGroup.Accounts, CommandScope.List, null,
            ["coa", "accounts", "masters", "groups"], RequiresBook: true, "Accounts"),
        new("accounts.opening-balances", "Opening Balances", "Set starting balances",
            CommandGroup.Accounts, CommandScope.List, null,
            ["opening", "balances"], RequiresBook: true, "OpeningBalances"),
        new("costcentres.manage", "Cost centres", "Categories and cost centres for splitting journal lines (F11)",
            CommandGroup.Accounts, CommandScope.List, null,
            ["cost centre", "cost centres", "cc", "categories", "masters"], RequiresBook: true, "CostCentres"),

        new("audit.new-note", "Add audit note", "Record an append-only audit note; it never affects balances",
            CommandGroup.Audit, CommandScope.Global, "Alt+N",
            ["audit", "note", "attestation", "att", "new"], RequiresBook: true, "AuditNote"),
        new("audit.review", "Review scan", "Find dormant accounts, stopped recurring items, and sharp pattern changes",
            CommandGroup.Audit, CommandScope.Report, null,
            ["review", "scan", "dormant", "exception", "audit"], RequiresBook: true, "ReviewScan"),
        new("audit.log", "Audit log", "Browse audit notes and events for this book",
            CommandGroup.Audit, CommandScope.Global, null,
            ["audit", "log", "events", "notes", "history"], RequiresBook: true, "BookSettings"),

        new("settings.settings", "Settings", "Preferences, theme and data",
            CommandGroup.Settings, CommandScope.Global, null,
            ["preferences", "theme", "backup", "import", "export"], RequiresBook: false, "Settings")
    ];

    public static IReadOnlyList<GlobalShortcut> GlobalShortcuts { get; } =
    [
        new("Alt+G", "Go to"),
        new("Ctrl+K", "Agent"),
        new("F4–F7", "New entry"),
        new("F11", "Features")
    ];

    public static string DisplayName(CommandGroup group) => group switch
    {
        CommandGroup.Book => "Book",
        CommandGroup.Entries => "Entries",
        CommandGroup.Reports => "Reports",
        CommandGroup.Accounts => "Accounts",
        CommandGroup.Audit => "Audit",
        CommandGroup.Settings => "Settings",
        _ => group.ToString()
    };
}
