// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Grt.Core;

/// <summary>One tab in a load's &lt;appendix&gt;, shown after Results in GRT's tab order (<see cref="Index"/>).</summary>
public abstract record AppendixTab(int Index, string Title, bool HasFocus, bool ShowInReport)
{
    /// <summary>Order among the appendix's children in the file. Tabs can share an index; edits address a tab by this.</summary>
    public int Position { get; init; }

    /// <summary>The tab's hidden ID while its load is open (LoadDocument); 0 for a tab not read from a document.
    /// Tabs keep it through edits and undo; it is never saved.</summary>
    public long Id { get; init; }
}

public sealed record NoteTab(int Index, string Title, bool HasFocus, bool ShowInReport, string Text, bool ReportTemplate = false)
    : AppendixTab(Index, Title, HasFocus, ShowInReport);

public sealed record MeasurementTab(int Index, string Title, bool HasFocus, bool ShowInReport, IReadOnlyList<Charge> Charges)
    : AppendixTab(Index, Title, HasFocus, ShowInReport);

/// <summary>A measured charge: mass in kg, shots in m/s and bar. ShowStats is the "ShowSummary" key of GRT's sourceoptions
/// JSON (missing or unreadable = true), GRT's own Show Summary; GRT's expandedstats attribute is not it and is not read.
/// A LabRadar series has a Menu of velocity columns (V0, V20, …), MenuValue, the one in use, and MenuUnit, the distance
/// unit its tracks were measured in ("yard" or "meter"); others have none. ShowTrackingDiagram is the
/// "ShowTrackingDiagram" key of GRT's sourceoptions JSON (missing or unreadable = true). ShowInReport is GRT's
/// showinreport: false leaves the charge out of the report.</summary>
public sealed record Charge(string Name, double MassKg, string Note, bool Expanded, IReadOnlyList<Shot> Shots, bool ShowStats = true)
{
    public IReadOnlyList<string> Menu { get; init; } = [];
    public string MenuValue { get; init; } = "";
    public string MenuUnit { get; init; } = "";
    public bool ShowTrackingDiagram { get; init; } = true;
    public bool ShowInReport { get; init; } = true;
    /// <summary>The Measurements table's fold arrow: true shows the charge's name line alone. GMP's own "folded"
    /// attribute; missing = false, so Show Shots / Show Summary alone decide, as before it.</summary>
    public bool Folded { get; init; }

    /// <summary>Some shot has tracking points (GRT's group.HasTrack): the series can show a tracking diagram.</summary>
    public bool HasTrack => Shots.Any(s => s.Track.Count > 0);

    /// <summary>The shot's velocity in the column in use (GRT's ComputeShots): the shot's own velocity when the
    /// charge has no menu, or for V0 when the shot has no V0 column; null when the shot has no value in that column.</summary>
    public double? Velocity(Shot shot) =>
        Menu.Count == 0 || MenuValue.Length == 0 ? shot.VelocityMs
        : shot.Values.TryGetValue(MenuValue, out var v) ? v
        : MenuValue == "V0" ? shot.VelocityMs
        : null;

    /// <summary>The shots with the velocity in use; a missing value is 0, which the charts leave out.</summary>
    public IReadOnlyList<Shot> ShotsInUse => Menu.Count == 0 ? Shots : Shots.Select(s => s with { VelocityMs = Velocity(s) ?? 0 }).ToList();
}

/// <summary>Excluded (excludefromsummary) shots are listed but left out of the stats. Values are the shot's V&lt;distance&gt;
/// columns in m/s by upper-case name (LabRadar), Track its tracking points. ShowTrackDiagramInReport is GRT's
/// showtrackdiagraminreport: with tracking points, the report shows the shot's tracking diagram after its row.</summary>
public sealed record Shot(string Name, double VelocityMs, double PressureBar, string Note, bool Excluded = false)
{
    public IReadOnlyDictionary<string, double> Values { get; init; } = new Dictionary<string, double>();
    public IReadOnlyList<TrackPoint> Track { get; init; } = [];
    public bool ShowTrackDiagramInReport { get; init; } = true;
}

