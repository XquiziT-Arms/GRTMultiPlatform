// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core.Import;

/// <summary>The mass each imported series gets (spec Section 2). GRT looks it up as xdata(Ubound − idx) with
/// xdata = [load, step0, step1, …]: series 0 gets the last ladder step, the last series the load's own charge. Ladder
/// steps run down from the load's charge, so the list is ascending. Without a ladder (or with saved steps that cannot be
/// read) only the load's charge. A step below 0 (a blank or too small load charge) gives 0, never a negative mass.</summary>
public static class ImportMass
{
    public static IReadOnlyList<double> Masses(XDocument load)
    {
        var (_, p) = GrtLoad.Parse(load);
        IReadOnlyList<double> steps = GrtLoad.LadderSteps(load) is { } custom ? LadderDriver.StepCharges(p, custom) : [];
        return [.. steps.Reverse().Select(m => Math.Max(0, m)), Math.Max(0, p.mc)];
    }

    /// <summary>The mass +Charge gives the charge at position <paramref name="index"/>: with a ladder, the
    /// ladder's charges from the lowest up and 0 once they run out; without one, the load's charge every time.</summary>
    public static double ForNewCharge(IReadOnlyList<double> masses, int index) =>
        masses.Count == 1 ? masses[0] : index >= 0 && index < masses.Count ? masses[index] : 0;

    /// <summary>Charge i gets masses[i] (kg); past the end of the list, 0 (shown with the red "required" outline).</summary>
    public static void Apply(IReadOnlyList<XElement> charges, IReadOnlyList<double> masses)
    {
        for (var i = 0; i < charges.Count; i++)
            charges[i].SetAttributeValue("value", MeasurementEdit.Number(i < masses.Count ? masses[i] : 0));
    }
}
