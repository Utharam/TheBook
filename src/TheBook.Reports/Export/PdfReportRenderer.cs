using System.Globalization;
using System.IO;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;
using TheBook.Contracts;

namespace TheBook.Reports;

/// <summary>Renders a <see cref="ReportDocument"/> as a PDF.</summary>
public sealed class PdfReportRenderer : IReportFileRenderer<ReportDocument>
{
    public string Format => "pdf";

    public string Extension => ".pdf";

    public byte[] Render(ReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (GlobalFontSettings.FontResolver is null)
        {
            GlobalFontSettings.FontResolver = new WindowsFontResolver();
        }

        var headingFont = "Georgia";
        var tableFont = "Calibri";

        var doc = new Document();
        doc.Info.Title = document.Title;

        var section = doc.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.TopMargin = Unit.FromMillimeter(18);
        section.PageSetup.BottomMargin = Unit.FromMillimeter(18);
        section.PageSetup.LeftMargin = Unit.FromMillimeter(18);
        section.PageSetup.RightMargin = Unit.FromMillimeter(18);

        var ink = Color.FromRgb(0x0F, 0x17, 0x2A);
        var secondary = Color.FromRgb(0x47, 0x55, 0x69);
        var jade = Color.FromRgb(0x05, 0x96, 0x69);
        var line = Color.FromRgb(0xE2, 0xE8, 0xF0);
        var paleSurface = Color.FromRgb(0xF4, 0xF6, 0xF8);

        // Header block.
        var kicker = section.AddParagraph("THE BOOK");
        kicker.Format.Font.Size = 9;
        kicker.Format.Font.Bold = true;
        kicker.Format.Font.Color = jade;
        kicker.Format.SpaceAfter = Unit.FromMillimeter(1);

        if (!string.IsNullOrWhiteSpace(document.BookName))
        {
            var bookName = section.AddParagraph(document.BookName);
            bookName.Format.Font.Name = headingFont;
            bookName.Format.Font.Size = 12;
            bookName.Format.Font.Color = secondary;
            bookName.Format.SpaceAfter = Unit.FromMillimeter(1);
        }

        var title = section.AddParagraph(document.Title);
        title.Format.Font.Name = headingFont;
        title.Format.Font.Size = 16;
        title.Format.Font.Bold = true;
        title.Format.Font.Color = ink;
        title.Format.SpaceAfter = Unit.FromMillimeter(1);

        if (!string.IsNullOrWhiteSpace(document.Period))
        {
            var period = section.AddParagraph(document.Period);
            period.Format.Font.Size = 10;
            period.Format.Font.Color = secondary;
            period.Format.SpaceAfter = Unit.FromMillimeter(1);
        }

        if (!string.IsNullOrWhiteSpace(document.Note))
        {
            var note = section.AddParagraph(document.Note);
            note.Format.Font.Size = 9;
            note.Format.Font.Color = secondary;
            note.Format.SpaceAfter = Unit.FromMillimeter(2);
        }

        var rule = section.AddParagraph();
        rule.Format.Borders.Bottom.Width = Unit.FromPoint(0.75);
        rule.Format.Borders.Bottom.Color = jade;
        rule.Format.SpaceAfter = Unit.FromMillimeter(4);

        if (document.Rows.Count == 0)
        {
            var empty = section.AddParagraph("No data for this period.");
            empty.Format.Font.Size = 10;
            empty.Format.Font.Color = secondary;
            empty.Format.Font.Italic = true;
        }
        else
        {
            var totalWeight = document.Columns.Sum(c => c.WidthWeight);
            var usableMm = 210 - 36; // A4 width minus margins
            var table = section.AddTable();
            table.Borders.Width = 0;

            foreach (var col in document.Columns)
            {
                var widthMm = usableMm * (col.WidthWeight / totalWeight);
                table.AddColumn(Unit.FromMillimeter(widthMm));
            }

            // Header row.
            var headerRow = table.AddRow();
            headerRow.Shading.Color = jade;
            for (var i = 0; i < document.Columns.Count; i++)
            {
                var cell = headerRow.Cells[i];
                var para = cell.AddParagraph(document.Columns[i].Header);
                para.Format.Font.Name = tableFont;
                para.Format.Font.Size = 9;
                para.Format.Font.Bold = true;
                para.Format.Font.Color = Color.FromRgb(0xFF, 0xFF, 0xFF);
                if (document.Columns[i].Alignment == ReportCellAlignment.Right)
                {
                    para.Format.Alignment = ParagraphAlignment.Right;
                }
                else if (document.Columns[i].Alignment == ReportCellAlignment.Center)
                {
                    para.Format.Alignment = ParagraphAlignment.Center;
                }
                cell.Borders.Bottom.Width = Unit.FromPoint(0.5);
                cell.Borders.Bottom.Color = jade;
            }

            foreach (var row in document.Rows)
            {
                if (row.IsSection)
                {
                    var sectionRow = table.AddRow();
                    var label = row.Cells.Count > 1 ? row.Cells[1].Text : (row.Cells.Count > 0 ? row.Cells[0].Text : string.Empty);
                    var cell = sectionRow.Cells[0];
                    cell.MergeRight = document.Columns.Count - 1;
                    cell.Shading.Color = paleSurface;
                    var para = cell.AddParagraph(label);
                    para.Format.Font.Name = tableFont;
                    para.Format.Font.Size = 10;
                    para.Format.Font.Bold = true;
                    para.Format.Font.Color = ink;
                    // borders hairline
                    cell.Borders.Bottom.Width = Unit.FromPoint(0.25);
                    cell.Borders.Bottom.Color = line;
                    continue;
                }

                var tableRow = table.AddRow();
                for (var i = 0; i < document.Columns.Count && i < row.Cells.Count; i++)
                {
                    var cell = tableRow.Cells[i];
                    var text = row.Cells[i].Text;
                    var para = cell.AddParagraph(text);
                    para.Format.Font.Name = tableFont;
                    para.Format.Font.Size = 9;
                    para.Format.Font.Color = ink;
                    if (row.IsGroup)
                    {
                        para.Format.Font.Bold = true;
                    }
                    if (row.Level > 0 && i == document.IndentColumn)
                    {
                        // indent account/code column
                        para.Format.LeftIndent = Unit.FromMillimeter(3 * row.Level);
                    }
                    if (document.Columns[i].Alignment == ReportCellAlignment.Right)
                    {
                        para.Format.Alignment = ParagraphAlignment.Right;
                    }
                    else if (document.Columns[i].Alignment == ReportCellAlignment.Center)
                    {
                        para.Format.Alignment = ParagraphAlignment.Center;
                    }
                    cell.Borders.Bottom.Width = Unit.FromPoint(0.25);
                    cell.Borders.Bottom.Color = line;
                }
            }
        }

        // Totals block.
        if (document.Totals.Count > 0)
        {
            var totalsTable = section.AddTable();
            totalsTable.AddColumn(Unit.FromMillimeter(120));
            totalsTable.AddColumn(Unit.FromMillimeter(54));
            var first = true;
            foreach (var total in document.Totals)
            {
                var row = totalsTable.AddRow();
                if (first)
                {
                    row.Cells[0].Borders.Top.Width = Unit.FromPoint(0.75);
                    row.Cells[0].Borders.Top.Color = ink;
                    row.Cells[1].Borders.Top.Width = Unit.FromPoint(0.75);
                    row.Cells[1].Borders.Top.Color = ink;
                    first = false;
                }
                var labelPara = row.Cells[0].AddParagraph(total.Label);
                labelPara.Format.Font.Name = tableFont;
                labelPara.Format.Font.Size = 10;
                labelPara.Format.Font.Bold = total.IsEmphasis;
                labelPara.Format.Font.Color = ink;

                var valuePara = row.Cells[1].AddParagraph(total.Value);
                valuePara.Format.Font.Name = tableFont;
                valuePara.Format.Font.Size = 10;
                valuePara.Format.Font.Bold = total.IsEmphasis;
                valuePara.Format.Font.Color = ink;
                valuePara.Format.Alignment = ParagraphAlignment.Right;
            }
        }

        // Footer.
        var footer = section.Footers.Primary;
        var footerPara = footer.AddParagraph();
        footerPara.Format.Font.Size = 8;
        footerPara.Format.Font.Color = secondary;
        footerPara.AddText("The Book by Utharam \u00b7 Generated " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.CurrentCulture));
        footerPara.AddTab();
        footerPara.AddText("Page ");
        footerPara.AddPageField();
        footerPara.AddText(" of ");
        footerPara.AddNumPagesField();
        footerPara.Format.TabStops.AddTabStop(Unit.FromMillimeter(174), TabAlignment.Right);

