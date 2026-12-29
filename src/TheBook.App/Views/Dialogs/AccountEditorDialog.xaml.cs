using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TheBook.Core;
using TheBook_App.ViewModels;

namespace TheBook_App.Views.Dialogs;

/// <summary>
/// Add/edit dialog for one chart-of-accounts entry. Structural validation runs
/// through the view model on Save and is shown inline; an invalid draft keeps
/// the dialog open with the errors listed.
/// </summary>
public sealed partial class AccountEditorDialog : ContentDialog
{
    private readonly Func<AccountDraft, IReadOnlyList<string>> _validate;
    private readonly Guid? _editingId;

    public AccountEditorDialog(
        AccountDraft initial,
        IReadOnlyList<Account> accounts,
        Func<AccountDraft, IReadOnlyList<string>> validate)
    {
        InitializeComponent();
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(validate);

        _validate = validate;
        _editingId = initial.Id;
        Title = initial.Id is null ? "Add account" : "Edit account";

        CodeBox.Text = initial.Code;
        NameBox.Text = initial.Name;
        DescriptionBox.Text = initial.Description ?? string.Empty;
        GroupCheck.IsChecked = initial.IsGroup;
        BillWiseCheck.IsChecked = initial.IsBillWise && !initial.IsGroup;
        UpdateBillWiseCheck();
        GroupCheck.Checked += OnGroupCheckedChanged;
        GroupCheck.Unchecked += OnGroupCheckedChanged;

        TypeBox.ItemsSource = Enum.GetValues<AccountType>().ToList();
        TypeBox.SelectedItem = initial.Type;

        var options = ParentOptions(accounts, initial.Id);
        ParentBox.ItemsSource = options;
        ParentBox.DisplayMemberPath = nameof(ParentOption.Label);
        ParentBox.SelectedItem = options.FirstOrDefault(option => option.Id == initial.ParentId);

        PrimaryButtonClick += OnPrimaryButtonClick;
        Opened += OnOpened;
    }

    private void OnGroupCheckedChanged(object sender, RoutedEventArgs args) => UpdateBillWiseCheck();

    private void UpdateBillWiseCheck()
    {
        var isGroup = GroupCheck.IsChecked == true;
        BillWiseCheck.IsEnabled = !isGroup;
        if (isGroup)
        {
            BillWiseCheck.IsChecked = false;
        }
    }

    private void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        if (string.IsNullOrWhiteSpace(CodeBox.Text))
        {
            CodeBox.Focus(FocusState.Programmatic);
        }
        else
        {
            NameBox.Focus(FocusState.Programmatic);
            NameBox.SelectAll();
        }
    }

    /// <summary>The validated draft, set only when the dialog was confirmed.</summary>
    public AccountDraft? Draft { get; private set; }

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        var draft = new AccountDraft(
            _editingId,
            (ParentBox.SelectedItem as ParentOption)?.Id,
            CodeBox.Text.Trim(),
            NameBox.Text.Trim(),
            TypeBox.SelectedItem is AccountType type ? type : AccountType.Asset,
            GroupCheck.IsChecked == true,
            string.IsNullOrWhiteSpace(DescriptionBox.Text) ? null : DescriptionBox.Text.Trim(),
            BillWiseCheck.IsChecked == true && GroupCheck.IsChecked != true);

        var errors = _validate(draft);
        if (errors.Count > 0)
        {
            args.Cancel = true;
            ErrorText.Text = string.Join("\n", errors);
            return;
        }

        Draft = draft;
    }

    /// <summary>Offers every group except the account itself and its descendants.</summary>
    private static IReadOnlyList<ParentOption> ParentOptions(
        IReadOnlyList<Account> accounts,
        Guid? editingId)
    {
        var options = new List<ParentOption> { new(null, "(none - root)") };
        var tree = CoatTree.Build(accounts);

        var excluded = new HashSet<Guid>();
        if (editingId is Guid id)
        {
            excluded.Add(id);
            var self = Find(tree, id);
            if (self is not null)
            {
                CollectIds(self.Children, excluded);
            }
        }

        Walk(tree, 0, options, excluded);
        return options;
    }

    private static void Walk(
        IReadOnlyList<AccountNode> nodes,
        int depth,
        List<ParentOption> options,
        HashSet<Guid> excluded)
    {
        foreach (var node in nodes)
        {
            if (!node.Account.IsGroup || excluded.Contains(node.Account.Id))
            {
                continue;
            }

            var indent = new string(' ', depth * 2);
            options.Add(new ParentOption(
                node.Account.Id,
                $"{indent}{node.Account.Code}  {node.Account.Name}"));
            Walk(node.Children, depth + 1, options, excluded);
        }
    }

    private static AccountNode? Find(IReadOnlyList<AccountNode> nodes, Guid id)
    {
        foreach (var node in nodes)
        {
            if (node.Account.Id == id)
            {
                return node;
            }

            var found = Find(node.Children, id);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static void CollectIds(IReadOnlyList<AccountNode> nodes, HashSet<Guid> ids)
    {
        foreach (var node in nodes)
        {
            if (!ids.Add(node.Account.Id))
            {
                continue;
            }

            CollectIds(node.Children, ids);
        }
    }

    private sealed record ParentOption(Guid? Id, string Label);
}
