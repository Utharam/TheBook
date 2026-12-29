using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using TheBook.Core;
using TheBook.Data;

namespace TheBook_App.ViewModels;

/// <summary>One posting account offered by the Select Ledger list.</summary>
public sealed record SelectLedgerItem(Account Account, string Label, string GroupName)
{
    public string Code => Account.Code;

    public string Name => Account.Name;

    public override string ToString() => Label;
}

/// <summary>
/// The Select Ledger list reached from the Familiar Gateway (D→A→L): every
/// active posting (non-group) account, filterable by typing, with arrow keys
/// moving through the list and Enter opening that account's statement.
/// </summary>
public partial class SelectLedgerViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private IReadOnlyList<SelectLedgerItem> _all = [];

    public SelectLedgerViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
    }

    /// <summary>The filtered posting accounts shown in the list.</summary>
    public ObservableCollection<SelectLedgerItem> Items { get; } = [];

    /// <summary>Text typed in the filter box; matching is over code and name.</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>The highlighted account; Enter opens its statement.</summary>
    [ObservableProperty]
    public partial SelectLedgerItem? SelectedItem { get; set; }

    /// <summary>Count / no-match line under the filter box.</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    /// <summary>True when the list has an account to open.</summary>
    public bool HasSelection => SelectedItem is not null;

    partial void OnSelectedItemChanged(SelectLedgerItem? value) =>
        OnPropertyChanged(nameof(HasSelection));

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    public async Task LoadAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            _all = [];
            Items.Clear();
            SelectedItem = null;
            StatusText = "Open a book to select a ledger.";
            return;
        }

        var accounts = await new AccountRepository(session).GetAllAsync();
        var byId = accounts.ToDictionary(account => account.Id);
        _all = accounts
            .Where(account => !account.IsGroup && account.IsActive)
            .OrderBy(account => account.Code, StringComparer.OrdinalIgnoreCase)
            .Select(account =>
            {
                var groupName = account.ParentId is Guid parentId &&
                    byId.TryGetValue(parentId, out var parent)
                    ? parent.Name
                    : string.Empty;
                return new SelectLedgerItem(
                    account,
                    $"{account.Code} {account.Name}",
                    groupName);
            })
            .ToList();

        ApplyFilter();
    }

    /// <summary>
    /// Rebuilds the visible list from the search text, keeping the current
    /// selection when it still matches and otherwise highlighting the first.
    /// </summary>
    public void ApplyFilter()
    {
        var previous = SelectedItem;
        Items.Clear();
        foreach (var item in _all.Where(item => AccountSearch.Matches(item.Account, SearchText)))
        {
            Items.Add(item);
        }

        SelectedItem = Items.FirstOrDefault(item => ReferenceEquals(item.Account, previous?.Account))
            ?? Items.FirstOrDefault();

        StatusText = Items.Count switch
        {
            0 => _all.Count == 0 ? "No posting accounts in this book yet." : "No matching accounts",
            1 => "1 account — Enter opens its statement",
            var count => $"{count} accounts — ↑↓ to move, Enter opens the statement",
        };
    }

    /// <summary>Moves the highlight through the visible accounts, wrapping at the ends.</summary>
    public void MoveSelection(int delta)
    {
        if (Items.Count == 0)
        {
            SelectedItem = null;
            return;
        }

        var index = SelectedItem is null ? -1 : Items.IndexOf(SelectedItem);
        var next = index < 0
            ? (delta < 0 ? Items.Count - 1 : 0)
            : (int)Math.Clamp((long)index + delta, 0, Items.Count - 1);
        if (index >= 0 && delta > 0 && index == Items.Count - 1)
        {
            next = 0;
        }
        else if (index >= 0 && delta < 0 && index == 0)
        {
            next = Items.Count - 1;
        }

        SelectedItem = Items[next];
    }

    /// <summary>The account Enter would open, if any.</summary>
    public SelectLedgerItem? CurrentItem => SelectedItem ?? Items.FirstOrDefault();
}
