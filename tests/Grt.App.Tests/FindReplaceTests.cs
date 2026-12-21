// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.ViewModels;
using Grt.Core;
using Xunit;

namespace Grt.App.Tests;

/// <summary>Edit ▸ Find/Replace.. and Continue search: the search itself and the window's
/// view model over a plain text target.</summary>
public sealed class FindReplaceTests
{
    /// <summary>A text with a selection; each Replace is one step, like an editor's undo.</summary>
    sealed class FakeTarget(string text, bool readOnly = false) : IFindTarget
    {
        public string Text { get; private set; } = text;
        public int SelectionStart { get; private set; }
        public int SelectionEnd { get; private set; }
        public bool IsReadOnly => readOnly;
        public bool IsAlive { get; set; } = true;
        public int Replaces { get; private set; }

        public void Select(int start, int length) => (SelectionStart, SelectionEnd) = (start, start + length);

        public void Replace(int start, int length, string text)
        {
            Text = Text.Remove(start, length).Insert(start, text);
            Replaces++;
            Select(start, text.Length);
        }

        public string Selected => Text[SelectionStart..SelectionEnd];
    }

    readonly FakeDialogs _dialogs = new();
    readonly FindPrefs _prefs = new();

    FindReplaceViewModel Vm(FakeTarget target, string find, string? replace = null)
    {
        var vm = new FindReplaceViewModel(_dialogs, _prefs);
        vm.SetTarget(target);
        vm.FindText = find;
        if (replace != null) { vm.DoReplace = true; vm.ReplaceText = replace; }
        return vm;
    }

    [Fact]
    public void Next_IgnoresCase_AndStartsAt()
    {
        Assert.Equal((4, 3), TextSearch.Next("abc ABC abc", "abc", false, 1, 0, 11));
        Assert.Equal((8, 3), TextSearch.Next("abc ABC abc", "abc", false, 5, 0, 11));
        Assert.Null(TextSearch.Next("abc ABC abc", "abc", false, 9, 0, 11));
    }

    [Fact]
    public void Next_PlainText_IsLiteral_RegexIsAPattern()
    {
        Assert.Equal((3, 3), TextSearch.Next("a.b(.)c", "(.)", false, 0, 0, 7));
        Assert.Equal((0, 2), TextSearch.Next("12 gr", @"\d+", true, 0, 0, 5));
        Assert.Null(TextSearch.Next("12 gr", @"\d+", false, 0, 0, 5));
    }

    [Fact]
    public void Next_StaysInTheRange_AndSkipsEmptyMatches()
    {
        Assert.Null(TextSearch.Next("ab ab ab", "ab", false, 4, 3, 7));
        Assert.Equal((3, 2), TextSearch.Next("ab ab ab", "ab", false, 0, 3, 7));
        Assert.Equal((2, 1), TextSearch.Next("ab1", "[0-9]*", true, 0, 0, 3));
    }

    [Fact]
    public async Task FindNext_SelectsTheMatches_ThenWrapsToTheStart()
    {
        var t = new FakeTarget("Seated 10 thou, seated again");
        var vm = Vm(t, "seated");
        await vm.FindNextAsync();
        Assert.Equal((0, 6), (t.SelectionStart, t.SelectionEnd));
        await vm.FindNextAsync();
        Assert.Equal("seated", t.Selected);
        Assert.Equal(16, t.SelectionStart);
        await vm.FindNextAsync();
        Assert.Equal(0, t.SelectionStart);
        Assert.Empty(_dialogs.Infos);
    }

    [Fact]
    public async Task FromCursor_StartsAtTheSelection_OtherwiseAtTheTop()
    {
        var t = new FakeTarget("ab ab ab");
        t.Select(3, 0);
        var vm = Vm(t, "ab");
        await vm.FindNextAsync();
        Assert.Equal(0, t.SelectionStart);

        t.Select(3, 0);
        vm.SetTarget(t);
        vm.FromCursor = true;
        await vm.FindNextAsync();
        Assert.Equal(3, t.SelectionStart);
    }

