using System.Globalization;
using System.Text;
using TheBook.Contracts;

namespace TheBook.Reports;

/// <summary>
/// Renders the balance sheet as CSV. The section and level columns preserve the displayed
/// hierarchy; synthetic retained-earnings rows have an empty account code.
/// </summary>
public sealed class CsvBalanceSheetRenderer : IReportRenderer<BalanceSheetReport>
{
    internal const string Header = "Section,Account Code,Account Name,Level,Amount";

    public string Format => "csv";

    public string Render(BalanceSheetReport report, ReportRenderContext context)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);

        var decimalPlaces = context.Settings.DecimalPlaces;
        var csv = new StringBuilder(Header);

        foreach (var row in report.Rows)
        {
            csv.Append(CsvFormatting.NewLine);
            csv.Append(row.Section).Append(',');
            csv.Append(CsvFormatting.Field(row.Code)).Append(',');
            csv.Append(CsvFormatting.Field(row.Name)).Append(',');
            csv.Append(row.Level.ToString(CultureInfo.InvariantCulture)).Append(',');
            csv.Append(CsvFormatting.Amount(row.AmountMinor, decimalPlaces));
        }

        return csv.ToString();
    }
}
