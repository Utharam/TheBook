using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using TheBook.Core;
using TheBook.Core.Audit;
using TheBook.Data;
using TheBook.Data.Audit;
using TheBook_App.Controls;
using TheBook_App.ViewModels;
using Windows.System;

namespace TheBook_App.Views.Dialogs;

/// <summary>
/// The shared dialog for recording one append-only audit note. Notes are
/// created through <see cref="AuditNoteService"/> with zero ledger impact;
/// a failed save keeps the dialog open with the typed input intact.
/// Ctrl+Enter saves; Esc cancels, asking before discarding a typed narrative.
/// </summary>
public sealed partial class AuditNoteDialog : ContentDialog
{
    private readonly BookSession _session;
    private readonly Guid? _prefillAccountId;
    private readonly Guid? _voucherId;
    private readonly AuditReason[] _reasons = Enum.GetValues<AuditReason>();
    private Account? _selectedAccount;
    private bool _saving;
    private bool _saved;
    private bool _discardConfirmed;

    public AuditNoteDialog(
        BookSession session,
        DateOnly date,
        Guid? accountId = null,
        Guid? voucherId = null,
        AuditReason reason = AuditReason.Other,
        string? voucherLabel = null,
        string? narrativePlaceholder = null)
    {
        InitializeComponent();
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
        _prefillAccountId = accountId;
        _voucherId = voucherId;

        DateBox.Date = new DateTimeOffset(
            date.Year, date.Month, date.Day, 0, 0, 0, DateTimeOffset.Now.Offset);
        ReasonBox.ItemsSource = _reasons.Select(AuditReasonCodes.DisplayLabel).ToList();
        ReasonBox.SelectedIndex = Math.Max(0, Array.IndexOf(_reasons, reason));

        if (voucherId is Guid id)
        {
            VoucherText.Text = string.IsNullOrWhiteSpace(voucherLabel)
                ? $"Linked voucher: {id}"
                : voucherLabel;
            VoucherText.Visibility = Visibility.Visible;
        }

        if (!string.IsNullOrWhiteSpace(narrativePlaceholder))
        {
            NarrativeBox.PlaceholderText = narrativePlaceholder;
        }

        AccountPicker.AccountChosen += OnAccountChosen;
        PrimaryButtonClick += OnPrimaryButtonClick;
        Closing += OnClosing;
        Opened += OnOpened;
        PreviewKeyDown += OnDialogPreviewKeyDown;
        UpdateCounter();
    }

    /// <summary>The saved note; set only after the service accepted it.</summary>
    public AuditNote? ResultNote { get; private set; }

    /// <summary>Shows the dialog over <paramref name="xamlRoot"/> and returns the saved note, if any.</summary>
    public static async Task<AuditNote?> ShowAsync(
        XamlRoot xamlRoot,
        BookSession session,
        DateOnly date,
        Guid? accountId = null,
        Guid? voucherId = null,
        AuditReason reason = AuditReason.Other,
        string? voucherLabel = null,
        string? narrativePlaceholder = null)
    {
        var dialog = new AuditNoteDialog(
            session,
            date,
            accountId,
            voucherId,
            reason,
            voucherLabel,
            narrativePlaceholder)
        {
            XamlRoot = xamlRoot,
        };
        await dialog.ShowAsync();
        return dialog.ResultNote;
    }

