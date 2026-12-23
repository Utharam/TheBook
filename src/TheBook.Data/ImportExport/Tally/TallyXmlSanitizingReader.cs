using System.Globalization;
using System.Text;

namespace TheBook.Data.ImportExport.Tally;

/// <summary>
/// Streams text from a Tally XML export while removing what makes real
/// exports invalid XML 1.0: raw control characters and numeric character
/// references to characters XML 1.0 does not allow. Valid references such as
/// <c>&amp;#13;</c> pass through untouched so the XML reader decodes them.
/// </summary>
internal sealed class TallyXmlSanitizingReader : TextReader
{
    private const int MaxReferenceDigits = 16;

    private readonly TextReader _inner;
    private readonly char[] _input = new char[4096];
    private readonly Queue<char> _pending = new();
    private int _inputIndex;
    private int _inputCount;
    private bool _inputExhausted;

    public TallyXmlSanitizingReader(TextReader inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    public override int Peek()
    {
        if (_pending.Count == 0 && !FillPending())
        {
            return -1;
        }

        return _pending.Peek();
    }

    public override int Read()
    {
        if (_pending.Count == 0 && !FillPending())
        {
            return -1;
        }

        return _pending.Dequeue();
    }

    public override int Read(char[] buffer, int index, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (buffer.Length - index < count)
        {
            throw new ArgumentException("The buffer is too small for the requested count.", nameof(buffer));
        }

        var read = 0;
        while (read < count)
        {
            if (_pending.Count == 0 && !FillPending())
            {
                break;
            }

            while (read < count && _pending.Count > 0)
            {
                buffer[index + read] = _pending.Dequeue();
                read++;
            }
        }

        return read;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }

    private bool FillPending()
    {
        while (_pending.Count == 0)
        {
            if (!TryReadRaw(out var character))
            {
                return false;
            }

            if (character == '&')
            {
                ProcessAmpersand();
                continue;
            }

            if (IsValidRawChar(character))
            {
                _pending.Enqueue(character);
            }
        }

        return true;
    }

    private void ProcessAmpersand()
    {
        if (!TryPeekRaw(out var next) || next != '#')
        {
            _pending.Enqueue('&');
            return;
        }

        ConsumeRaw(); // '#'

        if (!TryPeekRaw(out var marker))
        {
            Enqueue("&#");
            return;
        }

        if (marker is 'x' or 'X')
        {
            ConsumeRaw();
            EmitNumericReference(isHex: true, marker, ReadDigits(isHex: true));
            return;
        }

        if (!char.IsAsciiDigit(marker))
        {
            Enqueue("&#");
            return;
        }

        EmitNumericReference(isHex: false, default, ReadDigits(isHex: false));
    }

    private void EmitNumericReference(bool isHex, char hexMarker, string digits)
    {
        var complete = digits.Length > 0 && TryPeekRaw(out var terminator) && terminator == ';';
        if (complete)
        {
            ConsumeRaw(); // ';'
            if (!TryParseCodePoint(digits, isHex, out var codePoint) ||
                !IsValidXmlChar(codePoint))
            {
                return;
            }
        }

        // A complete valid reference is passed through untouched; an incomplete
        // reference is passed through as the characters that were consumed.
        Enqueue("&#");
        if (isHex)
        {
            _pending.Enqueue(hexMarker);
        }

        foreach (var digit in digits)
        {
            _pending.Enqueue(digit);
        }

        if (complete)
        {
            _pending.Enqueue(';');
        }
    }

    private string ReadDigits(bool isHex)
    {
        var digits = new StringBuilder();
        while (digits.Length < MaxReferenceDigits &&
               TryPeekRaw(out var character) &&
               (isHex ? char.IsAsciiHexDigit(character) : char.IsAsciiDigit(character)))
        {
            ConsumeRaw();
            digits.Append(character);
        }

        return digits.ToString();
    }

    private static bool TryParseCodePoint(string digits, bool isHex, out int codePoint) =>
        int.TryParse(
            digits,
            isHex ? NumberStyles.AllowHexSpecifier : NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out codePoint);

    private static bool IsValidRawChar(char character)
    {
        if (character is '\t' or '\n' or '\r')
        {
            return true;
        }

        return character >= 0x20 && character != '\uFFFE' && character != '\uFFFF';
    }

    private static bool IsValidXmlChar(int codePoint) =>
        codePoint is 0x9 or 0xA or 0xD ||
        (codePoint >= 0x20 && codePoint <= 0xD7FF) ||
        (codePoint >= 0xE000 && codePoint <= 0xFFFD) ||
        (codePoint >= 0x10000 && codePoint <= 0x10FFFF);

    private bool TryPeekRaw(out char value)
    {
        if (!EnsureInput())
        {
            value = default;
            return false;
        }

        value = _input[_inputIndex];
        return true;
    }

    private bool TryReadRaw(out char value)
    {
        if (!EnsureInput())
        {
            value = default;
            return false;
        }

        value = _input[_inputIndex];
        _inputIndex++;
        return true;
    }

    private void ConsumeRaw()
    {
        if (EnsureInput())
        {
            _inputIndex++;
        }
    }

    private bool EnsureInput()
    {
        if (_inputIndex < _inputCount)
        {
            return true;
        }

        if (_inputExhausted)
        {
            return false;
        }

        _inputCount = _inner.Read(_input, 0, _input.Length);
        _inputIndex = 0;
        if (_inputCount > 0)
        {
            return true;
        }

        _inputExhausted = true;
        _inputCount = 0;
        return false;
    }

    private void Enqueue(string text)
    {
        foreach (var character in text)
        {
            _pending.Enqueue(character);
        }
    }
}
