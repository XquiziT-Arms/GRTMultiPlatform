// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace Grt.Core;

/// <summary>A read .shotgroup file: its sheets, or the reason it could not be read.</summary>
public sealed record ShotGroupLoad(IReadOnlyList<ShotGroupSheet> Sheets, string? Error);

/// <summary>GRT's .shotgroup file (XmlFile/XmlString): UTF-8 XML,
/// GordonsReloadingTool/InnerBallistikInput/appendix with one &lt;shotgroup&gt; per sheet. Text is URL-encoded (GRT's),
/// numbers invariant with up to 15 decimals, booleans "true"/"false", the picture base64. Unknown tags and attributes
/// are skipped on read and not written back; a bad value falls back to its default.</summary>
public static class ShotGroupFile
{
    public const string Extension = "shotgroup";
    const string Header = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>";

    /// <summary>Reads every appendix/shotgroup; never throws.</summary>
    public static ShotGroupLoad Load(string path)
    {
        try
        {
            var doc = GrtXml.Load(new MemoryStream(BoundedFile.ReadAllBytes(path)));
            // some files name it <ShotGroup>: any case, as in a load's appendix (LoadAppendix)
            var sheets = doc.Root?.Element("InnerBallistikInput")?.Element("appendix")?.Elements()
                .Where(e => e.Name.LocalName.Equals("shotgroup", StringComparison.OrdinalIgnoreCase))
                .Select(Sheet).ToList() ?? [];
            return sheets.Count > 0 ? new(sheets, null) : new([], "no <shotgroup> in the file");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return new([], e.Message);
        }
    }

    public static void Save(string path, IReadOnlyList<ShotGroupSheet> sheets) => AtomicFile.WriteAllText(path, Text(sheets), new UTF8Encoding(false));

    public static string Text(IReadOnlyList<ShotGroupSheet> sheets)
    {
        var root = new XElement("GordonsReloadingTool",
            new XElement("InnerBallistikInput", new XElement("appendix", sheets.Select(Element))));
        var xml = new System.Text.StringBuilder();
        using (var w = System.Xml.XmlWriter.Create(xml, new System.Xml.XmlWriterSettings
            { OmitXmlDeclaration = true, Indent = true, IndentChars = "  ", NewLineChars = "\n", NewLineHandling = System.Xml.NewLineHandling.Replace }))
            root.WriteTo(w);
        return Header + "\n" + xml + "\n";
    }

    /// <summary>A sheet as GRT's &lt;shotgroup&gt;, attributes in GRT's order.</summary>
    public static XElement Element(ShotGroupSheet s, int index) => Element(s, index, s.ReferenceOf(s.Groups.FirstOrDefault()));

    static XElement Element(ShotGroupSheet s, int index, ShotReference r) => new("shotgroup",
        new XAttribute("index", index), Attr("hasfocus", s.HasFocus), Attr("title", s.Title), Attr("zoom", s.Zoom),
        Attr("scrollPositionX", s.ScrollX), Attr("scrollPositionY", s.ScrollY),
        Ref(r), Attr("shootDistance", s.ShootDistanceM), Attr("pointSize", s.PointSize),
        Attr("statisticSize", s.StatisticSize), Attr("darkenImageAlpha", s.DarkenImageAlpha),
        Attr("showQuickHelp", s.ShowQuickHelp),
        s.ViewWidth is { } vw ? Attr("viewWidth", vw) : null, s.ViewHeight is { } vh ? Attr("viewHeight", vh) : null,
        s.Picture is { } p
            ? new XElement("picture", Attr("name", p.Name), Attr("type", p.Type), new XAttribute("width", p.Width),
                new XAttribute("height", p.Height), new XAttribute("data", Base64(p.Data)))
            : null,
        s.Groups.Select(g => Group(g, s.ReferenceOf(g))));

    /// <summary>GRT's refPoint1X..refDistance; on a &lt;group&gt; too, its own scale (GRT skips them).</summary>
    static XAttribute[] Ref(ShotReference r) =>
        [Attr("refPoint1X", r.X1), Attr("refPoint1Y", r.Y1), Attr("refPoint2X", r.X2), Attr("refPoint2Y", r.Y2), Attr("refDistance", r.DistanceMm)];

