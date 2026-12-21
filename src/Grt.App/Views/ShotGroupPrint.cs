// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>A Shot group tab's picture in the report: the whole picture with everything
/// the tab draws on it (groups, statistics box, notes, reference), fitted into the control. Lines and text keep the
/// size they have on screen, so the print looks like the tab's pane with the picture fitted. The hint line and the
/// grabs are not drawn. Read-only: the calculator is only drawn.</summary>
public sealed class ShotGroupPrint : Control
{
    Bitmap? _bitmap;

    public ShotGroupPrint(ShotGroupViewModel calc) => Calc = calc;

    /// <summary>The calculator drawn: the tab's own, so the print shows the tab as it is (its units, the selected group).</summary>
    public ShotGroupViewModel Calc { get; }

    /// <summary>Screen pixels per picture pixel at the control's size (tests).</summary>
    internal double Zoom => Calc.Sheet.Picture is { Width: >= 1, Height: >= 1 } p && Bounds.Width > 0 && Bounds.Height > 0
        ? Math.Min(Bounds.Width / p.Width, Bounds.Height / p.Height) : 0;

    public override void Render(DrawingContext ctx)
    {
        if (Calc.Sheet.Picture is not { Width: >= 1, Height: >= 1 } pic || Zoom is not (> 0 and var zoom)) return;
        // decoded once per control; not disposed by hand: the printed pages record what it drew (as the gallery's
        // pictures, it goes with the control)
        _bitmap ??= ShotGroupView.Decode(pic);
        using (ctx.PushTransform(Matrix.CreateScale(zoom, zoom)))
            ShotGroupView.Draw(ctx, Calc, _bitmap, 1 / zoom);
    }
}
