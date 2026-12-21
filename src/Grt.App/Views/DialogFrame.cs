// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace Grt.App.Views;

/// <summary>GRT's assistant dialogs: a fixed size and, on Windows, only the close button in the title bar
/// (Avalonia 11.2 has no CanMinimize, so the minimize box is taken off the native window once it is open).</summary>
static class DialogFrame
{
    public static void CloseOnly(Window w)
    {
        w.CanResize = false;
        if (!OperatingSystem.IsWindows()) return;
        w.Opened += (_, _) =>
        {
            if (w.TryGetPlatformHandle()?.Handle is not { } hwnd || hwnd == 0) return;
            var style = GetWindowLongPtr(hwnd, GwlStyle);
            SetWindowLongPtr(hwnd, GwlStyle, style & ~(nint)(WsMinimizeBox | WsMaximizeBox));
            SetWindowPos(hwnd, 0, 0, 0, 0, 0, SwpFrameChanged | SwpNoMove | SwpNoSize | SwpNoZOrder | SwpNoActivate);
        };
    }

    const int GwlStyle = -16;
    const int WsMinimizeBox = 0x00020000, WsMaximizeBox = 0x00010000;
    const uint SwpNoSize = 0x1, SwpNoMove = 0x2, SwpNoZOrder = 0x4, SwpNoActivate = 0x10, SwpFrameChanged = 0x20;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
}
