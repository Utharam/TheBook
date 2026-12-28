using TheBook.Core;

namespace TheBook_App.Services;

/// <summary>The interaction layout the user picked; persisted per user, never per book.</summary>
public enum AppLayout
{
    Utharam,
    Familiar,
}

/// <summary>
/// One global keyboard binding in a layout profile. <see cref="Keys"/> is the
/// display text (for example "F7" or "Alt+G"); <see cref="IsEnabled"/> is false
/// for planned bindings that belong to a later phase and must not be wired.
/// </summary>
public sealed record LayoutKeyBinding(
    string Keys,
    string Label,
    string CommandId,
    bool IsEnabled = true,
    string? PlannedPhase = null);

/// <summary>
/// One command row on the Familiar Gateway-style home sheet. Exactly one of
/// <see cref="NavigationTag"/>, <see cref="EntryType"/> or <see cref="ActionId"/>
/// describes where the row goes; <see cref="ActionId"/> covers shell-owned
/// actions such as "palette" and "shortcuts".
/// </summary>
public sealed record LayoutGatewayCommand(
    string Label,
    string ShortcutHint,
    string? NavigationTag = null,
    VoucherType? EntryType = null,
    string? ActionId = null,
    bool IsEnabled = true);

/// <summary>A titled group of commands on the Familiar Gateway-style home sheet.</summary>
public sealed record LayoutGatewayGroup(
    string Title,
    IReadOnlyList<LayoutGatewayCommand> Commands);

/// <summary>
/// The central shortcut profile for one layout: every global shell binding and
/// the Gateway command groups resolve through here instead of being scattered
/// as hard-coded logic per page. The two layouts differ only in which extras
/// are enabled; the accounting keys themselves are shared.
///
/// F8/F9 (Sales/Purchase), F11 (Features) and F12 (Configure) are present as
/// planned/disabled metadata for the Familiar layout only. They belong to the
/// later normalization phases (F2), so no accelerator is wired for them yet.
/// </summary>
public sealed class LayoutProfile
{
    private static readonly LayoutProfile UtharamProfile = new(
        AppLayout.Utharam,
        bindings: SharedBindings(),
        gatewayGroups: []);

    private static readonly LayoutProfile FamiliarProfile = new(
        AppLayout.Familiar,
        bindings:
        [
            .. SharedBindings(),
            new("F8", "New Sales", "entry.sales", IsEnabled: false, PlannedPhase: "F2"),
            new("F9", "New Purchase", "entry.purchase", IsEnabled: false, PlannedPhase: "F2"),
            new("F11", "Features", "features", IsEnabled: false, PlannedPhase: "F2"),
            new("F12", "Configure", "configure", IsEnabled: false, PlannedPhase: "F2"),
        ],
        gatewayGroups: FamiliarGatewayGroups());

    private LayoutProfile(
        AppLayout layout,
        IReadOnlyList<LayoutKeyBinding> bindings,
        IReadOnlyList<LayoutGatewayGroup> gatewayGroups)
    {
        Layout = layout;
        Bindings = bindings;
        GatewayGroups = gatewayGroups;
    }

    public AppLayout Layout { get; }

    public bool IsFamiliar => Layout == AppLayout.Familiar;

    /// <summary>All global bindings for this layout, including planned/disabled ones.</summary>
    public IReadOnlyList<LayoutKeyBinding> Bindings { get; }

    /// <summary>Gateway groups; only the Familiar layout renders a Gateway home.</summary>
    public IReadOnlyList<LayoutGatewayGroup> GatewayGroups { get; }

    /// <summary>The profile for a layout.</summary>
    public static LayoutProfile For(AppLayout layout) =>
        layout == AppLayout.Familiar ? FamiliarProfile : UtharamProfile;