/// <summary>One LabRadar tracking point: time in ms, velocity in m/s, distance in m (&lt;track time velo dist&gt;).</summary>
public sealed record TrackPoint(double TimeMs, double VelocityMs, double DistM);

public sealed record GalleryTab(int Index, string Title, bool HasFocus, bool ShowInReport, IReadOnlyList<GalleryItem> Items)
    : AppendixTab(Index, Title, HasFocus, ShowInReport);

/// <summary>A gallery entry: a picture, or any other file GRT stored (e.g. type "xls"). Read from a load, its Data is
/// decoded on first use: tabs are read again on every appendix write, and GRT keeps photos at full size.</summary>
public sealed record GalleryItem(string Name, string Type, int Width, int Height)
{
    static readonly string[] PictureTypes = ["png", "jpeg", "jpg", "gif", "bmp"];

    readonly Lazy<byte[]> _data = new(Array.Empty<byte>());

    public GalleryItem(string name, string type, int width, int height, byte[] data) : this(name, type, width, height) =>
        _data = new(data);

    /// <summary>From stored base64, already checked with Base64.IsValid.</summary>
    internal GalleryItem(string name, string type, int width, int height, string base64) : this(name, type, width, height) =>
        _data = new(() => Convert.FromBase64String(base64));

    public byte[] Data => _data.Value;
    public bool IsPicture => PictureTypes.Contains(Type, StringComparer.OrdinalIgnoreCase);
    public int SizeKb => (int)Math.Round(Data.Length / 1024.0, MidpointRounding.AwayFromZero);
}

/// <summary>A Shot group tab. HasPicture: its &lt;shotgroup&gt; holds a picture, so a report can print it.</summary>
public sealed record ShotGroupTab(int Index, string Title, bool HasFocus, bool ShowInReport)
    : AppendixTab(Index, Title, HasFocus, ShowInReport)
{
    public bool HasPicture { get; init; }
}

/// <summary>A tab GRTMultiPlatform can't show yet, or one that failed to parse. It stays in the file untouched.</summary>
public sealed record UnknownTab(int Index, string Title, bool HasFocus, bool ShowInReport, string ElementName)
    : AppendixTab(Index, Title, HasFocus, ShowInReport);

/// <summary>Reads a load's appendix tabs. Never writes to the document and never throws on content.</summary>
public static class LoadAppendix
{
    /// <summary>Stored shot pressure → bar. GRT stores bar: its FAQ sample load (validation load 000,
    /// PressureTrace shots of 49 gr IMR4166 under a 168 gr 30-06) has 814.7 m/s at 3614.9, i.e. ~52,400 psi.</summary>
    public const double PressureToBar = 1.0;

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static IReadOnlyList<AppendixTab> Read(LoadDocument doc) =>
        doc.AppendixChildren().Select((c, i) => Parse(c.Tab) with { Position = i, Id = c.Id }).OrderBy(t => t.Index).ToList();

    /// <summary>The measurement groups that carry a trace GRT stored in them, in tab order:
    /// the tab's title, the group's charge in kg, the trace, and a key that names the group while the tab is renamed or
    /// its charge edited (the tab's hidden ID and the group's place among the tab's trace groups; review6 T10). Read
    /// only when asked (a trace holds thousands of points).</summary>
    public static IReadOnlyList<(string Tab, double MassKg, Import.TraceFile Trace, string Key)> Traces(LoadDocument doc)
    {
        var children = doc.AppendixChildren();
        return TraceGroups(children.Select(c => c.Tab)).Select(g =>
            (Attr(g.Tab, "title") is { Length: > 0 } t ? t : g.Tab.Name.LocalName,
             double.TryParse(g.Charge.Attribute("value")?.Value, NumberStyles.Float, Inv, out var kg) ? kg : 0,
             Import.TraceFile.FromXml(g.File)!,
             string.Create(Inv, $"{children[g.Pos].Id}|{g.Nth}"))).ToList();
    }

