using TheBook.Data;

namespace TheBook_App.ViewModels;

/// <summary>Display item for one saved report view in the Views flyout.</summary>
public sealed record SavedViewItem(
    Guid Id,
    string Name,
    string Summary,
    SavedReportView View);
