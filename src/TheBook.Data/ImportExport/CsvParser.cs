using System.Text;

namespace TheBook.Data.ImportExport;

/// <summary>
/// Minimal RFC 4180 CSV parsing: quoted fields with "" escapes, comma
/// separators, and CR LF, LF, or CR record ends. Returns one entry per record;
/// the first record is the header row.
/// </summary>
internal static class CsvParser
{
    public static IReadOnlyList<string[]> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var records = new List<string[]>();
        var field = new StringBuilder();
        var record = new List<string>();
        var inQuotes = false;
        var fieldStarted = false;

        for (var i = 0; i < text.Length; i++)
        {
            var character = text[i];

            if (inQuotes)
            {
                if (character == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    field.Append(character);
                }

                continue;
            }

            switch (character)
            {
                case '"':
                    inQuotes = true;
                    fieldStarted = true;
                    break;
                case ',':
                    record.Add(field.ToString());
                    field.Clear();
                    fieldStarted = false;
                    break;
                case '\r':
                case '\n':
                    if (character == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    record.Add(field.ToString());
                    field.Clear();
                    AddRecord(records, record);
                    record.Clear();
                    fieldStarted = false;
                    break;
                default:
                    field.Append(character);
                    fieldStarted = true;
                    break;
            }
        }

        // A trailing separator or a final record without a line break.
        if (field.Length > 0 || fieldStarted || record.Count > 0)
        {
            record.Add(field.ToString());
            AddRecord(records, record);
        }

        return records;
    }

    private static void AddRecord(List<string[]> records, List<string> record) =>
        records.Add([.. record]);
}
