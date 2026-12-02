namespace TheBook.Contracts;

/// <summary>Renders a report document into a binary format such as PDF or XLSX.</summary>
public interface IReportFileRenderer<in TDocument>
{
    string Format { get; }

    string Extension { get; }

    byte[] Render(TDocument document);
}