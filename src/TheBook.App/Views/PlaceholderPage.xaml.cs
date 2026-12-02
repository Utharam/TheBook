using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace TheBook_App.Views;

/// <summary>
/// Placeholder page used for Flows, Daybook, Ledger, Reports, Chart of
/// Accounts, and Settings until their milestones land.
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
    }
}
