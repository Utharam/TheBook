using System.Globalization;

namespace TheBook.Core;

/// <summary>
/// Evaluates the light arithmetic accepted in amount cells: plain numbers,
/// <c>+ - * /</c>, parentheses, and Tally-style percentages
/// (<c>1200+18%</c> means 1200 plus 18% of 1200). Results round to the book's
/// minor unit.
/// </summary>
public static class AmountExpression
{
    public static bool TryEvaluateMinor(
        string? input,
        int decimalPlaces,
        CultureInfo culture,
        out long minor)
    {
        minor = 0;
        if (string.IsNullOrWhiteSpace(input) || decimalPlaces is < 0 or > 6)
        {
            return false;
        }

        string normalized;
        try
        {
            normalized = Normalize(input, culture);
        }
        catch (FormatException)
        {
            return false;
        }

        if (normalized.Length == 0)
        {
            return false;
        }

        try
        {
            var parser = new Parser(normalized);
            var result = parser.ParseExpression();
            if (!parser.AtEnd || double.IsNaN(result.Value) || double.IsInfinity(result.Value))
            {
                return false;
            }

            var value = result.IsPercent ? result.Value / 100d : result.Value;
            var scaled = decimal.Round(
                (decimal)value * Pow10(decimalPlaces),
                0,
                MidpointRounding.AwayFromZero);
            if (scaled is > long.MaxValue or < long.MinValue)
            {
                return false;
            }

            minor = (long)scaled;
            return true;
        }
        catch (Exception exception) when (exception is FormatException or DivideByZeroException or OverflowException or InvalidOperationException)
        {
            return false;
        }
    }

    private static decimal Pow10(int places)
    {
        var value = 1m;
        for (var i = 0; i < places; i++)
        {
            value *= 10m;
        }

        return value;
    }

    private static string Normalize(string input, CultureInfo culture)
    {
        var builder = new System.Text.StringBuilder(input.Length);
        var number = culture.NumberFormat;
        var decimalSeparator = number.NumberDecimalSeparator;
        var groupSeparator = number.NumberGroupSeparator;
        foreach (var ch in input)
        {
            if (char.IsWhiteSpace(ch))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(groupSeparator) && ch.ToString() == groupSeparator &&
                decimalSeparator != groupSeparator && groupSeparator != ".")
            {
                continue;
            }

            if (ch == ',' && decimalSeparator != "," && groupSeparator == ",")
            {
                continue;
            }

            if (ch == '\u20B9' || ch == '$' || ch == '\u00A3' || ch == '\u20AC')
            {
                continue;
            }

            if (!string.IsNullOrEmpty(decimalSeparator) && ch.ToString() == decimalSeparator && decimalSeparator != ".")
            {
                builder.Append('.');
                continue;
            }

            if (ch is >= '0' and <= '9' or '.' or '+' or '-' or '*' or '/' or '(' or ')' or '%')
            {
                builder.Append(ch);
            }
            else
            {
                throw new FormatException("Unsupported character.");
            }
        }

        return builder.ToString();
    }

    private readonly record struct Eval(double Number, bool IsPercent)
    {
        public double Value => Number;
    }

    private sealed class Parser(string text)
    {
        private int _index;

        public bool AtEnd => _index >= text.Length;

        public Eval ParseExpression()
        {
            var value = ParseAdditive();
            if (!AtEnd)
            {
                throw new FormatException("Unexpected trailing input.");
            }

            return value;
        }

        private Eval ParseAdditive()
        {
            var left = ParseMultiplicative();
            while (!AtEnd && (text[_index] == '+' || text[_index] == '-'))
            {
                var op = text[_index++];
                var right = ParseMultiplicative();
                var leftValue = left.IsPercent ? left.Value / 100d : left.Value;
                var rightValue = right.IsPercent
                    ? leftValue * right.Value / 100d
                    : right.Value;
                var result = op == '+' ? leftValue + rightValue : leftValue - rightValue;
                left = new Eval(result, false);
            }

            return left;
        }

        private Eval ParseMultiplicative()
        {
            var left = ParseUnary();
            while (!AtEnd && (text[_index] == '*' || text[_index] == '/'))
            {
                var op = text[_index++];
                var right = ParseUnary();
                var leftValue = left.IsPercent ? left.Value / 100d : left.Value;
                var rightValue = right.IsPercent ? right.Value / 100d : right.Value;
                if (op == '/' && rightValue == 0)
                {
                    throw new DivideByZeroException();
                }

                left = new Eval(op == '*' ? leftValue * rightValue : leftValue / rightValue, false);
            }

            return left;
        }

        private Eval ParseUnary()
        {
            if (!AtEnd && (text[_index] == '+' || text[_index] == '-'))
            {
                var op = text[_index++];
                var inner = ParseUnary();
                return new Eval(op == '-' ? -inner.Value : inner.Value, inner.IsPercent);
            }

            var value = ParsePrimary();
            while (!AtEnd && text[_index] == '%')
            {
                _index++;
                value = new Eval(value.Value, true);
            }

            return value;
        }

        private Eval ParsePrimary()
        {
            if (AtEnd)
            {
                throw new FormatException("Missing value.");
            }

            if (text[_index] == '(')
            {
                _index++;
                var inner = ParseAdditive();
                if (AtEnd || text[_index] != ')')
                {
                    throw new FormatException("Missing closing parenthesis.");
                }

                _index++;
                return new Eval(inner.IsPercent ? inner.Value / 100d : inner.Value, false);
            }

            var start = _index;
            var seenDot = false;
            while (!AtEnd && (char.IsAsciiDigit(text[_index]) || (!seenDot && text[_index] == '.')))
            {
                if (text[_index] == '.')
                {
                    seenDot = true;
                }

                _index++;
            }

            if (start == _index)
            {
                throw new FormatException("Expected a number.");
            }

            var number = double.Parse(text[start.._index], CultureInfo.InvariantCulture);
            return new Eval(number, false);
        }
    }
}

