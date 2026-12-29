using System.Collections.Specialized;
using System.ComponentModel;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using TheBook.Data;
using TheBook_App.ViewModels;
using Windows.System;
using Windows.UI.Core;

namespace TheBook_App.Views.Dialogs;

/// <summary>
/// The in-app Agent console (Ctrl+K): a read-only chat/command transcript with
/// offline slash commands, a single-line input, and a collapsible settings
/// panel. The dialog is created fresh per open and owns no state after close.
/// </summary>
public sealed partial class AgentConsoleDialog : ContentDialog
{
    private readonly AgentConsoleViewModel _viewModel;
    private bool _closed;
    private bool _loadingSettings;

    public AgentConsoleDialog(AgentConsoleViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        _viewModel = viewModel;

        InitializeComponent();
        ProviderBox.ItemsSource = AgentProviderCatalog.All;

        Root.DataContext = viewModel;
        TranscriptList.ItemsSource = viewModel.Entries;
        TranscriptList.ItemTemplateSelector = new AgentTranscriptTemplateSelector
        {
            UserTemplate = (DataTemplate)Resources["UserEntryTemplate"],
            AgentTemplate = (DataTemplate)Resources["AgentEntryTemplate"],
            ToolTemplate = (DataTemplate)Resources["ToolEntryTemplate"],
            ErrorTemplate = (DataTemplate)Resources["ErrorEntryTemplate"],
        };

        viewModel.Entries.CollectionChanged += OnEntriesChanged;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Opened += OnOpened;
        Closed += OnClosed;

        viewModel.Initialize();
        UpdateBusyState();
    }

    /// <summary>Focuses the input; also used when Ctrl+K is pressed while open.</summary>
    public void FocusInput()
    {
        if (_closed)
        {
            return;
        }

        InputBox.Focus(FocusState.Programmatic);
        InputBox.SelectAll();
    }

