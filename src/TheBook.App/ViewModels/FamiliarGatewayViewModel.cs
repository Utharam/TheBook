using CommunityToolkit.Mvvm.ComponentModel;
using TheBook.Core;
using TheBook_App.Services;

namespace TheBook_App.ViewModels;

/// <summary>
/// Drives the Familiar Gateway: a stack of <see cref="GatewayPanel"/>s from
/// <see cref="FamiliarGatewayMenu"/>, a visible selection for arrow keys, and
/// mnemonic activation. Navigation is requested through the shell so rail
/// selection and the content frame stay in agreement.
/// </summary>
public partial class FamiliarGatewayViewModel : ObservableObject
{
    private readonly ShellViewModel _shell;
    private readonly List<GatewayPanel> _panelStack = [FamiliarGatewayMenu.Root];

    public FamiliarGatewayViewModel(ShellViewModel shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        _shell = shell;
        SelectedItem = CurrentPanel.AllItems.FirstOrDefault(item => item.IsEnabled);
    }

    /// <summary>The panel currently on top of the stack.</summary>
    public GatewayPanel CurrentPanel => _panelStack[^1];

    /// <summary>True below the root panel; Esc/Q pops instead of offering exit.</summary>
    public bool CanGoBack => _panelStack.Count > 1;

    /// <summary>"Gateway of The Book › Display More Reports › Account Books".</summary>
    public string BreadcrumbText => string.Join(" \u203a ", _panelStack.Select(panel => panel.Title));

    /// <summary>The mnemonic map for the current panel, shown as page hints.</summary>
    public string MnemonicHintsText =>
        string.Join("    ", CurrentPanel.AllItems
            .Where(item => item.IsEnabled)
            .Select(item => $"{char.ToUpperInvariant(item.Mnemonic)} {item.Label}"));

    /// <summary>Caption under the current panel title.</summary>
    public string PanelCaption => CurrentPanel.Id == FamiliarGatewayMenu.RootPanelId
        ? "Choose a task \u2014 press its letter, use the arrow keys, or click."
        : "Press a letter, use the arrow keys, or press Esc to go back.";

    [ObservableProperty]
    public partial GatewayItem? SelectedItem { get; set; }

    public string BookName => _shell.HasBook ? _shell.BookName : string.Empty;

    partial void OnSelectedItemChanged(GatewayItem? value) => OnPropertyChanged(nameof(SelectedItem));

    /// <summary>Resets the panel stack to the root (used when the page is entered fresh).</summary>
    public void ResetToRoot()
    {
        _panelStack.Clear();
        _panelStack.Add(FamiliarGatewayMenu.Root);
        NotifyPanelChanged();
    }

    /// <summary>Moves the selection through the enabled rows, wrapping at the ends.</summary>
    public void MoveSelection(int delta)
    {
        var items = CurrentPanel.AllItems.Where(item => item.IsEnabled).ToList();
        if (items.Count == 0)
        {
            SelectedItem = null;
            return;
        }

        var index = SelectedItem is null ? -1 : items.IndexOf(SelectedItem);
        var next = index < 0
            ? (delta < 0 ? items.Count - 1 : 0)
            : (int)Math.Clamp((long)index + delta, 0, items.Count - 1);
        // Wrap when stepping past either end so Home/End-style cycling works.
        if (index >= 0 && delta > 0 && index == items.Count - 1)
        {
            next = 0;
        }
        else if (index >= 0 && delta < 0 && index == 0)
        {
            next = items.Count - 1;
        }

        SelectedItem = items[next];
    }

    public void SelectFirst() => MoveSelection(0);

    /// <summary>Activates the currently selected row, if any.</summary>
    public void ActivateSelected()
    {
        if (SelectedItem is { } item)
        {
            Activate(item);
        }
    }

    /// <summary>
    /// Handles one plain letter key: drills into a child panel or executes the
    /// leaf for that mnemonic in the current panel. Returns false when the
    /// current panel has no enabled row for the letter. Modifier and text-input
    /// gating is the page's job; this method sees letters only.
    /// </summary>
    public bool TryActivateMnemonic(char letter)
    {
        var item = CurrentPanel.FindByMnemonic(letter);
        if (item is null)
        {
            return false;
        }

        SelectedItem = item;
        Activate(item);
        return true;
    }

    /// <summary>
    /// One step back: pops a child panel, or — at the root — asks the shell
    /// for its exit prompt. Returns true when the key was consumed.
    /// </summary>
    public bool GoBack()
    {
        if (CanGoBack)
        {
            _panelStack.RemoveAt(_panelStack.Count - 1);
            NotifyPanelChanged();
            return true;
        }

        _shell.RequestExit();
        return true;
    }

    /// <summary>Runs one Gateway row through the shell.</summary>
    public void Activate(GatewayItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!item.IsEnabled)
        {
            return;
        }

        switch (item.Kind)
        {
            case GatewayActionKind.OpenPanel:
                if (FamiliarGatewayMenu.FindPanel(item.TargetPanelId) is { } panel)
                {
                    _panelStack.Add(panel);
                    NotifyPanelChanged();
                }
                break;
            case GatewayActionKind.Back:
                GoBack();
                break;
            case GatewayActionKind.Exit:
                _shell.RequestExit();
                break;
            case GatewayActionKind.NewEntry:
                _shell.RequestManualJournal(
                    item.EntryType is { } entryType
                        ? new ManualEntryRequest(entryType)
                        : null);
                break;
            case GatewayActionKind.DaybookFiltered:
                _shell.RequestDaybook(item.DaybookType);
                break;
            case GatewayActionKind.Navigate:
                if (item.NavigationTag == "Daybook")
                {
                    _shell.RequestDaybook();
                }
                else if (!string.IsNullOrWhiteSpace(item.NavigationTag))
                {
                    _shell.RequestNavigation(item.NavigationTag);
                }
                break;
        }
    }

    private void NotifyPanelChanged()
    {
        OnPropertyChanged(nameof(CurrentPanel));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(BreadcrumbText));
        OnPropertyChanged(nameof(MnemonicHintsText));
        OnPropertyChanged(nameof(PanelCaption));
        SelectedItem = CurrentPanel.AllItems.FirstOrDefault(item => item.IsEnabled);
    }
}
