// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;

namespace Grt.Core.Report;

/// <summary>Xojo's Format(value, mask) as GRT's report pragmas use it: <c>#</c> digit or
/// nothing, <c>0</c> digit, <c>.</c> decimal point, <c>,</c> thousands, <c>%</c> ×100, <c>-</c> minus when
/// negative, <c>+</c> plus or minus, <c></c> only when negative, <c>E</c> exponent, <c>\x</c> literal x,
/// <c>;</c> positive;negative;zero sections. Anything else is printed as is. Invariant culture.</summary>
public static class XojoFormat
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    enum Kind { Literal, Number, Minus, Plus, Open, Close }

    public static string Format(double value, string mask)
    {
        var sections = Sections(mask);
        var section = sections[0];
        if (value < 0 && sections.Count >= 2) section = sections[1];
        else if (value == 0 && sections.Count >= 3) section = sections[2];

        var tokens = new List<(Kind Kind, string Text)>();
        var number = new StringBuilder();
        bool percent = false, inNumber = false, numberPlaced = false;
        char? expSign = null;
        int expDigits = -1;
        for (int i = 0; i < section.Length; i++)
        {
            char c = section[i];
            if (c == '\\' && i + 1 < section.Length) { tokens.Add((Kind.Literal, section[++i].ToString())); inNumber = false; continue; }
            if (c is '#' or '0' or '.' or ',')
            {
                if (!numberPlaced) { tokens.Add((Kind.Number, "")); numberPlaced = true; }
                number.Append(c);
                inNumber = true;
                continue;
            }
            if (c is 'E' or 'e' && inNumber && expDigits < 0)
            {
                int j = i + 1;
                if (j < section.Length && section[j] is '+' or '-') expSign = section[j++];
                int digits = 0;
                while (j < section.Length && section[j] is '0' or '#') { digits++; j++; }
                if (digits > 0) { expDigits = section[(i + 1)..j].Count(ch => ch == '0'); i = j - 1; continue; }
                expSign = null;
            }
            inNumber = false;
            switch (c)
            {
                case '%': percent = true; tokens.Add((Kind.Literal, "%")); break;
                case '-': tokens.Add((Kind.Minus, "")); break;
                case '+': tokens.Add((Kind.Plus, "")); break;
                case '(': tokens.Add((Kind.Open, "")); break;
                case ')': tokens.Add((Kind.Close, "")); break;
                default: tokens.Add((Kind.Literal, c.ToString())); break;
            }
        }

        bool negative = value < 0;
        string digitsText = Digits(Math.Abs(value) * (percent ? 100 : 1), number.ToString(), expSign, expDigits);
        var sb = new StringBuilder();
        bool hasSign = tokens.Any(t => t.Kind is Kind.Minus or Kind.Plus or Kind.Open or Kind.Close);
        if (negative && !hasSign && sections.Count == 1 && numberPlaced) sb.Append('-');
        foreach (var (kind, text) in tokens)
            sb.Append(kind switch
            {
                Kind.Number => digitsText,
                Kind.Minus => negative ? "-" : "",
                Kind.Plus => negative ? "-" : "+",
                Kind.Open => negative ? "(" : "",
                Kind.Close => negative ? ")" : "",
                _ => text,
            });
        return sb.ToString();
    }

    /// <summary>The mask split at <c>;</c> outside <c>\x</c> escapes.</summary>
    static List<string> Sections(string mask)
    {
        var list = new List<string>();
        var sb = new StringBuilder();
        for (int i = 0; i < mask.Length; i++)
        {
            if (mask[i] == '\\' && i + 1 < mask.Length) { sb.Append(mask, i, 2); i++; }
            else if (mask[i] == ';') { list.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(mask[i]);
        }
        list.Add(sb.ToString());
        return list;
    }

    static string Digits(double a, string mask, char? expSign, int expDigits)
    {
        if (mask.Length == 0) return "";
        int point = mask.IndexOf('.');
        string intMask = point < 0 ? mask : mask[..point], fracMask = point < 0 ? "" : mask[(point + 1)..];
        bool group = intMask.Contains(',');
        int intZeros = intMask.Count(c => c == '0'), intPlaces = intMask.Count(c => c is '0' or '#');
        int fracZeros = fracMask.Count(c => c == '0'), fracPlaces = fracMask.Count(c => c is '0' or '#');

        int exp = 0;
        if (expDigits >= 0)
        {
            int lead = Math.Max(1, intPlaces);
            if (a != 0) exp = (int)Math.Floor(Math.Log10(a)) - (lead - 1);
            a /= Math.Pow(10, exp);
            if (Math.Round(a, fracPlaces, MidpointRounding.AwayFromZero) >= Math.Pow(10, lead)) { a /= 10; exp++; }
        }

        var s = Math.Round(a, fracPlaces, MidpointRounding.AwayFromZero).ToString("F" + fracPlaces, Inv);
        int dot = s.IndexOf('.');
        string intPart = dot < 0 ? s : s[..dot], frac = dot < 0 ? "" : s[(dot + 1)..];
        if (intPart == "0" && intZeros == 0) intPart = "";
        intPart = intPart.PadLeft(intZeros, '0');
        if (group && intPart.Length > 3)
        {
            var g = new StringBuilder();
            for (int i = 0; i < intPart.Length; i++)
            {
                if (i > 0 && (intPart.Length - i) % 3 == 0) g.Append(',');
                g.Append(intPart[i]);
            }
            intPart = g.ToString();
        }
        while (frac.Length > fracZeros && frac[^1] == '0') frac = frac[..^1];
        var result = frac.Length > 0 ? intPart + "." + frac : intPart;
        if (expDigits >= 0)
        {
            string sign = exp < 0 ? "-" : expSign == '+' ? "+" : "";
            result += "E" + sign + Math.Abs(exp).ToString(Inv).PadLeft(expDigits, '0');
        }
        return result;
    }
}
