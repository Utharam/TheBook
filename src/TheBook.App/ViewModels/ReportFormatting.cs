using System.Globalization;
using TheBook.Core;
using TheBook.Reports;

namespace TheBook_App.ViewModels;

/// <summary>
/// Money display for the report screens: amounts never show signs; balances
/// carry a Dr/Cr marker and zero renders as a dash.
/// </summary>
internal static class ReportFormatting
{
    /// <summary>Find-bar sort labels, in <see cref="ReportSortMode"/> enum order.</summary>
    public static IReadOnlyList<string> SortLabels { get; } =
    [
        "Default",
        "Name A-Z",
        "Name Z-A",
        "Amount high-low",
        "Amount low-high",
    ];

    /// <summary>Maps the sort picker index to a valid sort mode, defaulting to Default.</summary>
    public static ReportSortMode SortModeFromIndex(int index) =>
        Enum.IsDefined(typeof(ReportSortMode), index)
            ? (ReportSortMode)index
            : ReportSortMode.Default;

    public static string Amount(long magnitude, BookSettings settings) =>
        new Money(magnitude, settings.DecimalPlaces, settings.Currency).Format(CultureInfo.CurrentCulture);

    public static string Balance(long signed, BookSettings settings)
    {
        var (magnitude, side) = BalanceSide.FromSigned(signed);
        return magnitude == 0 ? "\u2014" : $"{Amount(magnitude, settings)} {side}";
    }

    /// <summary>"123.45 Dr / 67.00 Cr" for total rows, or a dash when both sides are zero.</summary>
    public static string Pair(long debitMagnitude, long creditMagnitude, BookSettings settings)
    {
        var debit = debitMagnitude == 0 ? string.Empty : $"{Amount(debitMagnitude, settings)} Dr";
        var credit = creditMagnitude == 0 ? string.Empty : $"{Amount(creditMagnitude, settings)} Cr";
        return (debit, credit) switch
        {
            ("", "") => "\u2014",
            ("", _) => credit,
            (_, "") => debit,
            _ => $"{debit} / {credit}",
        };
    }

    /// <summary>Period net (debit minus credit): "X Dr", "X Cr", or a dash at zero.</summary>
    public static string Net(long debitMinor, long creditMinor, BookSettings settings)
    {
        var net = debitMinor - creditMinor;
        return net == 0
            ? "\u2014"
            : $"{Amount(Math.Abs(net), settings)} {(net > 0 ? "Dr" : "Cr")}";
    }

    /// <summary>Common-size percentage with one decimal place, or a dash when undefined.</summary>
    public static string Percent(decimal? percent) =>
        percent is { } value
            ? $"{value.ToString("0.0", CultureInfo.CurrentCulture)}%"
            : "\u2014";
}
