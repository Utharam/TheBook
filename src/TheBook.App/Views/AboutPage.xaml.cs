using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.ViewModels;

namespace TheBook_App.Views;

/// <summary>
/// Full-page About The Book: brand, Guide and Terms &amp; conditions tabs.
/// Reached from the Dashboard footer and Go To palette; Esc returns.
/// </summary>
public sealed partial class AboutPage : Page, IFocusLanding, IShortcutHints
{
    private readonly ShellViewModel _shell;

    public AboutPage()
    {
        InitializeComponent();
        _shell = AppHost.Services.GetRequiredService<ShellViewModel>();
        var version = typeof(AboutPage).Assembly.GetName().Version;
        VersionText.Text = version is null ? "The Book" : $"The Book v{version.Major}.{version.Minor}.{version.Build}";
    }

    public string ShortcutHints => "Esc Back    Alt+G Go to";

    public void FocusOnEntered(NavigationMode mode) =>
        GuideTab.Focus(FocusState.Programmatic);

    private void OnGuideTabClick(object sender, RoutedEventArgs args) =>
        VisualStateManager.GoToState(this, "Guide", false);

    private void OnTermsTabClick(object sender, RoutedEventArgs args) =>
        VisualStateManager.GoToState(this, "Terms", false);

    private void OnBackClick(object sender, RoutedEventArgs args)
    {
        if (Frame.CanGoBack)
        {
            Frame.GoBack();
            return;
        }

        _shell.RequestNavigation(_shell.HasBook ? "Dashboard" : "CompanyLibrary");
    }
}
