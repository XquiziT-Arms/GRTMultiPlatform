// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Services;
using Grt.Core;

namespace Grt.App.ViewModels;

public sealed partial class MainWindowViewModel
{
    /// <summary>A QuickLOAD load (.dat) opens as a new, unsaved load: what the file holds in GMP's units,
    /// its caliber, bullet and powder looked up as Gordon's does, then a tester's note on checking an import, with what
    /// was found. A caliber found nowhere may then be saved as the user's own.</summary>
    async Task<LoadDocument?> ImportQuickLoadAsync(string path, List<(MainWindowViewModel Window, LoadDocument Doc)>? opened)
    {
        await DbOpenedAsync();
        QuickLoadLoad load;
        try
        {
            load = QuickLoadLoads.Read(path, QuickLoadLookup.From(Db, _user));
        }
        catch (FormatException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_NotALoad", path));
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Strings.Format("Error_OpenFailed", path, e.Message));
            return null;
        }
        var doc = Adopt(() =>
        {
            _ws.Add(load.Document);
            return load.Document;
        });
        opened?.Add((this, doc));
        await _dialogs.ShowAlertAsync(Strings.Get("QlImport_Title"), QuickLoadNote(load), Strings.Get("Ok"));
        if (load.CaliberFound == null && load.Caliber.Trim().Length > 0
            && await _dialogs.AskAlertAsync(Strings.Get("QlImport_Title"), Strings.Format("QlLoad_SaveCaliber", load.Caliber),
                Strings.Get("QlLoad_SaveYes"), Strings.Get("QlLoad_SaveNo"))
            && Tabs.FirstOrDefault(t => t.Document == doc) is { } tab
            && tab.Groups.FirstOrDefault(g => g.Def.DbTable == "caliber") is { } group)
            await tab.AddToDbCommand.ExecuteAsync(group);
        return doc;
    }

    /// <summary>The note after a QuickLOAD load: what was found for its caliber, bullet and powder, then a tester's
    /// disclaimer (units, caliber, powder) in GMP's own words.</summary>
    internal static string QuickLoadNote(QuickLoadLoad load)
    {
        string Line(string key, string? found, string file) => Strings.Format(key,
            found ?? (file.Trim().Length == 0 ? "–" : Strings.Format("QlLoad_NotFound", file.Trim())));
        return string.Join("\n\n",
            Strings.Get("QlImport_Intro"),
            string.Join("\n", Line("QlLoad_Caliber", load.CaliberFound, load.Caliber),
                Line("QlLoad_Bullet", load.BulletFound, load.Bullet),
                Line("QlLoad_Powder", load.PowderFound, load.Powder)),
            Strings.Get("QlImport_Units"), Strings.Get("QlImport_Caliber"), Strings.Get("QlImport_Powder"));
    }
}