    [Fact]
    public async Task NoMatch_IsGrtsNoSearchResults_AndKeepsTheSelection()
    {
        var t = new FakeTarget("abc");
        t.Select(1, 1);
        await Vm(t, "zz").FindNextAsync();
        Assert.Equal(Strings.Get("Find_NoResults"), Assert.Single(_dialogs.Infos));
        Assert.Equal((1, 2), (t.SelectionStart, t.SelectionEnd));
    }

    [Fact]
    public async Task BadRegex_IsAnError()
    {
        var vm = Vm(new FakeTarget("abc"), "(");
        vm.UseRegex = true;
        await vm.FindNextAsync();
        Assert.StartsWith(Strings.Format("Find_BadRegex", "").TrimEnd(), Assert.Single(_dialogs.Errors));
    }

    [Fact]
    public async Task Replace_ASlowRegex_IsAnError_NotACrash()
    {
        var t = new FakeTarget(new string('a', 40) + "!");
        t.Select(0, t.Text.Length);
        var vm = Vm(t, @"(a+)+b", "x");
        vm.UseRegex = true;
        await vm.ReplaceAsync();
        Assert.Equal(Strings.Get("Find_Timeout"), Assert.Single(_dialogs.Errors));   // Too slow, not invalid
        Assert.Equal(0, t.Replaces);
    }

    /// <summary>A regex that runs into the timeout is reported as too slow, not as invalid, on every command.</summary>
    [Theory]
    [InlineData("find")]
    [InlineData("all")]
    public async Task ASlowRegex_IsReportedAsTooSlow(string command)
    {
        var t = new FakeTarget(new string('a', 40) + "!");
        var vm = Vm(t, @"(a+)+b", "x");
        vm.UseRegex = true;
        await (command == "find" ? vm.FindNextAsync() : vm.ReplaceAllAsync());
        Assert.Equal(Strings.Get("Find_Timeout"), Assert.Single(_dialogs.Errors));
        Assert.Equal(new string('a', 40) + "!", t.Text);
    }

    [Fact]
    public async Task Replace_ReplacesTheSelectedMatch_ThenFindsTheNext()
    {
        var t = new FakeTarget("ab ab ab");
        var vm = Vm(t, "AB", "xyz");
        await vm.ReplaceAsync();          // nothing selected yet: finds the first
        Assert.Equal("ab ab ab", t.Text);
        Assert.Equal((0, 2), (t.SelectionStart, t.SelectionEnd));
        await vm.ReplaceAsync();
        Assert.Equal("xyz ab ab", t.Text);
        Assert.Equal((4, 6), (t.SelectionStart, t.SelectionEnd));
        Assert.Equal(1, t.Replaces);
    }

    [Fact]
    public async Task ReplaceAll_IsOneStep_RegexGroupsWork()
    {
        var t = new FakeTarget("10 gr, 12 gr");
        var vm = Vm(t, @"(\d+) gr", "$1 grain");
        vm.UseRegex = true;
        await vm.ReplaceAllAsync();
        Assert.Equal("10 grain, 12 grain", t.Text);
        Assert.Equal(1, t.Replaces);
        Assert.Equal(Strings.Format("Find_Replaced", 2), vm.Status);
    }

    [Fact]
    public async Task ReplaceAll_PlainText_KeepsDollarSigns()
    {
        var t = new FakeTarget("a b a");
        await Vm(t, "a", "$1").ReplaceAllAsync();
        Assert.Equal("$1 b $1", t.Text);
    }

    [Fact]
    public async Task InSelection_LimitsFindAndReplaceAll()
    {
        var t = new FakeTarget("ab [ab ab] ab");
        t.Select(3, 7);
        var vm = Vm(t, "ab", "X");
        Assert.True(vm.CanInSelection);
        vm.InSelection = true;
        await vm.ReplaceAllAsync();
        Assert.Equal("ab [X X] ab", t.Text);
        await vm.FindNextAsync();
        Assert.Equal(Strings.Get("Find_NoResults"), Assert.Single(_dialogs.Infos));
    }

