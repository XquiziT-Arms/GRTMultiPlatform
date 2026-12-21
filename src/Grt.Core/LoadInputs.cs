// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>Everything of a load the interior solvers read, as one text: every public field of the parsed
/// <see cref="Work"/> and <see cref="Propellant"/> (barrel, charge, case, projectile, powder values, leakage), doubles by
/// their bits. Two loads with the same text give the same GRT and BNP1 run for the same settings, so a BNP1 seed is kept
/// under it. Reflection, so a new solver input is never left out.</summary>
public static class LoadInputs
{
    static readonly ConcurrentDictionary<Type, FieldInfo[]> Fields = new();

    /// <summary>The load's solver inputs as text. Throws as <see cref="GrtLoad.Parse"/> does for a load it can't read.</summary>
    public static string Fingerprint(XDocument load)
    {
        var (w, p) = GrtLoad.Parse(load);
        var sb = new StringBuilder(2048);
        Append(sb, w, 0);
        sb.Append('|');
        Append(sb, p, 0);
        return sb.ToString();
    }

    /// <summary>The settings' values as text (every public property but the resolver functions), for the check a
    /// load's own seed is stored with (<see cref="Bnp1LoadSeed"/>). Bnp1Covolume is left out while on (the default), so
    /// the seeds saved in .grtload files before it existed still match.</summary>
    public static string Of(Settings s)
    {
        var sb = new StringBuilder(256);
        foreach (var p in typeof(Settings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(p => !typeof(Delegate).IsAssignableFrom(p.PropertyType)).OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            if (p.Name == nameof(Settings.Bnp1Covolume) && s.Bnp1Covolume) continue;
            sb.Append(p.Name).Append('=');
            Append(sb, p.GetValue(s), 0);
            sb.Append(';');
        }
        return sb.ToString();
    }

    // The types walked are Work, Propellant and their field types, all in Grt.Core and Grt.Engine. GMP Web's trimmed
    // static build roots both assemblies whole (TrimmerRootAssembly), so no public field is removed.
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Grt.Core and Grt.Engine are trimmer roots")]
    static FieldInfo[] FieldsOf(Type t) => t.GetFields(BindingFlags.Public | BindingFlags.Instance)
        .OrderBy(x => x.Name, StringComparer.Ordinal).ToArray();

    static void Append(StringBuilder sb, object? v, int depth)
    {
        switch (v)
        {
            case null: sb.Append('~'); return;
            case double d: sb.Append(BitConverter.DoubleToInt64Bits(d).ToString("x", CultureInfo.InvariantCulture)); return;
            case float f: sb.Append(BitConverter.SingleToInt32Bits(f).ToString("x", CultureInfo.InvariantCulture)); return;
            case string s: sb.Append(s.Length).Append(':').Append(s); return;
            case bool b: sb.Append(b ? '1' : '0'); return;
            case Enum e: sb.Append(Convert.ToInt64(e, CultureInfo.InvariantCulture)); return;
            case IFormattable n when v.GetType().IsPrimitive || v is decimal: sb.Append(n.ToString(null, CultureInfo.InvariantCulture)); return;
        }
        if (depth > 4) { sb.Append('?'); return; }
        if (v is IEnumerable list)
        {
            sb.Append('[');
            foreach (var item in list) { Append(sb, item, depth + 1); sb.Append(','); }
            sb.Append(']');
            return;
        }
        sb.Append('{');
        foreach (var f in Fields.GetOrAdd(v.GetType(), FieldsOf))
        {
            sb.Append(f.Name).Append('=');
            Append(sb, f.GetValue(v), depth + 1);
            sb.Append(';');
        }
        sb.Append('}');
    }
}
