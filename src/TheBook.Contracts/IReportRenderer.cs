using TheBook.Core;

namespace TheBook.Contracts;

/// <summary>
/// Renders a report into a text format such as CSV or JSON. Implementations live in the
/// report layer so new formats can be added without changing report queries.
/// </summary>
public interface IReportRenderer<in TReport>
{
    string Format { get; }

    string Render(TReport report, ReportRenderContext context);
}

/// <summary>
/// Ambient information a renderer may need that is not part of the report itself.
/// </summary>
public sealed record ReportRenderContext(string BookName, BookSettings Settings, string? PeriodText = null);

/// <summary>
/// Parses an external file into keyed rows for import. No provider ships in v1's report task.
/// </summary>
public interface IImportProvider
{
    string Format { get; }

    IReadOnlyList<ImportRow> Parse(Stream stream);
}

/// <summary>
/// One parsed import row; column names are provider-defined and values are raw text.
/// </summary>
public sealed record ImportRow(IReadOnlyDictionary<string, string> Values);
