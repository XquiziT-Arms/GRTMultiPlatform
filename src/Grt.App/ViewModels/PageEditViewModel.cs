// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using Grt.App.Services;

namespace Grt.App.ViewModels;

/// <summary>GRT's DokuTextEditWin: the DokuWiki text of the report's shown page. Save writes it (the user's copy, or
/// the load's template note) and the report redraws.</summary>
public sealed partial class PageEditViewModel : ObservableObject
{
    readonly ReportViewModel _report;
    readonly DocumentViewModel _load;
    readonly IDialogs _dialogs;
    string _saved;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsDirty))] string _text;

    public PageEditViewModel(ReportViewModel report)
    {
        _report = report;
        _load = report.Document;
        _dialogs = _load.Dialogs;
        PageId = report.CurrentId;
        _text = _saved = report.EditText();
        ShowRestore = !report.IsTemplatePage;
        CanRestore = report.CanRestore;
    }

    public string PageId { get; }
    public string Title => Strings.Format("PageEdit_Title", PageId);
    /// <summary>The template note has no original to restore.</summary>
    public bool ShowRestore { get; }
    public bool CanRestore { get; }
    public bool IsDirty => Text != _saved;

    /// <summary>Writes the text. False (the reason shown) when it could not be written; the editor then stays open.</summary>
    public async Task<bool> SaveAsync()
    {
        try
        {
            _report.SavePage(_load, PageId, Text);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("PageEdit_SaveFailed", PageId, e.Message));
            return false;
        }
        _saved = Text;
        OnPropertyChanged(nameof(IsDirty));
        return true;
    }

    /// <summary>"Restore original", after asking. True when the user's copy is gone and the editor may close.</summary>
    public async Task<bool> RestoreAsync()
    {
        if (!CanRestore || !await _dialogs.ConfirmAsync(Strings.Format("PageEdit_RestoreAsk", PageId), Strings.Get("PageEdit_Restore")))
            return false;
        try
        {
            _report.RestorePage(PageId);
            return true;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("PageEdit_RestoreFailed", PageId, e.Message));
            return false;
        }
    }

    /// <summary>Cancel or closing the window: unsaved text asks Save / Don't save / Cancel. True when it may close.</summary>
    public async Task<bool> CanCloseAsync()
    {
        if (!IsDirty) return true;
        return await _dialogs.AskSavePageAsync(PageId) switch
        {
            SaveChoice.Save => await SaveAsync(),
            SaveChoice.Discard => true,
            _ => false,
        };
    }
}
