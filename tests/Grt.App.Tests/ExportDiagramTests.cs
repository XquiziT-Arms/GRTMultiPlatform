// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Grt.Engine;
using Xunit;

namespace Grt.App.Tests;

/// <summary>GRT's ExportDiagramWin: width, height, output, colour preset and
/// "Show exported file"; the output and size kept as GRT's ExportDiagramWinImage* prefs.</summary>
public sealed class ExportDiagramTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grt-expdia-").FullName;
    readonly FakeDialogs _dialogs = new();
    readonly List<string> _opened = [];

    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    [Fact]
    public void Defaults_AreGrts()
    {
        var vm = new ExportDiagramViewModel(new ExportDiagramPrefs());
        Assert.Equal("1400", vm.Width);
        Assert.Equal("650", vm.Height);
        Assert.Equal(0, vm.Output);
        Assert.Equal(["Complete", "Diagram only", "Propellant graph only"], vm.Outputs);
        Assert.Equal(["currently used preset", "Default", "DefaultDark"], vm.Styles);
        Assert.Equal(0, vm.Style);
        Assert.False(vm.ShowAfter);
    }

    [Theory]
    [InlineData(0, false)]   // the screen's colours are DefaultDark's
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void Accept_GivesTheChoice_AndKeepsOutputAndSize(int style, bool light)
    {
        var prefs = new ExportDiagramPrefs();
        var vm = new ExportDiagramViewModel(prefs) { Width = " 800 ", Height = "500", Output = 2, Style = style, ShowAfter = true };
        Assert.Equal(new ExportDiagramChoice(DiagramOutput.PropellantOnly, 800, 500, light, true), vm.Accept());
        Assert.Equal((2, 800, 500), (prefs.Output, prefs.Width, prefs.Height));
        var again = new ExportDiagramViewModel(prefs);
        Assert.Equal(("800", "500", 2), (again.Width, again.Height, again.Output));
    }

    [Theory]
    [InlineData("", "650")]
    [InlineData("abc", "650")]
    [InlineData("0", "650")]
    [InlineData("1400", "-5")]
    [InlineData("20001", "650")]
    [InlineData("16385", "650")]     // a side past DrawingExport.MaxPx
    [InlineData("20000", "20000")]   // 1.6 GB of surface
    [InlineData("10001", "10000")]   // just past 100 megapixels
    public void Accept_BadSize_IsNull_PrefsUntouched(string w, string h)
    {
        var prefs = new ExportDiagramPrefs();
        var vm = new ExportDiagramViewModel(prefs) { Width = w, Height = h };
        Assert.False(vm.IsValid);
        Assert.Null(vm.Accept());
        Assert.Equal((0, 1400, 650), (prefs.Output, prefs.Width, prefs.Height));
    }

    [Theory]
    [InlineData("16384", "650")]
    [InlineData("10000", "10000")]
    public void Accept_LargestSizes_AreValid(string w, string h)
    {
        var vm = new ExportDiagramViewModel(new ExportDiagramPrefs()) { Width = w, Height = h };
        Assert.True(vm.IsValid);
        Assert.NotNull(vm.Accept());
    }

    /// <summary>Too many pixels marks both fields, whichever one was typed last.</summary>
    [Fact]
    public void TooManyPixels_MarksBothFieldsInvalid()
    {
        var vm = new ExportDiagramViewModel(new ExportDiagramPrefs()) { Width = "15000" };
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        vm.Height = "15000";
        Assert.True(vm.WidthInvalid);
        Assert.True(vm.HeightInvalid);
        Assert.Contains(nameof(vm.WidthInvalid), changed);
    }

    [Fact]
    public void Prefs_SurviveTheSession()
    {
        var prefs = new ExportDiagramPrefs { Output = 1, Width = 900, Height = 300 };
        var back = new ExportDiagramPrefs();
        back.Load(prefs.Output, prefs.Width, prefs.Height);
        Assert.Equal((1, 900, 300), (back.Output, back.Width, back.Height));
        back.Load(7, -1, null);   // a bad or missing pref → GRT's default
        Assert.Equal((0, 1400, 650), (back.Output, back.Width, back.Height));
    }

    MainWindowViewModel Main(Workspace ws, ReloadingDb db) =>
        new(ws, db, TestUserDb.Unused(), _dialogs, a => a()) { Opener = p => { _opened.Add(p); return true; } };

    [SampleAvaloniaFact]
    public async Task Command_SavesThePicture_SuggestsTheLoadName_OpensItWhenAsked()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var main = Main(ws, db);
        var load = Path.Combine(_tmp, "006 test.grtload");
        File.Copy(Samples.First, load);
        await main.OpenPathAsync(load);
        var png = Path.Combine(_tmp, "006 test.png");
        _dialogs.ExportDiagrams.Enqueue(new ExportDiagramChoice(DiagramOutput.DiagramOnly, 320, 200, false, true));
        _dialogs.PictureSaves.Enqueue(png);
        await main.ExportResultsDiagramCommand.ExecuteAsync(null);
        Assert.Equal(["006 test.png"], _dialogs.PictureNames);
        Assert.Equal([Strings.Get("ExpDia_Title")], _dialogs.PictureTitles);
        Assert.Equal(0x89, File.ReadAllBytes(png)[0]);
        Assert.Equal([png], _opened);
    }

    /// <summary>Any failure to write (here a path the system refuses outright) is a message, not a crash.</summary>
    [SampleAvaloniaFact]
    public async Task Command_BadPath_ShowsAnError()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var main = Main(ws, db);
        await main.OpenPathAsync(Samples.First);
        _dialogs.ExportDiagrams.Enqueue(new ExportDiagramChoice(DiagramOutput.DiagramOnly, 320, 200, false, true));
        _dialogs.PictureSaves.Enqueue(Path.Combine(_tmp, "bad\0name.png"));
        await main.ExportResultsDiagramCommand.ExecuteAsync(null);
        Assert.Single(_dialogs.Errors);
        Assert.Empty(_opened);
    }

    [SampleAvaloniaFact]
    public async Task Command_Cancelled_WritesNothing()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var main = Main(ws, db);
        await main.OpenPathAsync(Samples.First);
        await main.ExportResultsDiagramCommand.ExecuteAsync(null);   // dialog cancelled
        Assert.Empty(_dialogs.PictureNames);
        _dialogs.ExportDiagrams.Enqueue(new ExportDiagramChoice(DiagramOutput.Complete, 320, 200, false, true));
        await main.ExportResultsDiagramCommand.ExecuteAsync(null);   // save dialog cancelled
        Assert.Single(_dialogs.PictureNames);
        Assert.Empty(_opened);
        Assert.Empty(Directory.GetFiles(_tmp, "*.png"));
    }

    [Fact]
    public void Command_NeedsALoad()
    {
        using var ws = new Workspace(new Settings(), TimeSpan.FromMilliseconds(20));
        using var db = ReloadingDb.Open(Path.Combine(_tmp, "no-such.db"));
        using var main = Main(ws, db);
        Assert.False(main.ExportResultsDiagramCommand.CanExecute(null));
    }
}
