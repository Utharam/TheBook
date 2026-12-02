namespace TheBook.Reports;

/// <summary>Horizontal alignment of a report cell.</summary>
public enum ReportCellAlignment { Left, Right, Center }

/// <summary>One column in an exported report.</summary>
public sealed record ReportColumn(
    string Header,
    ReportCellAlignment Alignment,
    double WidthWeight,
    string? NumberFormat = null);

/// <summary>One cell in an exported report.</summary>
public sealed record ReportCell(
    string Text,
    decimal? Number = null);

/// <summary>One row in an exported report.</summary>
public sealed record ReportRow(
    IReadOnlyList<ReportCell> Cells,
    int Level = 0,
    bool IsGroup = false,
    bool IsSection = false,
    bool IsEmphasis = false);

/// <summary>A label/value pair in the totals block.</summary>
public sealed record ReportTotalLine(string Label, string Value, bool IsEmphasis = true);

/// <summary>A format-neutral description of a report ready for PDF/XLSX rendering.</summary>
public sealed record ReportDocument(
    string Title,
    string Period,
    IReadOnlyList<ReportColumn> Columns,
    IReadOnlyList<ReportRow> Rows,
    IReadOnlyList<ReportTotalLine> Totals,
    string? Note = null,
    string? BookName = null,
    int IndentColumn = 0);