// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>ISO 639-1 codes (and es-419, Latin American Spanish, and pt-br, Brazilian Portuguese) with each
/// language's own name, for "code: Name" texts and Translate Application.. ▸ Add new language. A fixed table, not
/// CultureInfo (Linux/Docker builds may lack ICU).</summary>
public static class LanguageNames
{
    /// <summary>Sorted by code.</summary>
    public static readonly IReadOnlyList<(string Code, string Name)> All =
    [
        ("af", "Afrikaans"), ("am", "አማርኛ"), ("ar", "العربية"), ("az", "Azərbaycan"), ("be", "Беларуская"),
        ("bg", "Български"), ("bn", "বাংলা"), ("bs", "Bosanski"), ("ca", "Català"), ("cs", "Čeština"),
        ("cy", "Cymraeg"), ("da", "Dansk"), ("de", "Deutsch"), ("el", "Ελληνικά"), ("en", "English"),
        ("eo", "Esperanto"), ("es", "Español (España)"), ("es-419", "Español (Latinoamérica)"),
        ("et", "Eesti"), ("eu", "Euskara"), ("fa", "فارسی"),
        ("fi", "Suomi"), ("fo", "Føroyskt"), ("fr", "Français"), ("ga", "Gaeilge"), ("gl", "Galego"),
        ("gu", "ગુજરાતી"), ("he", "עברית"), ("hi", "हिन्दी"), ("hr", "Hrvatski"), ("hu", "Magyar"),
        ("hy", "Հայերեն"), ("id", "Bahasa Indonesia"), ("is", "Íslenska"), ("it", "Italiano"), ("ja", "日本語"),
        ("ka", "ქართული"), ("kk", "Қазақ"), ("km", "ខ្មែរ"), ("kn", "ಕನ್ನಡ"), ("ko", "한국어"),
        ("lb", "Lëtzebuergesch"), ("lt", "Lietuvių"), ("lv", "Latviešu"), ("mk", "Македонски"), ("ml", "മലയാളം"),
        ("mn", "Монгол"), ("mr", "मराठी"), ("ms", "Bahasa Melayu"), ("mt", "Malti"), ("nb", "Norsk bokmål"),
        ("ne", "नेपाली"), ("nl", "Nederlands"), ("nn", "Norsk nynorsk"), ("pa", "ਪੰਜਾਬੀ"), ("pl", "Polski"),
        ("pt", "Português (Portugal)"), ("pt-br", "Português (Brasil)"), ("ro", "Română"), ("ru", "Русский"),
        ("sk", "Slovenčina"), ("sl", "Slovenščina"),
        ("sq", "Shqip"), ("sr", "Српски"), ("sv", "Svenska"), ("sw", "Kiswahili"), ("ta", "தமிழ்"),
        ("te", "తెలుగు"), ("th", "ไทย"), ("tl", "Tagalog"), ("tr", "Türkçe"), ("uk", "Українська"),
        ("ur", "اردو"), ("uz", "Oʻzbek"), ("vi", "Tiếng Việt"), ("zh", "中文（简体）"), ("zu", "isiZulu"),
    ];

    static readonly Dictionary<string, string> ByCode = All.ToDictionary(l => l.Code, l => l.Name, StringComparer.Ordinal);

    /// <summary>The language's own name, or null for a code not in the table.</summary>
    public static string? NameOf(string code) => ByCode.GetValueOrDefault(code);

    /// <summary>"de: Deutsch"; a code not in the table is its own name.</summary>
    public static string Label(string code) => $"{code}: {NameOf(code) ?? code}";
}
