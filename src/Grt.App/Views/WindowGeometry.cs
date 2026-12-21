// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.App.Views;

/// <summary>Plugins expect Win32-style rectangles in the desktop's units. Avalonia's Position is already in those
/// units while Width/Height are logical, so only the size is scaled, by DesktopScaling: physical pixels on Windows
/// and X11 (where it equals RenderScaling), points on macOS (where it is 1 and RenderScaling is 2 on Retina).</summary>
public static class WindowGeometry
{
    public static (int Left, int Top, int Width, int Height) ToPhysical(int x, int y, double width, double height, double scale) =>
        (x, y, (int)Math.Round(width * scale), (int)Math.Round(height * scale));
}
