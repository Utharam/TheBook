using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using TheBook.Data;
using Windows.System;

namespace TheBook_App.Views.Dialogs;

/// <summary>
/// Compact Utharam dialog for naming and saving the current report state as a
/// per-book <see cref="SavedReportView"/>. Enter saves, Esc cancels, and a
/// colliding name within the same report asks for inline overwrite confirmation.
/// </summary>
public sealed partial class SaveReportViewDialog : ContentDialog
{
    private readonly HashSet<string> _existingNames;
    private readonly bool _atCapacity;
    private string? _pendingOverwriteName;

    public SaveReportViewDialog(
        string reportDisplayName,
        string summaryText,
        IEnumerable<string> existingNames,
        bool atCapacity)
    {
        InitializeComponent();

        ReportLabelText.Text = reportDisplayName;
        SummaryText.Text = summaryText;
        NameBox.MaxLength = SavedReportViews.MaxNameLength;
        _existingNames = new HashSet<string>(
            existingNames.Select(SavedReportViews.NormalizeName).Where(n => n.Length > 0),
            StringComparer.OrdinalIgnoreCase);
        _atCapacity = atCapacity;

        Opened += OnOpened;
        PrimaryButtonClick += OnPrimaryButtonClick;
    }

    /// <summary>The validated, trimmed view name once confirmed.</summary>
    public string? ConfirmedName { get; private set; }

    /// <summary>Shows the dialog and returns the confirmed view name, or null if cancelled.</summary>
    public static async Task<string?> ShowAsync(
        XamlRoot xamlRoot,
        string reportDisplayName,
        string summaryText,
        IEnumerable<string> existingNames,
        bool atCapacity)
    {
        var dialog = new SaveReportViewDialog(
            reportDisplayName,
            summaryText,
            existingNames,
            atCapacity)
        {
            XamlRoot = xamlRoot,
        };
        await dialog.ShowAsync();
        return dialog.ConfirmedName;
    }

    private void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        NameBox.Focus(FocusState.Programmatic);
        NameBox.SelectAll();
    }

    private void OnNameTextChanged(object sender, TextChangedEventArgs args)
    {
        ErrorText.Visibility = Visibility.Collapsed;
        var current = SavedReportViews.NormalizeName(NameBox.Text);
        if (_pendingOverwriteName is not null &&
            !string.Equals(current, _pendingOverwriteName, StringComparison.OrdinalIgnoreCase))
        {
            ResetOverwritePrompt();
        }
    }

    private void OnNameBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
        {
            return;
        }

        e.Handled = true;
        if (TryConfirm())
        {
            Hide();
        }
    }

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (!TryConfirm())
        {
            args.Cancel = true;
        }
    }

    private bool TryConfirm()
    {
        var error = SavedReportViews.ValidateName(NameBox.Text);
        if (error is not null)
        {
            ShowError(error);
            NameBox.Focus(FocusState.Programmatic);
            return false;
        }

        var normalized = SavedReportViews.NormalizeName(NameBox.Text);
        var exists = _existingNames.Contains(normalized);
        if (exists)
        {
            if (!string.Equals(_pendingOverwriteName, normalized, StringComparison.OrdinalIgnoreCase))
            {
                _pendingOverwriteName = normalized;
                OverwriteText.Text = $"A view named \"{normalized}\" already exists for this report. Replace it?";
                OverwritePanel.Visibility = Visibility.Visible;
                PrimaryButtonText = "Replace";
                ErrorText.Visibility = Visibility.Collapsed;
                return false;
            }
        }
        else if (_atCapacity)
        {
            ShowError($"You can save up to {SavedReportViews.MaxViewsPerBook} views per book. Delete an unused view first.");
            return false;
        }

        ConfirmedName = normalized;
        return true;
    }

    private void ResetOverwritePrompt()
    {
        _pendingOverwriteName = null;
        OverwritePanel.Visibility = Visibility.Collapsed;
        PrimaryButtonText = "Save";
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
