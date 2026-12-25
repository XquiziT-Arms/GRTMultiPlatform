// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>One open .grtload. Keeps GRT's XML as-is; an edit rewrites only the touched
/// &lt;input value&gt; (URL-encoded as GRT writes it), so everything the app does not
/// understand survives a save. Edits come from one (UI) thread; Snapshot() is safe to hand
/// to background work.</summary>
public sealed partial class LoadDocument
{
    /// <summary>Version attribute GRT writes on the root element: the last release, the one users run (GMP
    /// files said 2020.1892). Every save stamps it, as GRT stamps its own.</summary>
    public const string GrtVersion = "2021.2030-NIGHTLY";

    static int _lastHandle;
    readonly object _gate = new();
    const int UndoLimit = 100;
    readonly LinkedList<(List<XNode> Content, long Version)> _undo = new();   // newest last
    readonly Stack<(List<XNode> Content, long Version)> _redo = new();
    int _stepDepth;
    List<XNode>? _stepBefore;
    long _lastTabId;
    readonly Dictionary<long, XElement> _closed = new();   // tabs RemoveAppendixTab took out, by ID, for undo

    public LoadDocument(XDocument xml, string? path = null)
    {
        CheckLoad(xml);
        Xml = xml;
        Path = path;
        Xml.Changed += (_, _) => Interlocked.Increment(ref _xmlVersion);   // any change, through this class or not
    }

    // InvalidFields' answer and the XML change count it was made at (every field asks it on
    // each refresh, so a whole-load refresh was fields × inputs parses)
    long _xmlVersion;
    (long Version, (string Section, string Name)[] Fields)? _invalid;

    /// <summary>Stable id for the document's lifetime (IPC tabhandle).</summary>
    public int Handle { get; } = Interlocked.Increment(ref _lastHandle);
    public XDocument Xml { get; }
    public string? Path { get; internal set; }
    /// <summary>Unsaved changes: the load is not at the step it was saved (or opened) at, or it holds a change Undo
    /// can't take back (undoing back to the saved values clears it, as a later Redo sets it again).</summary>
    public bool Changed
    {
        get { lock (_gate) return _unsaved || _version != _savedVersion; }
        private set { lock (_gate) { _unsaved = value; if (!value) _savedVersion = _version; _stamp++; } }
    }

    // Which undo step the content is at: every recorded step gets a new number, Undo and Redo bring the step's back.
    // Changed compares it with the number saved; _unsaved marks a change outside undo (copy, restored fields, a note's text).
    long _version, _lastVersion, _savedVersion, _stepBeforeVersion;
    bool _unsaved;
    // Counts every change of the content or of _unsaved, so a save written off the UI thread can tell whether the
    // document changed while it was being written (MarkSaved).
    long _stamp;
    public bool Locked { get; set; }

    /// <summary>GRT's shown ladder curve, &lt;config name="CurveFocusIdx"&gt;: 0 the load, n step n−1. Missing or
    /// junk reads 0. Setting it is view state: it never marks the document changed nor raises ValueChanged, and a
    /// locked document keeps its value.</summary>
    public int CurveFocusIdx
    {
        get
        {
            lock (_gate)
                return int.TryParse((string?)Config("CurveFocusIdx")?.Attribute("value"), NumberStyles.None,
                    CultureInfo.InvariantCulture, out var n) ? n : 0;
        }
        set
        {
            lock (_gate)
            {
                if (Locked) return;
                var text = value.ToString(CultureInfo.InvariantCulture);
                if (Config("CurveFocusIdx") is { } e) e.SetAttributeValue("value", text);
                else Root.Add(new XElement("config", new XAttribute("name", "CurveFocusIdx"), new XAttribute("value", text),
                    new XAttribute("unit", ""), new XAttribute("type", "integer"),
                    new XAttribute("descr", "selected ladder curve for display")));
            }
        }
    }

