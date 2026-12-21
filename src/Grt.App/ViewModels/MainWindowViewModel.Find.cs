// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.App.ViewModels;

/// <summary>Edit ▸ Find/Replace.. (Ctrl+F) and Continue search.. (F3).</summary>
public sealed partial class MainWindowViewModel
{
    /// <summary>Find/Replace's texts and switches: one for the app, kept in the session.</summary>
    public FindPrefs FindPrefs { get; init; } = new();

    FindReplaceViewModel? _find;

    /// <summary>This window's Find/Replace (made on first use).</summary>
    public FindReplaceViewModel Find => _find ??= new FindReplaceViewModel(_dialogs, FindPrefs);

    /// <summary>Find/Replace..: the window, now working on <paramref name="target"/>.</summary>
    public void FindReplace(IFindTarget target)
    {
        Find.Reload();
        Find.SetTarget(target);
        _dialogs.ShowFindReplace(Find);
    }

    /// <summary>Continue search..: the last search again after the selection, or the window when nothing was searched
    /// yet.</summary>
    public async Task ContinueSearchAsync(IFindTarget target)
    {
        Find.Reload();
        if (string.IsNullOrEmpty(Find.FindText))
        {
            FindReplace(target);
            return;
        }
        if (Find.Target != target) Find.SetTarget(target);
        await Find.FindNextFromSelectionAsync();
    }
}
