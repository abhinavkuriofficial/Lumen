using System.Globalization;

namespace Lumen.Spot;

/// <summary>
/// Quick math typed into Spot, for example "25*4", "(3+4)^2", "15% of 200", "sqrt 81".
/// A small hand-written parser: it only understands numbers and math, never runs code.
/// </summary>
internal static class Calc
{
    public static bool TryEvaluate(string input, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(input) || input.Length > 120) return false;
        var text = input.Trim().ToLowerInvariant()
            .Replace("×", "*").Replace("x", "*").Replace("÷", "/").Replace(",", "")
            .Replace(" of ", "*");
        if (text.EndsWith("=")) text = text[..^1];

        // Must contain at least one operator or function, and at least one digit, so plain words are not math.
        if (!text.Any(char.IsDigit)) return false;
        if (!text.Any(c => "+-*/^%()".Contains(c)) && !text.StartsWith("sqrt")) return false;
        if (text.Any(c => !(char.IsDigit(c) || char.IsWhiteSpace(c) || "+-*/^%().".Contains(c) || "sqrtpie".Contains(c)))) return false;

        try
        {
            var p = new Parser(text);
            value = p.ParseExpression();
            p.SkipSpaces();
            if (!p.AtEnd) return false;
            return double.IsFinite(value);
        }
        catch
        {
            return false;
        }
    }

    public static string Format(double v) =>
        Math.Abs(v) >= 1e15 || (Math.Abs(v) < 1e-6 && v != 0)
            ? v.ToString("G10", CultureInfo.InvariantCulture)
            : Math.Round(v, 10).ToString("#,0.##########", CultureInfo.InvariantCulture);

    private sealed class Parser
    {
        private readonly string _s;
        private int _i;
        private int _depth;

        public Parser(string s) => _s = s;
        public bool AtEnd => _i >= _s.Length;

        public void SkipSpaces()
        {
            while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++;
        }

        private bool Eat(char c)
        {
            SkipSpaces();
            if (_i < _s.Length && _s[_i] == c) { _i++; return true; }
            return false;
        }

        // expression = term (('+' | '-') term)*
        public double ParseExpression()
        {
            if (++_depth > 40) throw new FormatException("too deep");
            double v = ParseTerm();
            while (true)
            {
                if (Eat('+')) v += ParseTerm();
                else if (Eat('-')) v -= ParseTerm();
                else break;
            }
            _depth--;
            return v;
        }

        // term = power (('*' | '/') power)*
        private double ParseTerm()
        {
            double v = ParsePower();
            while (true)
            {
                if (Eat('*')) v *= ParsePower();
                else if (Eat('/')) v /= ParsePower();
                else break;
            }
            return v;
        }

        // power = unary ('^' power)?
        private double ParsePower()
        {
            double v = ParseUnary();
            if (Eat('^'))
            {
                double e = ParsePower();
                if (Math.Abs(e) > 1000) throw new FormatException("too big");
                v = Math.Pow(v, e);
            }
            return v;
        }

        private double ParseUnary()
        {
            if (Eat('-')) return -ParseUnary();
            if (Eat('+')) return ParseUnary();
            double v = ParseAtom();
            if (Eat('%')) v /= 100;
            return v;
        }

        private double ParseAtom()
        {
            SkipSpaces();
            if (Eat('('))
            {
                double v = ParseExpression();
                if (!Eat(')')) throw new FormatException(")");
                return v;
            }
            if (Word("sqrt")) return Math.Sqrt(ParseUnary());
            if (Word("pi")) return Math.PI;

            int start = _i;
            while (_i < _s.Length && (char.IsDigit(_s[_i]) || _s[_i] == '.')) _i++;
            if (start == _i) throw new FormatException("number");
            return double.Parse(_s.AsSpan(start, _i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        private bool Word(string w)
        {
            SkipSpaces();
            if (string.CompareOrdinal(_s, _i, w, 0, w.Length) != 0) return false;
            _i += w.Length;
            return true;
        }
    }
}
