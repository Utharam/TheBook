using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.Services;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// Placeholder page used for Flows, Daybook, Ledger, Reports, and Settings
/// until their milestones land. The Flows placeholder offers the manual
/// journal entry as its first flow action.
/// </summary>
public sealed partial class PlaceholderPage : Page
{
    public PlaceholderPage()
    {
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        TitleText.Text = args.Parameter as string ?? "Coming soon";
        ManualJournalButton.Visibility = TitleText.Text == "Flows"
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void OnManualJournalClick(object sender, RoutedEventArgs args) =>
        AppHost.Services.GetRequiredService<ShellViewModel>().RequestManualJournal();
}