    static XElement Group(ShotGroup g, ShotReference r) => new("group",
        Attr("name", g.Name), Attr("expanded", g.Expanded), Attr("expandedNotes", g.ExpandedNotes),
        Attr("expandedOptions", g.ExpandedOptions), Attr("showinreport", g.ShowInReport), Color("color", g.Color),
        Attr("showPOA", g.ShowPoa), Attr("showSD1", g.ShowSd1), Attr("showSD2", g.ShowSd2), Attr("showSD3", g.ShowSd3),
        Attr("showES", g.ShowEs), Attr("showStatsText", g.ShowStatsText),
        Attr("showOscillationTendency", g.ShowOscillationTendency), Attr("showFlyerTendency", g.ShowFlyerTendency),
        Attr("showSizeRect", g.ShowSizeRect), Attr("showPointCaption", g.ShowPointCaption),
        Attr("statsTextLeft", g.StatsTextLeft), Attr("statsTextTop", g.StatsTextTop),
        g.StatisticSize is { } size ? Attr("statisticSize", size) : null, Color("foreColor", g.ForeColor), Ref(r),
        g.Points.Select(p => new XElement("point", Attr("x", p.X), Attr("y", p.Y), Attr("flyer", p.Flyer),
            Attr("score", p.Score), Color("foreColor", p.ForeColor), Attr("PointOfAim", p.PointOfAim), Attr("caption", p.Caption))),
        g.Notes.Select(n => new XElement("note", Attr("x", n.X), Attr("y", n.Y), Attr("w", n.W), Attr("h", n.H),
            new XAttribute("border", n.Border), Color("borderColor", n.BorderColor), Color("foreColor", n.ForeColor),
            Color("backColor", n.BackColor), Attr("text", n.Text), Attr("textSize", n.TextSize), Attr("textFont", n.TextFont),
            Attr("alpha", n.Alpha))));

    /// <summary>Each picture's base64 text, made once: every edit and undo step of a tab then shares one string
    /// instead of copying the whole picture again.</summary>
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[], string> Base64Text = new();

    static string Base64(byte[] data) => Base64Text.GetValue(data, Convert.ToBase64String);

    /// <summary>The &lt;shotgroup&gt; attributes that hold the picture field's view (<see cref="SetView"/>).</summary>
    public static readonly IReadOnlyList<string> ViewAttributes = ["zoom", "scrollPositionX", "scrollPositionY", "viewWidth", "viewHeight"];

    /// <summary>A kept view into a &lt;shotgroup&gt;: GRT's zoom and scroll position and GMP's field size (see
    /// <see cref="ShotGroupSheet.ViewWidth"/>); null (fitted) takes the field size out and leaves GRT's zoom and
    /// scroll as they are. True when an attribute changed.</summary>
    public static bool SetView(XElement e, (double Zoom, double ScrollX, double ScrollY, double Width, double Height)? view)
    {
        var before = ViewAttributes.Select(n => (string?)e.Attribute(n)).ToList();
        if (view is { } v)
            foreach (var a in new[] { Attr("zoom", v.Zoom), Attr("scrollPositionX", v.ScrollX), Attr("scrollPositionY", v.ScrollY),
                                      Attr("viewWidth", v.Width), Attr("viewHeight", v.Height) })
                e.SetAttributeValue(a.Name, a.Value);
        else
        {
            e.SetAttributeValue("viewWidth", null);
            e.SetAttributeValue("viewHeight", null);
        }
        return !before.SequenceEqual(ViewAttributes.Select(n => (string?)e.Attribute(n)));
    }

    static XAttribute Attr(string name, double v) => new(name, v.ToString("0.###############", CultureInfo.InvariantCulture));
    static XAttribute Attr(string name, bool v) => new(name, v ? "true" : "false");
    static XAttribute Attr(string name, string v) => new(name, Uri.EscapeDataString(v));
    /// <summary>Colors "#rrggbb" are written as they are.</summary>
    static XAttribute Color(string name, string v) => new(name, v);

    /// <summary>One &lt;shotgroup&gt; element (a .shotgroup sheet or a load's Shot group tab) as a sheet; never throws on
    /// content (bad numbers read as their defaults).</summary>
    public static ShotGroupSheet Sheet(XElement e)
    {
        var d = new ShotGroupSheet("");
        var s = new ShotGroupSheet(Str(e, "title"))
        {
            HasFocus = Bool(e, "hasfocus", d.HasFocus),
            Zoom = Num(e, "zoom", d.Zoom),
            ScrollX = Num(e, "scrollPositionX", 0),
            ScrollY = Num(e, "scrollPositionY", 0),
            Ref1X = Num(e, "refPoint1X", 0),
            Ref1Y = Num(e, "refPoint1Y", 0),
            Ref2X = Num(e, "refPoint2X", 0),
            Ref2Y = Num(e, "refPoint2Y", 0),
            RefDistanceMm = Num(e, "refDistance", 0),
            ShootDistanceM = Num(e, "shootDistance", d.ShootDistanceM),
            PointSize = Num(e, "pointSize", d.PointSize),
            StatisticSize = Num(e, "statisticSize", d.StatisticSize),
            DarkenImageAlpha = Num(e, "darkenImageAlpha", 0),
            ShowQuickHelp = Bool(e, "showQuickHelp", d.ShowQuickHelp),
            ViewWidth = Num(e, "viewWidth", double.NaN) is >= 1 and var vw ? vw : null,
            ViewHeight = Num(e, "viewHeight", double.NaN) is >= 1 and var vh ? vh : null,
            Picture = e.Element("picture") is { } p ? Picture(p) : null,
        };
        return s with { Groups = e.Elements("group").Select(g => Group(g) with { Reference = Ref(g, s.Reference) }).ToList() };
    }

