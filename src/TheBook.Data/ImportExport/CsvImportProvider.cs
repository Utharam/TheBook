using System.Text;
using TheBook.Contracts;

namespace TheBook.Data.ImportExport;

/// <summary>
/// Parses CSV text into keyed rows. The first record is the header; column
/// lookup is case-insensitive and missing cells read as empty strings.
/// </summary>
public sealed class CsvImportProvider : IImportProvider
{
    public string Format => "csv";

    public IReadOnlyList<ImportRow> Parse(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var text = reader.ReadToEnd();

        var records = CsvParser.Parse(text);
        if (records.Count == 0)
        {
            return [];
        }

        var headers = records[0]
            .Select(header => header.Trim())
            .ToArray();

        var rows = new List<ImportRow>();
        foreach (var record in records.Skip(1))
        {
            if (record.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < headers.Length; i++)
            {
                if (headers[i].Length == 0)
                {
                    continue;
                }

                values[headers[i]] = i < record.Length ? record[i] : string.Empty;
            }

            rows.Add(new ImportRow(values));
        }

        return rows;
    }
}
