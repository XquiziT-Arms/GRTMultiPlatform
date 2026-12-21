// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Grt.App.ViewModels;

/// <summary>One of GRT's general bullet constructions / materials (InfoGmaterialWin.kTypes).</summary>
public sealed class BulletType(string image, string name, string description)
{
    readonly Lazy<Bitmap?> _picture = new(() =>
    {
        var uri = new Uri($"avares://GRTMultiPlatform/Assets/Bullets/{Uri.EscapeDataString(image)}.png");
        if (!AssetLoader.Exists(uri)) return null;   // an image name a translation changed
        using var stream = AssetLoader.Open(uri);
        return new Bitmap(stream);
    });

    public string Image { get; } = image;
    public string Name { get; } = name;
    /// <summary>The text beside the big picture; **…** spans are bold.</summary>
    public string Description { get; } = description;
    /// <summary>Null when the image name is not one of ours.</summary>
    public Bitmap? Picture => _picture.Value;
}

/// <summary>GRT's "Info - Projectile construction / material", the ◇ on Construction / Material: a strip of bullet
/// pictures; the picked one is shown large with its name and text. Purely informative, it changes nothing.</summary>
public sealed partial class InfoMaterialViewModel : ObservableObject
{
    public InfoMaterialViewModel() : this(Strings.Get("InfoMaterial_Types")) { }

    /// <summary>From GRT's kTypes, "group:image:name:text;" each; the group digit is not used by the window. The text
    /// is translatable, so a part without all four is left out.</summary>
    internal InfoMaterialViewModel(string types) =>
        Types = types.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.Split(':', 4))
            .Where(p => p.Length == 4)
            .Select(p => new BulletType(p[1], p[2], p[3]))
            .ToList();

    public IReadOnlyList<BulletType> Types { get; }

    static readonly BulletType None = new("", "", "");

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Selected))]
    private int _selectedIndex;

    public BulletType Selected => Types.Count == 0 ? None : Types[Math.Clamp(SelectedIndex, 0, Types.Count - 1)];
}
