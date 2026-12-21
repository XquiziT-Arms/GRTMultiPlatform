// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>The working copy behind GRT's "Loading ladder steps" dialog (AssistLadderStepsWin): the step gaps of a
/// charge ladder, uniform ("Automatically") or the user's own ("Custom"). All values are kg. Nothing is written until
/// the caller saves <see cref="Xml"/>.</summary>
public sealed class LadderStepsEdit
{
    readonly double[] _gaps = new double[LadderDriver.MaxSteps];   // fixed slots, as GRT's mcstep array
    int _slots;   // slots to save: the shown steps plus any saved ones hidden by a lower laddercnt
    double[] _opened = [];   // the gaps as opened, for Changed
    bool _openedCustom;

    LadderStepsEdit(double mc, int count) { Mc = mc; Count = count; _slots = count; }

    /// <summary>The load's own charge, the "Main charge" row.</summary>
    public double Mc { get; }

    /// <summary>Steps shown and saved: min(laddercnt − 1, MaxSteps), as GRT's Count(laddercnt − 1).</summary>
    public int Count { get; }

    /// <summary>True for "Custom" (the gaps are saved), false for "Automatically" (uniform laddermc).</summary>
    public bool Custom { get; set; }

    /// <summary>Opens on the load's saved steps ("Custom") when it has some, else on laddermc for every gap
    /// ("Automatically"). Unreadable saved steps count as none.</summary>
    public static LadderStepsEdit Open(XDocument load)
    {
        var (_, p) = GrtLoad.Parse(load);
        var e = new LadderStepsEdit(p.mc, Math.Clamp(p.laddercnt - 1, 0, LadderDriver.MaxSteps));
        var saved = GrtLoad.LadderSteps(load);
        if (saved is { Count: > 0 })
        {
            e.Custom = true;
            e._slots = Math.Max(e.Count, Math.Min(saved.Count, e._gaps.Length));
            for (int i = 0; i < Math.Min(saved.Count, e._gaps.Length); i++) e._gaps[i] = Math.Abs(saved[i]);
        }
        else
            for (int i = 0; i < e.Count; i++) e._gaps[i] = Math.Abs(p.laddermc);
        (e._openedCustom, e._opened) = (e.Custom, e._gaps[..e._slots]);
        return e;
    }

    /// <summary>True when saving would change the load: the mode differs from the one opened, or "Custom" gaps
    /// were edited. An unedited OK then writes nothing, so a GRT load is not marked changed by rewriting its steps
    /// in our number format.</summary>
    public bool Changed => Custom != _openedCustom || (Custom && !_gaps.AsSpan(0, _slots).SequenceEqual(_opened));

    public double Gap(int i) => _gaps[i];

    /// <summary>GRT's Gradation(i, v): stores the size, |v|.</summary>
    public void SetGap(int i, double kg) => _gaps[i] = Math.Abs(kg);

    /// <summary>Step i's charge: mc less the gaps so far, 0 for a step in error (LadderDriver.Charges).</summary>
    public double Charge(int i) => LadderDriver.Charges(Mc, _gaps[..Count])[i];

    /// <summary>GRT's Charge(i, mc, v): this step's gap becomes the previous charge less <paramref name="kg"/>
    /// (no Abs, so a charge above the previous one makes an error step). The previous charge is mc for the
    /// first step, or when it is ≤ 0 or above mc. Later gaps stay, so later charges move by the same amount.</summary>
    public void SetCharge(int i, double kg)
    {
        double prev = i == 0 ? Mc : Charge(i - 1);
        if (prev <= 0 || prev > Mc) prev = Mc;
        _gaps[i] = prev - kg;
    }

    /// <summary>The first gap, which OK writes to laddermc in "Custom"; null otherwise.</summary>
    public double? FirstGap => Custom && Count > 0 ? _gaps[0] : null;

    /// <summary>The &lt;laddersteps&gt; element as GRT saves it inside &lt;propellant&gt;: one mcstep var in grams per
    /// step for "Custom", empty for "Automatically". Saved steps beyond Count are kept, as GRT keeps its slots
    /// when laddercnt drops; the run count still follows laddercnt.</summary>
    public XElement Xml() => new("laddersteps", Custom
        ? Enumerable.Range(0, _slots).Select(i => new XElement("var", new XAttribute("name", "mcstep"),
            new XAttribute("value", LoadDocument.Format(_gaps[i] * 1000)), new XAttribute("unit", "g"),
            new XAttribute("type", "decimal"), new XAttribute("descr", "")))
        : null);
}
