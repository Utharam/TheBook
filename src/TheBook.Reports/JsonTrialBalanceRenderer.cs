using System.Text.Json;
using TheBook.Contracts;

namespace TheBook.Reports;

/// <summary>
/// Renders the trial balance as camelCase JSON. The shape mirrors the report DTOs so the same
/// types can read the document back without lossy conversion.
/// </summary>
public sealed class JsonTrialBalanceRenderer : IReportRenderer<TrialBalanceReport>
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public string Format => "json";

    public string Render(TrialBalanceReport report, ReportRenderContext context)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(context);

        return JsonSerializer.Serialize(report, Options);
    }
}
