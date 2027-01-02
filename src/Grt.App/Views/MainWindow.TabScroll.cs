// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Grt.App.Views;

public partial class MainWindow
{
    /// <summary>The scroll bar below the file tabs shows while tabs are hidden, and scrolls the tab row. It
    /// stays a solid bar instead of thinning out when the mouse leaves.</summary>
    void HookTabScroll() => HookTabScroll(Tabs);

    /// <summary>Ties <paramref name="tabs"/>' PART_TabsScroll bar to its <see cref="ShrinkTabPanel"/> row: the file tabs
    /// here, the Results tabs in <see cref="ResultsView"/>.</summary>
    internal static void HookTabScroll(TabControl tabs) => tabs.TemplateApplied += (_, e) =>
    {
        var bar = e.NameScope.Find<ScrollBar>("PART_TabsScroll")!;
        // the panel is made on the first layout
        void Attach(object? s, EventArgs a)
        {
            if (tabs.ItemsPanelRoot is not ShrinkTabPanel panel) return;
            tabs.LayoutUpdated -= Attach;
            bar[!RangeBase.MaximumProperty] = panel[!ShrinkTabPanel.ScrollMaximumProperty];
            bar[!ScrollBar.ViewportSizeProperty] = panel[!ShrinkTabPanel.ViewportWidthProperty];
            bar[!!RangeBase.ValueProperty] = panel[!!ShrinkTabPanel.OffsetProperty];
        }
        tabs.LayoutUpdated += Attach;
    };
}
