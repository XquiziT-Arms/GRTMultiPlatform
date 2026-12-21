// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Grt.App.Views;

/// <summary>A segment of a <see cref="ModelPanel"/> row: a toggle button whose "on" follows the setting only. A
/// click runs its command and the setting decides, so a click on the segment that is on keeps it on.</summary>
public sealed class SegmentButton : ToggleButton
{
    protected override Type StyleKeyOverride => typeof(ToggleButton);

    protected override void Toggle() { }
}

/// <summary>The card the toolbar's Model button drops down. Top to bottom: the two
/// interior-ballistics models as segment buttons with a line on the running one; Kolbe's model options (heat loss,
/// covolume, compare), shown only while Kolbe's model runs; a footnote. Every segment changes the setting the
/// keys change (Ctrl+B, Ctrl+H, …), so the recalculation and the warnings are the same. This is the only place for
/// them: Extras has none of it any more. Paths bind on the main window's view model.</summary>
public sealed class ModelPanel : UserControl
{
    /// <summary>The card's width (about 400 px).</summary>
    public const double CardWidth = 400;

    readonly Func<string, string> _text;

    /// <summary>The ScrollViewer around the card: <see cref="FitHeight"/> limits it to the room below the button.</summary>
    public ScrollViewer Scroller { get; }

    /// <summary>Kolbe's options, shown only while Kolbe's model runs (they were greyed out under Gordon's).</summary>
    public StackPanel KolbeOptions { get; }

    /// <summary>"Kolbe powders…", opens the Kolbe powders list (the flyout closes).</summary>
    public Button PowdersButton { get; }

    /// <param name="text">a key's text (<see cref="Strings.Get"/>; a test passes a language's)</param>
    public ModelPanel(Func<string, string>? text = null)
    {
        _text = text ?? Strings.Get;
        Classes.Add("modelpanel");
        Focusable = false;
        AutomationProperties.SetName(this, _text("Model_Panel"));

        // Compact, one gap each: a section's heading, row and note SectionGap apart, the sections
        // GroupGap apart, the separators GroupGap from what they part
        KolbeOptions = new StackPanel { Name = "KolbeOptions", Spacing = GroupGap, Classes = { "kolbeoptions" } };
        KolbeOptions.Bind(IsVisibleProperty, new Binding("Bnp1Model"));
        // Ctrl+B back to Gordon's with focus on one of them: the focus moves to Gordon's segment, so Esc and the keys still work
        KolbeOptions.AddHandler(LostFocusEvent, (_, _) =>
        {
            if (!KolbeOptions.IsVisible) SegmentsOf("ModelRow")[0].Focus(NavigationMethod.Tab);
        });
        KolbeOptions.Children.Add(new TextBlock { Text = _text("Menu_Bnp1Options"), FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });

        var percent = Strings.WithoutAccessKey(_text("Cmd_Bnp1HeatLoss75"));   // the language's way of writing 75 %
        string Pct(string n) => percent.Replace("75", n, StringComparison.Ordinal);
        Row(KolbeOptions, "HeatLossRow", _text("Model_HeatLoss"), _text("Model_HeatLossNote"),
        [
            new(Pct("100"), "UseBnp1HeatLossCommand", "1", Condition("Bnp1HeatLoss == 1"), Strings.WithoutAccessKey(_text("Cmd_Bnp1HeatLossFull"))),
            new(Pct("75"), "UseBnp1HeatLossCommand", "0.75", Condition("Bnp1HeatLoss == 0.75")),
            new(Pct("50"), "UseBnp1HeatLossCommand", "0.5", Condition("Bnp1HeatLoss == 0.5")),
            new(Pct("25"), "UseBnp1HeatLossCommand", "0.25", Condition("Bnp1HeatLoss == 0.25")),
            new(Pct("0"), "UseBnp1HeatLossCommand", "0", Condition("Bnp1HeatLoss == 0"), Strings.WithoutAccessKey(_text("Cmd_Bnp1HeatLossNone"))),
        ]);
        Row(KolbeOptions, "CovolumeRow", _text("Chart_Bnp1Covolume"), _text("Model_CovolumeNote"), OnOff("UseBnp1CovolumeCommand", "Bnp1Covolume"));
        Row(KolbeOptions, "CompareRow", Strings.WithoutAccessKey(_text("Cmd_CompareGrt")), _text("Model_CompareNote"), OnOff("UseCompareGrtCommand", "CompareGrt"));

        var card = new StackPanel { Spacing = GroupGap, Width = CardWidth };
        var models = Row(card, "ModelRow", _text("Model_Interior"), null,
        [
            new(_text("Model_Gordons"), "UseModelCommand", "Grt", new Binding("GordonsModel")),
            new(_text("Label_Bnp1Model"), "UseModelCommand", "Bnp1", new Binding("Bnp1Model")),
        ]);
        var noteGordons = Faint(_text("Model_NoteGordons"));
        noteGordons.Name = "NoteGordons";
        noteGordons.Bind(IsVisibleProperty, new Binding("GordonsModel"));
        var noteKolbe = Faint(_text("Model_NoteKolbe"));
        noteKolbe.Name = "NoteKolbe";
        noteKolbe.Bind(IsVisibleProperty, new Binding("Bnp1Model"));
        models.Children.Add(noteGordons);
        models.Children.Add(noteKolbe);
        // Its own row under the model segments: one model for every load tab, or each tab its own
        Row(card, "ScopeRow", _text("Model_AppliesTo"), null,
        [
            new(_text("Model_AllTabs"), "UseModelScopeCommand", "all", new Binding("ModelAllTabs")),
            new(_text("Model_ThisTab"), "UseModelScopeCommand", "tab", new Binding("ModelPerTab")),
        ]);
        card.Children.Add(new Separator { Margin = new Thickness(0) });
        card.Children.Add(KolbeOptions);
        // The Kolbe powders list, every powder's Ba and Back to starting value; open under either model
        // (outside KolbeOptions, which is hidden under Gordon's), so a Ba can be checked before switching
        PowdersButton = new Button
        {
            Name = "KolbePowdersButton",
            Content = new TextBlock { Text = _text("Bnp1List_Open"), TextWrapping = TextWrapping.Wrap },
            Classes = { "inpanel" },
            HorizontalAlignment = HorizontalAlignment.Left,
            IsVisible = Services.Bnp1Startup.Available,
        };
        AutomationProperties.SetName(PowdersButton, Strings.WithoutAccessKey(_text("Bnp1List_Open")));
        ToolTip.SetTip(PowdersButton, Strings.WithoutAccessKey(_text("Bnp1List_Title")));
        PowdersButton.Bind(Button.CommandProperty, new Binding("OpenBnp1PowdersCommand"));
        card.Children.Add(PowdersButton);
        card.Children.Add(new Separator { Margin = new Thickness(0) });
        var shield = new PathIcon { Width = 14, Height = 14, VerticalAlignment = VerticalAlignment.Top };
        shield.Bind(PathIcon.DataProperty, shield.GetResourceObservable("IconShield"));
        shield.Bind(ForegroundProperty, shield.GetResourceObservable("GrtDerived"));
        var footnote = Faint(_text("Model_Footnote"));
        footnote.Name = "Footnote";
        var foot = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(shield, Dock.Left);
        shield.Margin = new Thickness(0, 1, 6, 0);
        foot.Children.Add(shield);
        foot.Children.Add(footnote);
        card.Children.Add(foot);

        Scroller = new ScrollViewer
        {
            Content = card,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        Content = Scroller;
    }

    /// <summary>A segment: its label, the command it runs with its parameter, when it is on, and a tip (none: the label).</summary>
    public sealed record Segment(string Label, string Command, string Parameter, Binding On, string? Tip = null);

    static Binding Condition(string condition)
    {
        var b = MenuBuilder.Condition(condition);
        b.Mode = BindingMode.OneWay;
        b.FallbackValue = false;
        return b;
    }

    Segment[] OnOff(string command, string path) =>
    [
        new(_text("Model_On"), command, "1", new Binding(path)),
        new(_text("Model_Off"), command, "0", new Binding(path) { Converter = BoolConverters.Not }),
    ];

    static TextBlock Faint(string text)
    {
        var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Classes = { "small" } };
        t.Bind(ForegroundProperty, t.GetResourceObservable("GrtDerived"));
        return t;
    }

