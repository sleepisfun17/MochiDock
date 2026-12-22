using System.Globalization;
using System.Text;

namespace MochiDock.Core;

/// <summary>
/// The command box's calculator: + − × ÷, brackets and percent ("125000 * 11%", "80000 - 20%", "11% of 125000"). Numbers are read like
/// in the currency converter, so "12.500" and "12,500" are both 12500; the result repeats them, so a wrong reading can be seen.
/// </summary>
public static class Calculator
{
    private const int MaxLength = 200, MaxDepth = 32;

    /// <summary>"125,000 × 11%" and its value, or null when the text is not a whole calculation (a plain number is not one).</summary>
    public static (string Expression, decimal Value)? Evaluate(string? text)
    {
        text = (text ?? "").Trim().TrimEnd('=').TrimEnd();
        if (text.Length is 0 or > MaxLength || !char.IsAsciiDigit(text[0]) && !"(-−+.,".Contains(text[0])) return null;
        var reader = new Reader(text);
        try
        {
            var value = reader.Sum(0);
            return reader is { AtEnd: true, Failed: false, Operations: > 0 } ? (reader.Shown, decimal.Round(value.Number, 10)) : null;
        }
        catch (Exception ex) when (ex is OverflowException or DivideByZeroException) { return null; }
    }

    /// <summary>"13,750" or "0.3333"; six decimals at most.</summary>
    public static string Show(decimal value) => value.ToString(value != 0 && Math.Abs(value) < 0.001m ? "0.##########" : "#,##0.######", CultureInfo.InvariantCulture);

    /// <summary>The value as it is copied: without grouping, so it can be pasted into any other field.</summary>
    public static string Plain(decimal value) => Show(value).Replace(",", "");

    // Reads from left to right; × and ÷ before + and −. A percent is taken from the value on its left when it is added or subtracted.
    private sealed class Reader(string text)
    {
        private readonly StringBuilder _shown = new();
        private int _at;

        public int Operations { get; private set; }
        public bool Failed { get; private set; }
        public bool AtEnd { get { SkipSpaces(); return _at >= text.Length; } }
        public string Shown => _shown.ToString();

        public (decimal Number, bool Percent) Sum(int depth)
        {
            var left = Product(depth);
            while (!Failed && Operator("+", "-−–") is { } sign)
            {
                _shown.Append(sign == 0 ? " + " : " − ");
                var right = Product(depth);
                decimal change = right.Percent ? left.Number * right.Number : right.Number;
                left = (sign == 0 ? left.Number + change : left.Number - change, false);
                Operations++;
            }
            return left;
        }

        private (decimal Number, bool Percent) Product(int depth)
        {
            var left = Value(depth);
            while (!Failed && (Operator("*×xX", "/÷") ?? Of()) is { } kind)
            {
                _shown.Append(kind == 1 ? " ÷ " : " × ");
                var right = Value(depth);
                if (Failed) break;
                left = (kind == 1 ? left.Number / right.Number : left.Number * right.Number, false);
                Operations++;
            }
            return left;
        }

        private (decimal Number, bool Percent) Value(int depth)
        {
            SkipSpaces();
            if (_at >= text.Length || depth > MaxDepth) return Fail();
            char c = text[_at];
            if (c is '-' or '−' or '+')
            {
                _at++;
                if (c != '+') _shown.Append('−');
                var (number, percent) = Value(depth + 1);
                return (c == '+' ? number : -number, percent);
            }
            decimal value;
            if (c == '(')
            {
                _at++;
                _shown.Append('(');
                value = Sum(depth + 1).Number;
                SkipSpaces();
                if (Failed || _at >= text.Length || text[_at] != ')') return Fail();
                _at++;
                _shown.Append(')');
            }
            else
            {
                int start = _at;
                while (_at < text.Length && (char.IsAsciiDigit(text[_at]) || text[_at] is '.' or ',')) _at++;
                if (_at == start || FxConverter.Number(text[start.._at]) is not { } number) return Fail();
                value = number;
                _shown.Append(Show(number));
            }
            SkipSpaces();
            if (_at >= text.Length || text[_at] != '%') return (value, false);
            _at++;
            _shown.Append('%');
            return (value / 100, true);
        }

        private int? Operator(string first, string second)
        {
            SkipSpaces();
            if (_at >= text.Length) return null;
            int? found = first.Contains(text[_at]) ? 0 : second.Contains(text[_at]) ? 1 : null;
            if (found != null) _at++;
            return found;
        }

        private int? Of()
        {
            if (_at + 3 > text.Length || !text.AsSpan(_at, 2).Equals("of", StringComparison.OrdinalIgnoreCase) || !char.IsWhiteSpace(text[_at + 2])) return null;
            _at += 2;
            return 0;
        }

        private (decimal, bool) Fail() { Failed = true; return (0, false); }
        private void SkipSpaces() { while (_at < text.Length && char.IsWhiteSpace(text[_at])) _at++; }
    }
}
