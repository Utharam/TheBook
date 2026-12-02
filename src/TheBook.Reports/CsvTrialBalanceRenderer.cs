using System.Text;
using TheBook.Contracts;

namespace TheBook.Reports;

/// <summary>
/// Renders the trial balance as CSV. Amounts are written as signed major units; the UI decides
/// which side to display each balance on.
/// </summary>
public sealed class CsvTrialBalanceRenderer : IReportRenderer<TrialBalanceReport>
{
    internal const string Header = "Account Code,Account Name,Type,Opening,Debit,Credit,Closing";

    public string Format => "csv";

    public string Render(TrialBalanceReport report, ReportRenderContext context)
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
            csv.Append(CsvFormatting.Amount(row.OpeningMinor, decimalPlaces)).Append(',');
            csv.Append(CsvFormatting.Amount(row.DebitMinor, decimalPlaces)).Append(',');
            csv.Append(CsvFormatting.Amount(row.CreditMinor, decimalPlaces)).Append(',');
            csv.Append(CsvFormatting.Amount(row.ClosingMinor, decimalPlaces));
        }

        return csv.ToString();
    }
}