    private void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args) =>
        FocusInput();

    private void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        _closed = true;
        _viewModel.Entries.CollectionChanged -= OnEntriesChanged;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
    }

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action != NotifyCollectionChangedAction.Add)
        {
            return;
        }

        DispatcherQueue.TryEnqueue(
            Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
            () =>
            {
                if (_closed)
                {
                    return;
                }

                TranscriptScroll.UpdateLayout();
                TranscriptScroll.ChangeView(null, TranscriptScroll.ScrollableHeight, null, true);
            });
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AgentConsoleViewModel.IsSettingsOpen):
                _ = ApplySettingsVisibilityAsync(_viewModel.IsSettingsOpen);
                break;
            case nameof(AgentConsoleViewModel.IsBusy):
                UpdateBusyState();
                break;
        }
    }

    private void UpdateBusyState()
    {
        var busy = _viewModel.IsBusy;
        BusyRing.IsActive = busy;
        BusyRing.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        SendButton.IsEnabled = !busy;
        SendButton.Content = busy ? "Working…" : "Send";
    }

    private async Task ApplySettingsVisibilityAsync(bool open)
    {
        if (_closed)
        {
            return;
        }

        SettingsPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (!open)
        {
            return;
        }

        SettingsStatusText.Text = string.Empty;
        try
        {
            var state = await _viewModel.LoadSettingsForEditorAsync();
            if (_closed || !_viewModel.IsSettingsOpen)
            {
                return;
            }

            ApplySettingsState(state);
            SettingsStatusText.Text = string.Empty;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            SettingsStatusText.Text = "Could not load settings: " + exception.Message;
        }
    }

    private void ApplySettingsState(AgentSettingsEditorState state)
    {
        _loadingSettings = true;
        try
        {
            var preset = AgentProviderCatalog.Get(state.Provider);
            ProviderBox.SelectedItem = preset;
            EffectiveSettingsText.Text = state.EffectiveSummary;
            EndpointBox.Text = state.Endpoint;
            ModelBox.Text = state.Model;
            ApiKeyBox.Password = state.ApiKey;
            EndpointBox.PlaceholderText = preset.DefaultEndpoint;
            ModelBox.PlaceholderText = preset.DefaultModel;
            ApiKeyBox.PlaceholderText = $"API key for {preset.DisplayName} (or {preset.ApiKeyEnvironmentVariable})";
        }
        finally
        {
            _loadingSettings = false;
        }
    }

    private void OnProviderSelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_loadingSettings || ProviderBox.SelectedItem is not AgentProviderPreset preset)
        {
            return;
        }

        EndpointBox.Text = preset.DefaultEndpoint;
        ModelBox.Text = preset.DefaultModel;
        EndpointBox.PlaceholderText = preset.DefaultEndpoint;
        ModelBox.PlaceholderText = preset.DefaultModel;
        ApiKeyBox.Password = string.Empty;
        ApiKeyBox.PlaceholderText = $"API key for {preset.DisplayName} (or {preset.ApiKeyEnvironmentVariable})";
        SettingsStatusText.Text = string.Empty;
    }

    private void OnSettingsClick(object sender, RoutedEventArgs args) =>
        _viewModel.ToggleSettings();

    private void OnCloseSettingsClick(object sender, RoutedEventArgs args) =>
        _viewModel.CloseSettings();

    private async void OnSaveSettingsClick(object sender, RoutedEventArgs args)
    {
        if (_closed)
        {
            return;
        }

        SaveSettingsButton.IsEnabled = false;
        SettingsStatusText.Text = "Saving…";
        try
        {
            var provider = (ProviderBox.SelectedItem as AgentProviderPreset)?.Provider
                ?? AgentProvider.OpenAI;
            var message = await _viewModel.SaveSettingsAsync(
                provider,
                EndpointBox.Text,
                ModelBox.Text,
                ApiKeyBox.Password);
            if (_closed)
            {
                return;
            }

            var state = await _viewModel.LoadSettingsForEditorAsync();
            if (_closed)
            {
                return;
            }

            ApplySettingsState(state);
            SettingsStatusText.Text = message;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            SettingsStatusText.Text = "Could not save settings: " + exception.Message;
        }
        finally
        {
            SaveSettingsButton.IsEnabled = true;
        }
    }

    private void OnInputPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var control = IsKeyDown(VirtualKey.Control);
        var alt = IsKeyDown(VirtualKey.Menu);

        if (e.Key == VirtualKey.K && control && !alt)
        {
            // Ctrl+K is this console's own shortcut. Consume it while the input
            // has focus so it never bubbles to the shell or re-opens the dialog.
            e.Handled = true;
            FocusInput();
            return;
        }

        if (e.Key == VirtualKey.Enter && !control && !alt)
        {
            e.Handled = true;
            if (!_viewModel.IsBusy)
            {
                _ = SendAsync();
            }
        }
    }

    private async void OnSendClick(object sender, RoutedEventArgs args) =>
        await SendAsync();

    private async Task SendAsync()
    {
        if (_closed || _viewModel.IsBusy)
        {
            return;
        }

        var text = InputBox.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        InputBox.Text = string.Empty;
        try
        {
            await _viewModel.SendAsync(text);
        }
        finally
        {
            if (!_closed)
            {
                InputBox.Focus(FocusState.Programmatic);
            }
        }
    }

    private static bool IsKeyDown(VirtualKey key) =>
        (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) ==
        CoreVirtualKeyStates.Down;
}

/// <summary>Maps a transcript entry's kind to its Utharam-styled DataTemplate.</summary>
public sealed class AgentTranscriptTemplateSelector : DataTemplateSelector
{
    public DataTemplate UserTemplate { get; set; } = null!;

    public DataTemplate AgentTemplate { get; set; } = null!;

    public DataTemplate ToolTemplate { get; set; } = null!;

    public DataTemplate ErrorTemplate { get; set; } = null!;

    protected override DataTemplate SelectTemplateCore(object item) => Select(item);

    protected override DataTemplate SelectTemplateCore(object item, DependencyObject container) => Select(item);

    private DataTemplate Select(object item) =>
        item is AgentTranscriptEntry entry
            ? entry.Kind switch
            {
                AgentTranscriptKind.User => UserTemplate,
                AgentTranscriptKind.Tool => ToolTemplate,
                AgentTranscriptKind.Error => ErrorTemplate,
                _ => AgentTemplate,
            }
            : AgentTemplate;
}
