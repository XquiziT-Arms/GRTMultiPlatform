// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.App.ViewModels;

/// <summary>The panels View ▸ Show property fields ▸ shows or hides (GRT's clist, glist, plist, cdia, rdia, klist).
/// Saved as an int in the session; bits outside All are dropped on load.</summary>
[Flags]
public enum Panels
{
    None = 0,
    Caliber = 1,
    Projectile = 2,
    Propellant = 4,
    Drawing = 8,
    Results = 16,
    Compact = 32,
    All = Caliber | Projectile | Propellant | Drawing | Results | Compact,
    /// <summary>GRT's expert arrangement: the three lists, the drawing and the results.</summary>
    ExpertLayout = Caliber | Projectile | Propellant | Drawing | Results,
    /// <summary>GRT's compact arrangement (Gordon's cfg: klist and rdia only).</summary>
    CompactLayout = Compact | Results,
}
