using System.Text;
using TheBook.Contracts;

namespace TheBook.Reports;

/// <summary>
/// Renders ledger statement rows as CSV. Debit/credit are positive; the balance is signed.
/// </summary>
public sealed class CsvLedgerRenderer : IReportRenderer<LedgerReport>
{
    internal const string Header = "Date,Type,Number,Narration,Reference,Debit,Credit,Balance";

    public string Format => "csv";

    public string Render(LedgerReport report, ReportRenderContext context)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);

        var decimalPlaces = context.Settings.DecimalPlaces;
        var csv = new StringBuilder(Header);

        foreach (var line in report.Lines)
        {
            csv.Append(CsvFormatting.NewLine);
            csv.Append(CsvFormatting.Date(line.Date)).Append(',');
            csv.Append(line.Type).Append(',');
            csv.Append(CsvFormatting.Field(line.Number)).Append(',');
            csv.Append(CsvFormatting.Field(line.Narration)).Append(',');
            csv.Append(CsvFormatting.Field(line.Reference)).Append(',');
            csv.Append(CsvFormatting.Amount(line.DebitMinor, decimalPlaces)).Append(',');
            csv.Append(CsvFormatting.Amount(line.CreditMinor, decimalPlaces)).Append(',');
            csv.Append(CsvFormatting.Amount(line.RunningMinor, decimalPlaces));
        }

        return csv.ToString();
    }
}
