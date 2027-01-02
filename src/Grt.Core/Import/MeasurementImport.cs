// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;

namespace Grt.Core.Import;

/// <summary>The Import ▸ items. LabradarFile and LabradarFolder read the same report files; the folder item finds them
/// with <see cref="LabradarImport.FindReports"/>. PressureTrace and GRTrace are GRT's PressureTrace II .ptc and GRTrace .grtrace imports. GarminXero, FxConnect and Athlon are ours (GRT reads none
/// of them), last in the menu. ShotMarker is ours too: its strings become Measurement and Shot group tabs (see
/// <see cref="ShotMarker.ShotMarkerImport"/>); read here, an export gives its strings' velocities.</summary>
public enum ImportDevice { Caldwell, LabradarFile, LabradarFolder, MagnetoSpeed, ProChrono, PressureTrace, GRTrace, GarminXero, FxConnect, Athlon, ShotMarker }

public static class MeasurementImport
{
    /// <summary>Reads one export as UTF-8, or as Latin-1 when it is not valid UTF-8 (ANSI Windows software); a Garmin Xero .xlsx or .xls and an Athlon Rangecraft .xlsx as a workbook. A LabRadar report also gets the
    /// TRK/*.csv files beside it. <paramref name="proChronoMetric"/>: ProChrono's units are metric;
    /// <paramref name="garminSpeedsInMs"/>: Garmin Xero's FPS-labeled speeds are m/s. Throws
    /// the file system's IOException, UnauthorizedAccessException or NotSupportedException, and InvalidDataException for
    /// a damaged .xls or .xlsx.</summary>
    public static ImportResult ReadFile(ImportDevice device, string path, bool proChronoMetric = false, bool garminSpeedsInMs = false)
    {
        var name = Path.GetFileName(path);
        if (device == ImportDevice.ShotMarker) return ShotMarkerCharges(ShotMarker.ShotMarkerImport.Read(path, []));
        if (IsWorkbook(device, name))
        {
            using var stream = File.OpenRead(path);
            return ReadWorkbook(device, stream, name, garminSpeedsInMs);
        }
        var text = Decode(BoundedFile.ReadAllBytes(path));
        return ReadText(device, text, name, proChronoMetric, garminSpeedsInMs,
            device is ImportDevice.LabradarFile or ImportDevice.LabradarFolder ? () => TrackTexts(path) : () => []);
    }

    /// <summary>As <see cref="ReadFile"/>, from a file's name and bytes, e.g. a file kept in a load's gallery: the
    /// name's extension picks a workbook or text as for a path. A LabRadar report gets no TRK files (nothing lies
    /// beside it). Throws InvalidDataException for a damaged .xls or .xlsx.</summary>
    public static ImportResult ReadData(ImportDevice device, string name, byte[] data, bool proChronoMetric = false, bool garminSpeedsInMs = false)
    {
        if (device == ImportDevice.ShotMarker) return ShotMarkerCharges(ShotMarker.ShotMarkerImport.Read(name, data, []));
        if (IsWorkbook(device, name))
        {
            using var stream = new MemoryStream(data, writable: false);
            return ReadWorkbook(device, stream, name, garminSpeedsInMs);
        }
        return ReadText(device, Decode(data), name, proChronoMetric, garminSpeedsInMs, () => []);
    }

    static ImportResult ShotMarkerCharges(IReadOnlyList<ShotMarker.SmString> strings) =>
        new([.. strings.Select(ShotMarker.ShotMarkerImport.Charge).OfType<System.Xml.Linq.XElement>()]);

    static bool IsWorkbook(ImportDevice device, string name)
    {
        var ext = Path.GetExtension(name);
        return device == ImportDevice.Athlon
            || device == ImportDevice.GarminXero && (ImportText.Is(ext, ".xlsx") || ImportText.Is(ext, ".xls"));
    }

    static ImportResult ReadWorkbook(ImportDevice device, Stream stream, string name, bool garminSpeedsInMs) =>
        device == ImportDevice.Athlon ? AthlonImport.ReadXlsx(stream, name)
        : ImportText.Is(Path.GetExtension(name), ".xls") ? GarminXeroImport.ReadXls(stream, name, garminSpeedsInMs)
        : GarminXeroImport.ReadXlsx(stream, name, garminSpeedsInMs);

    static ImportResult ReadText(ImportDevice device, string text, string name, bool proChronoMetric, bool garminSpeedsInMs,
        Func<IReadOnlyList<string>> tracks) => device switch
    {
        ImportDevice.Caldwell => CaldwellImport.Read(text, name),
        ImportDevice.MagnetoSpeed => MagnetoSpeedImport.Read(text, name),
        ImportDevice.ProChrono => ProChronoImport.Read(text, name, proChronoMetric),
        ImportDevice.GarminXero => GarminXeroImport.Read(text, name, garminSpeedsInMs),
        ImportDevice.FxConnect => FxConnectImport.Read(text, name),
        ImportDevice.PressureTrace => PressureTraceImport.Read(text, name),
        ImportDevice.GRTrace => GRTraceImport.Read(text, name),
        _ => LabradarImport.Read(text, name, tracks()),
    };

    /// <summary>The bytes as UTF-8 (a BOM is honored); text that is not valid UTF-8 is read again as Latin-1.</summary>
    static string Decode(byte[] bytes)
    {
        try
        {
            using var reader = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false, throwOnInvalidBytes: true), true);
            return reader.ReadToEnd();
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }

    /// <summary>TRK/*.csv beside the report, or for a Labradar LX series file the Shot&lt;n&gt;.csv files beside it, at
    /// most BoundedFile.MaxBytes in all (FileTooLargeException).</summary>
    static IReadOnlyList<string> TrackTexts(string report)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(report))!;
        var trk = Path.Combine(dir, "TRK");
        IEnumerable<string> files = Directory.Exists(trk) ? Directory.GetFiles(trk).Where(f => ImportText.Is(Path.GetExtension(f), ".csv"))
            : LabradarImport.IsLxSeriesFile(report) ? Directory.GetFiles(dir).Where(LabradarImport.IsLxShotFile)
            : [];
        var left = BoundedFile.MaxBytes;
        var texts = new List<string>();
        foreach (var f in files.Order(StringComparer.Ordinal))
        {
            if (new FileInfo(f).Length > left) throw new FileTooLargeException(Path.GetDirectoryName(f)!, BoundedFile.MaxBytes);   // the track files in all
            var bytes = BoundedFile.ReadAllBytes(f, left);
            left -= bytes.Length;
            texts.Add(BoundedFile.Decode(bytes));
        }
        return texts;
    }
}
