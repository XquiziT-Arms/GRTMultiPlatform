// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.Core;

/// <summary>A BC trued from the user's own measurements: the value (lb/in²), its model (G7 or G1), how it was trued
/// (<see cref="LoadTruedBc.Speeds"/> or <see cref="LoadTruedBc.Drops"/>) and the day (yyyy-MM-dd).</summary>
public sealed record TruedBc(double Bc, bool G7, string Method, string Date)
{
    public string Model => G7 ? "G7" : "G1";
}

/// <summary>A load's trued BC, kept in its .grtload next to the projectile and never in place of the projectile's own
/// g1bc / g7bc (the database's, which stay as they are). GMP-only projectile inputs, carried through Gordon's Reloading
/// Tool by the "GMP fields" note (<see cref="GmpFields"/>): truedbc (the BC), truedbcmodel ("G1" or "G7"), truedbcmethod
/// ("speeds" or "drops"), truedbcdate (yyyy-MM-dd) and truedbcbullet (maker|name|lot of the projectile it was trued for,
/// lower case, so a load whose projectile was changed does not use the old bullet's BC). A load has one trued BC; a new
/// truing replaces it. A load that was never trued has none of these inputs.</summary>
public static class LoadTruedBc
{
    public const string Section = "projectile", BcName = "truedbc", ModelName = "truedbcmodel", MethodName = "truedbcmethod",
        DateName = "truedbcdate", BulletName = "truedbcbullet";

    public const string Speeds = "speeds", Drops = "drops";

    static readonly string[] Names = [BcName, ModelName, MethodName, DateName, BulletName];

    /// <summary>The projectile the load holds now: maker|name|lot, trimmed, lower case.</summary>
    public static string BulletKey(LoadDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        string Part(string name) => (doc.Get(Section, name) ?? "").Trim();
        return $"{Part("mname")}|{Part("pname")}|{Part("lotid")}".ToLowerInvariant();
    }

    /// <summary>The load's trued BC, when it has one for the projectile it holds now; else null.</summary>
    public static TruedBc? Read(LoadDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (doc.Get(Section, BcName)?.Trim() is not { Length: > 0 } text) return null;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var bc) || !double.IsFinite(bc) || !(bc > 0))
            return null;
        bool? g7 = doc.Get(Section, ModelName)?.Trim().ToUpperInvariant() switch { "G7" => true, "G1" => false, _ => null };
        if (g7 is not { } model) return null;
        if (!string.Equals(doc.Get(Section, BulletName)?.Trim(), BulletKey(doc), StringComparison.OrdinalIgnoreCase)) return null;
        var method = doc.Get(Section, MethodName)?.Trim() is Drops ? Drops : Speeds;
        return new TruedBc(bc, model, method, doc.Get(Section, DateName)?.Trim() ?? "");
    }

    /// <summary>Keeps <paramref name="trued"/> as the load's trued BC for the projectile it holds now: one undo step, marks
    /// the load changed. False when the document is locked.</summary>
    public static bool Set(LoadDocument doc, TruedBc trued)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(trued);
        if (doc.Locked) return false;
        using var step = doc.UndoStep();
        doc.Set(Section, BcName, LoadDocument.Format(Math.Round(trued.Bc, 4)), "", "decimal");
        doc.Set(Section, ModelName, trued.Model, "", "string");
        doc.Set(Section, MethodName, trued.Method is Drops ? Drops : Speeds, "", "string");
        doc.Set(Section, DateName, trued.Date, "", "string");
        doc.Set(Section, BulletName, BulletKey(doc), "", "string");
        return true;
    }

    /// <summary>Drops the load's trued BC: one undo step, marks the load changed. Nothing when the document is locked or
    /// keeps none.</summary>
    public static void Remove(LoadDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (doc.Locked || Names.All(n => doc.Get(Section, n) is null)) return;
        using var step = doc.UndoStep();
        foreach (var name in Names) doc.RemoveInput(Section, name);
    }

    /// <summary>A new user projectile entry: a copy of the load's projectile (<see cref="DbEntry.EntryFromLoad"/>) with the
    /// trued BC in its model's column, named by <paramref name="name"/> (the load's projectile name in, the entry's name
    /// out, e.g. "… (trued BC)"), and a description saying how and when it was trued and what the BC was before. The other
    /// model's BC stays as the load holds it.</summary>
    public static UserEntry UserEntry(LoadDocument doc, TruedBc trued, Func<string, string> name, string description)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(trued);
        var entry = DbEntry.EntryFromLoad(Section, doc);
        var column = DbEntry.NameColumn(Section);
        entry = entry.With(column, name(entry.Get(column).Trim()));
        entry = entry.With(trued.G7 ? "g7bc" : "g1bc", LoadDocument.Format(Math.Round(trued.Bc, 4)));
        var old = entry.Get("descr").Trim();
        return entry.With("descr", old.Length == 0 ? description : description + "\n" + old);
    }
}