    /// <summary>The gap between a section's heading, row and note.</summary>
    public const double SectionGap = 4;

    /// <summary>The gap between sections, and between a section and a separator.</summary>
    public const double GroupGap = 10;

    /// <summary>A section: a small caps heading, the row of joined segment buttons, and a faint line.</summary>
    StackPanel Row(Panel into, string name, string heading, string? note, IReadOnlyList<Segment> segments)
    {
        var section = new StackPanel { Spacing = SectionGap, Classes = { "section" } };
        var head = new TextBlock
        {
            Text = heading.ToUpper(CultureInfo.CurrentUICulture), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold,
            FontSize = 11, LetterSpacing = 0.6, Classes = { "heading" },
        };
        head.Bind(ForegroundProperty, head.GetResourceObservable("GrtDerived"));
        section.Children.Add(head);

        var row = new Grid { Name = name };
        AutomationProperties.SetName(row, heading);
        for (var i = 0; i < segments.Count; i++)
        {
            var s = segments[i];
            row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var first = i == 0;
            var last = i == segments.Count - 1;
            var b = new SegmentButton
            {
                Content = new TextBlock { Text = s.Label, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                CommandParameter = s.Parameter,
                Classes = { "segment" },
                CornerRadius = new CornerRadius(first ? 4 : 0, last ? 4 : 0, last ? 4 : 0, first ? 4 : 0),
                Margin = new Thickness(first ? 0 : -1, 0, 0, 0),   // the borders between segments overlap: one line
            };
            AutomationProperties.SetName(b, s.Label);
            ToolTip.SetTip(b, s.Tip ?? s.Label);
            b.Bind(Button.CommandProperty, new Binding(s.Command));
            b.Bind(ToggleButton.IsCheckedProperty, s.On);
            Grid.SetColumn(b, i);
            row.Children.Add(b);
        }
        section.Children.Add(row);
        _rows[name] = row;
        if (note != null) section.Children.Add(Faint(note));
        into.Children.Add(section);
        return section;
    }

    readonly Dictionary<string, Grid> _rows = [];

    /// <summary>The segment buttons, row by row, left to right.</summary>
    public IEnumerable<SegmentButton> Segments() => _rows.Values.SelectMany(r => r.Children.OfType<SegmentButton>());

    /// <summary>The row's segments (ModelRow, ScopeRow, HeatLossRow, CovolumeRow, CompareRow), left to right.</summary>
    public IReadOnlyList<SegmentButton> SegmentsOf(string row) => _rows[row].Children.OfType<SegmentButton>().ToList();

    /// <summary>The segment to focus when the card opens: the running model's.</summary>
    public SegmentButton FirstFocus => SegmentsOf("ModelRow").FirstOrDefault(b => b.IsChecked == true) ?? SegmentsOf("ModelRow")[0];

    /// <summary>The card scrolls when the room below the button is short (a short window).</summary>
    public void FitHeight(double room) => Scroller.MaxHeight = Math.Max(120, room);
}