    /// <summary>The saved overlay of each of <see cref="Traces"/>, in the same order: GRT's overlayidx, the ladder
    /// box in CurveFocusIdx numbering (0 the load, n step n−1), −1 when it overlays none. Missing or junk reads −1.</summary>
    public static IReadOnlyList<int> OverlayIndexes(LoadDocument doc) =>
        TraceGroups(doc.AppendixChildren().Select(c => c.Tab))
            .Select(g => int.TryParse(Attr(g.File, "overlayidx"), NumberStyles.Integer, Inv, out var i) && i >= 0 ? i : -1).ToList();

    /// <summary>Writes the overlay of each of <see cref="Traces"/>, in the same order, as GRT's overlayidx; it is
    /// saved with the load. No undo step, no ValueChanged. <paramref name="markChanged"/> (a pick by the user: GRT marks
    /// the load modified) marks the document changed when some index changed.</summary>
    public static void SetOverlayIndexes(LoadDocument doc, IReadOnlyList<int> boxes, bool markChanged = false) =>
        doc.EditAppendixView(appendix =>
        {
            var groups = TraceGroups(appendix.Elements());
            var changed = false;
            for (var i = 0; i < groups.Count && i < boxes.Count; i++)
            {
                var text = (boxes[i] < 0 ? -1 : boxes[i]).ToString(Inv);
                if ((string?)groups[i].File.Attribute("overlayidx") == text) continue;
                groups[i].File.SetAttributeValue("overlayidx", text);
                changed = true;
            }
            return changed;
        }, markChanged);

    /// <summary>A Shot group tab's view (<see cref="ShotGroupFile.SetView"/>) into the load with hidden ID
    /// <paramref name="id"/>: saved with the load, no undo step, no ValueChanged. <paramref name="markChanged"/> (the
    /// user zoomed or moved the picture) marks the load changed when an attribute changed.</summary>
    public static void SetShotGroupView(LoadDocument doc, long id,
        (double Zoom, double ScrollX, double ScrollY, double Width, double Height)? view, bool markChanged) =>
        doc.EditAppendixTabView(id, t => ShotGroupFile.SetView(t, view), markChanged);

    // The measurement groups that carry a trace with samples, each with its first PressureTraceFile, ordered by tab
    // index then file order (GRT writes <Measurement>).
    // (Pos: the tab's place among the appendix's children; Nth: the group's place among the tab's trace groups.)
    static List<(XElement Tab, XElement Charge, XElement File, int Pos, int Nth)> TraceGroups(IEnumerable<XElement> tabs)
    {
        var list = new List<(int Index, XElement Tab, XElement Charge, XElement File, int Pos, int Nth)>();
        var pos = 0;
        foreach (var e in tabs)
        {
            var at = pos++;
            if (!e.Name.LocalName.Equals("measurement", StringComparison.OrdinalIgnoreCase)) continue;
            var nth = 0;
            foreach (var c in Children(e, "charge"))
                if (Children(c, "PressureTraceFile").FirstOrDefault() is { } f && f.Elements("PressureTraceCurve").Any(k => k.Elements("point").Any()))
                    list.Add((IndexOf(e), e, c, f, at, nth++));   // the samples test is TraceFile.FromXml's null rule
        }
        return list.OrderBy(x => x.Index).ThenBy(x => x.Pos).Select(x => (x.Tab, x.Charge, x.File, x.Pos, x.Nth)).ToList();
    }

    /// <summary>A copy of the appendix child at <paramref name="position"/>, or null when there is none.</summary>
    public static XElement? Element(LoadDocument doc, int position) =>
        position < 0 ? null : Appendix(doc.Snapshot())?.Elements().ElementAtOrDefault(position);

