// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>One of GMP's 32x32 toolbar pictures (Assets/Icons), in the set <see cref="IconSet"/> picks. The mono pictures
/// are plain dark gray, so the mono set is drawn in the theme's text color through the picture's alpha, which keeps it
/// visible on the dark theme.</summary>
public sealed class ToolbarIcon : Decorator
{
    /// <summary>The pictures shipped in both sets.</summary>
    public static readonly IReadOnlyList<string> Names =
    [
        "document_empty", "folder_page", "disk", "disk_go", "refresh", "textdoc_dia", "file_pdf",
        "cartridge_drawing", "gun_stg", "caliber_db", "projectile_db", "propellant_db",
        "converter", "table_heatmap", "laufprofil", "cannon", "target_holes", "obt", "chart_propellant", "cartridge_draft",
        "ballistic", "powder_calibration",
        "arrow_left", "arrow_right", "home", "printer", "folder_win",
    ];

    static readonly Dictionary<(string, bool), Bitmap> Cache = new();

    public static Bitmap Load(string name, bool mono)
    {
        if (!Cache.TryGetValue((name, mono), out var bitmap))
        {
            using var stream = AssetLoader.Open(new Uri($"avares://GRTMultiPlatform/Assets/Icons/{(mono ? "mono/" : "")}{name}.png"));
            Cache[(name, mono)] = bitmap = new Bitmap(stream);
        }
        return bitmap;
    }

    public static readonly StyledProperty<string?> IconProperty =
        AvaloniaProperty.Register<ToolbarIcon, string?>(nameof(Icon));

    public string? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IconProperty) Show();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        IconSet.Changed += Show;
        Show();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        IconSet.Changed -= Show;
        base.OnDetachedFromVisualTree(e);
    }

    void Show()
    {
        if (Icon == null) { Child = null; return; }
        if (!IconSet.Mono)
        {
            Child = new Image { Source = Load(Icon, mono: false), Stretch = Stretch.Uniform };
            return;
        }
        var glyph = new Rectangle { OpacityMask = new ImageBrush(Load(Icon, mono: true)) { Stretch = Stretch.Uniform } };
        glyph.Bind(Shape.FillProperty, glyph.GetResourceObservable("GrtText"));
        Child = glyph;
    }
}
