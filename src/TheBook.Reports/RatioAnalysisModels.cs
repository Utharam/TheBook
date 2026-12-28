namespace TheBook.Reports;

/// <summary>How a ratio card should be presented: computed, honestly unavailable, or waiting for chart detail.</summary>
public enum RatioStatus
{
    /// <summary>The ratio has a meaningful value for the chosen period.</summary>
    Available,

    /// <summary>The ratio cannot be computed because a denominator is zero or negative.</summary>
    NotAvailable,

    /// <summary>The book's chart does not expose the groups this ratio needs.</summary>
    NeedsClassification,
}

/// <summary>The statement area a ratio belongs to, used for grouping and stable ordering.</summary>
public enum RatioCategory
{
    Profitability,
    Leverage,
    Liquidity,
    Efficiency,
}

/// <summary>What the numeric <see cref="RatioItem.Value"/> represents.</summary>
public enum RatioValueKind
{
    /// <summary>A multiple expressed as "x : 1".</summary>
    Ratio,

    /// <summary>A percentage value such as 18.4 for 18.4%.</summary>
    Percent,

    /// <summary>A number of days.</summary>
    Days,

    /// <summary>An amount in major currency units, without a currency symbol.</summary>
    Amount,
}

/// <summary>
/// One ratio card. Available items carry a numeric value and display text; unavailable
/// items carry a plain-language reason instead of a misleading zero, NaN, or infinity.
/// </summary>
public sealed record RatioItem(
    string Key,
    string Title,
    RatioCategory Category,
    string Formula,
    string Explanation,
    RatioValueKind ValueKind,
    decimal? Value,
    string ValueText,
    RatioStatus Status,
    string Reason)
{
    /// <summary>True when the ratio has a real value for the period.</summary>
    public bool IsAvailable => Status == RatioStatus.Available;

    /// <summary>Short label for muted lists: "Available", "Needs more detail", or "Not available now".</summary>
    public string StatusLabel => Status switch
    {
        RatioStatus.Available => "Available",
        RatioStatus.NeedsClassification => "Needs more detail",
        _ => "Not available now",
    };
}

/// <summary>
/// Ordered ratio cards for one period. Always contains the same ten ratios in the same
/// order; <see cref="AvailableItems"/> and <see cref="UnavailableItems"/> preserve that order.
/// </summary>
public sealed record RatioAnalysisReport
{
    public RatioAnalysisReport(IReadOnlyList<RatioItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        Items = items;
        AvailableItems = items.Where(item => item.Status == RatioStatus.Available).ToList();
        UnavailableItems = items.Where(item => item.Status != RatioStatus.Available).ToList();
    }

    /// <summary>Every ratio card in display order.</summary>
    public IReadOnlyList<RatioItem> Items { get; }

    /// <summary>Computed cards, in display order.</summary>
    public IReadOnlyList<RatioItem> AvailableItems { get; }

    /// <summary>Unavailable cards with reasons, in display order.</summary>
    public IReadOnlyList<RatioItem> UnavailableItems { get; }
}