    /// <summary>A copy of the appendix child with hidden ID <paramref name="id"/> and its position now, or null when the
    /// load has no such tab (it was closed, or undone away).</summary>
    public static (XElement Tab, int Position)? Find(LoadDocument doc, long id)
    {
        var children = doc.AppendixChildren();
        for (var i = 0; i < children.Count; i++)
            if (children[i].Id == id) return (children[i].Tab, i);
        return null;
    }

    /// <summary>Whether the load still has the appendix tab with hidden ID <paramref name="id"/>; unlike
    /// <see cref="Find"/> it copies nothing (no pictures).</summary>
    public static bool Exists(LoadDocument doc, long id) => doc.HasAppendixChild(id);

    static XElement? Appendix(XDocument x) => x.Root?.Element("InnerBallistikInput")?.Element("appendix");

    /// <summary>A tab's place key: its index attribute, or int.MaxValue when it has none (last). Ties keep file order.</summary>
    internal static int IndexOf(XElement e) =>
        int.TryParse(Attr(e, "index"), NumberStyles.Integer, Inv, out var i) ? i : int.MaxValue;

    /// <summary>One appendix child as a tab (Position 0). Never throws on content: what fails to parse is Unknown.</summary>
    public static AppendixTab Parse(XElement e)
    {
        var name = e.Name.LocalName;
        var index = IndexOf(e);
        var title = Attr(e, "title") is { Length: > 0 } t ? t : name;
        var focus = Bool(e, "hasfocus");
        var report = Bool(e, "showinreport");
        try
        {
            return name.ToLowerInvariant() switch
            {
                "note" => new NoteTab(index, title, focus, report, Attr(e, "text"), Bool(e, "reporttemplate")),
                "measurement" => new MeasurementTab(index, title, focus, report, Children(e, "charge").Select(ChargeOf).ToList()),
                "gallery" => new GalleryTab(index, title, focus, report, e.Elements().Select(ItemOf).ToList()),
                // the picture's data is not unescaped here (it can be megabytes): only whether there is any
                "shotgroup" => new ShotGroupTab(index, title, focus, report)
                    { HasPicture = Children(e, "picture").Any(p => ((string?)p.Attribute("data"))?.Length > 0) },
                _ => new UnknownTab(index, title, focus, report, name),
            };
        }
        catch (FormatException)
        {
            return new UnknownTab(index, title, focus, report, name);
        }
    }

    static Charge ChargeOf(XElement c)
    {
        // a non-empty legacy valuemenu wins over menu; an empty menuvalue is the first column. Other
        // charges may keep a menu and menuvalue that are not V columns ("m", "40"): no columns, no column in use.
        var menu = (Attr(c, "valuemenu") is { Length: > 0 } legacy ? legacy : Attr(c, "menu"))
            .Split(';', StringSplitOptions.RemoveEmptyEntries).Select(Column).Where(IsColumn).ToList();
        var value = Column(Attr(c, "menuvalue"));
        var options = SourceOptions(Attr(c, "sourceoptions"));
        return new(Attr(c, "name"), Num(c, "value"), Attr(c, "note"), Bool(c, "expanded"), Children(c, "shot").Select(ShotOf).ToList(),
            Option(options, "ShowSummary"))
        {
            Menu = menu,
            MenuValue = menu.Count == 0 ? "" : value.Length == 0 ? menu[0] : value,
            MenuUnit = Attr(c, "menuunit"),
            ShowInReport = Flag(c, "showinreport"),
            Folded = Attr(c, "folded").Equals("true", StringComparison.OrdinalIgnoreCase),
            ShowTrackingDiagram = Option(options, "ShowTrackingDiagram"),
        };
    }

    /// <summary>A charge's sourceoptions (already unescaped) as a JSON object; null when empty or not an object.</summary>
    // One true/false key of a charge's sourceoptions: GRT's Lookup(key, true), so missing or unreadable is true.
    static bool Option(JsonObject? options, string key) => options?[key] is not JsonValue v || !v.TryGetValue<bool>(out var on) || on;

