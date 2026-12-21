// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;

namespace Grt.App.Views;

/// <summary>GRT's top band of the results diagram (RenderDiagram_text + the propellant graph): the summary heading, the
/// result lines and lists, and the propellant chart in the top-right corner. The results tab and File ▸ Export
/// results-diagram as picture.. both show it.</summary>
public partial class DiagramHeaderView : UserControl
{
    public static readonly StyledProperty<bool> ShowPropellantGraphProperty =
        AvaloniaProperty.Register<DiagramHeaderView, bool>(nameof(ShowPropellantGraph), true);

    /// <summary>View ▸ Propellant graph.</summary>
    public bool ShowPropellantGraph
    {
        get => GetValue(ShowPropellantGraphProperty);
        set => SetValue(ShowPropellantGraphProperty, value);
    }

    /// <summary>The propellant graph in the light (Default) preset, for a picture or paper.</summary>
    public bool Print { get => PropellantChart.Print; set => PropellantChart.Print = value; }

    public DiagramHeaderView() => InitializeComponent();

    /// <summary>The tab's BNP1 powder values, so the chart draws BNP1's model in BNP1 mode.</summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        PropellantChart.Bnp1 = (DataContext as ViewModels.DocumentViewModel)?.Bnp1Panel;
    }
}
