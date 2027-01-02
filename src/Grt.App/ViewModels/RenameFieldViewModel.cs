// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>Right-click ▸ Rename.. on the round count or tuner setting: the field's name, and
/// an optional Results line "name = field − length" (or +) with a Cartridge length, CBTO by default, as a gun weight
/// gives the recoil. Empty names are the defaults.</summary>
public sealed partial class RenameFieldViewModel : ObservableObject
{
    readonly string _field;

    public RenameFieldViewModel(string field, UserFieldSetting current)
    {
        _field = field;
        DefaultName = UserFields.DefaultLabel(field);
        _name = current.Name ?? "";
        _showResult = current.Op != null;
        _resultName = current.ResultName ?? "";
        _signIndex = current.Op == UserFields.Plus ? 1 : 0;
        _lengthIndex = Math.Max(0, UserFields.Lengths.ToList().IndexOf(current.Other ?? ""));
        Lengths = UserFields.Lengths.Select(UserFields.LengthLabel).ToList();
    }

    /// <summary>The name shown greyed in an empty box.</summary>
    public string DefaultName { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(FieldName), nameof(AutoResultName))] string _name;

    /// <summary>The field's name in the formula: the typed one, else the default.</summary>
    public string FieldName => Name.Trim().Length > 0 ? Name.Trim() : DefaultName;

    [ObservableProperty] bool _showResult;

    [ObservableProperty] string _resultName;

    /// <summary>"−" and "+".</summary>
    public IReadOnlyList<string> Signs { get; } = ["−", "+"];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(AutoResultName))] int _signIndex;

    /// <summary>The Cartridge lengths by their row names, CBTO first.</summary>
    public IReadOnlyList<string> Lengths { get; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(AutoResultName))] int _lengthIndex;

    /// <summary>The Results line's name while none is typed: "field − CBTO".</summary>
    public string AutoResultName => UserFields.ResultLabel(_field, Formula(null));

    /// <summary>Back to the default name, without a Results line (the dialog's Reset to default).</summary>
    public void Reset()
    {
        Name = "";
        ShowResult = false;
        ResultName = "";
        SignIndex = 0;
        LengthIndex = 0;
    }

    /// <summary>The setup as entered; without Show a result, no formula (UserFields.Set cleans the rest).</summary>
    public UserFieldSetting Setting() => ShowResult
        ? Formula(ResultName.Trim().Length > 0 ? ResultName.Trim() : null)
        : new(Formula(null).Name);

    UserFieldSetting Formula(string? resultName) => new(
        Name.Trim().Length > 0 ? Name.Trim() : null,
        resultName,
        SignIndex == 1 ? UserFields.Plus : UserFields.Minus,
        UserFields.Lengths[Math.Clamp(LengthIndex, 0, UserFields.Lengths.Count - 1)]);
}
