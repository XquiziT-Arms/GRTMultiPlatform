// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;

namespace Grt.App.Services;

/// <summary>The printers the user can print to, and the default one (Windows only; empty elsewhere).</summary>
public sealed record InstalledPrinters(IReadOnlyList<string> Names, string? Default)
{
    public static readonly InstalledPrinters None = new([], null);
}

/// <summary>Sends a PDF to the printer: the shell's "print" action on Windows (the PDF app prints it on the default
/// printer), or its "printto" action for a printer picked in the print preview (GRT's Windows print dialog lets
/// the user pick one too). macOS and Linux have no such actions, so Print returns false there and the caller opens
/// the PDF in the system viewer, whose print dialog chooses the printer and copies (as GRT's OS print dialog does). lp
/// is not used: it printed at once to the default printer with no choice and could hold the window while CUPS
/// answered.</summary>
public static class SystemPrinter
{
    static string Os => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    /// <summary>False when nothing took the job (not Windows, or no "print" action for PDFs).</summary>
    public static bool Print(string path) => Start(StartInfo(path, Os));

    /// <summary>To the named printer; false when nothing took the job (not Windows, or the PDF app has no "printto"
    /// action), so the caller opens the viewer rather than printing on another printer.</summary>
    public static bool PrintTo(string path, string printer) => Start(StartInfo(path, Os, printer));

    static bool Start(ProcessStartInfo? info)
    {
        if (info == null) return false;
        try
        {
            using var p = Process.Start(info);
            return true;   // the PDF app may hand off to a running copy and return null
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return false;
        }
    }

    /// <summary>The shell's print action on Windows (printto with the printer's name when one is given); null
    /// elsewhere (the viewer prints).</summary>
    internal static ProcessStartInfo? StartInfo(string path, string os, string? printer = null) =>
        os != "windows" ? null
        : printer is { Length: > 0 }
            ? new ProcessStartInfo(path) { UseShellExecute = true, Verb = "printto", Arguments = $"\"{printer}\"" }
            : new ProcessStartInfo(path) { UseShellExecute = true, Verb = "print" };

    /// <summary>The user's printers from the registry (HKCU …\Devices, every printer the user can print to) and the
    /// default one (…\Windows "Device"); none outside Windows or when the registry cannot be read.</summary>
    public static InstalledPrinters Installed()
    {
        if (!OperatingSystem.IsWindows()) return InstalledPrinters.None;
        try
        {
            const string nt = @"Software\Microsoft\Windows NT\CurrentVersion\";
            using var devices = Registry.CurrentUser.OpenSubKey(nt + "Devices");
            using var windows = Registry.CurrentUser.OpenSubKey(nt + "Windows");
            var names = devices?.GetValueNames().Where(n => n.Length > 0).Order(StringComparer.CurrentCultureIgnoreCase)
                .ToList() ?? [];
            return new InstalledPrinters(names, DefaultFromDevice(windows?.GetValue("Device") as string));
        }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException)
        {
            return InstalledPrinters.None;
        }
    }

    /// <summary>The printer's name in Windows' "Device" value ("name,winspool,Ne01:"); null when empty.</summary>
    internal static string? DefaultFromDevice(string? device)
    {
        if (string.IsNullOrWhiteSpace(device)) return null;
        // the name may itself hold commas (network printers rarely do); the last two fields are driver and port
        var parts = device.Split(',');
        var name = parts.Length >= 3 ? string.Join(",", parts[..^2]) : parts[0];
        return name.Trim() is { Length: > 0 } n ? n : null;
    }
}
