using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TheBook.Core;
using TheBook.Data.ImportExport.Tally;
using TheBook_App.Services;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// The company library: recent books with create, open, and remove-recent.
/// Removing never deletes the book file.
/// </summary>
public sealed partial class CompanyLibraryPage : Page
{
    private readonly CompanyLibraryViewModel _viewModel;

    public CompanyLibraryPage()
    {
        InitializeComponent();
        _viewModel = AppHost.Services.GetRequiredService<CompanyLibraryViewModel>();
        RecentList.ItemsSource = _viewModel.Recent;
        Loaded += async (_, _) => await _viewModel.LoadAsync();
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs args) =>
        await _viewModel.LoadAsync();

    private async void OnCreateClick(object sender, RoutedEventArgs args)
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
            dialog.BooksStartDate);

        try
        {
            await _viewModel.CreateBookAsync(settings);
        }
        catch (Exception error)
        {
            await ShowErrorAsync("Could not create the book", error.Message);
        }
    }

    private async void OnImportTallyClick(object sender, RoutedEventArgs args)
    {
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

            TallyMasterExport masters;
            await using (var stream = File.OpenRead(mastersPath))
            {
                masters = await TallyXmlReader.ReadMastersAsync(stream);
            }

            TallyVoucherExport transactions;
            await using (var stream = File.OpenRead(transactionsPath))
            {
                transactions = await TallyXmlReader.ReadTransactionsAsync(stream);
            }

            var initialOptions = TallyXmlImportPlanner.SuggestOptions(masters, transactions);
            var initialPlan = TallyXmlImportPlanner.Plan(masters, transactions, initialOptions);
            var dialog = new TallyImportDialog(
                initialOptions,
                initialPlan,
                options => TallyXmlImportPlanner.Plan(masters, transactions, options),
                mastersPath,
                transactionsPath)
            {
                XamlRoot = XamlRoot,
            };
            await dialog.ShowAsync();

            if (dialog.Plan is { } plan)
            {
                await _viewModel.ImportTallyAsync(plan);
            }
        }
        catch (Exception error)
        {
            await ShowErrorAsync("Could not import Tally XML", error.Message);
        }
    }

    private async void OnOpenClick(object sender, RoutedEventArgs args)
    {
        if (sender is FrameworkElement { DataContext: RecentBookItem item })
        {
            try
            {
                await _viewModel.OpenBookAsync(item.Path);
            }
            catch (Exception error)
            {
                await ShowErrorAsync("Could not open the book", error.Message);
            }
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
