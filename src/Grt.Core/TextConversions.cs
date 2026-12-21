// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;

namespace Grt.Core;

/// <summary>The conversions on GRT's note right-click menu (SelTextConversion's modes).</summary>
public enum TextConversion
{
    UpperCase, LowerCase, TitleCase, Base64Encode, Base64Decode, UrlEncode, UrlDecode, HexEncode, HexDecode,
}

public static class TextConversions
{
    static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>The converted text, or null when <paramref name="text"/> can't be decoded (the selection then stays
    /// as it is). Text is UTF-8 for the byte encodings; Base64 lines break at 76 characters with CRLF and hex is upper
    /// case without spaces, as Xojo's EncodeBase64(s, 76) and EncodeHex.</summary>
    public static string? Apply(TextConversion mode, string text)
    {
        try
        {
            return mode switch
            {
                TextConversion.UpperCase => text.ToUpper(CultureInfo.CurrentCulture),
                TextConversion.LowerCase => text.ToLower(CultureInfo.CurrentCulture),
                TextConversion.TitleCase => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(text.ToLower(CultureInfo.CurrentCulture)),
                TextConversion.Base64Encode => Convert.ToBase64String(Encoding.UTF8.GetBytes(text), Base64FormattingOptions.InsertLineBreaks),
                TextConversion.Base64Decode => Utf8.GetString(Convert.FromBase64String(text)),
                TextConversion.UrlEncode => Uri.EscapeDataString(text),
                TextConversion.UrlDecode => Uri.UnescapeDataString(text),
                TextConversion.HexEncode => Convert.ToHexString(Encoding.UTF8.GetBytes(text)),
                TextConversion.HexDecode => Utf8.GetString(Convert.FromHexString(text)),
                _ => throw new ArgumentOutOfRangeException(nameof(mode)),
            };
        }
        catch (Exception e) when (e is FormatException or DecoderFallbackException)
        {
            return null;
        }
    }
}