    /// <summary>A &lt;group&gt;'s own reference; a GRT file has none, so the group takes the sheet's.</summary>
    static ShotReference Ref(XElement e, ShotReference sheet) => e.Attribute("refPoint1X") is null ? sheet
        : new(Num(e, "refPoint1X", 0), Num(e, "refPoint1Y", 0), Num(e, "refPoint2X", 0), Num(e, "refPoint2Y", 0), Num(e, "refDistance", 0));

    static ShotGroupPicture? Picture(XElement e)
    {
        var data = (string?)e.Attribute("data") ?? "";
        if (data.Length == 0 || !System.Buffers.Text.Base64.IsValid(data)) return null;
        var bytes = Convert.FromBase64String(data);
        Base64Text.AddOrUpdate(bytes, data);
        return new(Str(e, "name"), Str(e, "type"), LoadAppendix.Dimension(Num(e, "width", 0)), LoadAppendix.Dimension(Num(e, "height", 0)), bytes);
    }

    static ShotGroup Group(XElement e)
    {
        var d = new ShotGroup("");
        return new(Str(e, "name"))
        {
            Expanded = Bool(e, "expanded", d.Expanded),
            ExpandedNotes = Bool(e, "expandedNotes", d.ExpandedNotes),
            ExpandedOptions = Bool(e, "expandedOptions", d.ExpandedOptions),
            ShowInReport = Bool(e, "showinreport", d.ShowInReport),
            Color = Str(e, "color", d.Color),
            ShowPoa = Bool(e, "showPOA", d.ShowPoa),
            ShowSd1 = Bool(e, "showSD1", d.ShowSd1),
            ShowSd2 = Bool(e, "showSD2", d.ShowSd2),
            ShowSd3 = Bool(e, "showSD3", d.ShowSd3),
            ShowEs = Bool(e, "showES", d.ShowEs),
            ShowStatsText = Bool(e, "showStatsText", d.ShowStatsText),
            ShowOscillationTendency = Bool(e, "showOscillationTendency", d.ShowOscillationTendency),
            ShowFlyerTendency = Bool(e, "showFlyerTendency", d.ShowFlyerTendency),
            ShowSizeRect = Bool(e, "showSizeRect", d.ShowSizeRect),
            ShowPointCaption = Bool(e, "showPointCaption", d.ShowPointCaption),
            StatsTextLeft = Num(e, "statsTextLeft", d.StatsTextLeft),
            StatsTextTop = Num(e, "statsTextTop", d.StatsTextTop),
            StatisticSize = Num(e, "statisticSize", double.NaN) is var size && double.IsFinite(size) ? size : null,
            ForeColor = Str(e, "foreColor", d.ForeColor),
            Points = e.Elements("point").Select(p => new ShotPoint(Num(p, "x", 0), Num(p, "y", 0))
            {
                Flyer = Bool(p, "flyer", false),
                Score = Str(p, "score"),
                ForeColor = Str(p, "foreColor", ShotGroup.DefaultColor),
                PointOfAim = Bool(p, "PointOfAim", false),
                Caption = Str(p, "caption"),
            }).ToList(),
            Notes = e.Elements("note").Select(Note).ToList(),
        };
    }

    static ShotNote Note(XElement e)
    {
        var d = new ShotNote(0, 0, 0, 0);
        return new(Num(e, "x", 0), Num(e, "y", 0), Num(e, "w", 0.2), Num(e, "h", 0.1))
        {
            Border = (int)Num(e, "border", d.Border),
            BorderColor = Str(e, "borderColor", d.BorderColor),
            ForeColor = Str(e, "foreColor", d.ForeColor),
            BackColor = Str(e, "backColor", d.BackColor),
            Text = Str(e, "text"),
            TextSize = Num(e, "textSize", d.TextSize),
            TextFont = Str(e, "textFont", d.TextFont),
            Alpha = Num(e, "alpha", d.Alpha),
        };
    }

    static double Num(XElement e, string name, double fallback) =>
        double.TryParse((string?)e.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)
            ? v : fallback;

    static bool Bool(XElement e, string name, bool fallback) => (string?)e.Attribute(name) switch
    {
        { } s when s.Equals("true", StringComparison.OrdinalIgnoreCase) => true,
        { } s when s.Equals("false", StringComparison.OrdinalIgnoreCase) => false,
        _ => fallback,
    };

    static string Str(XElement e, string name, string fallback = "") =>
        (string?)e.Attribute(name) is { } s ? Uri.UnescapeDataString(s) : fallback;
}
