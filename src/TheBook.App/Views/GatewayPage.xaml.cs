using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using Windows.System;
using Windows.UI.Core;

namespace TheBook_App.Views;

/// <summary>
/// The Familiar Gateway: stacked Tally-style mnemonic panels rendered in
/// Utharam surfaces only. Plain letters activate the matching row, arrows move
/// the selection, Enter/click opens it, and Esc pops one panel (at the root the
/// shell exit prompt appears). Letters are ignored while Ctrl/Alt is held or a
/// text input has focus.
/// </summary>
public sealed partial class GatewayPage : Page, IFocusLanding, IShortcutHints
{
    private readonly FamiliarGatewayViewModel _viewModel;
    private readonly Dictionary<Button, GatewayItem> _buttons = [];

    public GatewayPage()
    {
        InitializeComponent();
        _viewModel = AppHost.Services.GetRequiredService<FamiliarGatewayViewModel>();
        DataContext = _viewModel;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        RebuildPanel();
    }

    public string ShortcutHints =>
        "C Create    A Alter    H Chart    V Vouchers    K Daybook    B Balance    P P&L    D More    O Dashboard    Q Quit    Esc Back";

    public void FocusOnEntered(NavigationMode mode) => FocusSelectedButton();

    protected override void OnNavigatedTo(NavigationEventArgs args)
    {
        base.OnNavigatedTo(args);
        RebuildPanel();
        FocusSelectedButton();
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Escape:
                e.Handled = true;
                _viewModel.GoBack();
                break;
            case VirtualKey.Down:
                e.Handled = true;
                _viewModel.MoveSelection(1);
                break;
            case VirtualKey.Up:
                e.Handled = true;
                _viewModel.MoveSelection(-1);
                break;
            case VirtualKey.Enter:
                // A focused row button activates itself; only step in when
                // focus sits on the page background.
                if (!IsGatewayButtonFocused())
                {
                    e.Handled = true;
                    _viewModel.ActivateSelected();
                }
                break;
            default:
                if (TryGetLetter(e.Key, out var letter) &&
                    !IsModifierHeld(VirtualKey.Control) &&
                    !IsModifierHeld(VirtualKey.Menu) &&
                    !IsTextInputFocused())
                {
                    if (_viewModel.TryActivateMnemonic(letter))
                    {
                        e.Handled = true;
                    }
                }
                break;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(FamiliarGatewayViewModel.CurrentPanel))
        {
            RebuildPanel();
            FocusSelectedButton();
        }
        else if (args.PropertyName is nameof(FamiliarGatewayViewModel.SelectedItem))
        {
            UpdateSelectionVisual();
        }
    }

    /// <summary>Builds the current panel's groups and rows with mnemonic runs.</summary>
    private void RebuildPanel()
    {
        GroupsPanel.Children.Clear();
        _buttons.Clear();

        var accentInk = Application.Current.Resources["TheBook.AccentInkBrush"] as Brush;
        var ink = Application.Current.Resources["TheBook.InkBrush"] as Brush;
        var selectedBrush = Application.Current.Resources["TheBook.AccentSoftBrush"] as Brush;

        foreach (var group in _viewModel.CurrentPanel.Groups)
        {
            if (!string.IsNullOrWhiteSpace(group.Title))
            {
                GroupsPanel.Children.Add(new TextBlock
                {
                    Text = group.Title,
                    Style = (Style)Application.Current.Resources["TheBook.KickerTextBlockStyle"],
                    Margin = new Thickness(8, 14, 0, 4),
                });
            }

            foreach (var item in group.Items)
            {
                var label = new TextBlock { FontSize = 15, VerticalAlignment = VerticalAlignment.Center };
                foreach (var (text, emphasised) in item.Segments)
                {
                    label.Inlines.Add(new Run
                    {
                        Text = emphasised ? text.ToUpperInvariant() : text,
                        FontWeight = emphasised
                            ? Microsoft.UI.Text.FontWeights.Bold
                            : Microsoft.UI.Text.FontWeights.Normal,
                        Foreground = emphasised && accentInk is not null ? accentInk : ink,
                    });
                }

                var button = new Button
                {
                    Style = (Style)Application.Current.Resources["TheBook.IndexRowButtonStyle"],
                    Content = label,
                    IsEnabled = item.IsEnabled,
                    Tag = item.Id,
                };
                AutomationProperties.SetName(button, item.Label);
                if (!item.IsEnabled)
                {
                    ToolTipService.SetToolTip(button, "Coming later \u2014 personalised reports are not in this version.");
                }

                button.Click += OnItemClick;
                button.GotFocus += OnItemGotFocus;
                _buttons[button] = item;
                GroupsPanel.Children.Add(button);
            }
        }

        _ = selectedBrush;
        UpdateSelectionVisual();
    }

    private void UpdateSelectionVisual()
    {
        var selectedBrush = Application.Current.Resources["TheBook.AccentSoftBrush"] as Brush;
        foreach (var (button, item) in _buttons)
        {
            button.Background = ReferenceEquals(item, _viewModel.SelectedItem) && selectedBrush is not null
                ? selectedBrush
                : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        }
    }

    private void FocusSelectedButton()
    {
        var target = _buttons.FirstOrDefault(pair => ReferenceEquals(pair.Value, _viewModel.SelectedItem)).Key;
        _ = DispatcherQueue.TryEnqueue(() =>
        {
            if (target is not null)
            {
                target.Focus(FocusState.Keyboard);
            }
            else
            {
                Focus(FocusState.Keyboard);
            }
        });
    }

    private bool IsGatewayButtonFocused()
    {
        var focused = FocusManager.GetFocusedElement(XamlRoot);
        return focused is Button button && _buttons.ContainsKey(button);
    }

    private void OnItemClick(object sender, RoutedEventArgs args)
    {
        if (sender is Button button && _buttons.TryGetValue(button, out var item))
        {
            _viewModel.SelectedItem = item;
            _viewModel.Activate(item);
        }
    }

    private void OnItemGotFocus(object sender, RoutedEventArgs args)
    {
        if (sender is Button button && _buttons.TryGetValue(button, out var item) &&
            !ReferenceEquals(item, _viewModel.SelectedItem))
        {
            _viewModel.SelectedItem = item;
        }
    }

    private bool IsTextInputFocused() =>
        FocusManager.GetFocusedElement(XamlRoot) is TextBox or ComboBox or AutoSuggestBox or PasswordBox;

    private static bool IsModifierHeld(VirtualKey key) =>
        (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) == CoreVirtualKeyStates.Down;

    private static bool TryGetLetter(VirtualKey key, out char letter)
    {
        letter = default;
        if (key is < VirtualKey.A or > VirtualKey.Z)
        {
            return false;
        }

        letter = (char)key;
        return true;
    }
}
