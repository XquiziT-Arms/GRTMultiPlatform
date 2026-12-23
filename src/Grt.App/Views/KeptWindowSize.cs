// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>A resizable window opens at the size the user last gave it, as GRT keeps CaliberWin,
/// CartridgeDesignWin, … Width and Height in its .cfg. Kept in the session (<see cref="DbColumnPrefs"/>) as
/// "width,height" in DIPs, per window type; each database window keeps its own ("caliber.size"). A window left at the
/// size it opened keeps nothing, so its default still follows the text size; deleting the session starts over.
/// Windows sized to their content, fixed-size dialogs and the main window (its own placement) are left alone.</summary>
public static class KeptWindowSize
{
    public const double MinKeptWidth = 300, MinKeptHeight = 200;   // smaller is no use: a hand-edited session gets the default

    /// <summary>Off in the app's own tests, where one test's resized window would open the next test's at that size;
    /// the tests of this switch it on.</summary>
    public static bool Enabled { get; set; } = true;

    sealed class Opened { public Size Size; }
    static readonly ConditionalWeakTable<Window, Opened> Watched = new();

    /// <summary>Register before <see cref="ScreenFit"/>: the kept size is applied first, then fitted to the screen.</summary>
    public static void Register() => Window.WindowOpenedEvent.AddClassHandler<Window>((w, _) =>
    {
        if (!Enabled || Key(w) is not { } key || Watched.TryGetValue(w, out Opened? _)) return;
        Restore(w, key);
        var opened = new Opened { Size = new(double.NaN, double.NaN) };
        Watched.Add(w, opened);
        // again after ScreenFit has fitted it in Opened, so a size it shrank is not taken for the user's
        w.Opened += (_, _) =>
        {
            opened.Size = w.ClientSize;
            Dispatcher.UIThread.Post(() => opened.Size = w.ClientSize, DispatcherPriority.Background);
        };
        w.Closing += (_, e) =>
        {
            if (!e.Cancel && w.WindowState == WindowState.Normal && w.ClientSize != opened.Size) Keep(w, key);
        };
    });

    /// <summary>The session key for a window, or null for one whose size is not kept.</summary>
    public static string? Key(Window w) => w switch
    {
        MainWindow => null,
        _ when !w.CanResize || w.SizeToContent != SizeToContent.Manual => null,
        DbWindow { DataContext: DbPickerViewModel vm } => vm.Table + ".size",
        _ when w.GetType().Namespace == typeof(KeptWindowSize).Namespace => "window." + w.GetType().Name,
        _ => null,   // a plugin's window
    };

    static void Restore(Window w, string key)
    {
        if (DbColumnPrefs.Get(key) is not { } saved) return;
        var parts = GridLength.ParseLengths(saved).ToList();
        if (parts is not [{ IsAbsolute: true, Value: >= MinKeptWidth } width, { IsAbsolute: true, Value: >= MinKeptHeight } height]) return;
        (w.Width, w.Height) = (Math.Max(w.MinWidth, width.Value), Math.Max(w.MinHeight, height.Value));
    }

    static void Keep(Window w, string key)
    {
        var (width, height) = (Math.Round(w.ClientSize.Width), Math.Round(w.ClientSize.Height));
        if (width < MinKeptWidth || height < MinKeptHeight) return;
        DbColumnPrefs.Set(key, string.Create(CultureInfo.InvariantCulture, $"{width},{height}"));
    }
}
