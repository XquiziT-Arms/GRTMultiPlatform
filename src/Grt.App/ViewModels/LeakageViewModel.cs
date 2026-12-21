// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Collections.ObjectModel;
using System.Globalization;
using System.Xml.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Fields;
using Grt.App.Services;
using Grt.Core;
using Grt.Engine;

namespace Grt.App.ViewModels;

/// <summary>One leak as LeakageDrawing draws it; lengths in m.</summary>
public sealed record LeakShape(int Type, string Name, double Position, double Width, double Height, bool HasError);

/// <summary>What LeakageDrawing draws: the bore (Dz), the barrel (Xe) and where the bullet path starts (xe − XeEff),
/// in m; the leaks in list order, the selected one's index (-1: none) and the length unit for the labels.</summary>
public sealed record LeakagePicture(double Dz, double Xe, double PathStart, IReadOnlyList<LeakShape> Leaks, int Selected, UnitDef Length);

/// <summary>A leak in the editor (GRT's vlist rows): the boxes write the working copy's Leak and re-run its Setup;
/// the area and the error lines follow.</summary>
public sealed partial class LeakItemViewModel : ObservableObject
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    readonly Work _w;
    readonly UnitDef _len, _area;
    readonly Action _changed;
    /// <summary>Each length box's text and value as the editor opened: typing the text back restores the value, so a
    /// rounded inch value isn't rewritten.</summary>
    readonly (string Text, double Value) _position, _width, _height;

    public LeakItemViewModel(Leak leak, Work w, UnitDef length, UnitDef area, Action changed)
    {
        (Leak, _w, _len, _area, _changed) = (leak, w, length, area, changed);
        LengthUnit = FileUnits.Pretty(length.Symbol);
        AreaUnit = FileUnits.Pretty(area.Symbol);
        _name = leak.Name;
        _descr = leak.Descr;
        _position = (_positionText = ShowLength(length, leak.Position), leak.Position);
        _width = (_widthText = ShowLength(length, leak.Width), leak.Width);
        _height = (_heightText = ShowLength(length, leak.Height), leak.Height);
        Compute();
    }

    public Leak Leak { get; }
    public string LengthUnit { get; }
    public string AreaUnit { get; }
    public string TypeName => LeakText.Long(Leak.Type);

    [ObservableProperty] string _name;
    [ObservableProperty] string _descr;
    [ObservableProperty] string _positionText;
    [ObservableProperty] string _widthText;
    [ObservableProperty] string _heightText;
    [ObservableProperty] bool _positionInvalid;
    [ObservableProperty] bool _widthInvalid;
    [ObservableProperty] bool _heightInvalid;
    [ObservableProperty] string _areaText = "";
    [ObservableProperty] string _errorText = "";
    [ObservableProperty] bool _hasError;

    partial void OnNameChanged(string value)
    {
        Leak.Name = value;
        _changed();
    }

    partial void OnDescrChanged(string value) => Leak.Descr = value;
    partial void OnPositionTextChanged(string value) => PositionInvalid = !Set(value, _position, v => Leak.Position = v);
    partial void OnWidthTextChanged(string value) => WidthInvalid = !Set(value, _width, v => Leak.Width = v);
    partial void OnHeightTextChanged(string value) => HeightInvalid = !Set(value, _height, v => Leak.Height = v);

    /// <summary>GRT's "Change to..": the leak keeps its values under the new type.</summary>
    public void ChangeType(int type)
    {
        Leak.Type = type;
        OnPropertyChanged(nameof(TypeName));
        Compute();
        _changed();
    }

    /// <summary>An empty box is 0 (the leak then shows its error); text that is no number leaves the value as it was;
    /// the text shown at opening is the value it showed.</summary>
    bool Set(string text, (string Text, double Value) shown, Action<double> set)
    {
        if (text.Trim().Length == 0) set(0);
        else if (text.Trim() == shown.Text) set(shown.Value);
        else if (FieldViewModel.TryParse(text, out double v)) set(_len.ToBase(v));
        else return false;
        Compute();
        _changed();
        return true;
    }

    void Compute()
    {
        Leak.Setup(_w);
        AreaText = _area.FromBase(Leak.Area).ToString("0." + new string('#', _area.Decimals), Inv);
        ErrorText = string.Join("\n", Leak.Errors.Select(k => Strings.Get("Leak_Err_" + k)));
        HasError = Leak.HasError;
    }

    /// <summary>A leak length as the boxes and the drawing's labels show it: mm to 3 places, inches to 4, so stored
    /// values like 50.514 mm show whole. A box is only read back when it is edited.</summary>
    public static string ShowLength(UnitDef unit, double m) =>
        unit.FromBase(m).ToString(unit.Symbol == "in" ? "0.####" : "0.###", Inv);
}

