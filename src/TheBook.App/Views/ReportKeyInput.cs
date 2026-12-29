using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using TheBook_App.Controls;
using Windows.System;
using Windows.UI.Core;

namespace TheBook_App.Views;

/// <summary>
/// Shared page-level key predicates for the report screens: plain bracket
/// period stepping must ignore text-entry controls and never fire while
/// Ctrl/Alt are held (so TreeTable's Ctrl+[ / Ctrl+] expand-collapse stays
/// intact).
/// </summary>
internal static class ReportKeyInput
{
    public const int LeftBracketKey = 219;
    public const int RightBracketKey = 221;

    public static bool IsControlOrAltDown() =>
        IsKeyDown(VirtualKey.Control) || IsKeyDown(VirtualKey.Menu);

    public static bool IsTextEntryFocused(XamlRoot? xamlRoot)
    {
        var focused = xamlRoot is null
            ? FocusManager.GetFocusedElement()
            : FocusManager.GetFocusedElement(xamlRoot);
        return focused is DependencyObject element && IsInsideTextEntry(element);
    }

    private static bool IsInsideTextEntry(DependencyObject element)
    {
        for (DependencyObject? current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is TextBox or SmartDateBox or AutoSuggestBox or ComboBox)
            {
                return true;
            }

            if (current is Page)
            {
                break;
            }
        }

        return false;
    }

    private static bool IsKeyDown(VirtualKey key) =>
        (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) ==
        CoreVirtualKeyStates.Down;
}
