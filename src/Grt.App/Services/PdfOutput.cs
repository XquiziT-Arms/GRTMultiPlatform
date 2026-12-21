// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.App.Services;

/// <summary>Writing a shown page as a PDF: Save PDF writes it to a chosen path; Print sends it to the printer on
/// Windows, and on macOS and Linux (or when that fails) opens it in the system viewer to print from there.</summary>
internal static class PdfOutput
{
    const string StampFormat = "yyyyMMdd-HHmmss-fff";
    static readonly TimeSpan KeepPrints = TimeSpan.FromDays(1);

    /// <summary>Each print has its own subfolder of <paramref name="printFolder"/> (a viewer may still hold the
    /// last one open), and subfolders more than a day old are removed.</summary>
    public static async Task PrintAsync(string printFolder, string fileName, DateTime now, Func<Stream, Task> write,
        IDialogs dialogs, Func<string, bool> printer, Func<string, bool> opener)
    {
        Prune(printFolder, now);
        var stamp = now.ToString(StampFormat, CultureInfo.InvariantCulture);
        var folder = Path.Combine(printFolder, stamp);
        for (int n = 2; Directory.Exists(folder); n++) folder = Path.Combine(printFolder, $"{stamp}-{n}");
        var path = Path.Combine(folder, fileName);
        if (!await WriteAsync(path, write, dialogs)) return;
        if (printer(path)) return;
        if (!opener(path)) await dialogs.ShowErrorAsync(Strings.Format("Report_OpenFailed", path));
    }

    /// <summary>Writes to a temp file next to <paramref name="path"/> and moves it into place, so a failure leaves
    /// no partial PDF; failures are shown.</summary>
    public static async Task<bool> WriteAsync(string path, Func<Stream, Task> write, IDialogs dialogs)
    {
        string? temp = null;
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
            Directory.CreateDirectory(dir);
            temp = Path.Combine(dir, $".{Guid.NewGuid():N}.pdf.tmp");
            await using (var s = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                await write(s);
            File.Move(temp, path, overwrite: true);
            temp = null;
            return true;
        }
        catch (Exception e)
        {
            await dialogs.ShowErrorAsync(Strings.Format("Report_PdfFailed", path, e.Message));
            return false;
        }
        finally
        {
            if (temp != null) try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    static void Prune(string printFolder, DateTime now)
    {
        try
        {
            foreach (var dir in Directory.GetDirectories(printFolder))
            {
                var name = Path.GetFileName(dir);
                if (name.Length < StampFormat.Length) continue;   // "-2" repeats carry a suffix
                if (!DateTime.TryParseExact(name[..StampFormat.Length], StampFormat, CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var at) || now - at <= KeepPrints) continue;
                try { Directory.Delete(dir, true); } catch (Exception) { }   // in use, or not ours to delete: leave it
            }
        }
        catch (Exception) { }   // no folder yet, or unreadable: nothing to prune
    }
}
