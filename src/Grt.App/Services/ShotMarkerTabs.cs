// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.App.ViewModels;
using Grt.Core;
using Grt.Core.Import;
using Grt.Core.Import.ShotMarker;

namespace Grt.App.Services;

/// <summary>Import ▸ ShotMarker and the "+" menu's ShotMarker item: asks for the exports (or takes a gallery file),
/// lists their strings with ticks, then adds for each ticked string a Measurement tab with its velocities and a Shot
/// group tab with the target, impacts, scores and ShotMarker's statistics, all as one undo step.</summary>
internal static class ShotMarkerTabs
{
    /// <summary>The IDs of the tabs added, first to last (none when canceled, locked or nothing was read), and the
    /// problems to show.</summary>
    internal static async Task<(List<long> Added, List<string> Problems)> ImportAsync(IDialogs dialogs, LoadDocument doc,
        GalleryItem? fromGallery = null)
    {
        var added = new List<long>();
        var problems = new List<string>();
        IReadOnlyList<string> files = fromGallery != null ? [fromGallery.Name]
            : await dialogs.OpenImportFilesAsync(Strings.Get("Import_ShotMarker"), ImportFileKind.ShotMarker);
        if (files.Count == 0) return (added, problems);

        var strings = new List<SmString>();
        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            var log = new List<string>();
            var read = fromGallery != null ? ShotMarkerImport.Read(fromGallery.Name, fromGallery.Data, log) : ShotMarkerImport.Read(file, log);
            if (read.Count == 0)
                problems.Add(log.Count > 0 ? Strings.Format("Import_Failed", name, log[^1]) : Strings.Format("ShotMarker_NoStrings", name));
            strings.AddRange(read);
        }
        if (strings.Count == 0) return (added, problems);

        var vm = new ShotMarkerImportViewModel(string.Join(", ", files.Select(Path.GetFileName)), strings);
        if (!await dialogs.ShowShotMarkerImportAsync(vm)) return (added, []);
        // the load may have been locked while the dialog was open
        if (doc.Locked) return (added, problems);

        var bulletMm = doc.GetNumber("projectile", "Dbul");
        var picked = new List<(SmString S, XElement? Charge, XElement? Group)>();
        foreach (var s in vm.Chosen)
        {
            var face = ShotMarkerImport.Face(s);
            var group = s.Shots.Any(sh => sh.IsImported)
                ? ShotMarkerImport.ShotGroupTab(s, face, ShotMarkerRenderer.Render(s, face, RenderOptions.ForGrt),
                    double.IsFinite(bulletMm) ? bulletMm : 0)
                : null;
            var charge = ShotMarkerImport.Charge(s);
            if (charge == null && group == null) problems.Add(Strings.Format("ShotMarker_NothingToAdd", s.Name));
            else picked.Add((s, charge, group));
        }
        // the ladder's masses, in the order of the strings, as the other imports give them
        ImportMass.Apply([.. picked.Select(p => p.Charge).OfType<XElement>()], ImportMass.Masses(doc.Snapshot()));
        var tabs = new List<XElement>();
        foreach (var (s, charge, group) in picked)
        {
            if (charge != null) tabs.Add(ShotMarkerImport.MeasurementTab(s, charge));
            if (group != null) tabs.Add(group);
        }
        if (tabs.Count == 0) return (added, problems);

        try
        {
            using (doc.UndoStep())
                foreach (var t in tabs)
                    added.Add(doc.AddAppendixTab(t));
        }
        catch (InvalidOperationException) when (doc.Locked)
        {
            return ([], problems);
        }
        return (added, problems);
    }
}
