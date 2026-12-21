// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>What each answer to the start-up portable questions does (PortableStart decides which is asked).</summary>
public sealed class PortableQuestionsTests : IDisposable
{
    readonly string _tmp = Directory.CreateTempSubdirectory("grtapp-pq-").FullName;
    readonly string _app, _local;

    public PortableQuestionsTests()
    {
        _app = Directory.CreateDirectory(Path.Combine(_tmp, "usb", "GMP")).FullName;
        _local = Path.Combine(_tmp, "profile", "GRTMultiPlatform");
    }

    public void Dispose() => Directory.Delete(_tmp, recursive: true);

    string Data => Path.Combine(_app, UserDb.PortableFolderName);

    [Fact]
    public void Question_HasTwoButtons_AndNamesTheFolder()
    {
        var q = PortableQuestions.Question(new(PortableAsk.CarryOver, "/usb/GMP-old"));
        Assert.Equal(2, q.Buttons.Length);
        Assert.Contains("/usb/GMP-old", q.Message);
    }

    [Fact]
    public void ChooseMode_Portable_MakesUserData()
    {
        Assert.Null(PortableQuestions.Apply(new(PortableAsk.ChooseMode), 1, _app, _local));
        Assert.True(Directory.Exists(Data));
    }

    [Fact]
    public void ChooseMode_Local_IsNotAskedAgain()
    {
        PortableQuestions.Apply(new(PortableAsk.ChooseMode), 0, _app, _local);
        Assert.False(Directory.Exists(Data));
        Assert.Equal(PortableAsk.None, PortableStart.Plan(_app, _local).Ask);
    }

    [Fact]
    public void ClosedWithoutAnswer_ChangesNothing_AndAsksNextTime()
    {
        PortableQuestions.Apply(new(PortableAsk.ChooseMode), -1, _app, _local);
        Assert.False(Directory.Exists(Data));
        Assert.Equal(PortableAsk.ChooseMode, PortableStart.Plan(_app, _local).Ask);
    }

    [Fact]
    public void CopyLocal_Yes_CopiesTheInstalledData()
    {
        Directory.CreateDirectory(_local);
        File.WriteAllText(Path.Combine(_local, "session.json"), "{}");
        Directory.CreateDirectory(Data);
        Assert.Null(PortableQuestions.Apply(new(PortableAsk.CopyLocal, _local), 0, _app, _local));
        Assert.True(File.Exists(Path.Combine(Data, "session.json")));
    }

    [Fact]
    public void CarryOver_Yes_CopiesTheEarlierUserData()
    {
        var old = Path.Combine(_tmp, "usb", "GMP-old");
        Directory.CreateDirectory(Path.Combine(old, UserDb.PortableFolderName));
        File.WriteAllText(Path.Combine(old, UserDb.PortableFolderName, "gun.xml"), "g");
        Assert.Null(PortableQuestions.Apply(new(PortableAsk.CarryOver, old), 0, _app, _local));
        Assert.Equal("g", File.ReadAllText(Path.Combine(Data, "gun.xml")));
    }

    [Fact]
    public void CarryOver_No_IsNotAskedAgain()
    {
        var old = Path.Combine(_tmp, "usb", "GMP-old");
        Directory.CreateDirectory(Path.Combine(old, UserDb.PortableFolderName));
        File.WriteAllText(Path.Combine(old, "GordonsReloadingTool.db"), "db");
        File.WriteAllText(Path.Combine(old, UserDb.PortableFolderName, "gun.xml"), "g");
        PortableQuestions.Apply(new(PortableAsk.CarryOver, old), 1, _app, _local);
        Assert.False(Directory.Exists(Data));
        Assert.Equal(PortableAsk.None, PortableStart.Plan(_app, _local).Ask);
    }

    [Fact]
    public void CopyFails_ReturnsTheReason()
    {
        var error = PortableQuestions.Apply(new(PortableAsk.CopyLocal, Path.Combine(_tmp, "gone")), 0, _app, _local);
        Assert.NotNull(error);
    }

    [Fact]
    public void SessionFolder_IsTheOneTheQuestionIsAbout()
    {
        // P7: the question is shown in the GUI language of the data it offers (or the installed one)
        var old = Path.Combine(_tmp, "usb", "GMP-old");
        Assert.Equal(_local, PortableQuestions.SessionFolder(new(PortableAsk.CopyLocal, _local), "/other"));
        Assert.Equal(Path.Combine(old, UserDb.PortableFolderName), PortableQuestions.SessionFolder(new(PortableAsk.CarryOver, old), _local));
        Assert.Equal(_local, PortableQuestions.SessionFolder(new(PortableAsk.ChooseMode), _local));
    }
}
