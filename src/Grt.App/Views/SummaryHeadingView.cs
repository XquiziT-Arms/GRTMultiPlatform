// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Grt.Core.Report;

namespace Grt.App.Views;

/// <summary>Draws GRT's configured results heading (SummaryMarkup): one text line per line, the '=' sizes as larger
/// text (=== as big as the built-in title), !!highlight!! in the accent color, separators as rules.</summary>
public sealed class SummaryHeadingView : StackPanel
{
    public static readonly StyledProperty<IReadOnlyList<SummaryLine>?> LinesProperty =
        AvaloniaProperty.Register<SummaryHeadingView, IReadOnlyList<SummaryLine>?>(nameof(Lines));

    public IReadOnlyList<SummaryLine>? Lines
    {
        get => GetValue(LinesProperty);
        set => SetValue(LinesProperty, value);
    }

    // Size 0 is the body text; '==' … '======'.
    static readonly double[] Sizes = [12, 12, 13, 16, 18, 20, 22];

    // The accent and rule colors follow the theme through this view's resources; a rebuild ends the old
    // pieces' bindings, or this view would keep every heading a compute has thrown away.
    readonly List<IDisposable> _colours = [];

    public SummaryHeadingView() => Spacing = 1;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LinesProperty) Build();
    }

    void Build()
    {
        foreach (var colour in _colours) colour.Dispose();
        _colours.Clear();
        Children.Clear();
        foreach (var line in Lines ?? [])
        {
            if (line.Rule > 0)
            {
                var rule = new Border { Name = "Rule", Height = line.Rule, Margin = new Thickness(0, 3) };
                _colours.Add(rule.Bind(Border.BackgroundProperty, this.GetResourceObservable(line.Rule == 1 ? "GrtHeaderBg" : "GrtDerived")));
                Children.Add(rule);
                continue;
            }
            var text = new TextBlock { TextWrapping = TextWrapping.Wrap, Inlines = [] };
            if (line.Spans.Count == 0) text.Text = " ";   // an empty line keeps its height
            foreach (var s in line.Spans)
            {
                var run = new Run(s.Text)
                {
                    FontSize = Sizes[s.Size],
                    FontWeight = s.Bold ? FontWeight.Bold : FontWeight.Normal,
                    FontStyle = s.Italic ? FontStyle.Italic : FontStyle.Normal,
                    TextDecorations = s.Underline ? TextDecorations.Underline : null,
                };
                if (s.Highlight) _colours.Add(run.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("GrtAccent")));
                text.Inlines!.Add(run);
            }
            Children.Add(text);
        }
    }
}
