using System.Globalization;
using TheBook.Core;
using TheBook.Data;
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

    /// <summary>Date-window preset labels, in <see cref="DatePreset"/> enum order.</summary>
    public static IReadOnlyList<string> PresetLabels { get; } =
    [
        "Today", "This Week", "This Month", "This FY", "All Time", "Custom",
    ];

    /// <summary>Maps the sort picker index to a valid sort mode, defaulting to Default.</summary>
    public static ReportSortMode SortModeFromIndex(int index) =>
        Enum.IsDefined(typeof(ReportSortMode), index)
            ? (ReportSortMode)index
            : ReportSortMode.Default;

    /// <summary>Maps a stored preset index to a valid <see cref="DatePreset"/>.</summary>
    public static DatePreset PresetFromIndex(int index, DatePreset fallback = DatePreset.ThisFiscalYear) =>
        Enum.IsDefined(typeof(DatePreset), index) ? (DatePreset)index : fallback;

    /// <summary>Formats a concise summary of a saved view for the Views flyout and Save dialog.</summary>
    public static string DescribeSavedView(SavedReportView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        var parts = new List<string>();
        if (string.Equals(view.ReportTag, SavedReportViewTags.BalanceSheet, StringComparison.Ordinal))
        {
            parts.Add(SavedReportViews.IsAsOfValid(view.AsOf)
                ? $"As of {view.AsOf!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}"
                : "As of today");
            parts.Add(view.HideZeroRows ? "Hiding zeros" : "All rows");
            if (view.ShowCommonSize)
            {
                parts.Add("Common-size %");
            }
        }
        else
        {
            var preset = PresetFromIndex(view.Preset);
            if (preset == DatePreset.Custom &&
                SavedReportViews.IsCustomWindowValid(view.CustomStart, view.CustomEnd))
            {
                parts.Add(DatePresets.FormatWindow(view.CustomStart!.Value, view.CustomEnd!.Value));
            }
            else
            {
                var idx = (int)preset;
                parts.Add(idx >= 0 && idx < PresetLabels.Count ? PresetLabels[idx] : "This FY");
            }

            if (string.Equals(view.ReportTag, SavedReportViewTags.TrialBalance, StringComparison.Ordinal))
            {
                parts.Add(view.LedgerWise ? "Ledger-wise" : "Group-wise");
                parts.Add(view.HideZeroRows ? "Hiding zeros" : "All rows");

                var columns = new List<string>();
                if (view.ShowOpening)
                {
                    columns.Add("Opening");
                }
                if (view.ShowPeriodDrCr)
                {
                    columns.Add("Dr/Cr");
                }
                if (view.ShowNet)
                {
                    columns.Add("Net");
                }
                if (view.ShowClosing)
                {
                    columns.Add("Closing");
                }

                parts.Add(columns.Count == 0 ? "Account only" : string.Join(", ", columns));
            }
            else
            {
                parts.Add(view.HideZeroRows ? "Hiding zeros" : "All rows");
                if (view.ShowCommonSize)
                {
                    parts.Add("Common-size %");
                }
            }
        }

        var sortMode = SortModeFromIndex(view.SortIndex);
        if (sortMode != ReportSortMode.Default)
        {
            parts.Add($"Sort: {SortLabels[(int)sortMode]}");
        }

        return string.Join(" \u00b7 ", parts);
    }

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