/// <summary>GRT's "Gas-Leakage (gas losses)" editor (GasLeakageWin)
/// over a working copy of the gun section's leaks. Lengths in the xe field's unit and areas in Aeff's, both fixed
/// when it opens. Apply writes the group once (one undo step); closing without it writes nothing.</summary>
public sealed partial class LeakageViewModel : ObservableObject
{
    readonly LoadDocument _doc;
    readonly IDialogs _dialogs;
    readonly Work _w;
    readonly UnitDef _len, _area;
    /// <summary>The load's group as Apply would write it, null when it has none: Apply compares against this.</summary>
    readonly XElement? _original;

    public LeakageViewModel(LoadDocument doc, UnitDef length, UnitDef area, IDialogs dialogs)
    {
        (_doc, _len, _area, _dialogs) = (doc, length, area, dialogs);
        (_w, _) = doc.ToEngineInputs();
        _original = _w.Leakage is { } group ? LeakageGroup.Write(group) : null;
        Items = new((_w.Leakage ?? []).Select(NewItem));
        NextCommand = new RelayCommand(() => Page = 1, () => Understood);
        ShowInfoCommand = new RelayCommand(() => Page = 0);
        AddCommand = new RelayCommand<int>(Add);
        ChangeTypeCommand = new RelayCommand<int>(type => Selected?.ChangeType(type));
        DeleteCommand = new AsyncRelayCommand(DeleteAsync);
        _selected = Items.FirstOrDefault();
        UpdatePicture();
    }

    public ObservableCollection<LeakItemViewModel> Items { get; }
    public RelayCommand NextCommand { get; }
    public RelayCommand ShowInfoCommand { get; }
    /// <summary>GRT's "Add" popup: a new leak of the given type, named A, B, … by its place, appended and selected.</summary>
    public RelayCommand<int> AddCommand { get; }
    public RelayCommand<int> ChangeTypeCommand { get; }
    /// <summary>"Delete entry..": the selected leak, after the user confirms.</summary>
    public AsyncRelayCommand DeleteCommand { get; }

    /// <summary>0 GRT's notes, 1 the editor; every opening starts on the notes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotesPage), nameof(IsEditorPage))]
    int _page;

    public bool IsNotesPage => Page == 0;
    public bool IsEditorPage => Page == 1;

    /// <summary>GRT's "Read &amp; understood": Next needs it.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    bool _understood;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    LeakItemViewModel? _selected;

    public bool HasSelected => Selected != null;
    partial void OnSelectedChanged(LeakItemViewModel? value) => UpdatePicture();

    [ObservableProperty] LeakagePicture? _picture;

    /// <summary>The drawing's click: selects the leak at <paramref name="index"/>; any other index does nothing.</summary>
    public void Select(int index)
    {
        if (index >= 0 && index < Items.Count) Selected = Items[index];
    }

    LeakItemViewModel NewItem(Leak leak) => new(leak, _w, _len, _area, UpdatePicture);

    void Add(int type)
    {
        var item = NewItem(new Leak { Type = type, Name = Leak.NameDefault(Items.Count) });
        Items.Add(item);
        Selected = item;
        UpdatePicture();
    }

    async Task DeleteAsync()
    {
        if (Selected is not { } item
            || !await _dialogs.ConfirmAsync(Strings.Format("Leak_DeleteConfirm", item.Name), Strings.Get("Leak_DeleteYes"))) return;
        int i = Items.IndexOf(item);
        Items.RemoveAt(i);
        Selected = Items.Count == 0 ? null : Items[Math.Min(i, Items.Count - 1)];
        UpdatePicture();
    }

    /// <summary>Says how many leaks have errors: GRT leaves those out of the simulation, so Apply would save a leak that does nothing.</summary>
    [ObservableProperty] string _errorNote = "";

    void UpdatePicture()
    {
        int bad = Items.Count(i => i.Leak.HasError);
        ErrorNote = bad == 0 ? "" : Strings.Format("Leak_ErrorsIgnored", bad);
        Picture = NewPicture();
    }

    LeakagePicture NewPicture() => new LeakagePicture(_w.Dz, _w.xe, _w.xe - Solver.XeEff(_w),
        Items.Select(i => new LeakShape(i.Leak.Type, i.Leak.Name, i.Leak.Position, i.Leak.Width, i.Leak.Height, i.Leak.HasError)).ToList(),
        Selected is { } s ? Items.IndexOf(s) : -1, _len);

    /// <summary>GRT's "Apply &amp; Close": the list becomes the gun section's group, an empty list removes it, one undo
    /// step either way. Nothing is written when the list says what the load already holds.</summary>
    public void Apply()
    {
        var leaks = Items.Select(i => i.Leak).ToList();
        var group = LeakageGroup.Write(leaks);
        if (leaks.Count == 0 ? _original == null : _original != null && XNode.DeepEquals(group, _original)) return;
        if (leaks.Count > 0) _doc.SetElement("gun", group);
        else _doc.RemoveElement("gun", "leakagegroup");
    }
}
