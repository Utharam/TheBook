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
/// The central shortcut profile for one layout: every global shell binding
/// resolves through here instead of being scattered as hard-coded logic per
/// page. The Gateway panels themselves live in <see cref="FamiliarGatewayMenu"/>.
/// The two layouts differ only in which extras are enabled; the accounting
/// keys themselves are shared.
///
/// F8/F9 (Sales/Purchase) are live in the Familiar layout only; the global
/// shell keys resolve through <see cref="TryResolveEntryType"/> so Utharam
/// never activates them, and the per-book Sales &amp; Purchase feature flag
/// gates them further in the shell. F11 (Features) is live in both layouts
/// when a book is open. F12 (Configure) stays present as planned/disabled
/// metadata here — it lives on the report pages themselves.
/// </summary>
public sealed class LayoutProfile
{
    private static readonly LayoutProfile UtharamProfile = new(
        AppLayout.Utharam,
        bindings: SharedBindings());

    private static readonly LayoutProfile FamiliarProfile = new(
        AppLayout.Familiar,
        bindings:
        [
            .. SharedBindings(),
            new("F8", "New Sales", "entry.sales"),
            new("F9", "New Purchase", "entry.purchase"),
            new("F12", "Configure", "configure", IsEnabled: false, PlannedPhase: "F2"),
        ]);

    private LayoutProfile(
        AppLayout layout,
        IReadOnlyList<LayoutKeyBinding> bindings)
    {
        Layout = layout;
        Bindings = bindings;
    }

    public AppLayout Layout { get; }

    public bool IsFamiliar => Layout == AppLayout.Familiar;

    /// <summary>All global bindings for this layout, including planned/disabled ones.</summary>
    public IReadOnlyList<LayoutKeyBinding> Bindings { get; }

    /// <summary>The profile for a layout.</summary>
    public static LayoutProfile For(AppLayout layout) =>
        layout == AppLayout.Familiar ? FamiliarProfile : UtharamProfile;

