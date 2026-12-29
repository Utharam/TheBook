using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using TheBook.Core;
using TheBook.Data;
using TheBook.Data.ImportExport.Tally;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using TheBook_App.Views.Dialogs;
using Windows.System;

namespace TheBook_App.Views;

/// <summary>
/// The company library: recent books with create, open, and remove-recent.
/// Removing never deletes the book file. Keyboard: arrows select a book,
/// Enter opens it, Delete asks before removing it from the list, Ctrl+N creates.
/// </summary>
public sealed partial class CompanyLibraryPage : Page, IFocusLanding, IShortcutHints
{
    private readonly CompanyLibraryViewModel _viewModel;
    private bool _importing;
    private bool _loaded;

    public CompanyLibraryPage()
    {
        InitializeComponent();
        _viewModel = AppHost.Services.GetRequiredService<CompanyLibraryViewModel>();
        RecentList.ItemsSource = _viewModel.Recent;
        Loaded += (_, _) => _ = LoadAndFocusAsync();
    }

    public string ShortcutHints =>
        "↑ ↓ Books    Enter Open    Delete Remove recent    Ctrl+N Create book";

    public void FocusOnEntered(NavigationMode mode)
    {
        if (_loaded)
        {
            FocusList();
        }
    }

    private async Task LoadAndFocusAsync()
    {
        await _viewModel.LoadAsync();
        _loaded = true;
        FocusList();
    }

