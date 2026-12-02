using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using TheBook.Core.Flow;

namespace TheBook_App.Controls;

/// <summary>
/// A text editor for narration/reference/memo templates with <c>[key]</c>
/// autocomplete over the flow's variable keys. Typing <c>[</c> (or pressing the
/// token button) opens matching variables; choosing one inserts the complete
/// token at the caret. Unknown tokens are allowed and surface as warnings.
/// </summary>
public sealed partial class TokenEditor : UserControl
{
    private MenuFlyout? _suggestions;
    private TokenCompletion? _completion;
    private bool _suppressSuggestion;

    public TokenEditor()
    {
        InitializeComponent();
    }

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text),
        typeof(string),
        typeof(TokenEditor),
        new PropertyMetadata(string.Empty));

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(
        nameof(Header),
        typeof(object),
        typeof(TokenEditor),
        new PropertyMetadata(null));

    public object? Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public static readonly DependencyProperty PlaceholderTextProperty = DependencyProperty.Register(
        nameof(PlaceholderText),
        typeof(string),
        typeof(TokenEditor),
        new PropertyMetadata(string.Empty));

    public string PlaceholderText
    {
        get => (string)GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    public static readonly DependencyProperty AcceptsReturnProperty = DependencyProperty.Register(
        nameof(AcceptsReturn),
        typeof(bool),
        typeof(TokenEditor),
        new PropertyMetadata(false));

    public bool AcceptsReturn
    {
        get => (bool)GetValue(AcceptsReturnProperty);
        set => SetValue(AcceptsReturnProperty, value);
    }

    public static readonly DependencyProperty TextWrappingProperty = DependencyProperty.Register(
        nameof(TextWrapping),
        typeof(TextWrapping),
        typeof(TokenEditor),
        new PropertyMetadata(TextWrapping.NoWrap));

    public TextWrapping TextWrapping
    {
        get => (TextWrapping)GetValue(TextWrappingProperty);
        set => SetValue(TextWrappingProperty, value);
    }

    public static readonly DependencyProperty VariableKeysProperty = DependencyProperty.Register(
        nameof(VariableKeys),
        typeof(IReadOnlyList<string>),
        typeof(TokenEditor),
        new PropertyMetadata(Array.Empty<string>()));

    public IReadOnlyList<string> VariableKeys
    {
        get => (IReadOnlyList<string>)GetValue(VariableKeysProperty);
        set => SetValue(VariableKeysProperty, value);
    }

    private void OnEditorTextChanged(object sender, TextChangedEventArgs args)
    {
        if (_suppressSuggestion)
        {
            return;
        }

        var completion = TokenCompletionFinder.Find(Editor.Text, Editor.SelectionStart);
        if (completion is null)
        {
            _suggestions?.Hide();
            return;
        }

        ShowSuggestions(completion);
    }

    private void OnTokenButtonClick(object sender, RoutedEventArgs args)
    {
        var completion = TokenCompletionFinder.Find(Editor.Text, Editor.SelectionStart);
        if (completion is null)
        {
            var caret = Editor.SelectionStart;
            _suppressSuggestion = true;
            Editor.Text = Editor.Text.Insert(caret, "[");
            _suppressSuggestion = false;
            Editor.SelectionStart = caret + 1;
            completion = new TokenCompletion(caret, string.Empty);
        }

        ShowSuggestions(completion);
    }

    private void ShowSuggestions(TokenCompletion completion)
    {
        var keys = (VariableKeys ?? Array.Empty<string>())
            .Where(key => key.StartsWith(completion.Prefix, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .Take(12)
            .ToList();

        if (keys.Count == 0)
        {
            _suggestions?.Hide();
            return;
        }

        _completion = completion;
        _suggestions = new MenuFlyout();
        foreach (var key in keys)
        {
            var item = new MenuFlyoutItem
            {
                Text = $"[{key}]",
                Tag = key,
            };
            item.Click += OnSuggestionClick;
            _suggestions.Items.Add(item);
        }

        _suggestions.ShowAt(Editor);
    }

    private void OnSuggestionClick(object sender, RoutedEventArgs args)
    {
        if (sender is not MenuFlyoutItem { Tag: string key } || _completion is not { } completion)
        {
            return;
        }

        _suppressSuggestion = true;
        try
        {
            var caret = Math.Clamp(Editor.SelectionStart, completion.Start, Editor.Text.Length);
            var replacement = $"[{key}]";
            Editor.Text = Editor.Text[..completion.Start] + replacement + Editor.Text[caret..];
            Editor.SelectionStart = completion.Start + replacement.Length;
            Text = Editor.Text;
        }
        finally
        {
            _suppressSuggestion = false;
        }

        _suggestions?.Hide();
    }
}
