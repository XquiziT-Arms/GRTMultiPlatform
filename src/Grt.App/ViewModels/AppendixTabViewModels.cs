// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using Grt.App.Services;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>One appendix tab after Results. Every tab writes its "Show in report" box; the Measurement, Gallery and
/// Shot group tabs write their content.</summary>
public abstract class AppendixTabViewModel : ObservableObject
{
    readonly LoadDocument _document;
    protected LoadDocument Document => _document;

    protected AppendixTabViewModel(AppendixTab tab, string iconKey, LoadDocument doc)
    {
        Tab = tab;
        IconKey = iconKey;
        _document = doc;
    }

    public AppendixTab Tab { get; private set; }
    /// <summary>The tab's hidden ID: the view model stays with its tab through closes, adds and undo.</summary>
    public long Id => Tab.Id;
    public string Title => Tab.Title;
    public string ShortTitle => Shorten(Tab.Title);
    /// <summary>GRT's "Show in report" box: a change is one undo step. Refused while the document is locked or
    /// the tab is closed; the box then shows the stored value again.</summary>
    public bool ShowInReport
    {
        get => Tab.ShowInReport;
        set
        {
            if (value != Tab.ShowInReport) Write(position => _document.SetShowInReport(position, value));
            OnPropertyChanged();
        }
    }
    public bool HasFocus => Tab.HasFocus;
    /// <summary>Resource key of the tab's icon in Themes/Icons.axaml.</summary>
    public string IconKey { get; }

    /// <summary>The title box: a change is written as one undo step (an empty title reads back as the tab's kind,
    /// as GRT reads it). Refused while the document is locked; the tab keeps its title.</summary>
    public virtual void CommitTitle(string title)
    {
        if (title != Title && Element() is { } e) Write(position => _document.SetAppendixTab(position, NoteEdit.SetTitle(e, title)));
    }

    /// <summary>The tab as read again after an appendix change (its Position can move, its title change).</summary>
    public virtual void Update(AppendixTab tab) => SetTab(tab);

    /// <summary>One write of this tab at its live position (one undo step), then the tab read again. Refused while
    /// the document is locked or the tab is closed; the tab then shows the stored value again.</summary>
    protected void Write(Action<int> write)
    {
        if (_document.Locked || LoadAppendix.Find(_document, Id) is not { } live) return;
        try
        {
            write(live.Position);
        }
        catch (InvalidOperationException) when (_document.Locked)
        {
        }
        if (LoadAppendix.Find(_document, Id) is { } now) Update(LoadAppendix.Parse(now.Tab) with { Position = now.Position, Id = Id });
    }

    /// <summary>A copy of this tab's stored element, or null when it is closed.</summary>
    protected System.Xml.Linq.XElement? Element() => LoadAppendix.Find(_document, Id)?.Tab;

    protected void SetTab(AppendixTab tab)
    {
        Tab = tab;
        OnPropertyChanged(nameof(Tab));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(ShortTitle));
        OnPropertyChanged(nameof(ShowInReport));
        OnPropertyChanged(nameof(HasFocus));
    }

    /// <summary>GRT's tab header: up to 5 characters as is, else the first 4 and "..". GRT cuts by pixel width
    /// ("Imp.."); this cuts by characters ("Impo..").</summary>
    public static string Shorten(string title)
    {
        var t = title.Trim();
        return t.Length <= 5 ? t : t[..4].TrimEnd() + "..";
    }

    public static AppendixTabViewModel For(AppendixTab tab, LoadDocument doc, Func<UnitSet> units, IDialogs dialogs,
        MeasurementClipboard? clipboard = null, ShotGroupPrefs? shotGroups = null, Action<UnitSet>? setUnits = null,
        Func<Settings>? settings = null, Func<bool>? isOpen = null) => tab switch
    {
        NoteTab n => new NoteTabViewModel(n, doc),
        MeasurementTab m => new MeasurementTabViewModel(doc, m, units, dialogs, clipboard, setUnits, settings, isOpen),
        GalleryTab g => new GalleryTabViewModel(g, doc, dialogs),
        ShotGroupTab s => new ShotGroupTabViewModel(s, doc, units, dialogs, shotGroups),
        _ => new PlaceholderTabViewModel(tab, doc, "IconFile", Strings.Get("Appendix_Unknown")),
    };
}

/// <summary>GRT's note: an editable title and plain text. Both are written when the box is left (the title also on
/// Enter), each as one undo step; GRT writes on every keystroke.</summary>
public sealed class NoteTabViewModel : AppendixTabViewModel
{
    public NoteTabViewModel(NoteTab tab, LoadDocument doc) : base(tab, "IconNote", doc) => Text = Lines(tab.Text);

    /// <summary>The stored text with "\n" line breaks (the file has CRLF).</summary>
    public string Text { get; private set; }

    public override void Update(AppendixTab tab)
    {
        SetTab(tab);
        if (tab is NoteTab n && Lines(n.Text) != Text)
        {
            Text = Lines(n.Text);
            OnPropertyChanged(nameof(Text));
        }
    }

    /// <summary>The text box's text: a change is written with CRLF line breaks, as GRT saves it.</summary>
    public void CommitText(string text)
    {
        if (Lines(text) != Text) Write(position => Document.SetNoteText(position, NoteEdit.FileText(text)));
    }

    internal static string Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');
}

/// <summary>A tab not known: its title and why it's empty.</summary>
public sealed class PlaceholderTabViewModel(AppendixTab tab, LoadDocument doc, string iconKey, string message)
    : AppendixTabViewModel(tab, iconKey, doc)
{
    public string Message { get; } = message;
}
