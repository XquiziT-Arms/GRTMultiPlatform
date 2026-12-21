// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;

namespace Grt.Core;

/// <summary>Edits of a &lt;gallery&gt; appendix tab. Each returns an edited deep copy and never changes
/// its input; the tab's attributes and the other items stay as they are. Items are addressed by position among the
/// tab's child elements, the order <see cref="LoadAppendix"/> reads. An index out of range throws
/// ArgumentOutOfRangeException.</summary>
public static class GalleryEdit
{
    /// <summary>GRT's gallery file icon size, written as a non-picture item's width and height.</summary>
    public const int FileIconSize = 128;

    /// <summary>GRT's "Add Pictures/Files": an empty tab titled "Pictures", not in the report.
    /// LoadDocument.AddAppendixTab gives it its index.</summary>
    public static XElement NewTab() => new("gallery",
        new XAttribute("hasfocus", "false"), new XAttribute("showinreport", "false"), new XAttribute("title", "Pictures"));

    /// <summary>GRT's Change Name/Description: the item's name (URL-escaped).</summary>
    public static XElement Rename(XElement tab, int item, string name) =>
        Edit(tab, t => At(t, item).SetAttributeValue("name", Uri.EscapeDataString(name)));

    /// <summary>GRT's Delete / Cut: the items at <paramref name="items"/> taken out.</summary>
    public static XElement Remove(XElement tab, IEnumerable<int> items) => Edit(tab, t =>
    {
        var remove = items.Distinct().Select(i => At(t, i)).ToList();
        foreach (var e in remove) e.Remove();
    });

    /// <summary>GRT's Add.. / Paste / drop: copies of <paramref name="items"/> after the last item.</summary>
    public static XElement Append(XElement tab, IEnumerable<XElement> items) =>
        Edit(tab, t => t.Add(items.Select(i => new XElement(i))));

    /// <summary>GMP's own: <paramref name="item"/> alone in a new Pictures/Files tab titled
    /// <paramref name="title"/>, last, as one undo step, so each save gets a tab of its own beside any earlier ones.
    /// False when the load is locked.</summary>
    public static bool AddPicturesTab(LoadDocument doc, string title, XElement item)
    {
        if (doc.Locked) return false;
        try
        {
            var tab = Append(NewTab(), [item]);
            tab.SetAttributeValue("title", title);
            doc.AddAppendixTab(tab);
            return true;
        }
        catch (InvalidOperationException) when (doc.Locked)
        {
            return false;
        }
    }

    /// <summary>GRT's Rotate: a copy of <paramref name="replacement"/> in the item's place.</summary>
    public static XElement Replace(XElement tab, int item, XElement replacement) =>
        Edit(tab, t => At(t, item).ReplaceWith(new XElement(replacement)));

    /// <summary>A copy of the item at <paramref name="item"/> as stored (for the clipboard).</summary>
    public static XElement Item(XElement tab, int item) => new(At(tab, item));

    /// <summary>GRT's picture item (UniversalGalleryFile XmlString): <paramref name="jpeg"/> holds JPEG data.</summary>
    public static XElement Picture(string name, int width, int height, byte[] jpeg) => new("picture",
        new XAttribute("name", Uri.EscapeDataString(name)), new XAttribute("type", "jpeg"),
        new XAttribute("width", width.ToString(CultureInfo.InvariantCulture)),
        new XAttribute("height", height.ToString(CultureInfo.InvariantCulture)),
        new XAttribute("data", Convert.ToBase64String(jpeg)));

    /// <summary>GRT's file item: no type, the icon's size, the file's bytes.</summary>
    public static XElement File(string name, byte[] data) => new("file",
        new XAttribute("name", Uri.EscapeDataString(name)),
        new XAttribute("width", FileIconSize.ToString(CultureInfo.InvariantCulture)),
        new XAttribute("height", FileIconSize.ToString(CultureInfo.InvariantCulture)),
        new XAttribute("data", Convert.ToBase64String(data)));

    static XElement Edit(XElement tab, Action<XElement> edit)
    {
        var copy = new XElement(tab);
        edit(copy);
        return copy;
    }

    static XElement At(XElement tab, int i) =>
        tab.Elements().ElementAtOrDefault(i) is { } e && i >= 0 ? e : throw new ArgumentOutOfRangeException(nameof(i), i, $"no gallery item at {i}");
}
