// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using System.Diagnostics;

namespace Grt.App.Services;

/// <summary>Opens a file in the system's default app: shell open on Windows, <c>open</c> on macOS, <c>xdg-open</c>
/// on Linux.</summary>
public static class SystemOpener
{
    /// <summary>False when the opener could not be started.</summary>
    public static bool Open(string path)
    {
        var os = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";
        try
        {
            using var p = Process.Start(StartInfo(path, os));
            return p != null || os == "windows";   // a shell open may hand off to a running viewer and return null
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return false;
        }
    }

    internal static ProcessStartInfo StartInfo(string path, string os)
    {
        if (os == "windows") return new ProcessStartInfo(path) { UseShellExecute = true };
        var p = new ProcessStartInfo(os == "macos" ? "open" : "xdg-open") { UseShellExecute = false };
        p.ArgumentList.Add(path);
        return p;
    }
}
