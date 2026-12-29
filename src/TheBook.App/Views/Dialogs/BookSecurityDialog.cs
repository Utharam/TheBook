using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using TheBook.Data;

namespace TheBook_App.Views.Dialogs;

/// <summary>
/// Optional post-creation security prompt. Returning Primary creates the admin
/// profile and encrypts the book; Close ("Not now") leaves the book unencrypted.
/// </summary>
public sealed class BookSecurityDialog : ContentDialog
{
    private readonly TextBox _usernameBox;
    private readonly PasswordBox _passwordBox;
    private readonly PasswordBox _confirmBox;
    private readonly TextBlock _errorText;

    public BookSecurityDialog()
    {
        Title = "Protect this book?";
        PrimaryButtonText = "Protect book";
        CloseButtonText = "Not now";
        DefaultButton = ContentDialogButton.Primary;
        Resources["ContentDialogMaxWidth"] = 560d;
        PrimaryButtonClick += OnPrimaryButtonClick;

        _usernameBox = new TextBox
        {
            Header = "Profile name",
            Text = BookSecurityStore.DefaultAdminUsername,
            PlaceholderText = "admin",
            MaxLength = BookSecurityStore.MaximumUsernameLength,
        };
        _passwordBox = new PasswordBox
        {
            Header = "Password",
            PlaceholderText = $"At least {BookSecurityStore.MinimumPasswordLength} characters",
            PasswordRevealMode = PasswordRevealMode.Peek,
        };
        _confirmBox = new PasswordBox
        {
            Header = "Confirm password",
            PlaceholderText = "Repeat the password",
            PasswordRevealMode = PasswordRevealMode.Peek,
        };
        _errorText = new TextBlock
        {
            Foreground = (Brush)Application.Current.Resources["TheBook.DangerBrush"],
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };

        var warning = new Border
        {
            Background = (Brush)Application.Current.Resources["TheBook.AccentSoftBrush"],
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 10, 12, 10),
            Child = new TextBlock
            {
                Text =
                    "There is no backdoor or recovery key. If you lose these credentials, " +
                    "the book cannot be recovered. Keep them safe.",
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Foreground = (Brush)Application.Current.Resources["TheBook.InkBrush"],
            },
        };

        Content = new StackPanel
        {
            Spacing = 12,
            MinWidth = 440,
            Children =
            {
                new TextBlock
                {
                    Text =
                        "Add an admin profile to encrypt this .ledger file on disk. " +
                        "This is optional — choose Not now to keep the book unencrypted.",
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 13,
                    Foreground = (Brush)Application.Current.Resources["TheBook.InkSecondaryBrush"],
                },
                warning,
                _usernameBox,
                _passwordBox,
                _confirmBox,
                _errorText,
            },
        };

        Opened += (_, _) =>
        {
            _passwordBox.Focus(FocusState.Programmatic);
        };
    }

    public string Username => _usernameBox.Text.Trim();

    public string Password => _passwordBox.Password;

    public bool IsValidated { get; private set; }

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        var username = Username;
        var password = Password;
        string? error = null;
        if (username.Length == 0)
        {
            error = "Enter a profile name.";
        }
        else if (username.Length > BookSecurityStore.MaximumUsernameLength)
        {
            error = $"A profile name can be at most {BookSecurityStore.MaximumUsernameLength} characters.";
        }
        else if (password.Length < BookSecurityStore.MinimumPasswordLength)
        {
            error = $"The password must be at least {BookSecurityStore.MinimumPasswordLength} characters.";
        }
        else if (!string.Equals(password, _confirmBox.Password, StringComparison.Ordinal))
        {
            error = "The passwords do not match.";
        }

        if (error is not null)
        {
            args.Cancel = true;
            _errorText.Text = error;
            _errorText.Visibility = Visibility.Visible;
            return;
        }

        IsValidated = true;
    }
}
