// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Grt.Core.Report;

namespace Grt.App.ViewModels;

/// <summary>GRT's View ▸ Results &amp; diagram ▸ Configure view of the result values (ConfigResultsValueViewWin): the
/// "Title &amp; Summary" and "Lists of the result values" texts, each with Add and Reset. A blank pref shows GRT's
/// default; Apply saves the default (or blank) as blank, so the built-in heading stays.</summary>
public sealed partial class ResultValuesViewModel : ObservableObject
{
    readonly Action<string?, string?> _apply;

    public ResultValuesViewModel(string? summary, string? lists, Action<string?, string?> apply)
    {
        _apply = apply;
        _summaryText = string.IsNullOrWhiteSpace(summary) ? SummaryMarkup.Default : summary;
        _listsText = string.IsNullOrWhiteSpace(lists) ? ResultValueLists.Default : lists;
    }

    [ObservableProperty] string _summaryText;
    [ObservableProperty] string _listsText;
    [ObservableProperty] int _summaryCaret;
    [ObservableProperty] int _listsCaret;

    /// <summary>OK: the window closes.</summary>
    public event Action? CloseRequested;

    public bool SummaryUses(string source, string name) => SummaryMarkup.Uses(SummaryText, source, name);

    public bool ListsUses(string name) => ResultValueLists.Uses(ListsText, name);

    public void AddSummary(string source, string name)
    {
        var text = SummaryMarkup.Insert(SummaryText, SummaryCaret, source, name);
        int caret = Math.Clamp(SummaryCaret, 0, SummaryText.Length) + text.Length - SummaryText.Length;
        SummaryText = text;
        SummaryCaret = caret;
    }

    public void AddList(string name)
    {
        var text = ResultValueLists.Insert(ListsText, ListsCaret, name);
        int caret = Math.Clamp(ListsCaret, 0, ListsText.Length) + text.Length - ListsText.Length;   // inserts are at or before the caret
        ListsText = text;
        ListsCaret = caret;
    }

    [RelayCommand]
    void ResetSummary() => SummaryText = SummaryMarkup.Default;

    [RelayCommand]
    void ResetLists() => ListsText = ResultValueLists.Default;

    [RelayCommand]
    void Apply() => _apply(Pref(SummaryText, SummaryMarkup.Default), Pref(ListsText, ResultValueLists.Default));

    [RelayCommand]
    void Ok()
    {
        Apply();
        CloseRequested?.Invoke();
    }

    static string? Pref(string text, string standard) =>
        string.IsNullOrWhiteSpace(text) || Norm(text) == Norm(standard) ? null : text;

    static string Norm(string s) => string.Join("\n", s.Replace("\r\n", "\n").Replace('\r', '\n').Trim().Split('\n').Select(l => l.TrimEnd()));
}
