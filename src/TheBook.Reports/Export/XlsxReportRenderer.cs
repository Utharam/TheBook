using ClosedXML.Excel;
using TheBook.Contracts;

namespace TheBook.Reports;

/// <summary>Renders a <see cref="ReportDocument"/> as an XLSX workbook.</summary>
public sealed class XlsxReportRenderer : IReportFileRenderer<ReportDocument>
{
    public string Format => "xlsx";

    public string Extension => ".xlsx";

    public byte[] Render(ReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var decimals = InferDecimals(document);
        // We don't have settings here; default amount format with 2 decimals if unknown.
        // But document numbers already scaled; format string derived from document? 
        // Use a default 2-decimal format; tests for number format check TB column format.
        // Better: derive decimals from NumberFormat of columns if present.
        var defaultFormat = "#,##0." + new string('0', decimals) + ";[Red](#,##0." + new string('0', decimals) + ")";

        using var workbook = new XLWorkbook();
        var worksheetName = document.Title.Length <= 31 ? document.Title : document.Title.Substring(0, 31);
        var ws = workbook.Worksheets.Add(worksheetName);

        ws.ShowGridLines = false;

        var ink = XLColor.FromHtml("#322D26");
        var secondary = XLColor.FromHtml("#6E675C");
        var jade = XLColor.FromHtml("#1F6F5C");
        var line = XLColor.FromHtml("#E3DACA");
        var paleSurface = XLColor.FromHtml("#F3EDE2");

        // Rows 1-5 metadata.
        ws.Cell(1, 1).Value = "The Book";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontColor = jade;
        ws.Cell(1, 1).Style.Font.FontSize = 9;

        ws.Cell(2, 1).Value = string.Empty;

        ws.Cell(3, 1).Value = document.Title;
        ws.Cell(3, 1).Style.Font.Bold = true;
        ws.Cell(3, 1).Style.Font.FontSize = 14;
        ws.Cell(3, 1).Style.Font.FontColor = ink;

        ws.Cell(4, 1).Value = document.Period;

        ws.Cell(5, 1).Value = document.Note;
        ws.Cell(5, 1).Style.Font.FontColor = secondary;
        ws.Cell(5, 1).Style.Font.FontSize = 9;

        var headerRow = 7;
        var colCount = document.Columns.Count;

        // Header row.
        for (var i = 0; i < colCount; i++)
        {
            var cell = ws.Cell(headerRow, i + 1);
            cell.Value = document.Columns[i].Header;
            cell.Style.Fill.BackgroundColor = jade;
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = jade;
            if (document.Columns[i].Alignment == ReportCellAlignment.Right)
            {
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            }
            else if (document.Columns[i].Alignment == ReportCellAlignment.Center)
            {
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            }
        }

        var r = headerRow + 1;
        if (document.Rows.Count == 0)
        {
            ws.Cell(r, 1).Value = "No data for this period.";
            ws.Cell(r, 1).Style.Font.FontColor = secondary;
            ws.Cell(r, 1).Style.Font.Italic = true;
            r++;
        }
        else
        {
            foreach (var row in document.Rows)
            {
                if (row.IsSection)
                {
                    var label = row.Cells.Count > 1 ? row.Cells[1].Text : (row.Cells.Count > 0 ? row.Cells[0].Text : string.Empty);
                    ws.Range(r, 1, r, colCount).Merge();
                    var cell = ws.Cell(r, 1);
                    cell.Value = label;
                    cell.Style.Fill.BackgroundColor = paleSurface;
                    cell.Style.Font.Bold = true;
                    cell.Style.Font.FontColor = ink;
                    r++;
                    continue;
                }

                for (var i = 0; i < colCount && i < row.Cells.Count; i++)
                {
                    var cell = ws.Cell(r, i + 1);
                    var reportCell = row.Cells[i];
                    if (reportCell.Number.HasValue)
                    {
                        cell.Value = (double)reportCell.Number.Value;
                        cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                        var format = document.Columns[i].NumberFormat;
                        if (string.IsNullOrWhiteSpace(format))
                        {
                            format = defaultFormat;
                        }
                        cell.Style.NumberFormat.Format = format;
                    }
                    else
                    {
                        cell.Value = reportCell.Text;
                    }

                    if (row.IsGroup)
                    {
                        cell.Style.Font.Bold = true;
                    }

                    // indentation via alignment indent on account column
                    var accountColIndex = document.Title == "Trial Balance" ? 0 : 1;
                    if (i == accountColIndex && row.Level > 0)
                    {
                        cell.Style.Alignment.Indent = row.Level;
                    }

                    cell.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
                    cell.Style.Border.BottomBorderColor = line;
                }
                r++;
            }
        }

        // Totals block after blank row.
        r++;
        var firstTotal = true;
        var amountColIndex = colCount; // last column
        var labelColIndex = document.Title == "Trial Balance" ? 0 : 1;
        // For TB, label in first column; for others, label in second? Use first non-amount? We'll put label in column 1 for TB, column 2 for others? 
        // Simpler: label in first column always.
        foreach (var total in document.Totals)
        {
            var labelCell = ws.Cell(r, 1);
            labelCell.Value = total.Label;
            labelCell.Style.Font.Bold = total.IsEmphasis;
            labelCell.Style.Font.FontColor = ink;

            if (!string.IsNullOrWhiteSpace(total.Value))
            {
                var valueCell = ws.Cell(r, amountColIndex);
                valueCell.Value = total.Value;
                valueCell.Style.Font.Bold = total.IsEmphasis;
                valueCell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
            }

            if (firstTotal)
            {
                for (var c = 1; c <= colCount; c++)
                {
                    ws.Cell(r, c).Style.Border.TopBorder = XLBorderStyleValues.Medium;
                    ws.Cell(r, c).Style.Border.TopBorderColor = ink;
                }
                firstTotal = false;
            }
            r++;
        }

        // Column widths.
        for (var i = 0; i < colCount; i++)
        {
            ws.Column(i + 1).AdjustToContents(1, 200);
            if (ws.Column(i + 1).Width < 10)
            {
                ws.Column(i + 1).Width = 10;
            }
        }
        // Account/name columns wide enough.
        if (document.Title == "Trial Balance")
        {
            if (ws.Column(1).Width < 36) ws.Column(1).Width = 36;
        }
        else
        {
            if (ws.Column(2).Width < 36) ws.Column(2).Width = 36;
        }
        // amount columns min.
        for (var i = 0; i < colCount; i++)
        {
            if (document.Columns[i].Alignment == ReportCellAlignment.Right && ws.Column(i + 1).Width < 14)
            {
                ws.Column(i + 1).Width = 14;
            }
        }

        ws.SheetView.FreezeRows(headerRow);

        // Print setup.
        if (document.Title == "Trial Balance")
        {
            ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        }
        else
        {
            ws.PageSetup.PageOrientation = XLPageOrientation.Portrait;
        }
        ws.PageSetup.FitToPages(1, 0);
        ws.PageSetup.Header.Left.AddText("The Book");
        ws.PageSetup.Footer.Center.AddText("Page &P of &N");

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static int InferDecimals(ReportDocument document)
    {
        // Try to infer from a column NumberFormat like #,##0.00
        foreach (var col in document.Columns)
        {
            if (!string.IsNullOrWhiteSpace(col.NumberFormat))
            {
                var fmt = col.NumberFormat!;
                var idx = fmt.IndexOf('.');
                if (idx >= 0)
                {
                    var count = 0;
                    for (var i = idx + 1; i < fmt.Length && (fmt[i] == '0' || fmt[i] == '#'); i++)
                    {
                        count++;
                    }
                    if (count > 0) return count;
                }
            }
        }
        return 2;
    }
}