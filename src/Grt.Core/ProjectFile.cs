// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace Grt.Core;

/// <summary>A main window's outer rectangle in desktop units (GRT's Left/Top/Width/Height), plus its maximized flag.
/// FullScreen (ours; GRT has none, its project file gets maximized) is kept in GMP's session only.</summary>
public sealed record WindowRect(int X, int Y, int Width, int Height, bool Maximized, bool FullScreen = false);

/// <summary>GRT's InnerBallistikProjectFile: one main window saved as the paths of its
/// tabs, the active tab and the window rectangle. It holds no load data. Read and written exactly as GRT does, so the
/// files are shared both ways.</summary>
public sealed record ProjectFile(IReadOnlyList<string> Items, int ActiveIdx, WindowRect? Window)
{
    public const string Extension = ".grtproject";

    public static ProjectFile Read(string path) => Parse(BoundedFile.ReadAllText(path));

    /// <summary>Root → <c>project</c> (FormatException "can't find node &lt;project&gt;" when missing) → <c>window</c>
    /// (x/y/w/h by Xojo Val, maximized "true") and <c>file</c> (path trimmed, a blank one skipped, <c>active="true"</c> marks the active
    /// tab). Attribute order is free; bad XML throws XmlException.</summary>
    public static ProjectFile Parse(string xml)
    {
        var root = GrtXml.Parse(xml).Root!;
        var project = Child(root, "project").FirstOrDefault() ?? throw new FormatException("can't find node <project>");
        WindowRect? window = null;
        var items = new List<string>();
        var active = 0;
        foreach (var e in project.Elements())
        {
            if (Is(e, "window"))
                window = new WindowRect(Int(e, "x"), Int(e, "y"), Int(e, "w"), Int(e, "h"), Bool(e, "maximized"));
            else if (Is(e, "file"))
            {
                var path = Attr(e, "path").Trim();
                if (path.Length == 0) continue;   // nothing to open
                if (Bool(e, "active")) active = items.Count;
                items.Add(path);
            }
        }
        return new ProjectFile(items, active, window);
    }

    /// <summary>XmlString: GRT's literal layout, one element per line, numbers as Format(n, "-#.###############").
    /// Paths are XML-escaped (GRT's reader decodes entities).</summary>
    public string ToXml()
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>\n<GordonsReloadingTool>\n<project>\n");
        if (Window is { } w)
            sb.Append($"<window maximized=\"{(w.Maximized ? "true" : "false")}\" x=\"{Num(w.X)}\" y=\"{Num(w.Y)}\" "
                + $"w=\"{Num(w.Width)}\" h=\"{Num(w.Height)}\" />\n");
        for (var i = 0; i < Items.Count; i++)
            sb.Append(i == ActiveIdx ? "<file active=\"true\" path=\"" : "<file path=\"").Append(Escape(Items[i])).Append("\" />\n");
        sb.Append("</project>\n</GordonsReloadingTool>\n");
        return sb.ToString();
    }

    public void Write(string path) => AtomicFile.WriteAllText(path, ToXml(), new UTF8Encoding(false));

    static string Num(int n) => n.ToString(CultureInfo.InvariantCulture);

    static string Escape(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    static bool Is(XElement e, string name) => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase);

    static IEnumerable<XElement> Child(XElement e, string name) => e.Elements().Where(c => Is(c, name));

    static string Attr(XElement e, string name) =>
        e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value ?? "";

    static bool Bool(XElement e, string name) => Attr(e, name).Trim().Equals("true", StringComparison.OrdinalIgnoreCase);

    static int Int(XElement e, string name) => (int)Math.Clamp(Math.Truncate(UnitConverter.Val(Attr(e, name))), int.MinValue, int.MaxValue);
}