    /// <summary>True when the named binding (for example "F3") is live in this layout.</summary>
    public bool IsBindingEnabled(string keys) =>
        Bindings.Any(binding =>
            binding.IsEnabled &&
            string.Equals(binding.Keys, keys, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Resolves a function-key display name ("F4".."F7") to its voucher type.
    /// Planned keys such as F8/F9 deliberately resolve to null until F2 wires them.
    /// </summary>
    public VoucherType? TryResolveEntryType(string? keys) => keys?.Trim().ToUpperInvariant() switch
    {
        "F4" when IsBindingEnabled("F4") => VoucherType.Contra,
        "F5" when IsBindingEnabled("F5") => VoucherType.Payment,
        "F6" when IsBindingEnabled("F6") => VoucherType.Receipt,
        "F7" when IsBindingEnabled("F7") => VoucherType.Journal,
        _ => null,
    };

    /// <summary>Maps an Alt+digit rail jump (1..8) to its destination tag, or null.</summary>
    public string? TryResolveRailTag(int digit) => digit switch
    {
        1 when IsBindingEnabled("Alt+1") => "Home",
        2 when IsBindingEnabled("Alt+2") => "Flows",
        3 when IsBindingEnabled("Alt+3") => "Daybook",
        4 when IsBindingEnabled("Alt+4") => "Ledger",
        5 when IsBindingEnabled("Alt+5") => "Reports",
        6 when IsBindingEnabled("Alt+6") => "OpeningBalances",
        7 when IsBindingEnabled("Alt+7") => "Accounts",
        8 when IsBindingEnabled("Alt+8") => "Settings",
        _ => null,
    };

    /// <summary>
    /// Footer hints for this layout, in display order. Planned/disabled
    /// bindings are excluded so the footer never advertises a dead key.
    /// </summary>
    public IReadOnlyList<(string Keys, string Label)> FooterHints => Layout switch
    {
        AppLayout.Familiar =>
        [
            ("Alt+G", "Go to"),
            ("Ctrl+K", "Commands"),
            ("F4", "Contra"),
            ("F5", "Payment"),
            ("F6", "Receipt"),
            ("F7", "Journal"),
            ("F1", "Keys"),
        ],
        _ =>
        [
            ("Alt+G", "Go to"),
            ("Ctrl+K", "Commands"),
            ("F4–F7", "New entry"),
            ("F1", "Keys"),
        ],
    };

    /// <summary>
    /// Shortcut-sheet rows (keys + action) for this layout. In Familiar mode the
    /// F4–F7 row expands into the individual voucher keys available now.
    /// </summary>
    public IReadOnlyList<(string Keys, string Action)> ShortcutSheetRows => Layout switch
    {
        AppLayout.Familiar =>
        [
            ("Alt+G / Ctrl+K", "Go to a screen, account, or action"),
            ("F1", "This shortcut sheet"),
            ("F3", "Company library"),
            ("Alt+1 ... Alt+8", "Home, Flows, Daybook, Ledger, Reports, Opening Balances, Accounts, Settings"),
            ("F4", "New Contra"),
            ("F5", "New Payment"),
            ("F6", "New Receipt"),
            ("F7", "New Journal (in place on a draft)"),
            ("Alt+F2", "Focus the date or period on this screen"),
            ("Esc", "Back; on Home asks before exiting"),
            ("Ctrl+F", "Find on reports, ledger, daybook, accounts, or flows"),
            ("Enter", "Open selected row / voucher / report account, or confirm a picker"),
            ("Tab / Shift+Tab", "Move between fields and controls"),
        ],
        _ =>
        [
            ("Alt+G / Ctrl+K", "Go to a screen, account, or action"),
            ("F1", "This shortcut sheet"),
            ("F3", "Company library"),
            ("Alt+1 ... Alt+8", "Home, Flows, Daybook, Ledger, Reports, Opening Balances, Accounts, Settings"),
            ("F4 / F5 / F6 / F7", "New Contra / Payment / Receipt / Journal (in place on a draft)"),
            ("Alt+F2", "Focus the date or period on this screen"),
            ("Esc", "Back; on Home asks before exiting"),
            ("Ctrl+F", "Find on reports, ledger, daybook, accounts, or flows"),
            ("Enter", "Open selected row / voucher / report account, or confirm a picker"),
            ("Tab / Shift+Tab", "Move between fields and controls"),
        ],
    };

    private static IReadOnlyList<LayoutKeyBinding> SharedBindings() =>
    [
        new("Alt+G", "Go to", "palette"),
        new("Ctrl+K", "Commands", "palette"),
        new("F1", "Shortcut sheet", "shortcuts"),
        new("F3", "Company library", "company-library"),
        new("Alt+F2", "Focus period", "period"),
        new("Alt+1", "Home", "rail.home"),
        new("Alt+2", "Flows", "rail.flows"),
        new("Alt+3", "Daybook", "rail.daybook"),
        new("Alt+4", "Ledger", "rail.ledger"),
        new("Alt+5", "Reports", "rail.reports"),
        new("Alt+6", "Opening balances", "rail.opening-balances"),
        new("Alt+7", "Chart of Accounts", "rail.accounts"),
        new("Alt+8", "Settings", "rail.settings"),
        new("F4", "New Contra", "entry.contra"),
        new("F5", "New Payment", "entry.payment"),
        new("F6", "New Receipt", "entry.receipt"),
        new("F7", "New Journal", "entry.journal"),
    ];

    private static IReadOnlyList<LayoutGatewayGroup> FamiliarGatewayGroups() =>
    [
        new("Transactions",
        [
            new("New Contra", "F4", EntryType: VoucherType.Contra),
            new("New Payment", "F5", EntryType: VoucherType.Payment),
            new("New Receipt", "F6", EntryType: VoucherType.Receipt),
            new("New Journal", "F7", EntryType: VoucherType.Journal),
            new("Daybook", "Alt+3", NavigationTag: "Daybook"),
            new("Flows", "Alt+2", NavigationTag: "Flows"),
        ]),
        new("Masters",
        [
            new("Chart of Accounts", "Alt+7", NavigationTag: "Accounts"),
            new("Opening Balances", "Alt+6", NavigationTag: "OpeningBalances"),
            new("Ledger", "Alt+4", NavigationTag: "Ledger"),
            new("Company library", "F3", NavigationTag: "CompanyLibrary"),
        ]),
        new("Reports",
        [
            new("Balance Sheet", "Alt+5", NavigationTag: "BalanceSheet"),
            new("Profit & Loss", "Alt+5", NavigationTag: "ProfitAndLoss"),
            new("Trial Balance", "Alt+5", NavigationTag: "TrialBalance"),
            new("All reports", "Alt+5", NavigationTag: "Reports"),
        ]),
        new("Utilities",
        [
            new("Go to…", "Alt+G", ActionId: "palette"),
            new("Settings", "Alt+8", NavigationTag: "Settings"),
            new("Keyboard shortcuts", "F1", ActionId: "shortcuts"),
        ]),
    ];
}