    /// <summary>GMP's own data kept with the load that is not an edit (the load's BNP1 seed, <see cref="Bnp1LoadSeed"/>):
    /// set as <see cref="Set"/> sets an input, but with no undo step, without marking the document changed and without
    /// ValueChanged, so it never asks for a save or starts a compute; the next save writes it. False when the value was
    /// already there or the document is locked.</summary>
    internal bool SetQuiet(string section, string name, string value, string type)
    {
        lock (_gate)
        {
            if (Locked) return false;
            var encoded = Uri.EscapeDataString(value);
            var input = Input(section, name);
            if (input == null)
            {
                var sec = Section(section);
                if (sec == null) Root.Add(sec = new XElement(section));
                sec.Add(new XElement("input",
                    new XAttribute("name", name), new XAttribute("value", encoded),
                    new XAttribute("unit", ""), new XAttribute("type", type), new XAttribute("descr", "")));
            }
            else
            {
                if (SameValue((string?)input.Attribute("value"), value)) return false;
                input.SetAttributeValue("value", encoded);
            }
            return true;
        }
    }

    XElement? Config(string name) =>
        Root.Elements("config").FirstOrDefault(e => string.Equals((string?)e.Attribute("name"), name, StringComparison.OrdinalIgnoreCase));
    /// <summary>The file name without extension; for a load never saved its <see cref="Name"/>, else <see cref="NoName"/>.</summary>
    public string Caption => Path == null ? Name ?? NoName : System.IO.Path.GetFileNameWithoutExtension(Path);

    /// <summary>GRT's <c>App.kTextNoname</c>: the caption of a new load, in the GUI language (set by the app at start).</summary>
    public static string NoName { get; set; } = "noname";

    /// <summary>The name of a load not saved yet (a created copy); the file name takes over once saved.</summary>
    public string? Name { get; init; }

    /// <summary>GRT's File tab ▸ Create copy (with attachments): the load as a new unsaved document, the plain copy
    /// without the appendix, named <see cref="CopyName"/> of the file name (or of this copy's name), the number
    /// counted past files in the source's folder and the <paramref name="open"/> loads. Changed, so closing it asks
    /// to save.</summary>
    public LoadDocument CreateCopy(bool withAppendix, IEnumerable<LoadDocument>? open = null)
    {
        var xml = Snapshot();
        if (!withAppendix) xml.Root!.Element("InnerBallistikInput")!.Elements("appendix").Remove();
        var dir = System.IO.Path.GetDirectoryName(Path ?? CopyPath);
        if (string.IsNullOrEmpty(dir)) dir = null;
        var others = open?.ToList() ?? [];
        string? Target(string name) => dir == null ? null : System.IO.Path.Combine(dir, name + GrtLoadFile.ExtensionOf(Path));
        bool Taken(string name) => Target(name) is { } t
            ? File.Exists(t) || others.Any(d => string.Equals(d.Path ?? d.CopyPath, t, StringComparison.OrdinalIgnoreCase))
            : others.Any(d => d.Path == null && d.CopyPath == null && d.Name == name);
        var copyName = CopyName(Path != null ? System.IO.Path.GetFileNameWithoutExtension(Path) : Name, Taken);
        var copy = new LoadDocument(xml) { Name = copyName, CopyPath = Target(copyName) };
        copy.Changed = true;
        return copy;
    }

    /// <summary>Where an unsaved copy will be saved, next to its source; null for a copy
    /// of a load never saved. <see cref="Path"/> stays null until it is saved.</summary>
    public string? CopyPath { get; init; }