    /// <summary>True when the named binding (for example "F3") is live in this layout.</summary>
    public bool IsBindingEnabled(string keys) =>
        Bindings.Any(binding =>
            binding.IsEnabled &&
            string.Equals(binding.Keys, keys, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Resolves a function-key display name ("F4".."F9") to its voucher type.
    /// F8/F9 resolve only where the layout enables them (Familiar), so the
    /// shell's global entry keys stay inert in Utharam.
    /// </summary>
    public VoucherType? TryResolveEntryType(string? keys) => keys?.Trim().ToUpperInvariant() switch
    {
        "F4" when IsBindingEnabled("F4") => VoucherType.Contra,
        "F5" when IsBindingEnabled("F5") => VoucherType.Payment,
        "F6" when IsBindingEnabled("F6") => VoucherType.Receipt,
        "F7" when IsBindingEnabled("F7") => VoucherType.Journal,
        "F8" when IsBindingEnabled("F8") => VoucherType.Sales,
        "F9" when IsBindingEnabled("F9") => VoucherType.Purchase,
        _ => null,
    };

    /// <summary>Maps an Alt+digit rail jump (1..8) to its destination tag, or null.</summary>
    public string? TryResolveRailTag(int digit) => digit switch
    {
        1 when IsBindingEnabled("Alt+1") => "Home",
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
            ("Ctrl+K", "Agent"),
            ("C\u2013Q", "Gateway"),
            ("F4", "Contra"),
            ("F5", "Payment"),
            ("F6", "Receipt"),
            ("F7", "Journal"),
            ("F8", "Sales"),
            ("F9", "Purchase"),
            ("Alt+C", "Cost centre"),
            ("Alt+B", "Bill allocation"),
            ("F11", "Features"),
            ("F1", "Keys"),
        ],
        _ =>
        [
            ("Alt+G", "Go to"),
            ("Ctrl+K", "Agent"),
            ("F4–F7", "New entry"),
            ("Alt+C", "Cost centre"),
            ("Alt+B", "Bill allocation"),
            ("F11", "Features"),
            ("F1", "Keys"),
        ],
    };

    /// <summary>
    /// Shortcut-sheet rows (keys + action) for this layout. In Familiar mode the
    /// F4–F9 rows expand into the individual voucher keys available now.
    /// </summary>
    public IReadOnlyList<(string Keys, string Action)> ShortcutSheetRows => Layout switch
    {
        AppLayout.Familiar =>
        [
            ("Alt+G", "Go to a screen, account, or action"),
            ("Ctrl+K", "Agent console — read-only book questions and local commands"),
            ("F1", "This shortcut sheet"),
            ("F3", "Company library"),
            ("Alt+1, Alt+3 ... Alt+8", "Home (Dashboard in Familiar), Daybook, Ledger, Reports, Opening Balances, Accounts, Settings"),
            ("Alt+2", "Copy the current transaction as a new Journal draft (Voucher detail, Daybook, Ledger row)"),
            ("C / A / H", "Gateway: Create or Alter (Ledger, Currency, Cost centre), Chart of Accounts"),
            ("V / K", "Gateway: Vouchers, Daybook"),
            ("B / P / R / D / O", "Gateway: Balance Sheet, Profit & Loss, Ratio Analysis, Display More Reports, Dashboard"),
            ("T / D / A (in Display)", "Trial Balance, Day Book, Account Books"),
            ("L (in Account Books)", "Select Ledger — choose an account, Enter opens its statement; letter registers open that voucher type in the Daybook"),
            ("Q", "Gateway: Quit \u2014 back one panel, or exit prompt at the root"),
            ("F4", "New Contra"),
            ("F5", "New Payment"),
            ("F6", "New Receipt"),
            ("F7", "New Journal (in place on a draft)"),
            ("F8", "New Sales (in place on a draft; hidden when Sales & Purchase is off in F11)"),
            ("F9", "New Purchase (in place on a draft; hidden when Sales & Purchase is off in F11)"),
            ("Alt+C", "Cost centre allocation on a journal line (hidden when Cost Centres is off in F11)"),
            ("Alt+B", "Bill allocation on a journal line (hidden when Bill-wise is off in F11)"),
            ("F11", "Book Features — Sales & Purchase, Forex, Cost Centres and Bill-wise for this book"),
            ("F12", "Configure on report pages (Trial Balance, Profit & Loss, Balance Sheet)"),
            ("Alt+F2", "Focus the date or period on this screen"),
            ("Alt+N", "Add audit note (Ledger, Voucher detail, Daybook)"),
            ("Esc", "Gateway: back one panel (exit prompt at the root); Dashboard: go to Gateway; elsewhere: back"),
            ("Ctrl+F", "Find on reports, ledger, daybook, accounts, or flows"),
            ("Enter", "Open selected row / voucher / report account, or confirm a picker"),
            ("Tab / Shift+Tab", "Move between fields and controls"),
        ],
        _ =>
        [
            ("Alt+G", "Go to a screen, account, or action"),
            ("Ctrl+K", "Agent console — read-only book questions and local commands"),
            ("F1", "This shortcut sheet"),
            ("F3", "Company library"),
            ("Alt+1, Alt+3 ... Alt+8", "Home, Daybook, Ledger, Reports, Opening Balances, Accounts, Settings"),
            ("Alt+2", "Copy the current transaction as a new Journal draft (Voucher detail, Daybook, Ledger row)"),
            ("F4 / F5 / F6 / F7", "New Contra / Payment / Receipt / Journal (in place on a draft; F8/F9 switch type on the entry screen)"),
            ("Alt+C", "Cost centre allocation on a journal line (hidden when Cost Centres is off in F11)"),
            ("Alt+B", "Bill allocation on a journal line (hidden when Bill-wise is off in F11)"),
            ("F11", "Book Features — Sales & Purchase, Forex, Cost Centres and Bill-wise for this book"),
            ("F12", "Configure on report pages (Trial Balance, Profit & Loss, Balance Sheet)"),
            ("Alt+F2", "Focus the date or period on this screen"),
            ("Alt+N", "Add audit note (Ledger, Voucher detail, Daybook)"),
            ("Esc", "Back; on Home asks before exiting"),
            ("Ctrl+F", "Find on reports, ledger, daybook, accounts, or flows"),
            ("Enter", "Open selected row / voucher / report account, or confirm a picker"),
            ("Tab / Shift+Tab", "Move between fields and controls"),
        ],
    };

    private static IReadOnlyList<LayoutKeyBinding> SharedBindings() =>
    [
        new("Alt+G", "Go to", "palette"),
        new("Ctrl+K", "Agent", "agent-console"),
        new("F1", "Shortcut sheet", "shortcuts"),
        new("F3", "Company library", "company-library"),
        new("Alt+F2", "Focus period", "period"),
        new("Alt+1", "Home", "rail.home"),
        new("Alt+2", "Copy transaction", "entry.copy"),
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
        new("Alt+C", "Cost centre allocation", "costcentres.allocate"),
        new("Alt+B", "Bill allocation", "bills.allocate"),
        new("F11", "Features", "features"),
    ];
}
