// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;

namespace Grt.Core.Import;

/// <summary>The &lt;charge&gt; elements read from one file, mass 0; empty when nothing in it was importable. UnknownUnit:
/// the file was refused because its velocity unit (this text) cannot be read (Garmin Xero). LabelledFps: a group came
/// from speeds labeled FPS, which a Xero set to m/s also writes (Garmin Xero).</summary>
public sealed record ImportResult(IReadOnlyList<XElement> Charges, string? UnknownUnit = null, bool LabelledFps = false);
