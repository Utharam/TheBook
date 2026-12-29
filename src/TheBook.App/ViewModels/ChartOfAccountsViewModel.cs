using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TheBook.Core;
using TheBook.Data;

namespace TheBook_App.ViewModels;

/// <summary>What the account editor sends back to the view model.</summary>
public sealed record AccountDraft(
    Guid? Id,
    Guid? ParentId,
    string Code,
    string Name,
    AccountType Type,
    bool IsGroup,
    string? Description,
    bool IsBillWise = false);

/// <summary>
/// Edits the chart of accounts through the same structural rules the ledger
/// uses: <see cref="CoatTree.Validate"/> is applied to the candidate tree on
/// every add or edit, so children of posting accounts, type mismatches,
/// cycles and duplicate codes are refused before anything is written.
/// </summary>
public partial class ChartOfAccountsViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private IReadOnlyList<Account> _allAccounts = [];

    public ChartOfAccountsViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
    }

    /// <summary>The page shows the editor and returns the draft, or null on cancel.</summary>
    public event Func<AccountDraft, Task<AccountDraft?>>? EditRequested;

    public ObservableCollection<AccountNode> Roots { get; } = [];

    /// <summary>Flat account list, used to populate the editor's parent choices.</summary>
    public IReadOnlyList<Account> Accounts { get; private set; } = [];

    [ObservableProperty]
    public partial AccountNode? SelectedAccount { get; set; }

    partial void OnSelectedAccountChanged(AccountNode? value)
    {
        OnPropertyChanged(nameof(HasSelectedAccount));
        OnPropertyChanged(nameof(CanSetOpeningBalance));
        OnPropertyChanged(nameof(ActiveStatusText));
        OnPropertyChanged(nameof(BillWiseStatusText));
    }

    /// <summary>True when an account is selected in the tree.</summary>
    public bool HasSelectedAccount => SelectedAccount is not null;

    /// <summary>Opening balances apply only to posting accounts, never groups.</summary>
    public bool CanSetOpeningBalance => SelectedAccount is { Account.IsGroup: false };

    /// <summary>Readable active/inactive state instead of a raw boolean.</summary>
    public string ActiveStatusText => SelectedAccount is null
        ? string.Empty
        : SelectedAccount.Account.IsActive ? "Active" : "Inactive";

    /// <summary>
    /// Bill-wise state of the selected account. The master flag can be seen
    /// and edited even while the F11 Bill-wise feature is off — the feature
    /// only hides the entry screens, never the account's stored setting.
    /// </summary>
    public string BillWiseStatusText => SelectedAccount is null
        ? string.Empty
        : SelectedAccount.Account.IsBillWise
            ? "Bill-wise: bill-by-bill details maintained"
            : SelectedAccount.Account.IsGroup
                ? "Bill-wise: not applicable (group)"
                : "Bill-wise: not maintained";

    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    /// <summary>Flat matching accounts shown while the filter box has text.</summary>
    public ObservableCollection<AccountNode> FilterMatches { get; } = [];

    public bool IsFiltering => !string.IsNullOrWhiteSpace(FilterText);

    partial void OnFilterTextChanged(string value)
    {
        UpdateFilterMatches();
        OnPropertyChanged(nameof(IsFiltering));
    }

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    public async Task LoadAsync()
    {
        var session = _shell.Session;
        if (session is null)
        {
            Roots.Clear();
            Accounts = [];
            _allAccounts = [];
            ErrorText = "Open a book before editing its chart of accounts.";
            return;
        }

        var accounts = await new AccountRepository(session).GetAllAsync();
        Accounts = accounts;
        _allAccounts = accounts;
        RebuildRoots();
        UpdateFilterMatches();

        SelectedAccount = null;
        StatusText = $"{accounts.Count} accounts in the chart.";
    }

    private void RebuildRoots()
    {
        Roots.Clear();
        foreach (var root in CoatTree.Build(_allAccounts))
        {
            Roots.Add(root);
        }
    }

    private void UpdateFilterMatches()
    {
        FilterMatches.Clear();
        var query = FilterText.Trim();
        if (query.Length == 0)
        {
            return;
        }

        foreach (var account in _allAccounts
                     .Where(account =>
                         account.Code.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                         account.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(account => account.Code, StringComparer.Ordinal))
        {
            FilterMatches.Add(new AccountNode(account, []));
        }
    }

    /// <summary>Validates a draft against the current tree without writing anything.</summary>
    public IReadOnlyList<string> Validate(AccountDraft draft)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(draft.Code))
        {
            errors.Add("Enter an account code.");
        }

        if (string.IsNullOrWhiteSpace(draft.Name))
        {
            errors.Add("Enter an account name.");
        }

        if (draft.IsGroup && draft.IsBillWise)
        {
            errors.Add("A group account cannot maintain bill-by-bill details. Uncheck Group, or uncheck \"Maintain bill-by-bill details\".");
        }

        var candidate = new Account(
            draft.Id ?? Guid.NewGuid(),
            draft.ParentId,
            draft.Code,
            draft.Name,
            draft.Type,
            draft.IsGroup,
            true,
            draft.Description,
            draft.IsBillWise);

        var tree = draft.Id is Guid existingId
            ? Accounts.Select(account => account.Id == existingId ? candidate : account).ToList()
            : [.. Accounts, candidate];

        if (draft.Id is Guid groupId && !draft.IsGroup && tree.Any(a => a.ParentId == groupId))
        {
            errors.Add("A group with child accounts cannot become a posting account.");
        }

        errors.AddRange(CoatTree.Validate(tree));
        return errors.Distinct(StringComparer.Ordinal).ToList();
    }

    [RelayCommand]
    private async Task AddGroupAsync(AccountNode? parent)
    {
        var (parentId, type) = SeedFor(parent);
        NotePostingParentFallback(parent);
        await EditDraftAsync(new AccountDraft(null, parentId, string.Empty, string.Empty, type, true, null));
    }

    [RelayCommand]
    private async Task AddAccountAsync(AccountNode? parent)
    {
        var (parentId, type) = SeedFor(parent);
        NotePostingParentFallback(parent);
        await EditDraftAsync(new AccountDraft(null, parentId, string.Empty, string.Empty, type, false, null));
    }

    [RelayCommand]
    private async Task EditAsync(AccountNode? node)
    {
        if (EditRequested is null)
        {
            ErrorText = "The account editor is not available.";
            return;
        }

        var account = node?.Account;
        var seed = account is null
            ? new AccountDraft(null, null, string.Empty, string.Empty, AccountType.Asset, false, null)
            : new AccountDraft(
                account.Id,
                account.ParentId,
                account.Code,
                account.Name,
                account.Type,
                account.IsGroup,
                account.Description,
                account.IsBillWise);

        var draft = await EditRequested(seed);
        if (draft is not null)
        {
            await PersistAsync(draft);
        }
    }

    [RelayCommand]
    private async Task DeactivateAsync(AccountNode? node)
    {
        if (node is null)
        {
            ErrorText = "Select an account to deactivate.";
            return;
        }

        var session = _shell.Session;
        if (session is null)
        {
            ErrorText = "Open a book before deactivating an account.";
            return;
        }

        if (!node.Account.IsActive)
        {
            StatusText = $"{node.Account.Code} is already inactive.";
            return;
        }

        if (node.Account.IsGroup &&
            Accounts.Any(child => child.ParentId == node.Account.Id && child.IsActive))
        {
            ErrorText =
                $"Cannot deactivate {node.Account.Code}: it still has active child accounts. " +
                "Deactivate or move the children first.";
            return;
        }

        // Deactivation is allowed for accounts with history: posted vouchers stay
        // immutable and the account remains in reports, but it cannot accept new
        // postings. Deletion is the operation the spec forbids for referenced accounts.
        await new AccountRepository(session).DeactivateAsync(node.Account.Id);
        ErrorText = string.Empty;
        await LoadAsync();
        StatusText = $"{node.Account.Code} deactivated. Its history remains in reports.";
    }

    [RelayCommand]
    private void SetOpeningBalance(AccountNode? node)
    {
        if (node is null)
        {
            ErrorText = "Select a posting account first.";
            return;
        }

        if (node.Account.IsGroup)
        {
            ErrorText = "Opening balances can only be set on a posting account, not a group.";
            return;
        }

        ErrorText = string.Empty;
        _shell.RequestOpeningBalances(node.Account.Id);
    }

    private void NotePostingParentFallback(AccountNode? node)
    {
        StatusText = node is { Account.IsGroup: false }
            ? "Posting accounts cannot have children; the new entry is placed under their parent group."
            : string.Empty;
    }

    private static (Guid? ParentId, AccountType Type) SeedFor(AccountNode? node)
    {
        if (node is null)
        {
            return (null, AccountType.Asset);
        }

        return node.Account.IsGroup
            ? (node.Account.Id, node.Account.Type)
            : (node.Account.ParentId, node.Account.Type);
    }

    private async Task EditDraftAsync(AccountDraft seed)
    {
        if (EditRequested is null)
        {
            ErrorText = "The account editor is not available.";
            return;
        }

        var draft = await EditRequested(seed);
        if (draft is not null)
        {
            await PersistAsync(draft);
        }
    }

    private async Task PersistAsync(AccountDraft draft)
    {
        var errors = Validate(draft);
        if (errors.Count > 0)
        {
            ErrorText = string.Join(" ", errors);
            return;
        }

        var session = _shell.Session;
        if (session is null)
        {
            ErrorText = "Open a book before editing its chart of accounts.";
            return;
        }

        var existing = draft.Id is Guid id
            ? Accounts.FirstOrDefault(account => account.Id == id)
            : null;
        var account = new Account(
            draft.Id ?? Guid.NewGuid(),
            draft.ParentId,
            draft.Code,
            draft.Name,
            draft.Type,
            draft.IsGroup,
            existing?.IsActive ?? true,
            draft.Description,
            draft.IsBillWise && !draft.IsGroup);

        var repository = new AccountRepository(session);
        if (draft.Id is null)
        {
            await repository.InsertAsync(account);
        }
        else
        {
            await repository.UpdateAsync(account);
        }

        ErrorText = string.Empty;
        await LoadAsync();
        StatusText = $"Saved {account.Code} {account.Name}.";
    }
}
