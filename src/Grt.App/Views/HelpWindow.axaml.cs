// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>GRT's handbook (Help ▸ Documentation, F1); one per app, see <see cref="Help"/>.</summary>
public partial class HelpWindow : Window
{
    HelpViewModel? _vm;
    double _imageWidth;   // the width the pictures were made for
    readonly DispatcherTimer _resized = new() { Interval = TimeSpan.FromMilliseconds(150) };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.Key == Key.F && e.KeyModifiers == FindModifier) { e.Handled = true; FocusSearch(); }
        else if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None) { e.Handled = true; Close(); }
    }

    static KeyModifiers FindModifier => OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    /// <summary>Ctrl+F (Cmd+F on a Mac): the search box, its text selected so typing replaces it.</summary>
    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    // Enter opens the first hit, Down goes to the hits, Escape empties a filled box (an empty one lets Escape close)
    void OnSearchKey(object? sender, KeyEventArgs e)
    {
        if (_vm is not { } vm || e.KeyModifiers != KeyModifiers.None) return;
        switch (e.Key)
        {
            case Key.Enter:
                e.Handled = true;
                vm.OpenHitCommand.Execute(null);
                break;
            case Key.Down when vm.Hits.Count > 0:
                e.Handled = true;
                HitList.SelectedIndex = Math.Max(0, HitList.SelectedIndex);
                (HitList.ContainerFromIndex(HitList.SelectedIndex) as Control ?? HitList).Focus();
                break;
            case Key.Escape when !string.IsNullOrEmpty(vm.SearchText):
                e.Handled = true;
                vm.SearchText = "";
                break;
        }
    }

    void OpenSelectedHit()
    {
        if (_vm is { } vm && HitList.SelectedItem is HelpHit hit) vm.OpenHitCommand.Execute(hit);
    }

    /// <summary>Scrolls the shown page so the hit's passage is at the top, once it is laid out.</summary>
    void OnPassage(int block) => Dispatcher.UIThread.Post(() =>
    {
        if (Page.Highlight != Highlight) ShowPage(keepScroll: true);   // the hit's own page: mark the words now
        UpdateLayout();
        if (Page.BlockControl(block) is not { } c || c.TranslatePoint(default, Page) is not { } at) return;
        Scroller.Offset = new Vector(0, Math.Max(0, at.Y + Page.Margin.Top - 8));
    }, DispatcherPriority.Loaded);

    public HelpWindow()
    {
        InitializeComponent();
        Page.LinkClicked += OnLink;
        SearchBox.AddHandler(KeyDownEvent, OnSearchKey, RoutingStrategies.Tunnel);
        HitList.SelectionChanged += (_, _) => OpenSelectedHit();
        HitList.Tapped += (_, _) => OpenSelectedHit();   // the chosen hit again: back to its passage
        HitList.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; OpenSelectedHit(); } };
        DataContextChanged += (_, _) => Attach(DataContext as HelpViewModel);
        _searched.Tick += (_, _) => ShowPage(keepScroll: true);
        Closed += (_, _) => { _resized.Stop(); _searched.Stop(); ViewLook.Current.PropertyChanged -= OnLookChanged; };
        ViewLook.Current.PropertyChanged += OnLookChanged;
        // the pictures are made at the page width: remake them once the window stops changing width (as the report's)
        _resized.Tick += (_, _) => { _resized.Stop(); ShowPage(keepScroll: true); };
        Scroller.PropertyChanged += (_, e) =>
        {
            if (e.Property != ScrollViewer.ViewportProperty || _vm == null || Math.Abs(ImageWidth() - _imageWidth) < 1) return;
            _resized.Stop();
            _resized.Start();
        };
    }

    double ImageWidth() => Scroller.Viewport.Width > 0 ? Scroller.Viewport.Width - 32 : 900;

    void Attach(HelpViewModel? vm)
    {
        if (_vm != null) { _vm.PropertyChanged -= OnVmChanged; _vm.PassageRequested -= OnPassage; _vm.RenderPrint = null; _vm.ShowPreview = null; _vm.CopyText = null; }
        _vm = vm;
        if (vm == null) return;
        vm.PropertyChanged += OnVmChanged;
        vm.PassageRequested += OnPassage;
        vm.RenderPrint = size => ReportPdf.RenderAsync(vm.Blocks, ReportPageSetup.ForThisComputer(DateTime.Now, size),
            (image, width, _) => HelpImages.Create(image, width));
        vm.ShowPreview = p => new PrintPreviewWindow { DataContext = p }.ShowDialog(this);
        vm.CopyText = async text => { if (Clipboard is { } clipboard) await clipboard.SetTextAsync(text); };
        ShowPage();
    }

    void OnLookChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewLook.Sizes)) ShowPage(keepScroll: true);
    }

    void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HelpViewModel.Blocks)) ShowPage();
        // a new search (or none) re-marks the shown page once typing pauses
        else if (e.PropertyName == nameof(HelpViewModel.SearchText) && Page.Highlight != Highlight)
        {
            _searched.Stop();
            _searched.Start();
        }
    }

    /// <summary>The words the shown page marks: the search box's while it holds a search, else none.</summary>
    string? Highlight => _vm is { IsSearching: true } vm ? vm.SearchText : null;

    readonly DispatcherTimer _searched = new() { Interval = TimeSpan.FromMilliseconds(250) };

    /// <summary>A pending re-mark now (tests: the headless dispatcher runs no timers).</summary>
    internal void MarkSearchNow()
    {
        if (_searched.IsEnabled) ShowPage(keepScroll: true);
    }

    void ShowPage(bool keepScroll = false)
    {
        if (_vm is null) return;
        _searched.Stop();
        Page.Highlight = Highlight;
        var width = _imageWidth = ImageWidth();
        Page.Images = image => HelpImages.Create(image, width);
        Page.Scale = ViewLook.Current.Sizes.Gui;   // Follows View ▸ Text size
        Page.Show(_vm.Blocks);
        if (!keepScroll) Scroller.Offset = default;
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