        var renderer = new PdfDocumentRenderer();
        renderer.Document = doc;
        renderer.RenderDocument();

        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, closeStream: false);
        return stream.ToArray();
    }

    private sealed class WindowsFontResolver : IFontResolver
    {
        private static readonly string FontsDir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

        public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
        {
            var faceName = ResolveFaceName(familyName, isBold, isItalic);
            return new FontResolverInfo(faceName);
        }

        public byte[] GetFont(string faceName)
        {
            var path = Path.Combine(FontsDir, faceName + ".ttf");
            if (!File.Exists(path))
            {
                // Fall back to Arial regular.
                path = Path.Combine(FontsDir, "arial.ttf");
            }
            return File.ReadAllBytes(path);
        }

        private static string ResolveFaceName(string familyName, bool isBold, bool isItalic)
        {
            var family = familyName?.Trim().ToLowerInvariant() ?? "arial";
            if (family == "georgia" && !File.Exists(Path.Combine(FontsDir, "georgia.ttf")))
            {
                family = "times new roman";
            }
            if (family == "calibri" && !File.Exists(Path.Combine(FontsDir, "calibri.ttf")))
            {
                family = "arial";
            }

            return family switch
            {
                "georgia" => isBold && isItalic ? "georgiaz" : isBold ? "georgiab" : isItalic ? "georgiai" : "georgia",
                "times new roman" => isBold && isItalic ? "timesbi" : isBold ? "timesbd" : isItalic ? "timesi" : "times",
                "calibri" => isBold && isItalic ? "calibriz" : isBold ? "calibrib" : isItalic ? "calibrii" : "calibri",
                _ => isBold && isItalic ? "arialbi" : isBold ? "arialbd" : isItalic ? "ariali" : "arial",
            };
        }
    }
}