    internal static JsonObject? SourceOptions(string json)
    {
        try
        {
            return json.Length == 0 ? null : JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // GRT may label the first column "V" (Format(0, "#")); it is V0
    static string Column(string name) => name.Trim().ToUpperInvariant() is "V" ? "V0" : name.Trim().ToUpperInvariant();

    static Shot ShotOf(XElement s) => new(Attr(s, "name"), Num(s, "velocity"), Num(s, "pressure") * PressureToBar, Attr(s, "note"),
        Bool(s, "excludefromsummary"))
    {
        // GRT looks attributes up ignoring case, so of "V0" and "v0" the first one counts
        Values = s.Attributes().Where(a => IsColumn(a.Name.LocalName)).GroupBy(a => a.Name.LocalName.ToUpperInvariant())
            .ToDictionary(g => g.Key, g => Num(s, g.First().Name.LocalName)),
        Track = Children(s, "track").Select(t => new TrackPoint(Num(t, "time"), Num(t, "velo"), Num(t, "dist"))).ToList(),
        ShowTrackDiagramInReport = Flag(s, "showtrackdiagraminreport"),
    };

    /// <summary>A V&lt;distance&gt; shot attribute (any case), a LabRadar velocity column: V10, or an LX's V9.14.</summary>
    internal static bool IsColumn(string name) => ColumnName.IsMatch(name);

    static readonly Regex ColumnName = new(@"^[Vv][0-9]+(\.[0-9]+)?\z", RegexOptions.CultureInvariant);

    static GalleryItem ItemOf(XElement p)
    {
        var data = Attr(p, "data");
        if (!System.Buffers.Text.Base64.IsValid(data)) throw new FormatException("data");
        return new(Attr(p, "name"), Attr(p, "type"), Dimension(Num(p, "width")), Dimension(Num(p, "height")), data);
    }

    /// <summary>A picture width or height from a file, clamped to 0..65535 (JPEG's limit) so a hostile 1e300 or a negative
    /// value never reaches image layout as int.MinValue.</summary>
    internal static int Dimension(double v) => (int)Math.Clamp(v, 0, MaxDimension);

    const int MaxDimension = 65535;

    internal static IEnumerable<XElement> Children(XElement e, string name) =>
        e.Elements().Where(c => c.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));

    static string Attr(XElement e, string name) => Uri.UnescapeDataString(e.Attribute(name)?.Value ?? "");

    static bool Bool(XElement e, string name) => Attr(e, name).Equals("true", StringComparison.OrdinalIgnoreCase);

    /// <summary>GRT's charge / shot report flags: missing or empty = true, otherwise <c>Val(s) &lt;&gt; 0 or s = "true"</c>
    /// (group ctor, shot ctor).</summary>
    static bool Flag(XElement e, string name) =>
        Attr(e, name) is not { Length: > 0 } s || s.Equals("true", StringComparison.OrdinalIgnoreCase) || XojoVal(s) != 0;

    static readonly System.Text.RegularExpressions.Regex Leading =
        new(@"^\s*[+-]?(\d+\.?\d*|\.\d+)([eE][+-]?\d+)?", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Xojo's Val: the number at the start of the text (leading blanks skipped), 0 when there is none.</summary>
    static double XojoVal(string s) =>
        Leading.Match(s) is { Success: true } m && double.TryParse(m.Value, NumberStyles.Float, Inv, out var v) ? v : 0;

    /// <summary>Missing → 0; present but not a finite number (NaN, Infinity, 1e400) → FormatException (the tab becomes Unknown).</summary>
    static double Num(XElement e, string name)
    {
        var s = Attr(e, name);
        if (s.Length == 0) return 0;
        return double.TryParse(s, NumberStyles.Float, Inv, out var v) && double.IsFinite(v) ? v : throw new FormatException($"{name}={s}");
    }
}
