// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Runtime.ExceptionServices;
using Avalonia.Controls;

namespace Grt.App.Views;

/// <summary>GRT's DownloadWin: a text, a progress bar (indeterminate until the work reports 0…1) and Cancel. Cancel
/// or closing the window cancels the work; the window closes itself when the work ends.</summary>
public partial class ProgressWindow : Window
{
    readonly CancellationTokenSource _cts = new();
    bool _finished;

    public ProgressWindow() => InitializeComponent();

    public ProgressWindow(string title, string text) : this()
    {
        Title = title;
        Message.Text = text;
        CancelButton.Click += (_, _) => _cts.Cancel();
        Closing += (_, _) => { if (!_finished) _cts.Cancel(); };
    }

    public double Value => Bar.Value;

    /// <summary>Shows the window modally over <paramref name="owner"/> while <paramref name="work"/> runs. True when
    /// it finished, false when canceled; its other errors are rethrown after the window has closed.</summary>
    public async Task<bool> RunAsync(Window owner, Func<IProgress<double>, CancellationToken, Task> work)
    {
        var shown = ShowDialog(owner);
        Exception? error = null;
        var done = false;
        try
        {
            await work(new Progress<double>(v =>
            {
                Bar.IsIndeterminate = false;
                Bar.Value = v;
            }), _cts.Token);
            done = true;
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested) { }
        catch (Exception e) { error = e; }
        _finished = true;
        Close();
        await shown;
        _cts.Dispose();
        if (error != null) ExceptionDispatchInfo.Throw(error);
        return done;
    }
}
