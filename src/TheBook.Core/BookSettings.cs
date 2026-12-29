namespace TheBook.Core;

public sealed record BookSettings(
    string Name,
    string Currency,
    int DecimalPlaces,
    int FiscalYearStartMonth,
    DateOnly BooksStartDate,
    IReadOnlyList<string>? EnabledCurrencies = null);
