// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using TestSupport;
using Xunit;
using Avalonia.Media.Imaging;

namespace Grt.App.Tests;

public class AppendixTabViewModelTests
{
    static readonly LoadDocument Doc = AppendixFixture.Doc(Samples.Load(Samples.Ladder));

    static AppendixTabViewModel Vm(AppendixTab t) => AppendixTabViewModel.For(t, Doc, () => UnitSet.Metric, new FakeDialogs());

    [Theory]
    [InlineData("Note", "Note")]
    [InlineData("Notes", "Notes")]
    [InlineData("Imported Measurement", "Impo..")]
    [InlineData("My Note", "My N..")]
    [InlineData("Group 1", "Grou..")]
    [InlineData("  Pad  ", "Pad")]
    public void Shorten_KeepsShortTitles_CutsLongOnes(string title, string shortTitle)
    {
        Assert.Equal(shortTitle, AppendixTabViewModel.Shorten(title));
    }

    [SampleFact]
    public void For_PicksTheViewModelAndIconPerKind()
    {
        Assert.Equal("IconNote", Assert.IsType<NoteTabViewModel>(Vm(new NoteTab(1, "n", false, true, ""))).IconKey);
        Assert.Equal("IconMeasurement", Assert.IsType<MeasurementTabViewModel>(Vm(new MeasurementTab(1, "m", false, true, []))).IconKey);
        Assert.Equal("IconGallery", Assert.IsType<GalleryTabViewModel>(Vm(new GalleryTab(1, "g", false, true, []))).IconKey);
        Assert.Equal("IconShotGroup", Assert.IsType<ShotGroupTabViewModel>(Vm(new ShotGroupTab(1, "s", false, true))).IconKey);
        Assert.Equal("IconFile", Assert.IsType<PlaceholderTabViewModel>(Vm(new UnknownTab(1, "u", false, true, "Report"))).IconKey);
    }

    [SampleFact]
    public void Placeholder_SaysWhy()
    {
        Assert.Equal("This tab can't be shown yet. It is kept when you save.", ((PlaceholderTabViewModel)Vm(new UnknownTab(1, "u", false, true, "Report"))).Message);
    }

    [SampleFact]
    public void Base_CarriesTitleAndFlags()
    {
        var vm = Vm(new NoteTab(1, "Imported Measurement", true, false, ""));
        Assert.Equal(("Imported Measurement", "Impo..", true, false), (vm.Title, vm.ShortTitle, vm.HasFocus, vm.ShowInReport));
    }

    [SampleFact]
    public void NoteText_CrLf_IsOneLineBreak()
    {
        var vm = (NoteTabViewModel)Vm(new NoteTab(1, "n", false, true, "a\r\nb\rc"));
        Assert.Equal("a\nb\nc", vm.Text);
    }

    [SampleAvaloniaFact]
    public void GalleryCards_HeaderAndPicture()
    {
        var g = (GalleryTab)LoadAppendix.Read(TestSupport.AppendixFixture.Doc(Samples.Load(Samples.Ladder)))[2];
        var cards = ((GalleryTabViewModel)Vm(g)).Cards;
        Assert.Equal("dot.png (1 × 1 px, 0 KB)", cards[0].Header);
        Assert.True(cards[0].HasImage);
        Assert.Equal(1, cards[0].Image!.PixelSize.Width);
        Assert.Equal("sheet.xls (0 × 0 px, 0 KB)", cards[1].Header);
        Assert.False(cards[1].HasImage);
        Assert.Equal("XLS", cards[1].Extension);
    }

    [SampleAvaloniaFact]
    public void GalleryCard_UndecodablePicture_ShowsFileIcon()
    {
        var card = ((GalleryTabViewModel)Vm(new GalleryTab(1, "g", false, true, [new GalleryItem("bad.png", "png", 9, 9, [1, 2, 3])]))).Cards[0];
        Assert.False(card.HasImage);
        Assert.Equal("PNG", card.Extension);
    }

    [SampleAvaloniaFact]
    public void GalleryCard_LargePicture_IsDecodedAtCardSize()
    {
        using var ms = new MemoryStream();
        using (var big = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(3000, 20), new Avalonia.Vector(96, 96),
                   Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul))
            big.Save(ms, PngBitmapEncoderOptions.Default);
        var card = ((GalleryTabViewModel)Vm(new GalleryTab(1, "g", false, true, [new GalleryItem("big.png", "png", 3000, 20, ms.ToArray())]))).Cards[0];
        Assert.True(card.HasImage);
        Assert.Equal(GalleryCardViewModel.DecodeWidth, card.Image!.PixelSize.Width);
    }

    [SampleAvaloniaFact]
    public void GalleryTab_Dispose_ReleasesThePictures()
    {
        var g = (GalleryTab)LoadAppendix.Read(TestSupport.AppendixFixture.Doc(Samples.Load(Samples.Ladder)))[2];
        var vm = (GalleryTabViewModel)Vm(g);
        Assert.True(vm.Cards[0].HasImage);
        vm.Dispose();
        Assert.Null(vm.Cards[0].Image);
    }
}
