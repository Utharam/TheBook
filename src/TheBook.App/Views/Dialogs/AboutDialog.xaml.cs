using Microsoft.UI.Xaml.Controls;

namespace TheBook_App.Views.Dialogs;

/// <summary>About The Book: Utharam attribution, independence statement and licence.</summary>
public sealed partial class AboutDialog : ContentDialog
{
    public AboutDialog()
    {
        InitializeComponent();
        var version = typeof(AboutDialog).Assembly.GetName().Version;
        VersionText.Text = version is null ? "The Book" : $"The Book v{version.Major}.{version.Minor}.{version.Build}";
    }
}
