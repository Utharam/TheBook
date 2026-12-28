using System.Globalization;

namespace TheBook.Core.Audit;

/// <summary>
/// Audit note numbers of the exact form <c>ATT-YYYY-####</c>: the literal prefix
/// <c>ATT</c>, a four-digit year, and a four-digit zero-padded sequence
/// (0001-9999) that is unique per year.
/// </summary>
/// <remarks>
/// Sequences are capped at 9999 per year. <see cref="Next"/> throws
/// <see cref="InvalidOperationException"/> when a year's sequence is exhausted
/// rather than emitting a five-digit number that would break the exact format.
/// Year and sequence are always formatted with <see cref="CultureInfo.InvariantCulture"/>.
/// </remarks>
public static class AuditNoteNumber
{
    /// <summary>The literal prefix of every audit note number.</summary>
    public const string Prefix = "ATT";

    private const int MinYear = 1;
    private const int MaxYear = 9999;
    private const int MinSequence = 1;
    private const int MaxSequence = 9999;
    private const int ExactLength = 13; // "ATT-" + 4-digit year + "-" + 4-digit sequence.

    /// <summary>
    /// Formats a number such as <c>ATT-2026-0007</c>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="year"/> is outside 1-9999 or <paramref name="sequence"/> is outside 1-9999.
    /// </exception>
    public static string Format(int year, int sequence)
    {
        if (year is < MinYear or > MaxYear)
            throw new ArgumentOutOfRangeException(nameof(year), year, "Year must be between 1 and 9999.");
        if (sequence is < MinSequence or > MaxSequence)
            throw new ArgumentOutOfRangeException(nameof(sequence), sequence, "Sequence must be between 1 and 9999.");

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Prefix}-{year:0000}-{sequence:0000}");
    }

    /// <summary>
    /// Parses an exact <c>ATT-YYYY-####</c> number. The match is case-sensitive,
    /// allows no surrounding whitespace, requires ASCII digits, and rejects
    /// year 0000 and sequence 0000.
    /// </summary>
    public static bool TryParse(string? value, out int year, out int sequence)
    {
        year = 0;
        sequence = 0;

        if (value is null || value.Length != ExactLength)
            return false;
        if (!value.StartsWith("ATT-", StringComparison.Ordinal))
            return false;
        if (value[8] != '-')
            return false;

        var parsedYear = 0;
        var parsedSequence = 0;
        for (var i = 0; i < 4; i++)
        {
            var yearDigit = value[4 + i] - '0';
            var sequenceDigit = value[9 + i] - '0';
            if (yearDigit is < 0 or > 9 || sequenceDigit is < 0 or > 9)
                return false;

            parsedYear = parsedYear * 10 + yearDigit;
            parsedSequence = parsedSequence * 10 + sequenceDigit;
        }

        if (parsedYear < MinYear || parsedSequence < MinSequence)
            return false;

        year = parsedYear;
        sequence = parsedSequence;
        return true;
    }

    /// <summary>Parses an exact <c>ATT-YYYY-####</c> number, throwing <see cref="FormatException"/> when invalid.</summary>
    public static (int Year, int Sequence) Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return TryParse(value, out var year, out var sequence)
            ? (year, sequence)
            : throw new FormatException($"'{value}' is not an audit note number of the form ATT-YYYY-####.");
    }

    /// <summary>Returns whether <paramref name="value"/> is an exact <c>ATT-YYYY-####</c> number.</summary>
    public static bool IsValid(string? value) => TryParse(value, out _, out _);

    /// <summary>
    /// Computes the next number for <paramref name="year"/> as one past the highest
    /// valid sequence already used in that year, or 0001 when none has been used.
    /// Entries for other years, malformed entries, and null entries are ignored;
    /// gaps in the existing sequence are not filled.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="year"/> is outside 1-9999.</exception>
    /// <exception cref="InvalidOperationException">
    /// Sequence 9999 has already been used for <paramref name="year"/>; the year's
    /// <c>ATT-YYYY-####</c> sequence space is exhausted.
    /// </exception>
    public static string Next(IEnumerable<string?> existingNumbers, int year)
    {
        ArgumentNullException.ThrowIfNull(existingNumbers);
        if (year is < MinYear or > MaxYear)
            throw new ArgumentOutOfRangeException(nameof(year), year, "Year must be between 1 and 9999.");

        var maxSequence = 0;
        foreach (var existing in existingNumbers)
        {
            if (TryParse(existing, out var existingYear, out var existingSequence) &&
                existingYear == year &&
                existingSequence > maxSequence)
            {
                maxSequence = existingSequence;
            }
        }

        if (maxSequence == MaxSequence)
            throw new InvalidOperationException(
                $"Audit note sequence for year {year.ToString(CultureInfo.InvariantCulture)} is exhausted (9999 already used).");

        return Format(year, maxSequence + 1);
    }
}
