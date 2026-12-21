// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>The Universal Bullet Classification Scheme (the projectile's gUBCS, "Construction / Material"): ten
/// attribute boxes, each one letter or digit from its list, written as "H2B1B-2C4N3" (a dash after the fifth). The codes
/// are fixed (they are stored in loads and databases); the names are shown in the chart and are not translated.</summary>
public static class Ubcs
{
    public const int Count = 10;

    /// <summary>The mark of a box nothing was picked for.</summary>
    public const char Unset = '?';

    public sealed record Choice(char Code, string Name);

    /// <summary>Box <paramref name="Position"/> (1–10) and the codes it takes.</summary>
    public sealed record Attribute(int Position, string Name, IReadOnlyList<Choice> Choices);

    static Choice[] C(params string[] items) => items.Select(i => new Choice(i[0], i[2..])).ToArray();

    /// <summary>The ten boxes in order, each with its codes and their names.</summary>
    public static IReadOnlyList<Attribute> Attributes { get; } =
    [
        new(1, "Use", C("M Military", "S Sport", "H Hunting", "V Varmint hunting", "B Big game hunting", "D Self-defense",
            "R Benchrest", "T Target shooting", "O Other")),
        new(2, "Effect on target", C("0 None", "1 Plain impact", "2 Expanding", "3 Armor piercing", "4 Anti-materiel")),
        new(3, "Point type", C("F Full metal jacket (FMJ)", "S Jacketed soft point (JSP)", "T Total metal jacket (TMJ)",
            "B Polymer tip", "H Hollow point (HP)", "L Lead nose")),
        new(4, "Nose shape", C("1 Spitzer (pointed)", "2 Round nose (RN)", "3 Wadcutter (WC)", "4 Semi-wadcutter (SWC)",
            "5 Conical", "6 Truncated cone (TC)", "7 Flat point (FP)")),
        new(5, "Base shape", C("F Flat base (FB)", "B Boat tail (BT)", "R Rebated boat tail (RBT)", "H Hollow base (HB)",
            "L Heel base (HEB)", "J Jacketed hollow base (JHB)", "G Gas check (GC)")),
        new(6, "Jacket material", C("1 None", "2 Copper", "3 Steel", "4 Coated", "5 Brass", "6 Tombac")),
        new(7, "Jacket surface", C("S Smooth", "C Cannelure", "D Driving bands", "T In a sabot")),
        new(8, "Core material", C("1 Copper", "2 Steel", "3 Depleted uranium", "4 Lead", "5 Brass", "6 Tombac", "7 Tungsten",
            "8 Tin", "9 Other")),
        new(9, "Core build", C("N Single core", "H Several cores", "C Other")),
        new(10, "Core bond", C("1 Not bonded", "2 Solid (one piece)", "3 Interlocked", "4 Bonded", "5 Soldered", "6 Other")),
    ];

    /// <summary>The ten boxes of a stored code: its letters and digits in order (the dash and spaces skipped, letters in
    /// capitals), <see cref="Unset"/> for the boxes it has no letter for. A code from elsewhere keeps its own letters.</summary>
    public static char[] Parse(string? code)
    {
        var boxes = Enumerable.Repeat(Unset, Count).ToArray();
        int i = 0;
        foreach (var c in code ?? "")
        {
            if (c == '-' || char.IsWhiteSpace(c)) continue;
            if (i == Count) break;
            boxes[i++] = char.ToUpperInvariant(c);
        }
        return boxes;
    }

    /// <summary>The stored code: the first five boxes, a dash, the last five ("H2B1B-2C4N3"); empty when nothing
    /// is picked.</summary>
    public static string Format(IReadOnlyList<char> boxes)
    {
        if (boxes.Count != Count) throw new ArgumentException($"UBCS has {Count} boxes", nameof(boxes));
        if (boxes.All(b => b == Unset)) return "";
        var s = new string(boxes.ToArray());
        return s[..5] + "-" + s[5..];
    }
}
