using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TheBook.Core;
using TheBook.Data;
using TheBook_App.Controls;
using TheBook_App.ViewModels;

namespace TheBook_App.Views.Dialogs;

/// <summary>
/// The F11 Features dialog: per-book, hide-only feature flags persisted through
/// <see cref="BookFeaturesRepository"/> (which also writes the feature_toggled
/// audit event atomically). Sales &amp; Purchase, Forex and Cost Centres are
/// wired; Bill-wise is shown as planned, and
/// Inventory stays read-only and out of scope. Esc cancels via the standard
/// ContentDialog close button; a failed save keeps the dialog open.
/// </summary>
public sealed partial class FeaturesDialog : ContentDialog
{
    private readonly BookSession _session;
    private BookFeatures _original = BookFeatures.Default;
    private Account? _fxAccount;
    private Guid? _fxAccountId;
    private bool _loaded;
    private bool _saving;
    private bool _saved;

    public FeaturesDialog(BookSession session)
    {
        InitializeComponent();
        ArgumentNullException.ThrowIfNull(session);
        _session = session;

        FxAccountPicker.AccountChosen += OnFxAccountChosen;
        PrimaryButtonClick += OnPrimaryButtonClick;
        Opened += OnOpened;
    }

    /// <summary>The saved features; set only after the repository accepted them.</summary>
    public BookFeatures? ResultFeatures { get; private set; }

    /// <summary>Stored bill-wise flag, shown on the disabled planned toggle.</summary>
    public bool PlannedBillByBillOn => _original.BillByBillEnabled;

    /// <summary>Shows the dialog over <paramref name="xamlRoot"/> and returns the saved features, if any.</summary>
    public static async Task<BookFeatures?> ShowAsync(XamlRoot xamlRoot, BookSession session)
    {
        var dialog = new FeaturesDialog(session) { XamlRoot = xamlRoot };
        await dialog.ShowAsync();
        return dialog.ResultFeatures;
    }

    private async void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        try
        {
            _original = await new BookFeaturesRepository(_session).GetAsync();
            SalesPurchaseToggle.IsOn = _original.SalesPurchaseEnabled;
            FxToggle.IsOn = _original.FxEnabled;
            CostCentresToggle.IsOn = _original.CostCentresEnabled;
            BillByBillToggle.IsOn = _original.BillByBillEnabled;

            var accounts = await new AccountRepository(_session).GetAllAsync();
            var byId = accounts.ToDictionary(account => account.Id);
            var choices = accounts
                .Where(account => !account.IsGroup && account.IsActive)
                .OrderBy(account => account.Code, StringComparer.OrdinalIgnoreCase)
                .Select(account => new AccountChoice(
                    account,
                    $"{account.Code} {account.Name}",
                    account.ParentId is Guid parentId && byId.TryGetValue(parentId, out var parent)
                        ? parent.Name
                        : string.Empty,
                    string.Empty))
                .ToList();
            FxAccountPicker.Suggestions = choices;

            _fxAccount = null;
            _fxAccountId = _original.FxGainLossAccountId;
            FxAccountInactiveNote.Visibility = Visibility.Collapsed;
            if (_fxAccountId is Guid fxAccountId)
            {
                if (choices.FirstOrDefault(choice => choice.Account.Id == fxAccountId) is { } choice)
                {
                    _fxAccount = choice.Account;
                    FxAccountPicker.Text = choice.Label;
                }
                else
                {
                    // Keep the stored reservation id untouched even though the
                    // inactive/missing account cannot be shown in the active picker.
                    FxAccountPicker.Text = string.Empty;
                    FxAccountInactiveNote.Visibility = Visibility.Visible;
                }
            }

            _loaded = true;
            UpdateFxAccountPanel();
            SalesPurchaseToggle.Focus(FocusState.Programmatic);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            ShowErrors(["Book features could not be loaded: " + exception.Message]);
        }
    }

    private void OnFeatureToggled(object sender, RoutedEventArgs args) => UpdateFxAccountPanel();

    private void UpdateFxAccountPanel() =>
        FxAccountPanel.Opacity = FxToggle.IsOn ? 1.0 : 0.55;

    private void OnFxAccountChosen(object? sender, AccountChosenEventArgs args)
    {
        _fxAccount = args.Account;
        _fxAccountId = args.Account.Id;
        FxAccountInactiveNote.Visibility = Visibility.Collapsed;
    }

    private void OnClearFxAccountClick(object sender, RoutedEventArgs args)
    {
        _fxAccount = null;
        _fxAccountId = null;
        FxAccountPicker.Text = string.Empty;
        FxAccountInactiveNote.Visibility = Visibility.Collapsed;
    }

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        // The save is async; keep the dialog open until the repository answers.
        args.Cancel = true;
        _ = SaveAsync();
    }

    private async Task SaveAsync()
    {
        if (_saving || _saved)
        {
            return;
        }

        if (!_loaded)
        {
            ShowErrors(["Book features are still loading. Please try again in a moment."]);
            return;
        }

        _saving = true;
        IsPrimaryButtonEnabled = false;
        ErrorText.Visibility = Visibility.Collapsed;
        try
        {
            // Enabling Cost Centres for the first time lazily seeds the
            // primary category; only save when that succeeds too.
            if (!_original.CostCentresEnabled && CostCentresToggle.IsOn)
            {
                await new CostCentreRepository(_session).EnsurePrimaryCategoryAsync();
            }

            // Preserve the planned Bill-wise flag exactly as stored: this
            // dialog owns Sales & Purchase, Forex, Cost Centres, and the FX
            // gain/loss account.
            var features = _original with
            {
                SalesPurchaseEnabled = SalesPurchaseToggle.IsOn,
                CostCentresEnabled = CostCentresToggle.IsOn,
                FxEnabled = FxToggle.IsOn,
                // Keep the picked account even while Forex is off, so turning
                // Forex back on later restores the same reservation. The id is
                // tracked independently of the active-account picker list so an
                // inactive saved reservation is never silently wiped by an
                // unrelated F11 toggle.
                FxGainLossAccountId = _fxAccountId ?? _fxAccount?.Id,
            };
            var saved = await new BookFeaturesRepository(_session).SetAsync(features);
            ResultFeatures = saved;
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
}
