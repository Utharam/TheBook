using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using TheBook.Data;

namespace TheBook_App.Views.Dialogs;

/// <summary>
/// Credential prompt shown before opening a protected book. It only collects
/// values; the caller unwraps the key and reports a wrong-password error back
/// through <paramref name="errorText"/>.
/// </summary>
public sealed class BookLoginDialog : ContentDialog
{
    private readonly TextBox _usernameBox;
    private readonly PasswordBox _passwordBox;
    private readonly TextBlock _errorText;

    public BookLoginDialog(string bookName, string? defaultUsername, string? errorText = null)
    {
        Title = string.IsNullOrWhiteSpace(bookName) ? "Unlock book" : $"Unlock {bookName}";
        PrimaryButtonText = "Unlock";
        CloseButtonText = "Cancel";
        DefaultButton = ContentDialogButton.Primary;
        Resources["ContentDialogMaxWidth"] = 500d;
        PrimaryButtonClick += OnPrimaryButtonClick;

        _usernameBox = new TextBox
        {
            Header = "Profile",
            Text = defaultUsername ?? BookSecurityStore.DefaultAdminUsername,
            PlaceholderText = BookSecurityStore.DefaultAdminUsername,
            MaxLength = BookSecurityStore.MaximumUsernameLength,
        };
        _passwordBox = new PasswordBox
        {
            Header = "Password",
            PlaceholderText = "Enter the profile password",
            PasswordRevealMode = PasswordRevealMode.Peek,
        };
        _errorText = new TextBlock
        {
            Text = errorText ?? string.Empty,
            Foreground = (Brush)Application.Current.Resources["TheBook.DangerBrush"],
            TextWrapping = TextWrapping.Wrap,
            Visibility = string.IsNullOrEmpty(errorText) ? Visibility.Collapsed : Visibility.Visible,
        };

        Content = new StackPanel
        {
            Spacing = 12,
            MinWidth = 400,
            Children =
            {
                new TextBlock
                {
                    Text =
                        "This book is encrypted. Enter its profile password to decrypt it. " +
                        "There is no recovery key or backdoor.",
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 13,
                    Foreground = (Brush)Application.Current.Resources["TheBook.InkSecondaryBrush"],
                },
                _usernameBox,
                _passwordBox,
                _errorText,
            },
        };

        Opened += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_usernameBox.Text))
            {
                _usernameBox.Focus(FocusState.Programmatic);
            }
            else
            {
                _passwordBox.Focus(FocusState.Programmatic);
            }
        };
    }

    public string Username => _usernameBox.Text.Trim();

    public string Password => _passwordBox.Password;

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (Username.Length == 0 || Password.Length == 0)
        {
            args.Cancel = true;
            _errorText.Text = "Enter the profile name and password.";
            _errorText.Visibility = Visibility.Visible;
        }
    }
}
