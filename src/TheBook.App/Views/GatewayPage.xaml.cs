using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using TheBook_App.Services;
using TheBook_App.ViewModels;
using Windows.Foundation;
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

    /// <summary>
    /// Handles navigation in the preview (tunnel) phase: focused buttons and the
    /// surrounding ScrollViewer otherwise consume arrow keys and scroll the page
    /// instead of moving the Gateway selection.
    /// </summary>
    public bool HandlePreviewKey(KeyRoutedEventArgs e)
    {
        if (e.Handled || IsTextInputFocused())
        {
            return false;
        }

        var controlDown = IsModifierHeld(VirtualKey.Control);
        var altDown = IsModifierHeld(VirtualKey.Menu);

        switch (e.Key)
        {
            case VirtualKey.Down when !controlDown && !altDown:
                _viewModel.MoveSelection(1);
                FocusSelectedButton();
                return true;
            case VirtualKey.Up when !controlDown && !altDown:
                _viewModel.MoveSelection(-1);
                FocusSelectedButton();
                return true;
            case VirtualKey.Enter when !controlDown && !altDown:
                if (_viewModel.SelectedItem is { } selected)
                {
                    _ = ActivateWithClickAsync(selected);
                }

                return true;
            default:
                if (TryGetLetter(e.Key, out var letter) && !controlDown && !altDown)
                {
                    var item = _viewModel.CurrentPanel.FindByMnemonic(letter);
                    if (item is not null)
                    {
                        _viewModel.SelectedItem = item;
                        _ = ActivateWithClickAsync(item);
                        return true;
                    }
                }

                return false;
        }
    }

    /// <summary>Pops one Gateway panel, or asks the shell for its exit prompt at the root.</summary>
    public bool GoBack() => _viewModel.GoBack();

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

        foreach (var group in _viewModel.CurrentPanel.Groups)
        {
            if (!string.IsNullOrWhiteSpace(group.Title))
            {
                GroupsPanel.Children.Add(new TextBlock
                {
                    Text = group.Title,
                    Style = (Style)Application.Current.Resources["TheBook.KickerTextBlockStyle"],
                    Margin = new Thickness(8, 4, 0, 1),
                });
            }

            foreach (var item in group.Items)
            {
                var label = new TextBlock { FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
                foreach (var (text, emphasised) in item.Segments)
                {
                    label.Inlines.Add(new Run
                    {
                        Text = emphasised ? text.ToUpperInvariant() : text,
                        FontWeight = emphasised
                            ? Microsoft.UI.Text.FontWeights.Bold
                            : Microsoft.UI.Text.FontWeights.Normal,
                    });
                }

                var button = new Button
                {
                    Style = (Style)Application.Current.Resources["TheBook.IndexRowButtonStyle"],
                    Content = label,
                    IsEnabled = item.IsEnabled,
                    Tag = item.Id,
                    Height = 31,
                    MinHeight = 0,
                    Padding = new Thickness(10, 0, 10, 0),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0),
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

        UpdateSelectionVisual();
    }

    private void UpdateSelectionVisual()
    {
        // The focused row's native WinUI focus visual marks the selection and
        // follows Light/Dark themes. Painting a brushed background from code
        // would resolve the Light theme dictionary even in Dark mode.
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
            _ = ActivateWithClickAsync(item, button);
        }
    }

    /// <summary>
    /// A crisp mechanical press pulse (one quick depress, then activate) so menu
    /// drilling feels like click-click rather than a sliding or flowing transition.
    /// </summary>
    private async Task ActivateWithClickAsync(GatewayItem item, Button? source = null)
    {
        var button = source ?? _buttons.FirstOrDefault(pair => ReferenceEquals(pair.Value, item)).Key;
        if (button is not null)
        {
            var scale = new ScaleTransform { ScaleX = 1, ScaleY = 1 };
            button.RenderTransformOrigin = new Point(0.5, 0.5);
            button.RenderTransform = scale;
            var storyboard = new Storyboard();
            foreach (var property in new[] { "ScaleX", "ScaleY" })
            {
                var animation = new DoubleAnimation
                {
                    To = 0.965,
                    Duration = new Duration(TimeSpan.FromMilliseconds(45)),
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                };
                Storyboard.SetTarget(animation, scale);
                Storyboard.SetTargetProperty(animation, property);
                storyboard.Children.Add(animation);
            }

            storyboard.Begin();
            await Task.Delay(45);
        }

        _viewModel.Activate(item);
    }

    private void OnGatewayPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        // Clicking blank space in the page must leave keyboard focus on the
        // Gateway surface so Escape still pops the current panel.
        DependencyObject? source = e.OriginalSource as DependencyObject;
        while (source is not null)
        {
            if (source is Button)
            {
                return;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        GatewayScroller.Focus(FocusState.Pointer);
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
