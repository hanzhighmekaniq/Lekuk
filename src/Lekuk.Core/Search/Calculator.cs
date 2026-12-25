using System.Globalization;

namespace Lekuk.Core.Search;

/// <summary>Hitungan singkat di kotak cari, misalnya "12.500 x 4" atau "15% dari 80rb".</summary>
public static class Calculator
{
    /// <returns>Null bila teksnya bukan hitungan.</returns>
    public static decimal? Evaluate(string text, CultureInfo culture)
    {
        if (text.Length > 200) return null; // juga membatasi kedalaman kurung
        var parser = new Parser(text.Trim().ToLowerInvariant(), culture.NumberFormat.NumberDecimalSeparator == ",");
        try
        {
            decimal value = parser.Sum();
            return parser is { AtEnd: true, HasOperator: true } ? value : null;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or DivideByZeroException) { return null; }
    }

    /// <summary>Satu angka saja, misalnya "50rb" atau "1.250,5".</summary>
    public static decimal? Number(string text, CultureInfo culture)
    {
        var parser = new Parser(text.Trim().ToLowerInvariant(), culture.NumberFormat.NumberDecimalSeparator == ",");
        try { return parser.Number() is var value && parser.AtEnd ? value : null; }
        catch (Exception ex) when (ex is FormatException or OverflowException) { return null; }
    }

    public static string Format(decimal value, CultureInfo culture) => Math.Round(value, 8).ToString("#,0.########", culture);

    private sealed class Parser(string text, bool commaIsDecimal)
    {
        private int _at;
        private bool _percent; // nilai yang baru dibaca adalah persentase murni

        public bool HasOperator { get; private set; }
        public bool AtEnd { get { Skip(); return _at == text.Length; } }

        public decimal Sum()
        {
            decimal left = Product();
            while (true)
            {
                int sign = Take("+") ? 1 : Take("-") || Take("−") ? -1 : 0;
                if (sign == 0) break;
                HasOperator = true;
                decimal right = Product();
                // "200rb - 10%" berarti dikurangi sepuluh persen dari 200rb.
                left += sign * (_percent ? left * right : right);
                _percent = false;
            }
            return left;
        }

        private decimal Product()
        {
            decimal left = Power();
            while (true)
            {
                if (Take("*") || Take("×") || Take("x") || Take("dari ") || Take("of ")) left *= Power();
                else if (Take("/") || Take("÷") || Take(":")) left /= Power();
                else break;
                HasOperator = true;
                _percent = false;
            }
            return left;
        }

        private decimal Power()
        {
            if (Take("-") || Take("−")) return -Power();
            decimal value = Atom();
            if (!Take("^")) return value;
            HasOperator = true;
            decimal exponent = Power();
            _percent = false;
            return checked((decimal)Math.Pow((double)value, (double)exponent));
        }

        private decimal Atom()
        {
            _percent = false;
            decimal value;
            if (Take("("))
            {
                value = Sum();
                if (!Take(")")) throw new FormatException();
                _percent = false;
            }
            else value = Number();
            if (Take("%")) { value /= 100; HasOperator = _percent = true; }
            return value;
        }

        public decimal Number()
        {
            Skip();
            int start = _at;
            while (_at < text.Length && (char.IsAsciiDigit(text[_at]) || text[_at] is '.' or ',')) _at++;
            string raw = text[start.._at];
            if (raw.Length == 0 || !raw.Any(char.IsAsciiDigit)) throw new FormatException();
            decimal value = decimal.Parse(Plain(raw), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            if (Unit("ribu") || Unit("rb")) return value * 1_000;
            if (Unit("juta") || Unit("jt")) return value * 1_000_000;
            return value;
        }

        // "1.500" bisa berarti seribu lima ratus atau satu setengah; ikuti kebiasaan bahasa pengguna.
        private string Plain(string raw)
        {
            int dot = raw.LastIndexOf('.'), comma = raw.LastIndexOf(',');
            char mark = dot >= 0 && comma >= 0 ? (dot > comma ? '.' : ',') : dot >= 0 ? '.' : ',';
            int last = raw.LastIndexOf(mark);
            bool grouping = last >= 0 && (raw.Count(c => c == mark) > 1 || (raw.Length - last - 1 == 3 && mark == (commaIsDecimal ? '.' : ',') && last is > 0 and <= 3));
            string digits = raw.Replace(mark == '.' ? "," : ".", "");
            return grouping ? digits.Replace(mark.ToString(), "") : digits.Replace(mark, '.');
        }

        private bool Unit(string unit)
        {
            if (!text.AsSpan(_at).TrimStart().StartsWith(unit)) return false;
            Skip();
            int end = _at + unit.Length;
            if (end < text.Length && char.IsLetter(text[end])) return false;
            _at = end;
            return true;
        }

        private bool Take(string symbol)
        {
            Skip();
            if (!text.AsSpan(_at).StartsWith(symbol)) return false;
            _at += symbol.Length;
            return true;
        }

        private void Skip() { while (_at < text.Length && text[_at] == ' ') _at++; }
    }
}
