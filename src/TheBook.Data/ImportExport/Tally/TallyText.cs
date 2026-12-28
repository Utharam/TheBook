using System.Text;

namespace TheBook.Data.ImportExport.Tally;

/// <summary>
/// Shared text rules for Tally import and export planning: collapsed display
/// names and optional trimmed text fields.
/// </summary>
internal static class TallyText
{
    /// <summary>
    /// Trims outer whitespace and collapses CR/LF/repeated whitespace to single
    /// spaces, matching the display names Tally's raw names should become.
    /// </summary>
    public static string NormalizeName(string? rawName)
    {
        if (string.IsNullOrEmpty(rawName))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(rawName.Length);
        var pendingSpace = false;
        foreach (var ch in rawName)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (builder.Length > 0)
                {
                    pendingSpace = true;
                }

                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(ch);
        }

        return builder.ToString();
    }

    public static string? TrimToNull(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length == 0 ? null : trimmed;
    }
}