    /// <summary>GRT's copy name: <paramref name="name"/> without '*' (blank → <see cref="NoName"/>), its trailing "(n)" counted
    /// up, else " (1)" appended; counted on past names <paramref name="taken"/> says are used.</summary>
    public static string CopyName(string? name, Func<string, bool>? taken = null)
    {
        var s = (name ?? "").Replace("*", "").Trim();
        if (s.Length == 0) s = NoName;
        var m = CopyNumber().Match(s);
        long next = 1;
        var stem = s + " ";
        if (m.Success && long.TryParse(m.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            (stem, next) = (m.Groups[1].Value, n + 1);
        string Candidate() => $"{stem}({next.ToString(CultureInfo.InvariantCulture)})";
        while (taken?.Invoke(Candidate()) == true) next++;
        return Candidate();
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^(.*)\((\d+)\)$")]
    private static partial System.Text.RegularExpressions.Regex CopyNumber();

    /// <summary>Raised after a value really changed: (document, section, name).</summary>
    public event Action<LoadDocument, string, string>? ValueChanged;

    public static LoadDocument CreateEmpty() => new(new XDocument(
        new XDeclaration("1.0", "UTF-8", "yes"),
        new XElement("GordonsReloadingTool", new XAttribute("version", GrtVersion),
            new XElement("InnerBallistikInput",
                new XElement("title"), new XElement("caliber"), new XElement("gun"),
                new XElement("projectile"), new XElement("propellant")))));

    /// <summary>A new load tab (Ctrl+N, File > New): empty, but with a tester's ladder defaults of one step and a
    /// 0.3 gr step size, and a powder temperature of 70 °F (21.1 °C), the standard GRT's own loads use.</summary>
    public static LoadDocument CreateNew()
    {
        var doc = CreateEmpty();
        doc.Root.Element("propellant")!.Add(
            NewInput("pt", Format((70 - 32) / 1.8), "Cel"),
            NewInput("laddercnt", "1", ""),
            NewInput("laddermc", Format(0.3 * Engine.Units.Grain * 1000), "g"));
        return doc;
    }

    static XElement NewInput(string name, string value, string unit) =>   // descr: saving fills it (LoadDescriptions)
        new("input", new XAttribute("name", name), new XAttribute("value", value),
            new XAttribute("unit", unit), new XAttribute("type", "decimal"), new XAttribute("descr", ""));

    XElement Root => Xml.Root!.Element("InnerBallistikInput")!;

    XElement? Section(string section) =>
        Root.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(section, StringComparison.OrdinalIgnoreCase));

    XElement? Input(string section, string name) =>
        Section(section)?.Elements("input")
            .FirstOrDefault(e => string.Equals((string?)e.Attribute("name"), name, StringComparison.OrdinalIgnoreCase));

    static XElement? Var(XElement? section, string name) =>
        section?.Elements("var")
            .FirstOrDefault(e => string.Equals((string?)e.Attribute("name"), name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Decoded value, or null when the input is missing.</summary>
    public string? Get(string section, string name)
    {
        lock (_gate)
        {
            var v = (string?)Input(section, name)?.Attribute("value");
            return v == null ? null : JsonEscapes.Decode(Uri.UnescapeDataString(v));
        }
    }

    /// <summary>Number as GRT reads it (REALbasic Val: leading numeric prefix, else 0).</summary>
    public double GetNumber(string section, string name) => GrtLoad.Val(Get(section, name) ?? "");

    /// <summary>Decoded value of a &lt;var&gt; (GRT's file-level data, e.g. caliberfile/ciptype), or null when missing.</summary>
    public string? GetVar(string section, string name)
    {
        lock (_gate)
        {
            var v = (string?)Var(Section(section), name)?.Attribute("value");
            return v == null ? null : JsonEscapes.Decode(Uri.UnescapeDataString(v));
        }
    }

    /// <summary>The input's unit attribute as stored ("mm", "g", "grain"…), or null when the input is missing.</summary>
    public string? UnitOf(string section, string name)
    {
        lock (_gate) return (string?)Input(section, name)?.Attribute("unit");
    }

    /// <summary>Sets a value. A missing input is added with <paramref name="unit"/> and
    /// <paramref name="type"/>; an existing one keeps its unit, type and descr.</summary>
    public void Set(string section, string name, string value, string unit = "", string type = "string")
    {
        lock (_gate)
        {
            if (Locked) throw new InvalidOperationException($"document {Handle} is locked");
            var encoded = Uri.EscapeDataString(value);
            var input = Input(section, name);
            if (input == null)
            {
                Record();
                var sec = Section(section);
                if (sec == null) Root.Add(sec = new XElement(section));
                sec.Add(new XElement("input",
                    new XAttribute("name", name), new XAttribute("value", encoded),
                    new XAttribute("unit", unit), new XAttribute("type", type), new XAttribute("descr", "")));
            }
            else
            {
                if (SameValue((string?)input.Attribute("value"), value)) return;
                Record();
                input.SetAttributeValue("value", encoded);
            }
        }
        ValueChanged?.Invoke(this, section, name);
    }

    /// <summary>True when the stored raw attribute decodes to <paramref name="value"/>. Compares decoded values, as GRT's
    /// own files are not always encoded the way Uri.EscapeDataString would ("Piezo CIP" with a raw space, "~" as %7E),
    /// so an unchanged value must not mark the document Changed or rewrite its bytes.</summary>
    static bool SameValue(string? raw, string value) => raw != null && JsonEscapes.Decode(Uri.UnescapeDataString(raw)) == value;

    public void SetNumber(string section, string name, double value, string unit = "") =>
        Set(section, name, Format(value), unit, "decimal");

    /// <summary>W.caselenL2 in m (the neck's start from the case head): the load's caselenL2 input, else the caliber
    /// file's L2 (mm). No .grtload GRT writes has the input, so GRT likely takes L2.</summary>
    public double CaselenL2() =>
        GetNumber("caliber", "caselenL2") is var mm and not 0 ? mm / 1000 : GrtLoad.Val(GetVar("caliberfile", "L2") ?? "") / 1000;

    /// <summary>Sets a &lt;var&gt; (e.g. caliberfile/c_Z), adding the section or the var when missing.</summary>
    public void SetVar(string section, string name, string value)
    {
        lock (_gate)
        {
            if (Locked) throw new InvalidOperationException($"document {Handle} is locked");
            var encoded = Uri.EscapeDataString(value);
            var sec = Section(section);
            var v = Var(sec, name);
            if (v != null && SameValue((string?)v.Attribute("value"), value)) return;
            Record();
            if (sec == null) Root.Add(sec = new XElement(section));
            if (v == null) sec.Add(new XElement("var", new XAttribute("name", name), new XAttribute("value", encoded)));
            else v.SetAttributeValue("value", encoded);
        }
        ValueChanged?.Invoke(this, section, name);
    }

    /// <summary>Replaces the section named like <paramref name="section"/> (any case) with a copy of it, or adds
    /// one. For content that has no inputs, such as GRT's caliberfile. Raises ValueChanged(document, section, "").</summary>
    public void ReplaceSection(XElement section)
    {
        var name = section.Name.LocalName;
        lock (_gate)
        {
            if (Locked) throw new InvalidOperationException($"document {Handle} is locked");
            var copy = new XElement(section);
            var old = Section(name);
            if (old != null && XNode.DeepEquals(old, copy)) return;
            Record();
            if (old == null) Root.Add(copy);
            else old.ReplaceWith(copy);
        }
        ValueChanged?.Invoke(this, name, "");
    }

    /// <summary>Replaces the element named like <paramref name="element"/> (any case) inside <paramref name="section"/>
    /// with a copy of it, or adds one (and the section when missing). For content inside a section that is not an
    /// input, such as the gun's leakagegroup. Raises ValueChanged(document, section, element name).</summary>
    public void SetElement(string section, XElement element)
    {
        var name = element.Name.LocalName;
        lock (_gate)
        {
            if (Locked) throw new InvalidOperationException($"document {Handle} is locked");
            var copy = new XElement(element);
            var old = Child(Section(section), name);
            if (old != null && XNode.DeepEquals(old, copy)) return;
            Record();
            var sec = Section(section);
            if (sec == null) Root.Add(sec = new XElement(section));
            if (old == null) sec.Add(copy);
            else old.ReplaceWith(copy);
        }
        ValueChanged?.Invoke(this, section, name);
    }

    /// <summary>Replaces the appendix child at <paramref name="position"/> (its order among the appendix's children;
    /// tabs can share an index) with a copy of <paramref name="tab"/>, as one undo step. Unchanged content writes
    /// nothing. Raises ValueChanged(document, "appendix", "").</summary>
    public void SetAppendixTab(int position, XElement tab)
    {
        lock (_gate)
        {
            if (Locked) throw new InvalidOperationException($"document {Handle} is locked");
            var old = AppendixChild(position);
            var copy = Tagged(new XElement(tab), IdOf(old));
            if (XNode.DeepEquals(old, copy)) return;
            Record();
            old.ReplaceWith(copy);
            // Undo puts back only such a tab's attributes, its content (a note's text) stays as it is now
            if (!IsFull(old) && !XNode.DeepEquals(new XElement("c", old.Nodes()), new XElement("c", copy.Nodes()))) { _unsaved = true; _stamp++; }
        }
        ValueChanged?.Invoke(this, "appendix", "");
    }

    /// <summary>GRT's "Show in report" box on the tab at <paramref name="position"/>: writes showinreport="true" or
    /// "false" and keeps the rest of the tab, as <see cref="SetAppendixTab"/> (one undo step; the same value writes
    /// nothing).</summary>
    public void SetShowInReport(int position, bool show)
    {
        XElement tab;
        lock (_gate) tab = new XElement(AppendixChild(position));
        tab.SetAttributeValue("showinreport", show ? "true" : "false");
        SetAppendixTab(position, tab);
    }

    /// <summary>A note tab's text (GRT's text="…", URI-escaped): writes it and keeps the rest of the tab, as
    /// <see cref="SetAppendixTab"/> (one undo step; the same text writes nothing).</summary>
    public void SetNoteText(int position, string text)
    {
        XElement tab;
        lock (_gate) tab = new XElement(AppendixChild(position));
        tab.SetAttributeValue("text", Uri.EscapeDataString(text));
        SetAppendixTab(position, tab);
    }

    /// <summary>Copies of the appendix's children in file order, each with its hidden ID.</summary>
    internal IReadOnlyList<(XElement Tab, long Id)> AppendixChildren()
    {
        lock (_gate) return Section("appendix")?.Elements().Select(e => (new XElement(e), IdOf(e))).ToList() ?? [];
    }

    /// <summary>Edits view state in the live appendix (a trace's overlayidx): no undo step, no ValueChanged.
    /// When <paramref name="edit"/> returns true and <paramref name="markChanged"/> is set the document is marked changed.
    /// A locked document, or one without an appendix, is left alone.</summary>
    internal void EditAppendixView(Func<XElement, bool> edit, bool markChanged)
    {
        lock (_gate)
        {
            if (!Locked && Section("appendix") is { } a && edit(a) && markChanged) Changed = true;
        }
    }

    /// <summary>Whether an appendix child has hidden ID <paramref name="id"/>; copies nothing.</summary>
    internal bool HasAppendixChild(long id)
    {
        lock (_gate) return Section("appendix")?.Elements().Any(e => IdOf(e) == id) ?? false;
    }

    /// <summary>Takes the appendix child at <paramref name="position"/> out, as one undo step (Undo puts it back in
    /// full, in its place). The other tabs keep their index. Raises ValueChanged(document, "appendix", "").</summary>
    public void RemoveAppendixTab(int position)
    {
        lock (_gate)
        {
            if (Locked) throw new InvalidOperationException($"document {Handle} is locked");
            var old = AppendixChild(position);
            var id = IdOf(old);
            Record();
            old.Remove();
            _closed[id] = old;   // detached, it keeps its annotation
        }
        ValueChanged?.Invoke(this, "appendix", "");
    }

    /// <summary>Drag a tab along the row: the tab at place <paramref name="from"/> in the row (index order, as
    /// <see cref="LoadAppendix.Read"/>) goes to place <paramref name="to"/>, and every tab's index is renumbered 1..n in
    /// the new row order, as GRT renumbers after a tab change. The file order stays. One undo
    /// step; the same place writes nothing. Raises ValueChanged(document, "appendix", "").</summary>
    public void MoveAppendixTab(int from, int to)
    {
        lock (_gate)
        {
            if (Locked) throw new InvalidOperationException($"document {Handle} is locked");
            var row = Section("appendix")?.Elements().OrderBy(LoadAppendix.IndexOf).ToList() ?? [];
            if (from < 0 || from >= row.Count) throw new ArgumentOutOfRangeException(nameof(from), from, "no appendix tab there");
            if (to < 0 || to >= row.Count) throw new ArgumentOutOfRangeException(nameof(to), to, "no appendix tab there");
            if (from == to) return;
            var tab = row[from];
            row.RemoveAt(from);
            row.Insert(to, tab);
            Record();
            for (var i = 0; i < row.Count; i++)
            {
                var index = (i + 1).ToString(CultureInfo.InvariantCulture);
                if (row[i].Attribute("index") is { } a) a.Value = index;
                else row[i].ReplaceAttributes(new XAttribute("index", index), row[i].Attributes().ToList());
            }
        }
        ValueChanged?.Invoke(this, "appendix", "");
    }

    /// <summary>Appends a copy of <paramref name="tab"/> as the appendix's last child, as one undo step, with
    /// <c>index</c> as its first attribute: the highest numeric index + 1, or 1 when none is a number. Creates the
    /// appendix when the load has none. Returns the new tab's hidden ID. Raises ValueChanged(document, "appendix", "").</summary>
    public long AddAppendixTab(XElement tab)
    {
        long id;
        lock (_gate)
        {
            if (Locked) throw new InvalidOperationException($"document {Handle} is locked");
            var appendix = Section("appendix");
            if (appendix == null)
            {
                // before Record, so the step holds an empty appendix and its undo drops the new tab; a step opened
                // earlier had no appendix either
                appendix = new XElement("appendix");
                Root.Add(appendix);
                _stepBefore?.Add(new XElement("appendix"));
            }
            var index = appendix.Elements()
                .Select(e => int.TryParse((string?)e.Attribute("index"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : (int?)null)
                .Max() is { } max ? max + 1 : 1;
            var copy = new XElement(tab);
            copy.ReplaceAttributes(new XAttribute("index", index.ToString(CultureInfo.InvariantCulture)),
                copy.Attributes().Where(a => a.Name.LocalName != "index").ToList());
            Record();
            id = IdOf(copy);
            appendix.Add(copy);
        }
        ValueChanged?.Invoke(this, "appendix", "");
        return id;
    }

    XElement AppendixChild(int position) =>
        (position < 0 ? null : Section("appendix")?.Elements().ElementAtOrDefault(position))
        ?? throw new ArgumentOutOfRangeException(nameof(position), position, "no appendix tab there");

    // An appendix child's hidden ID, an annotation: XElement copies don't carry annotations and files never hold
    // them. A child without one gets the next. Under _gate.
    sealed record TabId(long Value);

    long IdOf(XElement e)
    {
        if (e.Annotation<TabId>() is { } id) return id.Value;
        Tagged(e, ++_lastTabId);
        return _lastTabId;
    }

    static XElement Tagged(XElement e, long id)
    {
        e.RemoveAnnotations<TabId>();
        e.AddAnnotation(new TabId(id));
        return e;
    }

    /// <summary>Removes the element <paramref name="name"/> (any case) from <paramref name="section"/> as one undo
    /// step; nothing happens when there is none.</summary>
    public void RemoveElement(string section, string name)
    {
        lock (_gate)
        {
            if (Locked) throw new InvalidOperationException($"document {Handle} is locked");
            var old = Child(Section(section), name);
            if (old == null) return;
            Record();
            old.Remove();
        }
        ValueChanged?.Invoke(this, section, name);
    }

    /// <summary>Removes the input <paramref name="name"/> (any case) from <paramref name="section"/> as one undo
    /// step; nothing happens when there is none. Raises ValueChanged(document, section, name).</summary>
    public void RemoveInput(string section, string name)
    {
        lock (_gate)
        {
            if (Locked) throw new InvalidOperationException($"document {Handle} is locked");
            var old = Input(section, name);
            if (old == null) return;
            Record();
            old.Remove();
        }
        ValueChanged?.Invoke(this, section, name);
    }

    static XElement? Child(XElement? section, string name) =>
        section?.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>GRT's undo (InnerBallistikData.mundo): groups the writes made until the result is disposed into one
    /// step. Steps nest; only the outermost counts. A write outside any step is a step by itself.</summary>
    public IDisposable UndoStep()
    {
        lock (_gate) _stepDepth++;
        return new StepEnd(this);
    }

    sealed class StepEnd(LoadDocument doc) : IDisposable
    {
        bool _done;
        public void Dispose()
        {
            if (_done) return;
            _done = true;
            lock (doc._gate)
            {
                if (--doc._stepDepth > 0 || doc._stepBefore == null) return;
                doc.PushUndo((doc._stepBefore, doc._stepBeforeVersion));
                doc._redo.Clear();
                doc._stepBefore = null;
            }
        }
    }

    public bool CanUndo { get { lock (_gate) return !Locked && _undo.Count > 0; } }
    public bool CanRedo { get { lock (_gate) return !Locked && _redo.Count > 0; } }

    /// <summary>Restores the load as it was before the last step. View state (&lt;config&gt) stays as it is now; the appendix's tabs other than Measurement come back as they are now, or as they were when closed.
    /// Changed unless that is the step the load was saved at; raises ValueChanged(document, "", "").</summary>
    public void Undo()
    {
        lock (_gate)
        {
            if (Locked || _undo.Count == 0) return;
            _redo.Push((Content(), _version));
            var (content, version) = _undo.Last!.Value;
            Restore(content);
            _version = version;
            _stamp++;
            _undo.RemoveLast();
        }
        ValueChanged?.Invoke(this, "", "");
    }

    /// <summary>Puts back the step the last Undo took back; as Undo otherwise.</summary>
    public void Redo()
    {
        lock (_gate)
        {
            if (Locked || _redo.Count == 0) return;
            PushUndo((Content(), _version));
            var (content, version) = _redo.Pop();
            Restore(content);
            _version = version;
            _stamp++;
        }
        ValueChanged?.Invoke(this, "", "");
    }

    // Under _gate, right before a write's first real change: the content becomes a new step.
    void Record()
    {
        if (_stepDepth > 0)
        {
            if (_stepBefore != null) return;
            _stepBefore = Content();
            _stepBeforeVersion = _version;
        }
        else
        {
            PushUndo((Content(), _version));
            _redo.Clear();
        }
        _version = ++_lastVersion;
        _stamp++;
    }

    void PushUndo((List<XNode> Content, long Version) content)
    {
        _undo.AddLast(content);
        if (_undo.Count > UndoLimit) _undo.RemoveFirst();
    }

    // Every child node (sections and the whitespace between them, so a save after undo writes the file as it was).
    // A kept element is captured as a stub (see Capture): a large appendix is not copied per step.
    List<XNode> Content() => Root.Nodes().Select(n => n is XElement e && IsKept(e) ? Capture(e) : Copy(n)).ToList();

    static XNode Copy(XNode n) => n switch
    {
        XElement e => new XElement(e),
        XCData c => new XCData(c),
        XText t => new XText(t),
        XComment c => new XComment(c),
        XProcessingInstruction i => new XProcessingInstruction(i),
        _ => throw new NotSupportedException(n.GetType().Name),   // an element holds no other node kinds
    };

    // A kept element's name and attributes. For the appendix also its children, each with its hidden ID: Measurement,
    // gallery and shot group tabs (which the app edits) in full, other tabs as name-and-attribute stubs. A copied gallery shares
    // its picture data strings with the tab, so a step costs the elements, not the pictures.
    XElement Capture(XElement e)
    {
        var stub = new XElement(e.Name, e.Attributes());
        if (e.Name.LocalName == "appendix")
            stub.Add(e.Nodes().Select(n => n is XElement t
                ? Tagged(IsFull(t) ? new XElement(t) : new XElement(t.Name, t.Attributes()), IdOf(t))
                : Copy(n)));
        return stub;
    }

    static bool IsFull(XElement e) => e.Name.LocalName.ToLowerInvariant() is "measurement" or "gallery" or "shotgroup";

    // The captured appendix's nodes in order. A Measurement, gallery or shot group tab comes from the capture; another tab is the current tab
    // with the captured ID, or the copy RemoveAppendixTab kept when it has been closed since, with the captured
    // attributes (Show in report). A current tab whose ID is not in the capture was added after the step and is dropped;
    // it is kept like a closed tab, so a Redo of its add brings back its content (a note's text) and not only a stub.
    XElement Rebuild(XElement captured, XElement now)
    {
        var current = now.Elements().ToDictionary(IdOf);
        var appendix = new XElement(now.Name, now.Attributes());
        var ids = captured.Elements().Select(t => t.Annotation<TabId>()!.Value).ToHashSet();
        foreach (var (id, tab) in current)
            if (!ids.Contains(id)) _closed[id] = tab;   // detached by the caller's ReplaceNodes, it keeps its annotation
        foreach (var n in captured.Nodes())
        {
            if (n is not XElement t)
            {
                appendix.Add(Copy(n));
                continue;
            }
            var id = t.Annotation<TabId>()!.Value;
            var source = IsFull(t) ? t : current.GetValueOrDefault(id) ?? _closed.GetValueOrDefault(id);
            if (source == null) continue;
            var tab = new XElement(source);
            if (!IsFull(t)) tab.ReplaceAttributes(t.Attributes());
            appendix.Add(Tagged(tab, id));
        }
        return appendix;
    }

    // Kept as they are now through undo: view state (<config>) and the content of the appendix's tabs other than
    // Measurement and gallery, of which the app edits only the attributes. Those two are edited, so undo restores them.
    static bool IsKept(XElement e) => e.Name.LocalName is "config" or "appendix";

    static string Key(XElement e) => e.Name.LocalName + "/" + ((string?)e.Attribute("name"))?.ToLowerInvariant();

    // The captured nodes in their order, each kept stub swapped for the current element with that key (the appendix
    // rebuilt by Rebuild); a current kept element the capture lacks is appended, a stub with no current element is
    // dropped. The captured nodes go in as they are: the caller drops the capture right after.
    void Restore(List<XNode> content)
    {
        var kept = Root.Elements().Where(IsKept).ToList();
        var used = new HashSet<XElement>();
        var restored = new List<XNode>();
        foreach (var n in content)
        {
            if (n is not XElement e || !IsKept(e)) { restored.Add(n); continue; }
            if (kept.FirstOrDefault(k => !used.Contains(k) && Key(k) == Key(e)) is not { } now) continue;
            used.Add(now);
            restored.Add(e.Name.LocalName == "appendix" ? Rebuild(e, now) : new XElement(now));
        }
        // an appendix through Capture / Rebuild so its tabs keep their IDs
        restored.AddRange(kept.Where(k => !used.Contains(k)).Select(k => k.Name.LocalName == "appendix" ? Rebuild(Capture(k), k) : new XElement(k)));
        Root.ReplaceNodes(restored);
    }

    /// <summary>Invariant '.', shortest form that reads back to the same double.</summary>
    public static string Format(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Inputs typed "decimal" whose value is not a plain number ("Infinity" and "NaN" parse, but GRT reads them as 0).
    /// Worked out again only after the XML changed.</summary>
    public IReadOnlyList<(string Section, string Name)> InvalidFields()
    {
        lock (_gate)
        {
            long version = Interlocked.Read(ref _xmlVersion);
            if (_invalid is { } cached && cached.Version == version) return cached.Fields;
            var fields = Root.Elements().SelectMany(s => s.Elements("input")
                    .Where(i => (string?)i.Attribute("type") == "decimal"
                        && !(double.TryParse(Uri.UnescapeDataString((string?)i.Attribute("value") ?? ""),
                            NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)))
                    .Select(i => (s.Name.LocalName, (string?)i.Attribute("name") ?? "")))
                .ToArray();
            _invalid = (version, fields);
            return fields;
        }
    }

    /// <summary>Deep copy of the XML, safe to read on another thread.</summary>
    public XDocument Snapshot()
    {
        lock (_gate) return new XDocument(Xml);
    }

    public (Work W, Propellant P) ToEngineInputs() => GrtLoad.Parse(Snapshot());

    static void CheckLoad(XDocument xml)
    {
        if (xml.Root?.Element("InnerBallistikInput") == null)
            throw new FormatException("not a .grtload: no InnerBallistikInput element");
    }

    /// <summary>Takes the saved file's content as the whole document (GrtLoadFile.Reload): not changed, nothing to
    /// undo or redo. Raises ValueChanged(document, "", "").</summary>
    internal void Revert(XDocument saved)
    {
        CheckLoad(saved);
        lock (_gate)
        {
            if (Locked) throw new InvalidOperationException($"document {Handle} is locked");
            Xml.ReplaceNodes(saved.Nodes());
            _undo.Clear();
            _redo.Clear();
            _closed.Clear();
            _stepBefore = null;
            Changed = false;
        }
        ValueChanged?.Invoke(this, "", "");
    }

    IReadOnlyList<string> _restored = [];

    /// <summary>The labels of the GMP fields the last open or reload put back from the "GMP fields" note because the
    /// file had lost them (GRT saved it; <see cref="GmpFields"/>), once: the next call returns none.</summary>
    public IReadOnlyList<string> TakeRestoredFields()
    {
        lock (_gate)
        {
            var r = _restored;
            _restored = [];
            return r;
        }
    }

    /// <summary>Fields put back on open: the document then differs from its file, so it is Changed (nothing to undo).</summary>
    /// <summary>A load made from another program's file (a QuickLOAD load): unsaved, so closing it asks to save.</summary>
    internal void MarkImported() => Changed = true;

    internal void MarkRestored(IReadOnlyList<string> fields)
    {
        if (fields.Count == 0) return;
        lock (_gate) { _restored = fields; Changed = true; }
    }

    internal void MarkSaved(string path)
    {
        lock (_gate) { Path = path; Changed = false; }
    }

    /// <summary>A copy of the content with the step it is at, for a save written off the UI thread
    /// (<see cref="GrtLoadFile.SaveAsync"/>).</summary>
    internal (XDocument Xml, long Version, long Stamp) SnapshotForSave()
    {
        lock (_gate) return (new XDocument(Xml), _version, _stamp);
    }

    /// <summary>After a save of <see cref="SnapshotForSave"/>'s copy: an edit made while the file was written stays
    /// unsaved. Undoing back to the saved step reads as saved again; a change outside undo keeps the
    /// document Changed.</summary>
    internal void MarkSaved(string path, long version, long stamp)
    {
        lock (_gate)
        {
            Path = path;
            if (stamp == _stamp) Changed = false;
            else _savedVersion = version;
        }
    }
}
