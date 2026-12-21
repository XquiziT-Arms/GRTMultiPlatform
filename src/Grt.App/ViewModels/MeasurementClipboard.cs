// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;

namespace Grt.App.ViewModels;

/// <summary>What the Measurement tabs' Cut / Copy stored: detached &lt;charge&gt; or &lt;shot&gt; elements (one kind; several
/// from a Ctrl/Cmd selection), shared by every open load. Internal only, nothing goes on the system clipboard.
/// Values are SI, as in the file.</summary>
public sealed class MeasurementClipboard
{
    public IReadOnlyList<XElement> Items { get; set; } = [];

    /// <summary>The first stored element; setting it stores that one alone.</summary>
    public XElement? Item
    {
        get => Items.Count > 0 ? Items[0] : null;
        set => Items = value is null ? [] : [value];
    }

    public bool IsCharge => Is("charge");
    public bool IsShot => Is("shot");

    bool Is(string name) => string.Equals(Item?.Name.LocalName, name, StringComparison.OrdinalIgnoreCase);
}
