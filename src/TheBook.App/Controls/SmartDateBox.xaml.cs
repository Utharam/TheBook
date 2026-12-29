using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using TheBook.Core;
using Windows.System;

namespace TheBook_App.Controls;

/// <summary>
/// A typeable date field replacing WinUI's three-drum DatePicker. Shows a
/// friendly formatted date and accepts shortcuts such as <c>1-4</c>,
/// <c>15/4/20</c>, <c>2020-04-15</c>, <c>t</c>, and <c>+</c>/<c>-</c>.
/// </summary>
public sealed partial class SmartDateBox : UserControl
{
    public static readonly DependencyProperty DateProperty =
        DependencyProperty.Register(
            nameof(Date),
            typeof(DateTimeOffset),
            typeof(SmartDateBox),
            new PropertyMetadata(DateTimeOffset.Now, OnDatePropertyChanged));

    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(
            nameof(Header),
            typeof(string),
            typeof(SmartDateBox),
            new PropertyMetadata(string.Empty, OnHeaderPropertyChanged));

    private bool _committing;

    public SmartDateBox()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Input.Header = Header;
            SyncText();
        };
    }

    /// <summary>The date value; bindable like DatePicker.Date.</summary>
    public DateTimeOffset Date
    {
        get => (DateTimeOffset)GetValue(DateProperty);
        set => SetValue(DateProperty, value);
    }

    public string Header
    {
        get => (string)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    /// <summary>Raised only when the user committed a new date through typing.</summary>
    public event EventHandler? DateCommitted;

    /// <summary>Raised when Enter is pressed in the date field after commit/revert.</summary>
    public event EventHandler? EnterPressed;

    /// <summary>Moves keyboard focus into the editable text and selects it.</summary>
    public void FocusInput()
    {
        Input.Focus(FocusState.Keyboard);
        Input.SelectAll();
    }

    public void SelectAll() => Input.SelectAll();

    private static void OnDatePropertyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var box = (SmartDateBox)sender;
        if (!box._committing)
        {
            box.SyncText();
        }
    }

    private static void OnHeaderPropertyChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args) =>
        ((SmartDateBox)sender).Input.Header = (string)args.NewValue;

    private void SyncText()
    {
        if (Input is null)
        {
            return;
        }

        Input.Text = Date.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
    }

    private void OnInputKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            CommitOrRevert();
            Input.SelectAll();
            EnterPressed?.Invoke(this, EventArgs.Empty);
        }
        else if (e.Key == VirtualKey.Escape)
        {
            var formatted = Date.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
            if (!string.Equals(Input.Text, formatted, StringComparison.Ordinal))
            {
                e.Handled = true;
                SyncText();
                Input.SelectAll();
            }
        }
    }

    private void OnInputLostFocus(object sender, RoutedEventArgs e) => CommitOrRevert();

    private void CommitOrRevert()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var current = DateOnly.FromDateTime(Date.Date);
        if (DateInput.TryParse(Input.Text, today, current, out var parsed))
        {
            var offset = Date.Offset;
            var next = new DateTimeOffset(parsed.Year, parsed.Month, parsed.Day, 0, 0, 0, offset);
            var changed = next.Date != Date.Date;
            _committing = true;
            try
            {
                Date = next;
            }
            finally
            {
                _committing = false;
            }

            SyncText();
            if (changed)
            {
                DateCommitted?.Invoke(this, EventArgs.Empty);
            }
        }
        else
        {
            SyncText();
        }
    }
}
