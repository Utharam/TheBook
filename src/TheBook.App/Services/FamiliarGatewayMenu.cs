using TheBook.Core;

namespace TheBook_App.Services;

/// <summary>What activating one Familiar Gateway item does.</summary>
public enum GatewayActionKind
{
    /// <summary>Navigate to a shell destination by tag.</summary>
    Navigate,

    /// <summary>Open the New entry page with an initial voucher type.</summary>
    NewEntry,

    /// <summary>Open the Daybook filtered to one voucher type.</summary>
    DaybookFiltered,

    /// <summary>Drill into a child Gateway panel.</summary>
    OpenPanel,

    /// <summary>Pop one panel from the Gateway chain.</summary>
    Back,

    /// <summary>Ask the shell for its exit prompt (root panel only).</summary>
    Exit,

    /// <summary>Shown but unavailable in this version.</summary>
    Disabled,
}

/// <summary>
/// One row on a Familiar Gateway panel. Exactly the field matching
/// <see cref="Kind"/> is set. <see cref="MnemonicIndex"/> points into
/// <see cref="Label"/> at the emphasised letter (for example index 1 in
/// "CHart of Accounts"), rendered bold by the page.
/// </summary>
public sealed record GatewayItem(
    string Id,
    string Label,
    char Mnemonic,
    int MnemonicIndex,
    GatewayActionKind Kind,
    string? NavigationTag = null,
    VoucherType? EntryType = null,
    VoucherType? DaybookType = null,
    string? TargetPanelId = null,
    bool IsEnabled = true)
{
    /// <summary>The label split around the emphasised mnemonic letter.</summary>
    public IReadOnlyList<(string Text, bool IsEmphasised)> Segments
    {
        get
        {
            if (MnemonicIndex < 0 || MnemonicIndex >= Label.Length)
            {
                return [(Label, false)];
            }

            var segments = new List<(string, bool)>();
            if (MnemonicIndex > 0)
            {
                segments.Add((Label[..MnemonicIndex], false));
            }

            segments.Add((Label[MnemonicIndex].ToString(), true));
            if (MnemonicIndex + 1 < Label.Length)
            {
                segments.Add((Label[(MnemonicIndex + 1)..], false));
            }

            return segments;
        }
    }
}

/// <summary>A titled group of rows within one Gateway panel.</summary>
public sealed record GatewayGroup(string Title, IReadOnlyList<GatewayItem> Items);

/// <summary>One stacked Gateway panel: a title and its grouped rows.</summary>
public sealed record GatewayPanel(string Id, string Title, IReadOnlyList<GatewayGroup> Groups)
{
    /// <summary>Every row in display order.</summary>
    public IReadOnlyList<GatewayItem> AllItems => Groups.SelectMany(group => group.Items).ToList();

    /// <summary>The enabled row for a case-insensitive mnemonic letter, if any.</summary>
    public GatewayItem? FindByMnemonic(char letter) =>
        AllItems.FirstOrDefault(item =>
            item.IsEnabled &&
            char.ToUpperInvariant(item.Mnemonic) == char.ToUpperInvariant(letter));
}

/// <summary>
/// The pure Familiar Gateway menu model: the root panel and its two child
/// panels, exactly as the Familiar layout plan defines them. No UI types;
/// the page and view model render and drive this model.
/// </summary>
public static class FamiliarGatewayMenu
{
    public const string RootPanelId = "root";
    public const string CreatePanelId = "create";
    public const string AlterPanelId = "alter";
    public const string DisplayMorePanelId = "display-more";
    public const string AccountBooksPanelId = "account-books";

    private static readonly IReadOnlyDictionary<string, GatewayPanel> PanelsById =
        new Dictionary<string, GatewayPanel>(StringComparer.Ordinal)
        {
            [RootPanelId] = RootPanel(),
            [CreatePanelId] = CreatePanel(),
            [AlterPanelId] = AlterPanel(),
            [DisplayMorePanelId] = DisplayMorePanel(),
            [AccountBooksPanelId] = AccountBooksPanel(),
        };

    public static GatewayPanel Root => PanelsById[RootPanelId];

    public static GatewayPanel? FindPanel(string? id) =>
        id is not null && PanelsById.TryGetValue(id, out var panel) ? panel : null;

