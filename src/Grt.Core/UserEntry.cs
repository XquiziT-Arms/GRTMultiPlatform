// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core;

/// <summary>One entry of a GRT user file:
/// (name, value) pairs in file order. Values stay URL-encoded exactly as read, so an untouched field and any
/// field this code does not know are written back byte for byte. Immutable; With returns a copy.
/// An entry can hold nested entries after its fields, as GRT nests a user picture in a propellant
/// (&lt;imagefile&gt;, &lt;imagedetailfile&gt); a child's tag has the "file" suffix left off.</summary>
public sealed class UserEntry
{
    readonly (string Name, string Raw)[] _fields;
    readonly (string Tag, UserEntry Entry)[] _children;

    UserEntry((string Name, string Raw)[] fields, (string Tag, UserEntry Entry)[]? children = null)
    {
        _fields = fields;
        _children = children ?? [];
    }

    public static UserEntry FromRaw(IEnumerable<(string Name, string Raw)> fields,
        IEnumerable<(string Tag, UserEntry Entry)>? children = null) => new(fields.ToArray(), children?.ToArray());

    /// <summary>Encodes each value as GRT does (Uri.EscapeDataString).</summary>
    public static UserEntry FromValues(IEnumerable<(string Name, string Value)> fields) =>
        new(fields.Select(f => (f.Name, Uri.EscapeDataString(f.Value))).ToArray());

    public IReadOnlyList<(string Name, string Raw)> Fields => _fields;
    public IReadOnlyList<(string Tag, UserEntry Entry)> Children => _children;

    /// <summary>The first nested entry with this tag, or null.</summary>
    public UserEntry? Child(string tag) =>
        _children.FirstOrDefault(c => c.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase)).Entry;

    /// <summary>Replaces the nested entry with this tag in place, appends it when missing, or removes it when
    /// child is null.</summary>
    public UserEntry WithChild(string tag, UserEntry? child)
    {
        var i = Array.FindIndex(_children, c => c.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase));
        if (i < 0 && child is null) return this;
        var children = _children.ToList();
        if (child is null) children.RemoveAt(i);
        else if (i >= 0) children[i] = (children[i].Tag, child);
        else children.Add((tag, child));
        return new(_fields, children.ToArray());
    }
    public IEnumerable<string> Names => _fields.Select(f => f.Name);
    public bool Has(string name) => Index(name) >= 0;

    /// <summary>The decoded value (JSON escapes too, JsonEscapes), or "" when the field is missing.</summary>
    public string Get(string name)
    {
        var i = Index(name);
        return i < 0 ? "" : JsonEscapes.Decode(Uri.UnescapeDataString(_fields[i].Raw));
    }

    /// <summary>Sets a field in place, or appends it when missing. An unchanged value returns this entry, raw
    /// text untouched.</summary>
    public UserEntry With(string name, string value)
    {
        var i = Index(name);
        if (i >= 0 && Get(name) == value) return this;
        var fields = _fields.ToList();
        var raw = Uri.EscapeDataString(value);
        if (i >= 0) fields[i] = (fields[i].Name, raw);
        else fields.Add((name, raw));
        return new(fields.ToArray(), _children);
    }

    /// <summary>Same fields, same order, same raw text, and the same nested entries.</summary>
    public bool SameAs(UserEntry other) =>
        _fields.SequenceEqual(other._fields) && _children.Length == other._children.Length
        && _children.Zip(other._children).All(p => p.First.Tag == p.Second.Tag && p.First.Entry.SameAs(p.Second.Entry));

    int Index(string name) => Array.FindIndex(_fields, f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}
