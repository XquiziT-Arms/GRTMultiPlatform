// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using System.Text.Json;

namespace Grt.Core.Report;

/// <summary>The user's report designs, <c>&lt;folder&gt;/&lt;name&gt;.gmpreport</c> (JSON), after the built-in read-only
/// <see cref="BuiltInName"/>. A null folder has only the built-in. Names are file names: only characters a file name
/// can't hold are replaced (<see cref="SafeName"/>); names compare ignoring case. <paramref name="text"/> gives the
/// built-in's section headings in the GUI language (by string key; null: English).</summary>
public sealed class ReportDesigns(string? folder, Func<string, string>? text = null)
{
    public const string BuiltInName = "GMP standard";
    public const string Extension = ".gmpreport";
    const string PagePrefix = "design:";

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>The designs in GRTMultiPlatform's user folder (<c>reports/</c> there).</summary>
    public static ReportDesigns Default(Func<string, string>? text = null) => new(Path.Combine(UserDb.DefaultFolder(), "reports"), text);

    public string? Folder => folder;

    public bool IsBuiltIn(string name) => string.Equals(name.Trim(), BuiltInName, StringComparison.OrdinalIgnoreCase);

    /// <summary>The built-in first, then the saved designs by name. A folder that can't be read: just the built-in.</summary>
    public IReadOnlyList<string> List()
    {
        var names = new List<string> { BuiltInName };
        if (folder is not null && Directory.Exists(folder))
            try
            {
                names.AddRange(Directory.GetFiles(folder, "*" + Extension)
                    .Select(Path.GetFileNameWithoutExtension).OfType<string>()
                    .Where(n => !n.StartsWith('.') && !IsBuiltIn(n))
                    .Order(StringComparer.OrdinalIgnoreCase));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return names;
    }

    public bool Exists(string name) => List().Any(n => string.Equals(n, SafeName(name), StringComparison.OrdinalIgnoreCase));

    /// <summary>The design, named as its file; null when missing or unreadable.</summary>
    public ReportDesign? Load(string name)
    {
        if (IsBuiltIn(SafeName(name))) return BuiltIn(text);
        if (PathOf(name) is not { } path || !File.Exists(path)) return null;
        try
        {
            var d = JsonSerializer.Deserialize<ReportDesign>(File.ReadAllText(path));
            if (d is null) return null;
            d.Name = Path.GetFileNameWithoutExtension(path);
            // a hand-edited file: nulls dropped or made empty
            d.Sections = (d.Sections ?? []).OfType<ReportSection>().ToList();
            foreach (var s in d.Sections)
            {
                s.Heading ??= "";
                s.Items = (s.Items ?? []).OfType<ReportItem>().ToList();
                foreach (var i in s.Items) i.Key ??= "";
            }
            return d;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Writes the design under its (safe) name (AtomicFile: a failed write leaves the old file). Throws for
    /// the built-in or a blank name.</summary>
    public void Save(ReportDesign design)
    {
        var path = WritablePath(design.Name);
        design.Name = Path.GetFileNameWithoutExtension(path);
        Directory.CreateDirectory(folder!);
        AtomicFile.WriteAllText(path, JsonSerializer.Serialize(design, Json), new UTF8Encoding(false));
    }

    public void Delete(string name)
    {
        var path = WritablePath(name);
        if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>Renames a saved design; returns the new (safe) name. Throws for the built-in, a blank name or one
    /// another design has.</summary>
    public string Rename(string name, string newName)
    {
        var from = WritablePath(name);
        var to = WritablePath(newName);
        var safe = Path.GetFileNameWithoutExtension(to);
        if (string.Equals(from, to, StringComparison.Ordinal)) return safe;
        var caseOnly = string.Equals(from, to, StringComparison.OrdinalIgnoreCase);
        if (!caseOnly && Exists(safe)) throw new InvalidOperationException($"A report named {safe} already exists.");
        var d = Load(name) ?? throw new InvalidOperationException($"Report {name} not found.");
        d.Name = safe;
        if (!caseOnly)
        {
            // the new file first, then the old one goes: a crash in between leaves both, never neither
            Save(d);
            File.Delete(from);
            return safe;
        }
        // a case-only rename on a case-insensitive file system: moved aside first
        var aside = Path.Combine(folder!, $".{Guid.NewGuid():N}.old");
        File.Move(from, aside);
        try { Save(d); }
        catch { File.Move(aside, from); throw; }
        File.Delete(aside);
        return safe;
    }

    /// <summary>Saves a copy as "&lt;name&gt; copy" (or "copy 2", …); returns its name.</summary>
    public string Duplicate(string name)
    {
        var d = Load(name) ?? throw new InvalidOperationException($"Report {name} not found.");
        var copy = d.Clone();
        copy.Name = UniqueName(SafeName(name) + " copy");
        Save(copy);
        return copy.Name;
    }

    /// <summary>Saves a new design with one empty section under <paramref name="name"/> (or "name 2", …).</summary>
    public string Create(string name, string heading = "")
    {
        var d = new ReportDesign { Name = UniqueName(SafeName(name)), Sections = [new ReportSection { Heading = heading }] };
        Save(d);
        return d.Name;
    }

    /// <summary><paramref name="name"/>, or with " 2", " 3", … when taken.</summary>
    public string UniqueName(string name)
    {
        if (!Exists(name)) return name;
        for (var i = 2; ; i++)
            if (!Exists($"{name} {i}")) return $"{name} {i}";
    }

    /// <summary>The name trimmed, characters a file name can't hold (on any system) replaced with <c>_</c>.</summary>
    public static string SafeName(string name)
    {
        var bad = Path.GetInvalidFileNameChars().Concat("<>:\"/\\|?*").ToHashSet();
        return new string(name.Trim().Select(c => bad.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim('.', ' ');
    }

    /// <summary>The report page id a design is shown under.</summary>
    public static string PageId(string name) => PagePrefix + name;

    /// <summary>The design a report page id shows, or null when it isn't a design page.</summary>
    public static string? DesignName(string pageId) =>
        pageId.StartsWith(PagePrefix, StringComparison.OrdinalIgnoreCase) && pageId.Length > PagePrefix.Length
            ? pageId[PagePrefix.Length..] : null;

    string? PathOf(string name) =>
        folder is null || SafeName(name) is not { Length: > 0 } safe ? null : Path.Combine(folder, safe + Extension);

    string WritablePath(string name)
    {
        if (IsBuiltIn(SafeName(name))) throw new InvalidOperationException($"{BuiltInName} can't be changed.");
        if (folder is null) throw new InvalidOperationException("There is no folder for reports.");
        if (IsReserved(SafeName(name))) throw new InvalidOperationException($"{SafeName(name)} can't be used as a name on Windows.");
        return PathOf(name) ?? throw new InvalidOperationException("The report needs a name.");
    }

    /// <summary>A name Windows keeps for devices (CON, PRN, AUX, NUL, COM0-9, LPT0-9, with any extension).</summary>
    public static bool IsReserved(string name)
    {
        var stem = name.Split('.')[0].Trim().ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL"
            || (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal))
                && stem[3] is >= '0' and <= '9');
    }

    static ReportItem I(string key) => new() { Key = key };

    /// <summary>The built-in design: the load's inputs and results as the panels show them, with the drawing and chart.</summary>
    public static ReportDesign BuiltIn(Func<string, string>? text = null)
    {
        string H(string key, string english) => text?.Invoke(key) is { Length: > 0 } t ? t : english;
        return new()
        {
        Name = BuiltInName,
        Sections =
        [
            new() { Heading = H("Rd_SecFile", "File"), Items = [I("file:name"), I("file:path")] },
            new()
            {
                Heading = H("Rd_SecLoadData", "Load Data"), Columns = 2,
                Items =
                [
                    I("field:caliber.CaliberName"), I("load:projectilename"), I("load:propellantname"), I("field:propellant.mc"),
                    I("load:ladderlist"), I("field:caliber.casevol"), I("field:caliber.oal"), I("field:caliber.caselen"),
                    I("field:projectile.mp"), I("field:projectile.glen"), I("field:projectile.gdepth"),
                    I("field:projectile.cbto"), I("field:projectile.bbto"),
                    I("field:propellant.primer"), I("field:propellant.brass"),
                    I("field:gun.GunName"), I("field:gun.xe"), I("field:gun.twistlen"), I("field:gun.roundcount"), I("field:gun.tuner"),
                ],
            },
            new() { Heading = H("Rd_SecDrawing", "Drawing"), Items = [I("image:drawing")] },
            new()
            {
                Heading = H("Rd_SecResults", "Results"), Columns = 2,
                Items =
                [
                    I("result:MaxPressure"), I("result:MuzzlePressure"), I("result:MuzzleVelocity"), I("result:MuzzleEnergy"),
                    I("result:MuzzleTime"), I("result:BulletLeadTime"), I("result:OptimalBarrelTime"), I("result:LoadRatio"),
                    I("result:BurnRatio"), I("result:Efficiency"), I("result:RecoilEnergy"), I("result:Factors"),
                ],
            },
            new() { Heading = H("Rd_SecChart", "Chart"), Items = [I("image:chart")] },
            // Every tab ticked Show in report (notes among them), under its own title
            new() { Heading = H("Rd_SecTabs", "Tabs"), Items = [I("tabs:marked")] },
        ],
        };
    }
}
