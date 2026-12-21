// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Delta;

/// <summary>Describes a synced table: its name and primary-key column.
/// (Shipped columns are discovered at runtime from PRAGMA table_info.)</summary>
public sealed record TableSpec(string Name, string KeyColumn)
{
    public static readonly TableSpec Projectile = new("projectile", "id");
    public static readonly TableSpec Propellant = new("propellant", "id");
    public static readonly TableSpec Caliber    = new("caliber",    "id");
    public static readonly TableSpec Image      = new("image",      "id");

    public static readonly IReadOnlyList<TableSpec> All = new[] { Projectile, Propellant, Caliber, Image };
}
