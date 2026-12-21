// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using Grt.App.ViewModels;
using Grt.App.Views;
using Grt.PluginHost;
using Xunit;

namespace Grt.App.Tests;

/// <summary>The 2026-10 UI refresh: its new keys exist in every look, follow a user
/// preset, and leave exported pictures as they were.</summary>
[Collection("IconSet")]   // ViewLook.Current and the application's resources are app-wide
public sealed class UiRefreshTests : IDisposable
{
    public void Dispose()
    {
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        ViewLook.Current.Sizes = ViewSizes.Standard;
    }

    static Color Res(string key)
    {
        Assert.True(Application.Current!.TryGetResource(key, null, out var v), key);
        return Assert.IsAssignableFrom<ISolidColorBrush>(v).Color;
    }

    /// <summary>DefaultDark with Colored Window Background off: the theme's own dark values show.</summary>
    /// <summary>DefaultDark with one colour changed.</summary>
    static PresetColours Edited(string key, string hex)
    {
        var dark = ColorPresets.Default().All[1];
        return PresetColours.Of(dark with
        {
            Name = "Mine",
            Values = dark.Values.Select(kv => kv.Key == key ? new KeyValuePair<string, string>(key, hex) : kv).ToList(),
        });
    }

    static PresetColours DarkNoWindow()
    {
        var dark = ColorPresets.Default().All[1];
        return PresetColours.Of(dark with { Name = "Mine", ColoredWindowBg = false });
    }

    public static TheoryData<string> NewBrushes => new() { "GrtBorder", "GrtInputBg", "GrtPaperBg" };

    [AvaloniaTheory]
    [MemberData(nameof(NewBrushes))]
    public void NewBrushes_ExistInDarkLightAndPresetLooks(string key)
    {
        ViewLook.Current.Colours = DarkNoWindow();
        var dark = Res(key);
        ViewLook.Current.Colours = PresetColours.Default;
        var light = Res(key);
        ViewLook.Current.Colours = Edited("color_doku_bg", "#102030");
        var preset = Res(key);
        Assert.NotEqual(dark, light);
        Assert.NotEqual(dark, preset);   // read or mixed from the preset's own colours
    }

    [AvaloniaFact]
    public void Border_IsMixedFromThePresetsPanelAndText()
    {
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        // color_bar_bg moved 12 % of the way to color_window_text
        Assert.Equal(PresetChrome.Mix(Color.Parse(PresetColours.DefaultDark.Hex("color_bar_bg")),
            Color.Parse(PresetColours.DefaultDark.Hex("color_window_text")), 0.12), Res("GrtBorder"));
        ViewLook.Current.Colours = DarkNoWindow();
        Assert.Equal(Color.Parse("#3A414C"), Res("GrtBorder"));
    }

    [Fact]
    public void Mix_GoesTheShareOfTheWay()
    {
        Assert.Equal(Color.Parse("#000000"), PresetChrome.Mix(Colors.Black, Colors.White, 0));
        Assert.Equal(Color.Parse("#808080"), PresetChrome.Mix(Colors.Black, Colors.White, 0.5));
        Assert.Equal(Color.Parse("#ffffff"), PresetChrome.Mix(Colors.Black, Colors.White, 1));
    }

    [AvaloniaTheory]
    [InlineData("GrtWindowBg", "#1E2229")]
    [InlineData("GrtPanelBg", "#262B33")]
    [InlineData("GrtHeaderBg", "#30363F")]
    [InlineData("GrtDerived", "#7C8590")]
    [InlineData("GrtDanger", "#F07272")]     // DefaultDark's color_diagram_text_error
    [InlineData("GrtPressure", "#E87C7C")]   // color_diagram_pressure
    public void DarkPicture_KeepsThePreRefreshColours(string key, string hex)
    {
        var brush = AppLook.DarkBrushes().Single(k => k.Key == key).Brush;
        Assert.Equal(Color.Parse(hex), Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color);
    }

    /// <summary>Secondary and warning text reads at WCAG AA (4.5:1) on the panels of the dark theme, DefaultDark and
    /// the light look.</summary>
    [AvaloniaTheory]
    [InlineData("GrtDerived")]
    [InlineData("GrtDanger")]
    [InlineData("GrtPressure")]
    [InlineData("GrtMeasure")]    // The "to measure" note
    [InlineData("GrtUserFile")]   // The Cartridge Designer's bold label
    public void SecondaryText_PassesAaOnThePanels(string key)
    {
        foreach (var look in new[] { DarkNoWindow(), PresetColours.DefaultDark, PresetColours.Default })
        {
            ViewLook.Current.Colours = look;
            foreach (var bg in new[] { "GrtPanelBg", "GrtInputBg" })   // and in an editable cell's well
                Assert.True(Contrast(Res(key), Res(bg)) >= 4.5, $"{key} on {bg}, {look.Name}: {Contrast(Res(key), Res(bg)):F2}");
        }
    }

