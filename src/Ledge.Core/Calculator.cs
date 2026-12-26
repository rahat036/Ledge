using System.Globalization;

namespace Ledge.Core;

/// <summary>Evaluates sums typed into search, such as <c>12*(3+4)</c> or <c>20% of 50</c>.</summary>
public static class Calculator
{
    private const int LongestInput = 200;

    /// <summary>Returns false for anything that is not a sum, including a plain number.</summary>
    public static bool TryEvaluate(string input, out double result)
    {
        result = 0;
        var text = input.Trim().TrimEnd('=').ToLowerInvariant();
        if (text.Length is 0 or > LongestInput || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            return false;
        if (!text.Any(char.IsAsciiDigit) && !text.Contains("pi"))
            return false;

        var parser = new Parser(text);
        if (!parser.TryParse(out result))
            return false;
        // Adding zero turns -0 into 0.
        result = Math.Round(result, 12) + 0.0;
        return double.IsFinite(result);
    }

    public static string Format(double value) => value.ToString("#,##0.##########", CultureInfo.InvariantCulture);

    private ref struct Parser(string text)
    {
        private readonly string _text = text;
        private int _at = 0;
        private bool _failed = false;

        public bool TryParse(out double value)
        {
            value = Sum();
            SkipSpaces();
            return !_failed && _at == _text.Length;
        }

        private void SkipSpaces()
        {
            while (_at < _text.Length && char.IsWhiteSpace(_text[_at])) _at++;
        }

        private bool Take(string token)
        {
            SkipSpaces();
            if (string.CompareOrdinal(_text, _at, token, 0, token.Length) != 0) return false;
            _at += token.Length;
            return true;
        }

        private double Sum()
        {
            var value = Product();
            while (!_failed)
            {
                if (Take("+")) value += Product();
                else if (Take("-") || Take("−")) value -= Product();
                else break;
            }
            return value;
        }

        private double Product()
        {
            var value = Sign();
            while (!_failed)
            {
                if (Take("*") || Take("×") || Take("of ")) value *= Sign();
                else if (Take("/") || Take("÷")) value /= Sign();
                else break;
            }
            return value;
        }

        private double Sign()
        {
            if (_failed) return 0;
            if (Take("-") || Take("−")) return -Sign();
            if (Take("+")) return Sign();
            return Power();
        }

        private double Power()
        {
            var value = Atom();
            while (Take("%")) value /= 100;
            return Take("^") ? Math.Pow(value, Sign()) : value;
        }

        private double Atom()
        {
            SkipSpaces();
            if (Take("("))
            {
                var value = Sum();
                if (!Take(")")) _failed = true;
                return value;
            }
            if (Take("sqrt")) return Math.Sqrt(Atom());
            if (Take("round")) return Math.Round(Atom(), MidpointRounding.AwayFromZero);
            if (Take("abs")) return Math.Abs(Atom());
            if (Take("pi")) return Math.PI;

            var start = _at;
            while (_at < _text.Length && (char.IsAsciiDigit(_text[_at]) || _text[_at] is '.' or ',')) _at++;
            // A comma is a decimal point here, as in 3,5.
            var digits = _text[start.._at].Replace(',', '.');
            if (double.TryParse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)) return number;
            _failed = true;
            return 0;
        }
    }
}
