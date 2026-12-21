// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Grt.App.ViewModels;
using Grt.Core.Report;

namespace Grt.App.Views;

/// <summary>The simulation report: GRT's report pages for the selected load (one window per main window).</summary>
public partial class ReportWindow : Window
{
    ReportViewModel? _vm;
    (string Id, DocumentViewModel Doc)? _shown;   // what the page showed last: a live refresh keeps the scroll position

    double _imageWidth;   // the width the pictures were made for
    readonly DispatcherTimer _resized = new() { Interval = TimeSpan.FromMilliseconds(150) };

    /// <summary>Escape closes, as in the help window.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None) { e.Handled = true; Close(); }
    }

    public ReportWindow()
    {
        InitializeComponent();
        Page.LinkClicked += OnLink;
        DataContextChanged += (_, _) => Attach(DataContext as ReportViewModel);
        Closed += (_, _) => { _resized.Stop(); _vm?.Detach(); };
        // the pictures are made at the page width: remake them once the window stops changing width
        _resized.Tick += (_, _) => { _resized.Stop(); ShowPage(); };
        Scroller.PropertyChanged += (_, e) =>
        {
            if (e.Property != ScrollViewer.ViewportProperty || _vm == null || Math.Abs(ImageWidth() - _imageWidth) < 1) return;
            _resized.Stop();
            _resized.Start();
        };
    }

    double ImageWidth() => Scroller.Viewport.Width > 0 ? Scroller.Viewport.Width - 32 : 900;

    void Attach(ReportViewModel? vm)
    {
        if (_vm != null) { _vm.PropertyChanged -= OnVmChanged; _vm.WritePdf = null; _vm.RenderPrint = null; _vm.ShowPreview = null; }
        _vm = vm;
        if (vm == null) return;
        vm.PropertyChanged += OnVmChanged;
        Func<DokuImage, double, bool, Control?> images = (image, width, print) => ReportImages.Create(image, vm.Document, width, print);
        ReportPageSetup Setup(int textSize) => ReportPageSetup.ForThisComputer(DateTime.Now, textSize);
        vm.WritePdf = s => ReportPdf.WriteAsync(s, vm.Blocks, Setup(PrintPrefs.TextSize), images);
        vm.RenderPrint = size => ReportPdf.RenderAsync(vm.Blocks, Setup(size), images);
        vm.ShowPreview = p => new PrintPreviewWindow { DataContext = p }.ShowDialog(this);
        ShowPage();
    }

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReportViewModel.Blocks)) ShowPage();
    }

    void ShowPage()
    {
        if (_vm is not { } vm) return;
        var width = _imageWidth = ImageWidth();
        Page.Images = image => ReportImages.Create(image, vm.Document, width);
        Page.Show(vm.Blocks);
        var now = (vm.CurrentId, vm.Document);
        if (_shown != now) Scroller.Offset = default;
        _shown = now;
    }

    // async void: what fails is shown, it never ends the app
    async void OnLink(string target) => await HandlerGuard.RunAsync(this, async () =>
    {
        if (_vm is not { } vm) return;
        if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(target, UriKind.Absolute, out var uri)) await HandlerGuard.OpenLinkAsync(this, uri);
            return;
        }
        vm.Navigate(target);
    });
}