    static double Contrast(Color a, Color b)
    {
        static double L(Color c)
        {
            static double Ch(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * Ch(c.R) + 0.7152 * Ch(c.G) + 0.0722 * Ch(c.B);
        }
        double la = L(a), lb = L(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>The type scale follows View ▸ Text and Toolbar size like the body text.</summary>
    [AvaloniaFact]
    public void TypeScale_FollowsTheTextSize()
    {
        static double Size(string key)
        {
            Assert.True(Application.Current!.TryGetResource(key, null, out var v), key);
            return Assert.IsType<double>(v);
        }
        Assert.Equal((14, 12.6, 18.2), (Size("GrtFontSize"), Size("GrtFontSizeSmall"), Size("GrtFontSizeTitle")));
        ViewLook.Current.Sizes = new ViewSizes(1.5, 1, 1);
        Assert.Equal(21, Size("GrtFontSize"), 6);
        Assert.Equal(18.9, Size("GrtFontSizeSmall"), 6);
        Assert.Equal(27.3, Size("GrtFontSizeTitle"), 6);
    }

    /// <summary>Tooltips (such as a tab's file path) use the window text size, not Fluent's smaller 12, and follow
    /// View ▸ Text and Toolbar size.</summary>
    [AvaloniaFact]
    public void ToolTips_UseBodyText()
    {
        static double Size(string key)
        {
            Assert.True(Application.Current!.TryGetResource(key, null, out var v), key);
            return Assert.IsType<double>(v);
        }
        Assert.Equal(14, Size("ToolTipContentThemeFontSize"));
        ViewLook.Current.Sizes = new ViewSizes(1.5, 1, 1);
        Assert.Equal(21, Size("ToolTipContentThemeFontSize"), 6);
    }

    /// <summary>A long tooltip shows every line. In the Powder Calibration window at text size 1.2 the
    /// BNP1 model box's tip measured three lines but drew two ("…Ba only." / "…powders, not"), leaving "GRT's database."
    /// out: a TextBlock lays its text out again in the box it is given and drops a line that doesn't wholly fit, and
    /// on Windows the tooltip's popup can come out a fraction of a pixel shorter than the text. Here the open tip's text
    /// gets a box a hair shorter than its lines.</summary>
    [AvaloniaFact]
    public void ToolTip_LongText_ShowsEveryLine()
    {
        ViewLook.Current.Sizes = new ViewSizes(1.2, 1, 1);
        var box = new CheckBox { Content = "BNP1 model" };
        ToolTip.SetTip(box, Strings.Get("Calibration_Bnp1Fit"));
        var window = new Window { Content = box, Width = 600, Height = 400 };
        window.Show();
        try
        {
            ToolTip.SetIsOpen(box, true);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            // the open tip lives in Avalonia's internal ToolTip.ToolTipProperty
            var property = (AvaloniaProperty)typeof(ToolTip).GetField("ToolTipProperty",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
            var tip = Assert.IsType<ToolTip>(box.GetValue(property));
            var text = tip.GetVisualDescendants().OfType<Control>().Single(c => c is TextBlock or TipText);
            static TextLayout Drawn(Control c) => c is TipText t ? t.Layout! : ((TextBlock)c).TextLayout;
            var measured = Drawn(text);
            var lines = measured.TextLines.Count;
            Assert.True(lines >= 3, $"{lines} lines");

            text.Arrange(new Rect(text.Bounds.Position, new Size(text.DesiredSize.Width, Math.Floor(measured.Height) - 0.2)));
            var drawn = Drawn(text);
            Assert.True(lines == drawn.TextLines.Count, $"{lines} lines measured, {drawn.TextLines.Count} drawn in {text.Bounds}: " +
                string.Join(" | ", drawn.TextLines.Select(l => $"{l.Length} chars")));
        }
        finally { ToolTip.SetIsOpen(box, false); window.Close(); }
    }

    /// <summary>Fluent's 24 px tab headers come down to body text in every tab strip.</summary>
    [AvaloniaFact]
    public void Tabs_UseBodyText()
    {
        var item = new TabItem { Header = "Cartridge" };
        var strip = new TabStripItem { Content = "GRT Database" };
        var window = new Window { Content = new StackPanel { Children = { new TabControl { Items = { item } }, new TabStrip { Items = { strip } } } } };
        window.Show();
        try
        {
            Assert.Equal(14, item.FontSize);
            Assert.Equal(14, strip.FontSize);
        }
        finally { window.Close(); }
    }

    /// <summary>A value you can type into sits in the input well; the theme's style reaches the property
    /// grids.</summary>
    [AvaloniaFact]
    public void EditableCell_HasTheInputWell()
    {
        var box = new TextBox { Classes = { "cell" } };
        var window = new Window { Content = box };
        window.Show();
        try
        {
            Assert.Equal(Res("GrtInputBg"), Assert.IsAssignableFrom<ISolidColorBrush>(box.Background).Color);
            Assert.Equal(new Thickness(0, 0, 0, 1), box.BorderThickness);
        }
        finally { window.Close(); }
    }

    /// <summary>The column header is small grey text over a line; a section row has the header fill and
    /// an accent bar.</summary>
    [AvaloniaFact]
    public void SectionRows_OutweighTheColumnHeader()
    {
        var grid = new PropertyGrid { Rows = new object[] { new SectionRow("Optional Parameters") } };
        var window = new Window { Width = 600, Height = 400, Content = grid };
        window.Show();
        try
        {
            var texts = grid.GetVisualDescendants().OfType<TextBlock>().ToList();
            var header = texts.First();
            Assert.Equal(Res("GrtDerived"), Assert.IsAssignableFrom<ISolidColorBrush>(header.Foreground).Color);
            Assert.Equal(12.6, header.FontSize, 6);
            var section = texts.Single(t => t.Text == "Optional Parameters");
            Assert.Equal(FontWeight.SemiBold, section.FontWeight);
            var bar = Assert.IsType<Border>(section.GetVisualParent());
            Assert.Equal(new Thickness(3, 0, 0, 0), bar.BorderThickness);
            Assert.Equal(Res("GrtAccent"), Assert.IsAssignableFrom<ISolidColorBrush>(bar.BorderBrush).Color);
        }
        finally { window.Close(); }
    }

    /// <summary>A checked toolbar toggle (Units) is the header fill with an accent underline, the group
    /// separators are 8 px apart in the border colour, and the pressed fill exists in the dark and light looks.</summary>
    [AvaloniaFact]
    public void Toolbar_CheckedToggleIsUnderlined()
    {
        var toggle = new ToggleButton { IsChecked = true, Content = "U" };
        var separator = new Separator();
        var bar = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Classes = { "toolbar" }, Children = { toggle, separator } };
        var window = new Window { Content = bar };
        window.Show();
        try
        {
            var presenter = toggle.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First(p => p.Name == "PART_ContentPresenter");
            Assert.Equal(Res("GrtHeaderBg"), Assert.IsAssignableFrom<ISolidColorBrush>(presenter.Background).Color);
            Assert.Equal(new Thickness(0, 0, 0, 2), presenter.BorderThickness);
            Assert.Equal(new Thickness(8, 0), separator.Margin);
            Assert.Equal(Res("GrtBorder"), Assert.IsAssignableFrom<ISolidColorBrush>(separator.Background).Color);
        }
        finally { window.Close(); }
        var dark = Res("GrtAccentSoft");
        ViewLook.Current.Colours = PresetColours.Default;
        Assert.NotEqual(dark, Res("GrtAccentSoft"));
        Assert.Equal(0x40, Res("GrtAccentSoft").A);
    }

    /// <summary>On the Results tab the title is the Title size and SemiBold; an exported picture's heading
    /// (no "screen" class) keeps GRT's 16.</summary>
    [AvaloniaFact]
    public void ResultsTitle_LeadsOnScreenOnly()
    {
        var screen = new DiagramHeaderView { Classes = { "screen" } };
        var picture = new DiagramHeaderView();
        var window = new Window { Content = new StackPanel { Children = { screen, picture } } };
        window.Show();
        try
        {
            TextBlock Title(Control c) => c.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ResultTitle");
            Assert.Equal(18.2, Title(screen).FontSize, 6);
            Assert.Equal(FontWeight.SemiBold, Title(screen).FontWeight);
            Assert.Equal(16, Title(picture).FontSize, 6);
            Assert.Equal(FontWeight.Normal, Title(picture).FontWeight);
        }
        finally { window.Close(); }
    }

    /// <summary>Peak pressure and muzzle velocity show big on the Results tab; an exported picture
    /// keeps GRT's heading without them.</summary>
    [AvaloniaFact]
    public void Headline_ShowsOnScreenOnly()
    {
        var screen = new DiagramHeaderView { Classes = { "screen" } };
        var picture = new DiagramHeaderView();
        var window = new Window { Content = new StackPanel { Children = { screen, picture } } };
        window.Show();
        try
        {
            ItemsControl Headline(Control c) => c.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "Headline");
            Assert.True(Headline(screen).IsVisible);
            Assert.False(Headline(picture).IsVisible);
        }
        finally { window.Close(); }
    }

    /// <summary>A property grid's rows and its unit column grow with View ▸ Text size, so 150-200 % text
    /// is no longer clipped by a fixed 22 px row.</summary>
    [AvaloniaFact]
    public void TextSize_ScalesTheRowHeightAndUnitColumn()
    {
        var grid = new PropertyGrid();
        var window = new Window { Width = 600, Height = 400, Content = grid };
        window.Show();
        try
        {
            Grid Header() => grid.GetVisualDescendants().OfType<Grid>().First(g => g.ColumnDefinitions.Count == 3);
            Assert.Equal(20, Header().Bounds.Height);   // GRT's row spacing
            Assert.Equal(88, Header().ColumnDefinitions[2].ActualWidth);
            ViewLook.Current.Sizes = new ViewSizes(2, 1, 1);
            window.UpdateLayout();
            Assert.Equal(40, Header().Bounds.Height);
            Assert.Equal(176, Header().ColumnDefinitions[2].ActualWidth);
        }
        finally { window.Close(); }
    }

    /// <summary>The main window's grids keep the value column narrow, so the unit sits next to the number as
    /// in GRT ("4000 kJ/kg"); it grows with View ▸ Text size like the unit column. Other grids (the DB editors) keep
    /// the half-and-half columns for their names and notes.</summary>
    [AvaloniaFact]
    public void NarrowValues_KeepTheValueColumnNarrow_AndFollowTheTextSize()
    {
        var narrow = new PropertyGrid { NarrowValues = true };
        var wide = new PropertyGrid();
        var window = new Window { Width = 1000, Height = 400, Content = new StackPanel { Children = { narrow, wide } } };
        window.Show();
        try
        {
            static Grid Header(PropertyGrid g) => g.GetVisualDescendants().OfType<Grid>().First(x => x.ColumnDefinitions.Count == 3);
            Assert.Equal(80, Header(narrow).ColumnDefinitions[1].ActualWidth);   // Was 100
            Assert.Equal(Header(narrow).Bounds.Width - 80 - 88, Header(narrow).ColumnDefinitions[0].ActualWidth);   // the label takes the rest
            Assert.Equal(Header(wide).ColumnDefinitions[0].ActualWidth, Header(wide).ColumnDefinitions[1].ActualWidth);
            ViewLook.Current.Sizes = new ViewSizes(2, 1, 1);
            window.UpdateLayout();
            Assert.Equal(160, Header(narrow).ColumnDefinitions[1].ActualWidth);
        }
        finally { window.Close(); }
    }

    /// <summary>A drawing's paper is the preset's color_drawing_bg, light or dark.</summary>
    [AvaloniaFact]
    public void DrawingBg_FollowsThePreset()
    {
        ViewLook.Current.Colours = PresetColours.DefaultDark;
        Assert.Equal(Color.Parse(PresetColours.DefaultDark.Hex("color_drawing_bg")), Res("GrtDrawingBg"));
        ViewLook.Current.Colours = PresetColours.Default;
        Assert.Equal(Color.Parse(PresetColours.Default.Hex("color_drawing_bg")), Res("GrtDrawingBg"));
    }

    /// <summary>No window or view hard-codes the page, drawing or window background any more; they come
    /// from the theme so a light preset reaches them.</summary>
    [Fact]
    public void Views_DoNotHardCodeTheBackgrounds()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Grt.App", "Views"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var files = Directory.GetFiles(Path.Combine(dir!.FullName, "src", "Grt.App", "Views"), "*.axaml");
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            foreach (var hex in new[] { "#2d3643", "#1f252e" })
                Assert.False(text.Contains(hex, StringComparison.OrdinalIgnoreCase), $"{Path.GetFileName(file)} hard-codes {hex}");
        }
    }
}