    [Fact]
    public async Task InSelection_TextShortenedAfterOpening_ReplacesInWhatIsLeft()
    {
        var t = new FakeTarget("ab ab ab ab ab ab");
        t.Select(0, 17);
        var vm = Vm(t, "ab", "X");
        vm.InSelection = true;
        t.Replace(5, 12, "");   // the user deletes most of the text while the window is open
        await vm.ReplaceAllAsync();
        Assert.Equal("X X", t.Text);
    }

    [Fact]
    public void ReadOnlyTarget_CannotReplace()
    {
        var vm = Vm(new FakeTarget("abc", readOnly: true), "a", "b");
        Assert.False(vm.CanReplace);
        vm.SetTarget(new FakeTarget("abc"));
        Assert.True(vm.CanReplace);
        vm.DoReplace = false;
        Assert.False(vm.CanReplace);
    }

    [Fact]
    public async Task GoneTarget_DoesNothing()
    {
        var t = new FakeTarget("abc") { IsAlive = false };
        await Vm(t, "a").FindNextAsync();
        Assert.Equal(0, t.SelectionEnd);
        Assert.Empty(_dialogs.Infos);
    }

    [Fact]
    public void Prefs_FollowTheWindow_AndLoadDropsBadValues()
    {
        var vm = Vm(new FakeTarget("abc"), "seat", "Seat");
        vm.UseRegex = true;
        vm.FromCursor = true;
        Assert.Equal(("seat", "Seat", true, true, true), (_prefs.FindText, _prefs.ReplaceText, _prefs.Regex, _prefs.FromCursor, _prefs.DoReplace));

        var p = new FindPrefs();
        p.Load(new LastOpen([], 0, FindText: new string('x', 5000), FindReplaceText: null, FindRegEx: true));
        Assert.Equal("", p.FindText);
        Assert.Equal("", p.ReplaceText);
        Assert.True(p.Regex);
        Assert.False(p.FromCursor);
        Assert.False(p.DoReplace);
    }

    [Fact]
    public async Task Replace_SelectionThatOnlyMatchesInASubstring_IsNotReplaced()
    {
        var t = new FakeTarget("foobar foo");
        t.Select(0, 3);
        var vm = Vm(t, "foo$", "X");
        vm.UseRegex = true;
        await vm.ReplaceAsync();
        Assert.Equal("foobar foo", t.Text);   // "foo" in "foobar" is no match of foo$: nothing replaced, the real one selected
        Assert.Equal((7, 10), (t.SelectionStart, t.SelectionEnd));
        await vm.ReplaceAsync();
        Assert.Equal("foobar X", t.Text);
    }

    [Fact]
    public async Task Replace_OutsideTheSelectionRange_MovesOnInsideItInstead()
    {
        var t = new FakeTarget("ab ab ab");
        t.Select(3, 5);
        var vm = Vm(t, "ab", "X");
        vm.InSelection = true;
        t.Select(0, 2);   // the user moved the selection out of the range
        await vm.ReplaceAsync();
        Assert.Equal("ab ab ab", t.Text);
        Assert.Equal((3, 5), (t.SelectionStart, t.SelectionEnd));
    }

    [Fact]
    public async Task Replace_TimeoutOnTheSelectionCheck_IsReported()
    {
        var t = new FakeTarget(new string('a', 40) + "!");
        t.Select(0, 40);
        var vm = Vm(t, "(a+)+$", "X");
        vm.UseRegex = true;
        await vm.ReplaceAsync();   // must not throw
        Assert.Equal(new string('a', 40) + "!", t.Text);
        Assert.Equal(Strings.Get("Find_Timeout"), Assert.Single(_dialogs.Errors));
    }

    [Fact]
    public void Reload_TakesTheSharedPrefsAgain()
    {
        var vm = Vm(new FakeTarget("abc"), "old", "o");
        _prefs.FindText = "newer";
        _prefs.ReplaceText = "r";
        vm.Reload();
        Assert.Equal(("newer", "r"), (vm.FindText, vm.ReplaceText));
    }

    [Fact]
    public void Save_TruncatesLongTexts_ToWhatLoadAccepts()
    {
        var p = new FindPrefs { FindText = new string('x', 1500) };
        Assert.Equal(FindPrefs.MaxLength, p.Saved(p.FindText).Length);
        Assert.Equal("abc", p.Saved("abc"));
    }
}