    private async void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        await LoadAccountsAsync();
        NarrativeBox.Focus(FocusState.Programmatic);
    }

    private async Task LoadAccountsAsync()
    {
        try
        {
            var accounts = await new AccountRepository(_session).GetAllAsync();
            var byId = accounts.ToDictionary(account => account.Id);
            var choices = accounts
                .Where(account => !account.IsGroup)
                .OrderBy(account => account.Code, StringComparer.OrdinalIgnoreCase)
                .Select(account => new AccountChoice(
                    account,
                    $"{account.Code} {account.Name}",
                    account.ParentId is Guid parentId && byId.TryGetValue(parentId, out var parent)
                        ? parent.Name
                        : string.Empty,
                    string.Empty))
                .ToList();
            AccountPicker.Suggestions = choices;

            if (_prefillAccountId is Guid prefillId &&
                choices.FirstOrDefault(choice => choice.Account.Id == prefillId) is { } choice)
            {
                _selectedAccount = choice.Account;
                AccountPicker.Text = choice.Label;
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            ShowErrors(["Accounts could not be loaded: " + exception.Message]);
        }
    }

    private void OnAccountChosen(object? sender, AccountChosenEventArgs args) =>
        _selectedAccount = args.Account;

    private void OnClearAccountClick(object sender, RoutedEventArgs args)
    {
        _selectedAccount = null;
        AccountPicker.Text = string.Empty;
    }

    private void OnNarrativeTextChanged(object sender, TextChangedEventArgs args) => UpdateCounter();

    private void UpdateCounter() =>
        CounterText.Text = $"{NarrativeBox.Text.Length} / {AuditNoteValidator.MaxNarrativeLength}";

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        // The save is async; keep the dialog open until the service answers.
        args.Cancel = true;
        _ = SaveAsync();
    }

    private async Task SaveAsync()
    {
        if (_saving || _saved)
        {
            return;
        }

        var narrative = NarrativeBox.Text.Trim();
        if (narrative.Length == 0)
        {
            ShowErrors(["Audit note narrative is required."]);
            NarrativeBox.Focus(FocusState.Programmatic);
            return;
        }

        _saving = true;
        IsPrimaryButtonEnabled = false;
        ErrorText.Visibility = Visibility.Collapsed;
        DiscardPanel.Visibility = Visibility.Collapsed;
        try
        {
            var date = DateOnly.FromDateTime(DateBox.Date.Date);
            var reason = ReasonBox.SelectedIndex >= 0 && ReasonBox.SelectedIndex < _reasons.Length
                ? _reasons[ReasonBox.SelectedIndex]
                : AuditReason.Other;
            var result = await new AuditNoteService(_session).AddAsync(
                date,
                _selectedAccount?.Id,
                _voucherId,
                null,
                reason,
                narrative);
            if (!result.Success || result.Note is null)
            {
                ShowErrors(result.Errors.Count > 0
                    ? result.Errors
                    : ["The audit note could not be saved."]);
                return;
            }

            ResultNote = result.Note;
            _saved = true;
            Hide();
        }
        catch (Exception exception)
        {
            ShowErrors([exception.Message]);
        }
        finally
        {
            _saving = false;
            IsPrimaryButtonEnabled = true;
        }
    }

    private void ShowErrors(IReadOnlyList<string> errors)
    {
        ErrorText.Text = string.Join("\n", errors);
        ErrorText.Visibility = Visibility.Visible;
    }

    private void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
    {
        if (_saved || _discardConfirmed || string.IsNullOrWhiteSpace(NarrativeBox.Text))
        {
            return;
        }

        args.Cancel = true;
        DiscardPanel.Visibility = Visibility.Visible;
    }

    private void OnKeepWritingClick(object sender, RoutedEventArgs args)
    {
        DiscardPanel.Visibility = Visibility.Collapsed;
        NarrativeBox.Focus(FocusState.Programmatic);
    }

    private void OnDiscardClick(object sender, RoutedEventArgs args)
    {
        _discardConfirmed = true;
        Hide();
    }

    private void OnDialogPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var controlDown = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (e.Key == VirtualKey.Enter && controlDown)
        {
            e.Handled = true;
            _ = SaveAsync();
            return;
        }

        if (e.Key == VirtualKey.Escape && !IsFocusInsideDateOrAccountPickers())
        {
            // Let the dialog's own Closing guard show the discard prompt when
            // a narrative is typed; with an empty narrative it just closes.
            if (!string.IsNullOrWhiteSpace(NarrativeBox.Text) &&
                DiscardPanel.Visibility != Visibility.Visible)
            {
                e.Handled = true;
                DiscardPanel.Visibility = Visibility.Visible;
            }
        }
    }

    private bool IsFocusInsideDateOrAccountPickers()
    {
        if (XamlRoot is null)
        {
            return false;
        }

        var focused = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
        while (focused is not null)
        {
            if (ReferenceEquals(focused, DateBox) || ReferenceEquals(focused, AccountPicker))
            {
                return true;
            }

            focused = VisualTreeHelper.GetParent(focused);
        }

        return false;
    }
}