    private void FocusList()
    {
        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (_viewModel.Recent.Count == 0)
            {
                CreateButton.Focus(FocusState.Keyboard);
                return;
            }

            if (RecentList.SelectedIndex < 0)
            {
                RecentList.SelectedIndex = 0;
            }

            RecentList.UpdateLayout();
            if (RecentList.ContainerFromIndex(RecentList.SelectedIndex) is Control container)
            {
                container.Focus(FocusState.Keyboard);
            }
            else
            {
                RecentList.Focus(FocusState.Keyboard);
            }
        });
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs args)
    {
        await _viewModel.LoadAsync();
        FocusList();
    }

    private async void OnCreateClick(object sender, RoutedEventArgs args) => await CreateBookAsync();

    private async void OnCreateAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        await CreateBookAsync();
    }

    private async Task CreateBookAsync()
    {
        var dialog = new CreateBookDialog { XamlRoot = XamlRoot };
        await dialog.ShowAsync();

        if (!dialog.IsValidated)
        {
            return;
        }

        var settings = new BookSettings(
            dialog.CompanyName,
            dialog.Currency,
            dialog.DecimalPlaces,
            dialog.FiscalYearStartMonth,
            dialog.BooksStartDate,
            dialog.EnabledCurrencies);

        try
        {
            await _viewModel.CreateBookAsync(settings);
        }
        catch (Exception error)
        {
            await ShowErrorAsync("Could not create the book", error.Message);
        }
    }

    private async void OnItemClick(object sender, ItemClickEventArgs args)
    {
        if (args.ClickedItem is RecentBookItem item)
        {
            await OpenItemAsync(item);
        }
    }

    private void OnListPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && RecentList.SelectedItem is RecentBookItem item)
        {
            e.Handled = true;
            _ = OpenItemAsync(item);
        }
        else if (e.Key == VirtualKey.Delete && RecentList.SelectedItem is RecentBookItem removeItem)
        {
            e.Handled = true;
            _ = RemoveRecentWithPromptAsync(removeItem);
        }
    }

    private async Task OpenItemAsync(RecentBookItem item)
    {
        try
        {
            await OpenBookWithPromptAsync(item.Path);
        }
        catch (Exception error)
        {
            await ShowErrorAsync("Could not open the book", error.Message);
        }
    }

    /// <summary>
    /// Opens a recent book, prompting for the profile password when its security
    /// sidecar is present. A wrong password reopens the prompt with an error.
    /// </summary>
    private async Task OpenBookWithPromptAsync(string path)
    {
        string? errorText = null;
        while (true)
        {
            if (!BookSecurityStore.IsProtected(path))
            {
                await _viewModel.OpenBookAsync(path);
                return;
            }

            var envelope = await BookSecurityStore.ReadEnvelopeAsync(path);
            var username = envelope?.Profiles.FirstOrDefault()?.Username;
            var dialog = new BookLoginDialog(
                Path.GetFileNameWithoutExtension(path),
                username,
                errorText)
            {
                XamlRoot = XamlRoot,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }

            try
            {
                await _viewModel.OpenEncryptedBookAsync(path, dialog.Username, dialog.Password);
                return;
            }
            catch (TheBook.Data.Exceptions.InvalidBookPasswordException)
            {
                errorText = "That profile name or password is not correct.";
            }
        }
    }

    private async Task RemoveRecentWithPromptAsync(RecentBookItem item)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Remove from recent?",
            Content = $"Remove {item.Name} from the recent books list? The .ledger file stays on disk.",
            PrimaryButtonText = "Remove",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        await _viewModel.RemoveRecentAsync(item.Path);
        FocusList();
    }

    private async void OnImportTallyClick(object sender, RoutedEventArgs args)
    {
        if (_importing)
        {
            return;
        }

        _importing = true;
        ImportTallyButton.IsEnabled = false;
        try
        {
            var mastersPath = await FileDialogs.PickOpenAsync("Tally masters XML", ".xml");
            if (mastersPath is null)
            {
                return;
            }

            var transactionsPath = await FileDialogs.PickOpenAsync("Tally transactions XML", ".xml");
            if (transactionsPath is null)
            {
                return;
            }

            TallyMasterExport? masters = null;
            var preview = await RunWithProgressAsync(
                "Import Tally XML",
                async (progress, cancellationToken) =>
                {
                    progress.Report(new TallyImportProgress(
                        TallyImportPhase.ReadingMasters, 0, 0, 0, 0));
                    await using (var stream = File.OpenRead(mastersPath))
                    {
                        masters = await TallyXmlReader.ReadMastersAsync(stream, cancellationToken);
                    }

                    return await TallyXmlStreamingImporter.PreviewSuggestedAsync(
                        masters,
                        transactionsPath,
                        progress: progress,
                        cancellationToken: cancellationToken);
                });
            if (preview is null || masters is null)
            {
                return;
            }

            var dialog = new TallyImportDialog(preview, mastersPath, transactionsPath)
            {
                XamlRoot = XamlRoot,
            };
            await dialog.ShowAsync();
            if (dialog.Options is not { } options)
            {
                return;
            }

            // The summary is for the suggested options; if the user edited them,
            // stream the file once more to validate before touching a book file.
            if (!Equals(options, preview.Options))
            {
                var validated = await RunWithProgressAsync(
                    "Checking Tally import options",
                    (progress, cancellationToken) => TallyXmlStreamingImporter.PreviewAsync(
                        masters, transactionsPath, options, progress, cancellationToken));
                if (validated is null)
                {
                    return;
                }

                if (validated.HasErrors)
                {
                    await ShowErrorAsync("Could not import Tally XML", string.Join("\n", validated.Errors));
                    return;
                }
            }

            await RunWithProgressAsync(
                "Importing Tally XML",
                async (progress, cancellationToken) =>
                {
                    await _viewModel.ImportTallyAsync(
                        masters, transactionsPath, options, progress, cancellationToken);
                    return "imported";
                });
        }
        catch (OperationCanceledException)
        {
            // The user cancelled from the progress dialog; the partial book was removed.
        }
        catch (Exception error)
        {
            await ShowErrorAsync("Could not import Tally XML", error.Message);
        }
        finally
        {
            _importing = false;
            ImportTallyButton.IsEnabled = true;
        }
    }

    private async Task<T?> RunWithProgressAsync<T>(
        string title,
        Func<IProgress<TallyImportProgress>, CancellationToken, Task<T>> operation)
        where T : class
    {
        using var dialog = new TallyImportProgressDialog(title) { XamlRoot = XamlRoot };
        var progress = new Progress<TallyImportProgress>(dialog.Update);
        var showOperation = dialog.ShowAsync();
        try
        {
            var result = await operation(progress, dialog.Token);
            dialog.Complete();
            await WaitForDialogAsync(showOperation);
            return result;
        }
        catch (OperationCanceledException) when (dialog.Token.IsCancellationRequested)
        {
            dialog.Complete();
            await WaitForDialogAsync(showOperation);
            return null;
        }
        catch
        {
            dialog.Complete();
            await WaitForDialogAsync(showOperation);
            throw;
        }
    }

    private static async Task WaitForDialogAsync(Windows.Foundation.IAsyncOperation<ContentDialogResult> operation)
    {
        try
        {
            await operation;
        }
        catch (Exception)
        {
            // The dialog was dismissed by cancellation/close; the operation result
            // is reported separately through the streaming task.
        }
    }

    private async void OnOpenClick(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement { DataContext: RecentBookItem item })
        {
            await OpenItemAsync(item);
        }
    }

    private async void OnRemoveClick(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement { DataContext: RecentBookItem item })
        {
            // Only the recent entry is removed; the .ledger file stays on disk.
            await _viewModel.RemoveRecentAsync(item.Path);
        }
    }

    private async Task ShowErrorAsync(string title, string message)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = title,
            Content = message,
            CloseButtonText = "OK",
            DefaultButton = ContentDialogButton.Close,
        };
        await dialog.ShowAsync();
    }
}
