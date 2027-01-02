// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core.Report;

namespace Grt.App.Reports;

public enum ReportItemKind { Value, Image, Notes, Tabs, Text }

/// <summary>A value a report design can show: its key (<see cref="ReportItem.Key"/>), the picker's group and the
/// report's label, and the report markup that prints it. <see cref="HasDecimals"/>: the design can set its decimals.</summary>
public sealed record ReportItemDef(string Key, string Group, string Label, ReportItemKind Kind, bool HasDecimals, Func<int?, string> Code)
{
    /// <summary>The markup with the design's decimals (ignored without <see cref="HasDecimals"/>).</summary>
    public string Markup(int? decimals) => Code(HasDecimals ? decimals : null);
}

/// <summary>Every value a report design can show, by picker group: the four input groups' inputs, the Results panel's
/// values, the file, the load's names and ladder, the tabs marked Show in report, the drawing and charts, and a line of fixed text.</summary>
public sealed class ReportItemCatalog
{
    const string PicturePrefix = "picture:";
    public const string MarkedTabsKey = "tabs:marked";
    const string MarkedPicturesKey = "pictures:marked";
    /// <summary>The argument of <c>gmp.tabs</c> that starts each tab on a new printed page.</summary>
    public const string NewPageArgument = "newpage";

    readonly Dictionary<string, ReportItemDef> _byKey;

    public ReportItemCatalog()
    {
        var items = new List<ReportItemDef>();
        foreach (var g in FieldCatalog.Groups)
        {
            var group = Strings.Get(g.TitleKey);
            if (g.Section == "projectile") items.Add(Work("load:projectilename", group, "Rd_ProjectileName", "projectilename"));
            if (g.Section == "propellant")
            {
                items.Add(Work("load:propellantname", group, "Rd_PropellantName", "propellantname"));
                items.Add(new("load:ladderlist", group, Strings.Get("Rd_LadderList"), ReportItemKind.Value, true,
                    d => d is { } n ? $"~~work.ladderlist(\"{ResultView.DecimalsMask(n)}\")~~" : "~~work.ladderlist~~"));
            }
            foreach (var f in g.Fields)
            {
                bool decimals = f.Kind == FieldKind.Number && f.ChoiceKeys == null;
                items.Add(new($"field:{f.Section}.{f.Name}", group, UserFields.IsRenamable(f) ? UserFields.Label(f.Name) : Strings.Get(f.LabelKey), ReportItemKind.Value, decimals,
                    d => $"~~{f.Section}.{f.Name}{Arg(d)}~~"));
                // GRT's worked-out guided seating depth, under the seating depth as in the panel
                if (f.Section == "projectile" && f.Name == "gdepth")
                    items.Add(new("work:gdepthc", group, Strings.Get("Grid_GuidedSeatingDepth"), ReportItemKind.Value, true,
                        d => d is { } n ? $"~~work.gdepthc(\"{ResultView.DecimalsMask(n)}\")~~" : "~~work.gdepthc~~"));
                // The worked-out eff. case volume, after the cartridge length as in the panel
                if (f.Section == "caliber" && f.Name == "oal")
                    items.Add(new("work:Vb", group, Strings.Get("Grid_EffCaseVolume"), ReportItemKind.Value, true,
                        d => d is { } n ? $"~~work.Vb(\"{ResultView.DecimalsMask(n)}\")~~" : "~~work.Vb~~"));
            }
        }
        var results = Strings.Get("Rd_GroupResults");
        foreach (var name in ResultValueLists.Names)
            items.Add(new($"result:{name}", results, ResultView.Label(name) ?? name, ReportItemKind.Value, name != "Factors",
                d => $"~~results.{name}{Arg(d)}~~"));
        var file = Strings.Get("Rd_GroupFile");
        items.Add(new("file:name", file, Strings.Get("Rd_FileName"), ReportItemKind.Value, false, _ => "%%~~file.name~~%%"));
        items.Add(new("file:path", file, Strings.Get("Rd_FilePath"), ReportItemKind.Value, false, _ => "%%~~file.path~~%%"));
        // Only what the user ticked Show in report; GRT's own ~~result.notes~~ prints every note
        var tabs = Strings.Get("Rd_GroupTabs");
        items.Add(new("notes", tabs, Strings.Get("Rd_Notes"), ReportItemKind.Notes, false, _ => "~~gmp.notes~~"));
        items.Add(new(MarkedTabsKey, tabs, Strings.Get("Rd_MarkedTabs"), ReportItemKind.Tabs, false, _ => "~~gmp.tabs~~"));
        var images = Strings.Get("Rd_GroupImages");
        items.Add(new("image:drawing", images, Strings.Get("Rd_Drawing"), ReportItemKind.Image, false, _ => "{{caliber.drawing.png?400x400}}"));
        items.Add(new("image:chart", images, Strings.Get("Rd_Chart"), ReportItemKind.Image, false, _ => "{{result.diagramcurves.png?100%}}"));
        items.Add(new("image:propellantchart", images, Strings.Get("Rd_PropellantChart"), ReportItemKind.Image, false,
            _ => "{{result.diagrampropellant.png?400x400}}"));
        // a line of your own text (the CIP legends are made of them): the label left, the text right
        items.Add(new(ReportItem.TextKey, Strings.Get("Rd_GroupText"), Strings.Get("Rd_TextLine"), ReportItemKind.Text, false, _ => ""));
        Items = items;
        _byKey = items.GroupBy(i => i.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<ReportItemDef> Items { get; }

    /// <summary>The item a key names. Two kinds from earlier designs are no longer offered (not in <see cref="Items"/>)
    /// but still found and printed: the marked pictures (the marked tabs have them already) and a picture by
    /// name. Null for a key this version doesn't know.</summary>
    public ReportItemDef? Find(string? key) =>
        key == null ? null
        : _byKey.TryGetValue(key, out var def) ? def
        : key.Equals(MarkedPicturesKey, StringComparison.OrdinalIgnoreCase) ? MarkedPictures()
        : key.StartsWith(PicturePrefix, StringComparison.OrdinalIgnoreCase) && key[PicturePrefix.Length..] is { Length: > 0 } n && Printable(n)
            ? Picture(n) : null;

    static ReportItemDef MarkedPictures() =>
        new(MarkedPicturesKey, Strings.Get("Rd_GroupPictures"), Strings.Get("Rd_MarkedPictures"), ReportItemKind.Tabs, false,
            _ => "~~gmp.pictures~~");

    static ReportItemDef Picture(string name) =>
        new(PicturePrefix + name, Strings.Get("Rd_GroupPictures"), name, ReportItemKind.Image, false, _ => "{{result.picture." + name + "}}");

    static ReportItemDef Work(string key, string group, string labelKey, string work) =>
        new(key, group, Strings.Get(labelKey), ReportItemKind.Value, false, _ => $"%%~~work.{work}~~%%");

    static string Arg(int? decimals) => decimals is { } d ? $"(\"{Math.Clamp(d, 0, 9)}\")" : "";

    // a picture name that can't break the image markup
    internal static bool Printable(string name) => name.IndexOfAny(['|', '?', '{', '}', '\r', '\n']) < 0 && name.Trim().Length > 0;
}
