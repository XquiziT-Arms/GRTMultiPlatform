// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Grt.App.Views;
using Grt.Core.Report;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A long session must not pile up what a page or heading rebuild throws away (GMP got laggy after a while).</summary>
public sealed class LongSessionMemoryTests
{
    static void Collect()
    {
        for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); GC.Collect(); GC.WaitForPendingFinalizers(); }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static List<WeakReference> Pieces(SummaryHeadingView view) =>
        view.Children.SelectMany(c => c is TextBlock t ? t.Inlines!.Cast<object>().Append(t) : [c])
            .Select(o => new WeakReference(o)).ToList();

    [AvaloniaFact]
    public void SummaryHeading_RebuiltOnACompute_LetsTheOldTextGo()
    {
        var view = new SummaryHeadingView();
        var window = new Window { Content = view };
        window.Show();
        view.Lines = SummaryMarkup.Parse("== !!Vmax!! and !!Pmax!!\n----\nplain");
        var old = Pieces(view);
        Assert.NotEmpty(old);

        view.Lines = SummaryMarkup.Parse("== !!Vmax!! and !!Pmax!!\n----\nplain");   // the next compute's heading
        Collect();

        Assert.Equal(0, old.Count(w => w.IsAlive));
        window.Close();
    }

    static WriteableBitmap Picture() => new(new PixelSize(4, 4), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);

    static bool Disposed(WriteableBitmap b)
    {
        try { using (b.Lock()) return false; }
        catch (Exception e) when (e is ObjectDisposedException or NullReferenceException) { return true; }   // Avalonia drops the pixels on Dispose
    }

    [AvaloniaFact]
    public void PageShownAgain_FreesThePicturesOfTheOldPage()
    {
        var made = new List<WriteableBitmap>();
        var page = new DokuPageView
        {
            Images = _ => { var b = Picture(); made.Add(b); return new Image { Source = b }; },
        };
        var image = new DokuImage("a.png", null, null, null, DokuAlign.None, "");
        IReadOnlyList<DokuBlock> blocks =
        [
            new DokuImageBlock(image),
            new DokuParagraph([new DokuText("x", InlineStyle.None), new DokuImageRun(image)]),
        ];
        page.Show(blocks);
        var first = made.ToList();
        Assert.Equal(2, first.Count);

        page.Show(blocks);   // an edit or a resize re-renders the report page

        Assert.All(first, b => Assert.True(Disposed(b), "the old page's picture is still held"));
        Assert.All(made.Skip(2), b => Assert.False(Disposed(b)));
    }

    [AvaloniaFact]
    public void PageEmptied_FreesItsPictures()
    {
        WriteableBitmap? shown = null;
        var page = new DokuPageView { Images = _ => new Image { Source = shown = Picture() } };
        page.Show([new DokuImageBlock(new DokuImage("a.png", null, null, null, DokuAlign.None, ""))]);

        page.Show([]);   // the report or help window closes

        Assert.True(Disposed(shown!));
    }
}