    private static GatewayPanel RootPanel() => new(
        RootPanelId,
        "Gateway of The Book",
        [
            new GatewayGroup("MASTERS",
            [
                Panel(CreatePanelId, "Create", 'C', 0, CreatePanelId),
                Panel(AlterPanelId, "Alter", 'A', 0, AlterPanelId),
                Nav("chart", "CHart of Accounts", 'H', 1, "Accounts"),
            ]),
            new GatewayGroup("TRANSACTIONS",
            [
                new GatewayItem(
                    "vouchers", "Vouchers", 'V', 0, GatewayActionKind.NewEntry,
                    EntryType: VoucherType.Journal),
                Nav("daybook", "Day BooK", 'K', 7, "Daybook"),
            ]),
            new GatewayGroup("REPORTS",
            [
                Nav("balance-sheet", "Balance Sheet", 'B', 0, "BalanceSheet"),
                Nav("profit-and-loss", "Profit & Loss A/c", 'P', 0, "ProfitAndLoss"),
                Nav("ratios", "Ratio Analysis", 'R', 0, "Ratios"),
                Panel("display-more", "Display More Reports", 'D', 0, DisplayMorePanelId),
                Nav("dashboard", "DashbOard", 'O', 5, "Dashboard"),
            ]),
            new GatewayGroup(string.Empty,
            [
                new GatewayItem("quit", "Quit", 'Q', 0, GatewayActionKind.Exit),
            ]),
        ]);

    private static GatewayPanel CreatePanel() => new(
        CreatePanelId,
        "Create",
        [
            new GatewayGroup("MASTERS",
            [
                Nav("create-ledger", "Ledger", 'L', 0, "NewLedger"),
                Nav("create-currency", "Currency", 'C', 0, "Currencies"),
                Nav("create-cost-centre", "CosT centre", 'T', 3, "CostCentres"),
            ]),
            new GatewayGroup(string.Empty,
            [
                new GatewayItem("quit", "Quit", 'Q', 0, GatewayActionKind.Back),
            ]),
        ]);

    private static GatewayPanel AlterPanel() => new(
        AlterPanelId,
        "Alter",
        [
            new GatewayGroup("MASTERS",
            [
                Nav("alter-ledger", "Ledger", 'L', 0, "AlterLedger"),
                Nav("alter-currency", "Currency", 'C', 0, "Currencies"),
                Nav("alter-cost-centre", "CosT centre", 'T', 3, "CostCentres"),
            ]),
            new GatewayGroup(string.Empty,
            [
                new GatewayItem("quit", "Quit", 'Q', 0, GatewayActionKind.Back),
            ]),
        ]);

    private static GatewayPanel DisplayMorePanel() => new(
        DisplayMorePanelId,
        "Display More Reports",
        [
            new GatewayGroup("ACCOUNTING",
            [
                Nav("trial-balance", "Trial Balance", 'T', 0, "TrialBalance"),
                Nav("day-book", "Day Book", 'D', 0, "Daybook"),
                Panel("account-books", "Account Books", 'A', 0, AccountBooksPanelId),
            ]),
            new GatewayGroup("CUSTOM REPORTS",
            [
                new GatewayItem(
                    "custom-reports", "Custom Reports", 'C', 0, GatewayActionKind.Disabled,
                    IsEnabled: false),
            ]),
            new GatewayGroup(string.Empty,
            [
                new GatewayItem("quit", "Quit", 'Q', 0, GatewayActionKind.Back),
            ]),
        ]);

    private static GatewayPanel AccountBooksPanel() => new(
        AccountBooksPanelId,
        "Account Books",
        [
            new GatewayGroup("SUMMARY",
            [
                Nav("ledger", "Ledger", 'L', 0, "SelectLedger"),
            ]),
            new GatewayGroup("REGISTERS",
            [
                Register("register-contra", "Contra", 'C', 0, VoucherType.Contra),
                Register("register-payment", "Payment", 'P', 0, VoucherType.Payment),
                Register("register-receipt", "Receipt", 'R', 0, VoucherType.Receipt),
                Register("register-sales", "Sales", 'S', 0, VoucherType.Sales),
                Register("register-purchase", "PUrchase", 'U', 1, VoucherType.Purchase),
                Register("register-journal", "Journal", 'J', 0, VoucherType.Journal),
            ]),
            new GatewayGroup(string.Empty,
            [
                new GatewayItem("quit", "Quit", 'Q', 0, GatewayActionKind.Back),
            ]),
        ]);

    private static GatewayItem Nav(string id, string label, char mnemonic, int index, string tag) =>
        new(id, label, mnemonic, index, GatewayActionKind.Navigate, NavigationTag: tag);

    private static GatewayItem Panel(string id, string label, char mnemonic, int index, string panelId) =>
        new(id, label, mnemonic, index, GatewayActionKind.OpenPanel, TargetPanelId: panelId);

    private static GatewayItem Register(string id, string label, char mnemonic, int index, VoucherType type) =>
        new(id, label, mnemonic, index, GatewayActionKind.DaybookFiltered, DaybookType: type);
}
