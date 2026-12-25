namespace TheBook_App.ViewModels;

/// <summary>
/// Opens the ledger focused on one account, optionally overriding the date
/// window without overwriting the user's saved ledger preferences. Used by
/// report drill-down (Trial Balance, P&amp;L, Balance Sheet) and by opening a
/// ledger from a voucher line.
/// </summary>
public sealed record LedgerNavigationRequest(
    Guid AccountId,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    string? Source = null);
