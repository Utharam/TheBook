using System.Text;
using TheBook.Contracts;

namespace TheBook.Reports;

/// <summary>
/// Renders one CSV row per daybook voucher with its positive debit/credit totals.
/// </summary>
public sealed class CsvDaybookRenderer : IReportRenderer<IReadOnlyList<DaybookEntry>>
{
    internal const string Header = "Date,Type,Number,Narration,Reference,Debit,Credit";

    public string Format => "csv";

    public string Render(IReadOnlyList<DaybookEntry> report, ReportRenderContext context)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);

        var decimalPlaces = context.Settings.DecimalPlaces;
        var csv = new StringBuilder(Header);

        foreach (var entry in report)
        {
            csv.Append(CsvFormatting.NewLine);
            csv.Append(CsvFormatting.Date(entry.Date)).Append(',');
            csv.Append(entry.Type).Append(',');
            csv.Append(CsvFormatting.Field(entry.Number)).Append(',');
            csv.Append(CsvFormatting.Field(entry.Narration)).Append(',');
            csv.Append(CsvFormatting.Field(entry.Reference)).Append(',');
            csv.Append(CsvFormatting.Amount(entry.DebitMinor, decimalPlaces)).Append(',');
            csv.Append(CsvFormatting.Amount(entry.CreditMinor, decimalPlaces));
        }

        return csv.ToString();
    }
}
