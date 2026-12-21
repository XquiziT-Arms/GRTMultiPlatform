// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia.Controls;

namespace Grt.App.Views;

/// <summary>For the views' <c>async void</c> handlers: an exception is shown in a message over the window instead of
/// ending the app.</summary>
internal static class HandlerGuard
{
    /// <summary>Runs <paramref name="body"/>; an exception becomes a message (<paramref name="message"/> of it, or its
    /// own text) over <paramref name="owner"/>. Never throws.</summary>
    public static async Task RunAsync(Window owner, Func<Task> body, Func<Exception, string>? message = null)
    {
        try { await body(); }
        catch (Exception e) { await ShowAsync(owner, message?.Invoke(e) ?? e.Message); }
    }

    /// <summary><see cref="RunAsync(Window, Func{Task}, Func{Exception, string})"/> for a control's handler: the message
    /// shows over the control's window; with no window (the control left it) the exception is dropped, never thrown.</summary>
    public static async Task RunAsync(Control control, Func<Task> body, Func<Exception, string>? message = null)
    {
        if (TopLevel.GetTopLevel(control) is Window owner) { await RunAsync(owner, body, message); return; }
        try { await body(); }
        catch (Exception e) { System.Diagnostics.Trace.TraceError(e.ToString()); }
    }

    /// <summary>A web link in the system's browser; one that can't be opened says so.</summary>
    public static Task OpenLinkAsync(Window owner, Uri uri) => RunAsync(owner, async () =>
    {
        if (!await owner.Launcher.LaunchUriAsync(uri)) await ShowAsync(owner, Strings.Format("Datasheet_OpenFailed", uri.AbsoluteUri));
    }, e => Strings.Format("Error_OpenFailed", uri.AbsoluteUri, e.Message));

    static async Task ShowAsync(Window owner, string message)
    {
        try { await new PromptWindow(Strings.Get("AppTitle"), message, Strings.Get("Ok")).ShowDialog<int?>(owner); }
        catch { }   // the window is gone: nothing to show it over
    }
}
