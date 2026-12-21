// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>The UBCS chart: the projectile's name, the ten attribute boxes,
/// and each box's list. Clicking a list entry puts its letter or digit in that box; Clear empties them all; OK writes
/// the code to the Construction / Material input.</summary>
public sealed partial class UbcsViewModel : ObservableObject
{
    public UbcsViewModel(string name, string? code)
    {
        Name = name;
        var boxes = Ubcs.Parse(code);
        Boxes = Ubcs.Attributes.Select(a => new UbcsBoxViewModel(a.Position, boxes[a.Position - 1])).ToList();
        Attributes = Ubcs.Attributes.Select(a => new UbcsAttributeViewModel(a, this)).ToList();
        foreach (var a in Attributes) a.Refresh();
        _start = Code;
    }

    readonly string _start;

    /// <summary>A box was changed since the chart opened. OK writes only then, so an untouched OK keeps text typed in
    /// Construction / Material that is not a UBCS code.</summary>
    public bool Changed => Code != _start;

    /// <summary>The projectile's maker and name, shown above the chart.</summary>
    public string Name { get; }

    public IReadOnlyList<UbcsBoxViewModel> Boxes { get; }
    public IReadOnlyList<UbcsAttributeViewModel> Attributes { get; }

    /// <summary>Boxes 1–5 and 6–10, shown with a dash between them.</summary>
    public IEnumerable<UbcsBoxViewModel> FirstBoxes => Boxes.Take(5);
    public IEnumerable<UbcsBoxViewModel> LastBoxes => Boxes.Skip(5);

    /// <summary>The upper row of lists: Use, Point type, Base shape, Jacket material, Core material, Core bond (boxes 1, 3, 5, 6, 8, 10).</summary>
    public IEnumerable<UbcsAttributeViewModel> UpperRow => Attributes.Where(a => a.Position is 1 or 3 or 5 or 6 or 8 or 10);
    /// <summary>The lower row: Effect on target, Nose shape, Jacket surface, Core build (boxes 2, 4, 7, 9).</summary>
    public IEnumerable<UbcsAttributeViewModel> LowerRow => Attributes.Where(a => a.Position is 2 or 4 or 7 or 9);

    /// <summary>The code OK writes ("H2B1B-2C4N3"; empty when no box is filled).</summary>
    public string Code => Ubcs.Format(Boxes.Select(b => b.Code).ToList());

    /// <summary>Puts <paramref name="code"/> into box <paramref name="position"/>.</summary>
    public void Pick(int position, char code)
    {
        Boxes[position - 1].Code = code;
        Attributes[position - 1].Refresh();
        OnPropertyChanged(nameof(Code));
    }

    [RelayCommand]
    void Clear()
    {
        foreach (var b in Boxes) b.Code = Ubcs.Unset;
        foreach (var a in Attributes) a.Refresh();
        OnPropertyChanged(nameof(Code));
    }

    /// <summary>The pencil "Edit.." on a Construction / Material row: opens the chart for <paramref name="field"/>'s code and writes the
    /// code back on OK. The projectile's name is read from its maker and name inputs when it is shown.
    /// <paramref name="saving"/> (a load's grid) runs on an OK that changed the code, before it is written: false
    /// (Back) opens the chart again with the picks kept.</summary>
    public static IAsyncRelayCommand Command(FieldViewModel field, IDialogs dialogs, Func<string, Task<bool>>? saving = null) =>
        new AsyncRelayCommand(async () =>
        {
            var doc = field.Document;
            var name = string.Join(" ", new[] { doc.Get("projectile", "mname"), doc.Get("projectile", "pname") }
                .Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()));
            var vm = new UbcsViewModel(name, field.Text);
            while (await dialogs.ShowUbcsAsync(vm) && vm.Changed)
            {
                if (saving != null && !await saving(vm.Code)) continue;
                field.Text = vm.Code;
                return;
            }
        });
}

/// <summary>One of the ten attribute boxes: its number and the letter or digit in it (? when none).</summary>
public sealed partial class UbcsBoxViewModel(int position, char code) : ObservableObject
{
    public int Position { get; } = position;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Text))] char _code = code;

    public string Text => Code.ToString();
}

/// <summary>One box's list: its heading and entries.</summary>
public sealed class UbcsAttributeViewModel
{
    internal UbcsAttributeViewModel(Ubcs.Attribute a, UbcsViewModel owner)
    {
        Position = a.Position;
        Name = a.Name;
        Choices = a.Choices.Select(c => new UbcsChoiceViewModel(c, new RelayCommand(() => owner.Pick(a.Position, c.Code)))).ToList();
        _owner = owner;
    }

    readonly UbcsViewModel _owner;
    public int Position { get; }
    public string Name { get; }
    public IReadOnlyList<UbcsChoiceViewModel> Choices { get; }

    /// <summary>Marks the entry whose code is in the box.</summary>
    internal void Refresh()
    {
        var code = _owner.Boxes[Position - 1].Code;
        foreach (var c in Choices) c.IsPicked = c.Code == code;
    }
}

/// <summary>A list entry: its letter or digit, its name, and the click that puts it in the box.</summary>
public sealed partial class UbcsChoiceViewModel(Ubcs.Choice choice, IRelayCommand pick) : ObservableObject
{
    public char Code { get; } = choice.Code;
    public string CodeText => Code.ToString();
    public string Name { get; } = choice.Name;
    public IRelayCommand PickCommand { get; } = pick;

    /// <summary>Its code is the one in the box.</summary>
    [ObservableProperty] bool _isPicked;
}
