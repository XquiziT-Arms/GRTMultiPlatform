// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Diagnostics;

namespace Grt.App.Services;

/// <summary>Where loads live on disk: the Loads folder beside the program, and showing a load in
/// the system's file manager.</summary>
public static class LoadFolder
{
    /// <summary>Where the Open/Save dialogs start: the load's own folder, else the Loads folder; null lets the
    /// system choose.</summary>
    public static string? StartFor(string? loadPath, string? loadsFolder) =>
        Path.GetDirectoryName(loadPath) is { Length: > 0 } dir && Directory.Exists(dir) ? dir
        : loadsFolder != null && Directory.Exists(loadsFolder) ? loadsFolder
        : null;

    /// <summary>Opens the file manager on the load, selected where the system can; on its folder when the file is
    /// gone. Does nothing when the folder is gone too.</summary>
    public static void Show(string loadPath)
    {
        var os = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";
        if (ShowCommand(os, loadPath) is not { } start) return;
        try { Process.Start(start)?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }   // no file manager
    }

    public static ProcessStartInfo? ShowCommand(string os, string loadPath)
    {
        var file = File.Exists(loadPath);
        var dir = Path.GetDirectoryName(loadPath);
        if (!file && (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))) return null;
        switch (os)
        {
            case "windows":   // explorer wants /select,"path" as one raw argument
                return new("explorer.exe", file ? $"/select,\"{loadPath}\"" : $"\"{dir}\"") { UseShellExecute = false };
            case "macos":
                var open = new ProcessStartInfo("open") { UseShellExecute = false };
                if (file) open.ArgumentList.Add("-R");
                open.ArgumentList.Add(file ? loadPath : dir!);
                return open;
            default:   // freedesktop has no portable "select this file"
                var xdg = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
                xdg.ArgumentList.Add(dir!);
                return xdg;
        }
    }
}
