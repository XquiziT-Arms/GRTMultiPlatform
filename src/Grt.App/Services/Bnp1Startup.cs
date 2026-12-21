// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;
using Grt.Engine;

namespace Grt.App.Services;

/// <summary>The engine settings the app starts with: the model saved in the session (BNP1 mode off when missing) and the
/// BNP1 store's resolver. The store's seeding settings are set to the result, so seeds use the caller's other fields.</summary>
public static class Bnp1Startup
{
    /// <summary>False hides BNP1 mode (Extras menu items) and starts in GRT mode, so nobody is left in a mode they
    /// can't switch off. Extras > BNP1 model switches it.</summary>
    public static bool Available => true;

    /// <summary>The toolbar's BNP1 button: false hides it.</summary>
    public static bool ToolbarShown => true;

    /// <summary>Extras ▸ BNP1 heat loss from the session: 0 to 1, missing or bad = 1 (P-Max's full heat loss).</summary>
    public static double HeatLoss(LastOpen session) => session.Bnp1HeatLoss is double h && h >= 0 && h <= 1 ? h : 1;

    /// <summary>Extras ▸ BNP1 covolume from the session: off only when saved off; missing or bad = on (P-Max's model).</summary>
    public static bool Covolume(LastOpen session) => session.Bnp1Covolume != false;

    /// <summary>Extras ▸ OBT's "Include half-nodes" from the session (GRT's OBTHalfNodes): off only when saved off. The
    /// results header's optimal barrel time takes its node list from it, as in Gordon's Reloading Tool.</summary>
    public static bool HalfNodes(LastOpen session) => session.ObtHalfNodes != false;

    public static Settings Settings(LastOpen session, Bnp1PowderStore store)
    {
        var settings = new Settings
        {
            // GMP always starts in Gordon's model with Compare off; the last session's model is not restored
            Model = InteriorModel.Grt,
            Bnp1Powder = store.Resolve,
            CompareGrt = false,
            Bnp1HeatLoss = HeatLoss(session),
            Bnp1Covolume = Covolume(session),
            HalfNodes = HalfNodes(session),
        };
        store.SeedSettings = settings;
        return settings;
    }
}
