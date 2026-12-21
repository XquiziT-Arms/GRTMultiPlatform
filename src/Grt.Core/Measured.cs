// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>The state of one input a user should measure (Measured.Fields).</summary>
public enum MeasureState
{
    /// <summary>Not typed or verified: a database pick, a default or an assistant's value.</summary>
    Unverified,
    /// <summary>Typed in by the user, not yet verified.</summary>
    Entered,
    /// <summary>The user ticked it as verified.</summary>
    Verified,
}

/// <summary>GMP's own: the inputs a user should measure for their own gun and components. The form
/// shows each one's state, so a reviewer of a shared load sees what the user checked: unverified, typed in
/// (entered) or verified. Each mark is a string input beside the value holding the raw value it was given for,
/// "&lt;name&gt;_entered" and "&lt;name&gt;_measured" (verified); once the value differs (say a database pick fills
/// another one) that mark no longer counts. GRT skips the inputs and drops them when it re-saves the file.</summary>
public static class Measured
{
    /// <summary>The verified mark.</summary>
    public const string Suffix = "_measured";
    /// <summary>The typed-in mark.</summary>
    public const string EnteredSuffix = "_entered";

    /// <summary>Case length, case volume, cartridge length, barrel groove diameter, barrel length, projectile
    /// diameter, projectile length, CBTO, BBTO, powder bulk density, powder mass (an essential input the user must fill
    /// in).</summary>
    public static IReadOnlyList<(string Section, string Name)> Fields { get; } =
    [
        ("caliber", "caselen"), ("caliber", "casevol"), ("caliber", "oal"), ("caliber", "Dz"), ("gun", "xe"),
        ("projectile", "Dbul"), ("projectile", "glen"), ("projectile", "cbto"), ("projectile", "bbto"), ("propellant", "pcd"),
        ("propellant", "mc"),
    ];

    public static bool Applies(string section, string name) =>
        Fields.Any(f => f.Section.Equals(section, StringComparison.OrdinalIgnoreCase)
            && f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>True for a mark input's name (verified or typed in).</summary>
    public static bool IsMark(string inputName) => inputName.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase)
        || inputName.EndsWith(EnteredSuffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The input a mark belongs to ("casevol" for "casevol_measured"); the name itself when it isn't one.</summary>
    public static string Owner(string inputName) =>
        inputName.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase) ? inputName[..^Suffix.Length]
        : inputName.EndsWith(EnteredSuffix, StringComparison.OrdinalIgnoreCase) ? inputName[..^EnteredSuffix.Length]
        : inputName;

    static bool Holds(LoadDocument doc, string section, string name, string suffix) =>
        doc.Get(section, name + suffix) is { } mark && mark == (doc.Get(section, name) ?? "");

    /// <summary>True when the user verified the value as it is now.</summary>
    public static bool IsConfirmed(LoadDocument doc, string section, string name) => Holds(doc, section, name, Suffix);

    public static MeasureState State(LoadDocument doc, string section, string name) =>
        Holds(doc, section, name, Suffix) ? MeasureState.Verified
        : Holds(doc, section, name, EnteredSuffix) ? MeasureState.Entered
        : MeasureState.Unverified;

    /// <summary>True when the value is the user's own: typed in or verified.</summary>
    public static bool IsUsers(LoadDocument doc, string section, string name) =>
        State(doc, section, name) != MeasureState.Unverified;

    /// <summary>Verifies the input's value as it is now (an empty one too: a user who doesn't use CBTO).</summary>
    public static void Confirm(LoadDocument doc, string section, string name) =>
        doc.Set(section, name + Suffix, doc.Get(section, name) ?? "");

    /// <summary>Takes the verified mark back; a typed-in value is then shown as typed in again.</summary>
    public static void Unconfirm(LoadDocument doc, string section, string name) => doc.RemoveInput(section, name + Suffix);

    /// <summary>Takes the typed-in mark away.</summary>
    public static void Unenter(LoadDocument doc, string section, string name) => doc.RemoveInput(section, name + EnteredSuffix);

    /// <summary>Marks the input's value as it is now as typed in by the user.</summary>
    public static void Enter(LoadDocument doc, string section, string name) =>
        doc.Set(section, name + EnteredSuffix, doc.Get(section, name) ?? "");

    /// <summary>The inputs not verified yet, in Fields order.</summary>
    public static IReadOnlyList<(string Section, string Name)> Unconfirmed(LoadDocument doc) =>
        Fields.Where(f => !IsConfirmed(doc, f.Section, f.Name)).ToList();
}
