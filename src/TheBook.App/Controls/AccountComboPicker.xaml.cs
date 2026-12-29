using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using TheBook.Core;
using TheBook_App.ViewModels;

namespace TheBook_App.Controls;

/// <summary>
/// Inline voucher account picker: focus and type to filter posting accounts
/// immediately, with group and live balance shown in the attached suggestion
/// list. No modal dialog and no context switch; Enter chooses the top match.
/// </summary>
public sealed partial class AccountComboPicker : UserControl
{
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(
            nameof(Text),
            typeof(string),
            typeof(AccountComboPicker),
            new PropertyMetadata(string.Empty, OnTextPropertyChanged));

    public static readonly DependencyProperty SuggestionsProperty =
        DependencyProperty.Register(
            nameof(Suggestions),
            typeof(IReadOnlyList<AccountChoice>),
            typeof(AccountComboPicker),
            new PropertyMetadata(null, OnSuggestionsPropertyChanged));

    private IReadOnlyList<AccountChoice> _choices = [];
    private IReadOnlyList<AccountChoice> _filtered = [];
    private bool _syncing;
    private bool _chosenThisSession;
    private bool _userTyped;
    private bool _keyboardHighlighted;

    public AccountComboPicker()
    {
        InitializeComponent();
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public IReadOnlyList<AccountChoice> Suggestions
    {
        get => (IReadOnlyList<AccountChoice>)GetValue(SuggestionsProperty);
        set => SetValue(SuggestionsProperty, value);
    }

    public event EventHandler<AccountChosenEventArgs>? AccountChosen;

    public bool IsSuggestionListOpen => Box.IsSuggestionListOpen;

    /// <summary>Moves keyboard focus into the inline search text box.</summary>
    public void FocusInput()
    {
        // Focus the inner TextBox directly so arrow keys navigate the suggestion
        // list instead of being handled by the surrounding list/form.
        if (FindInnerTextBox(Box) is { } textBox)
        {
            textBox.Focus(FocusState.Keyboard);
            textBox.SelectAll();
        }
        else
        {
            Box.Focus(FocusState.Keyboard);
            _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (FindInnerTextBox(Box) is { } inner)
                {
                    inner.SelectAll();
                }
            });
        }
    }

    private static void OnTextPropertyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var picker = (AccountComboPicker)sender;
        if (!picker._syncing)
        {
            picker.SetBoxText((string?)args.NewValue ?? string.Empty);
        }
    }

    private static void OnSuggestionsPropertyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var picker = (AccountComboPicker)sender;
        picker._choices = args.NewValue as IReadOnlyList<AccountChoice> ?? [];
        picker._filtered = picker._choices;
    }

    private void SetBoxText(string text)
    {
        if (Box.Text == text)
        {
            return;
        }

        _syncing = true;
        try
        {
            Box.Text = text;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnGotFocus(object sender, RoutedEventArgs args)
    {
        _chosenThisSession = false;
        _userTyped = false;
        _keyboardHighlighted = false;
        if (Text == "Search account..." || Text is null)
        {
            SetBoxText(string.Empty);
        }

        _filtered = FilterChoices(Box.Text?.Trim() ?? string.Empty);
        _syncing = true;
        try
        {
            Box.ItemsSource = _filtered;
            Box.IsSuggestionListOpen = _filtered.Count > 0;
        }
        finally
        {
            _syncing = false;
        }

        _ = DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (FindInnerTextBox(Box) is { } textBox)
            {
                textBox.SelectAll();
            }
        });
    }

    private void OnLostFocus(object sender, RoutedEventArgs args)
    {
        if (!_chosenThisSession)
        {
            SetBoxText(Text);
        }

        _chosenThisSession = false;
        Box.IsSuggestionListOpen = false;
    }

    private void OnTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (_syncing || args.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
        {
            return;
        }

        _userTyped = true;
        var query = Box.Text.Trim();
        _filtered = FilterChoices(query);
        _syncing = true;
        try
        {
            Box.ItemsSource = _filtered;
            Box.IsSuggestionListOpen = _filtered.Count > 0;
        }
        finally
        {
            _syncing = false;
        }
    }

    private IReadOnlyList<AccountChoice> FilterChoices(string query) =>
        string.IsNullOrEmpty(query)
            ? _choices
            : _choices
                .Where(choice =>
                    choice.Code.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    choice.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    choice.GroupName.Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(choice => MatchRank(choice, query))
                .ThenBy(choice => choice.Code, StringComparer.OrdinalIgnoreCase)
                .ToList();

    private static int MatchRank(AccountChoice choice, string query)
    {
        if (choice.Code.Equals(query, StringComparison.OrdinalIgnoreCase) ||
            choice.Name.Equals(query, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        if (choice.Code.StartsWith(query, StringComparison.OrdinalIgnoreCase) ||
            choice.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase))
        {
            return 1;
        }

        if (choice.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Any(word => word.StartsWith(query, StringComparison.OrdinalIgnoreCase)))
        {
            return 2;
        }

        return choice.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ? 3 : 4;
    }

    private void OnBoxPreviewKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        // Tab should commit a typed search result and advance, like Tally's
        // quick ledger pick. Shift+Tab keeps native back-navigation.
        if (e.Key == Windows.System.VirtualKey.Tab &&
            (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift) &
                Windows.UI.Core.CoreVirtualKeyStates.Down) == 0 &&
            (_userTyped || _keyboardHighlighted) &&
            ResolveChoice() is { } choice)
        {
            e.Handled = true;
            Choose(choice);
        }
    }

    private void OnSuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
    {
        // Arrow-key highlight fires SuggestionChosen for preview only. Do not
        // commit or close the list here; Enter/Tab performs the actual choice.
        _keyboardHighlighted = args.SelectedItem is AccountChoice;
    }

    private AccountChoice? ResolveChoice()
    {
        var text = Box.Text?.Trim() ?? string.Empty;
        if (text.Length > 0)
        {
            var byLabel = _filtered.FirstOrDefault(choice =>
                string.Equals(choice.Label, text, StringComparison.OrdinalIgnoreCase));
            if (byLabel is not null)
            {
                return byLabel;
            }
        }

        return _filtered.FirstOrDefault();
    }

    private void OnQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (args.ChosenSuggestion is AccountChoice chosen)
        {
            Choose(chosen);
            return;
        }

        if (ResolveChoice() is { } choice)
        {
            Choose(choice);
        }
    }

    private void Choose(AccountChoice choice)
    {
        _chosenThisSession = true;
        _userTyped = false;
        _keyboardHighlighted = false;
        SetBoxText(choice.Label);
        Box.IsSuggestionListOpen = false;
        AccountChosen?.Invoke(this, new AccountChosenEventArgs(choice.Account));
    }

    private static TextBox? FindInnerTextBox(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is TextBox box)
            {
                return box;
            }

            var nested = FindInnerTextBox(child);
            if (nested is not null)
            {
                return nested;
            }
        }

        return null;
    }
}

/// <summary>Carries the posting account chosen in an <see cref="AccountComboPicker"/>.</summary>
public sealed class AccountChosenEventArgs(Account account) : EventArgs
{
    public Account Account { get; } = account;
}
