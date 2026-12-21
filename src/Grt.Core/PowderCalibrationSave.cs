// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Grt.Core;

/// <summary>Where a calibrated powder goes: the user DB, as a dated copy or over the user's own entry
/// (never Gordon's master DB), and into load files, which keep their own charge, ladder and appendix.</summary>
public static class PowderCalibrationSave
{
    public const string Unsaved = "open with unsaved changes";

    /// <summary>The model as a user DB propellant entry named <paramref name="name"/> (maker and lot as the model's).</summary>
    public static UserEntry ToEntry(PowderModel m, string name)
    {
        var scratch = new XDocument(new XElement("GordonsReloadingTool",
            new XElement("InnerBallistikInput", new XElement(m.Propellant))));
        return DbEntry.EntryFromLoad("propellant", new LoadDocument(scratch)).With(DbEntry.NameColumn("propellant"), name);
    }

    /// <summary>The model's values the fit and the window change; Update writes only these.</summary>
    static readonly string[] ModelColumns = ["Ba", "Qex", "k", "eta", "a0", "a1", "z1", "z2", "pc", "pcd", "pt", "tcc", "tch", "pn"];

    /// <summary>The user's own entry with the model's values put in (Update). Its name, lot, description, quality,
    /// burn-rate table and dates stay; Br, Bp and Brp are cleared, as they were worked out from the old model.</summary>
    public static UserEntry UpdateOf(UserEntry own, PowderModel m)
    {
        var fresh = ToEntry(m, own.Get("pname"));
        var e = own;
        foreach (var c in ModelColumns) e = e.With(c, fresh.Get(c));
        foreach (var c in new[] { "Br", "Bp", "Brp" }) e = e.With(c, "");
        return e;
    }

    /// <summary>"Name (calibrated yyyy-MM-dd)". A name that already ends in such dates (with or without the user DB's
    /// " CopyN") has them replaced, so calibrating a calibrated copy does not stack dates.</summary>
    public static string CopyName(PowderName k, DateTime day) =>
        $"{CalibratedSuffix.Replace(k.Name, "")} (calibrated {day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)})";

    static readonly Regex CalibratedSuffix = new(@"(\s*\(calibrated \d{4}-\d{2}-\d{2}\)( Copy\d+)?)+$", RegexOptions.CultureInvariant);

    /// <summary>The user's own entry for the powder (maker + name, ignoring case and lot), or null when it comes from
    /// the master DB.</summary>
    public static UserEntry? FindUserEntry(UserDb db, PowderName k) =>
        db.Entries("propellant").FirstOrDefault(e => new PowderName(e.Get("mname"), e.Get("pname")).Equals(k));

    /// <summary>Puts the model into each file. A file <paramref name="skip"/> accepts (open with unsaved changes) is
    /// left alone; a file that can't be read or written gets its error and the rest carry on.</summary>
    public static IReadOnlyList<(string Path, string? Error)> ApplyToFiles(PowderModel m, IEnumerable<string> paths,
        Func<string, bool> skip)
    {
        var rows = new List<(string, string?)>();
        foreach (var path in paths)
        {
            if (skip(path)) { rows.Add((path, Unsaved)); continue; }
            try
            {
                var applied = m.ApplyTo(GrtLoadFile.Open(path).Xml);
                GrtLoadFile.Save(new LoadDocument(applied, path), path);
                rows.Add((path, null));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException
                or FormatException or InvalidDataException)
            {
                rows.Add((path, e.Message));
            }
        }
        return rows;
    }

    public const string ChangedSince = "changed since";

    /// <summary>Undo of Apply: writes <paramref name="before"/> (the file's bytes before Apply) back, only while the file
    /// still holds <paramref name="after"/> (what Apply wrote); a file changed since is left alone. Null when put back,
    /// else why not.</summary>
    public static string? PutBack(string path, byte[] before, byte[] after)
    {
        try
        {
            if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(after)) return ChangedSince;
            AtomicFile.WriteAllBytes(path, before);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return e.Message;
        }
    }
}
