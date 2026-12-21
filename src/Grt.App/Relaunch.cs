// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using System.Diagnostics;

namespace Grt.App;

/// <summary>Starts GMP again after it closed for a restart (a new GUI language): the same program with the same
/// options. Files are left out, the session reopens them.</summary>
public static class Relaunch
{
    /// <summary>How to start <paramref name="processPath"/> again. A macOS bundle opens as a new copy with
    /// <c>open -n</c>; the <c>dotnet</c> host (a development run) gets <paramref name="entryDll"/> first.</summary>
    public static ProcessStartInfo StartInfo(string processPath, string? entryDll, IReadOnlyList<string> options)
    {
        ProcessStartInfo info;
        if (AppArgs.BundleOf(Path.GetDirectoryName(processPath) ?? "") is { } app)
        {
            info = new ProcessStartInfo("/usr/bin/open") { ArgumentList = { "-n", app } };
            if (options.Count > 0) info.ArgumentList.Add("--args");
        }
        else
        {
            info = new ProcessStartInfo(processPath);
            if (entryDll != null && Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                info.ArgumentList.Add(entryDll);
        }
        foreach (var o in options) info.ArgumentList.Add(o);
        info.UseShellExecute = false;
        return info;
    }

    /// <summary>Starts this program again with the options of <paramref name="args"/>; false when it can't.</summary>
    public static bool Start(string[] args)
    {
        if (Environment.ProcessPath is not { } path) return false;
        try
        {
            using var p = Process.Start(StartInfo(path, typeof(Relaunch).Assembly.Location, AppArgs.Options(args)));
            return p != null;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException) { return false; }
    }
}
