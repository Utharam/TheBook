using System.Text;
using TheBook.Contracts;

namespace TheBook.Reports;

/// <summary>
/// Renders the profit and loss as CSV. Amounts keep their natural sign and are written in
/// major units with the book's scale.
/// </summary>
public sealed class CsvProfitAndLossRenderer : IReportRenderer<ProfitAndLossReport>
{
    internal const string Header = "Account Code,Account Name,Type,Amount";

    public string Format => "csv";

    public string Render(ProfitAndLossReport report, ReportRenderContext context)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);

        var decimalPlaces = context.Settings.DecimalPlaces;
        var csv = new StringBuilder(Header);

        foreach (var row in report.Rows)
        {
            csv.Append(CsvFormatting.NewLine);
            csv.Append(CsvFormatting.Field(row.Code)).Append(',');
            csv.Append(CsvFormatting.Field(row.Name)).Append(',');
            csv.Append(row.Type).Append(',');
            csv.Append(CsvFormatting.Amount(row.AmountMinor, decimalPlaces));
        }

        return csv.ToString();
    }
}
