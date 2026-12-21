// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;

namespace Grt.App.Fields;

/// <summary>The unit attribute GRT writes on an input, as a UnitDef, and its display spelling.</summary>
public static class FileUnits
{
    /// <summary>The UnitDef for the stored symbol (case-insensitive, "cm3" = cm³, "gr" = grain); the
    /// fallback symbol when the attribute is missing or empty; null when neither is known.</summary>
    public static UnitDef? Of(string? symbol, string fallback) =>
        UnitCatalog.Find(string.IsNullOrWhiteSpace(symbol) ? fallback : symbol);

    /// <summary>The unit as shown: superscripts, °C, "gr" for GRT's stored "grain", lbf·s for "lbsec" and
    /// cm³/g for GRT's mislabelled covolume unit "cm3/kg".</summary>
    public static string Pretty(string symbol) => symbol switch
    {
        "mm2" => "mm²",
        "in2" => "in²",
        "cm3" => "cm³",
        // Covolume (eta): GRT stores "cm3/kg", but the value is per gram (GRT's powders hold 1.0; Kolbe's book ~0.92
        // cm³/g; the solver's z·mc[kg]·eta/1000 m³ needs dm³/kg = cm³/g). Files keep GRT's symbol; only the label is fixed.
        "cm3/kg" => "cm³/g",
        "kg/m3" => "kg/m³",
        "lb/ft3" => "lb/ft³",
        "Cel" => "°C",
        "grain" => "gr",
        "grain H2O" => "gr H₂O",
        "g H2O" => "g H₂O",
        "mm3" => "mm³",
        "in3" => "in³",
        "lbsec" => "lbf·s",
        _ => symbol,
    };
}
