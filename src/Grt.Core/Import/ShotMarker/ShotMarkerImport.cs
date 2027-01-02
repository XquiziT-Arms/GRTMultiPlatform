// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Grt.Core.Import.ShotMarker;

/// <summary>ShotMarker .csv / .tar exports into a load: each string becomes a Measurement tab (its velocities) and a
/// Shot group tab (the face drawn with the string's impacts, their scores and ShotMarker's own figures). The picture
/// is drawn by the app (SkiaSharp) through <see cref="TargetLayout"/>, so the points written here land on its discs.
///
/// <para>Shots as the ShotMarker import plugin took them: the velocities are the shots that count (no sighters,
/// rejects, device-excluded shots or shots left out of the selected group), named "Shot #n" after ShotMarker's own
/// numbers, each note the shot's time and temperature when the export has them. The Shot group holds every shot
/// with a position but the sighters, which a shot group cannot hold as anything but a hit or a flyer; device-excluded
/// and rejected shots are flyers. The scale is two reference points on the picture's midline, 10 % in from each edge,
/// the real distance between them in mm; the point size is the bullet diameter.</para></summary>
public static partial class ShotMarkerImport
{
    /// <summary>The point size (mm) when neither the export nor the load gives a bullet diameter.</summary>
    public const double DefaultBulletMm = 7.2;

    /// <summary>The charge's source (GRT's import source attribute).</summary>
    public const string Source = "ShotMarker";

    const double RefInset = 0.1;

    /// <summary>The strings of an export on disk; what could not be read goes to <paramref name="log"/>.</summary>
    public static IReadOnlyList<SmString> Read(string path, IList<string> log) => SmExportReader.Read(path, log);

    /// <summary>The strings of an export kept in the load's gallery.</summary>
    public static IReadOnlyList<SmString> Read(string name, byte[] data, IList<string> log) => SmExportReader.Read(name, data, log);

    /// <summary>The string's scoring face, or a plain board of the frame's size when the face is not known.</summary>
    public static TargetFace Face(SmString s) =>
        TargetFaceLibrary.Find(s.FaceId)
        ?? TargetFaceLibrary.Generic(s.FrameWidthMm > 0 ? s.FrameWidthMm : 1000, s.FrameHeightMm > 0 ? s.FrameHeightMm : 1000);

    /// <summary>The firing points of a shared frame in the device's slot order (Right, Middle, Left / One..Four);
    /// empty for a frame with one target.</summary>
    public static List<string> FiringPoints(IEnumerable<SmString> strings) =>
        SmFiringPoint.InSlotOrder(strings.Select(s => s.FiringPoint).OfType<string>());

    /// <summary>The firing point taken as the shooter's: the one the device had selected when the export was made,
    /// else the first in slot order; null when the frame had no points.</summary>
    public static string? DefaultFiringPoint(IReadOnlyList<SmString> strings)
    {
        var points = FiringPoints(strings);
        if (points.Count == 0) return null;
        return strings.FirstOrDefault(s => s.WasSelectedOnDevice && s.FiringPoint is not null)?.FiringPoint is { } mine
               && points.Contains(mine) ? mine : points[0];
    }

    /// <summary>Ticked at first: a string of no firing point, or of the shooter's.</summary>
    public static bool Ticked(SmString s, string? firingPoint) => s.FiringPoint is null || s.FiringPoint == firingPoint;

    /// <summary>The tabs' title.</summary>
    public static string Title(SmString s) => $"{Source} {s.Name}";

    /// <summary>The shots whose velocities are imported: the ones that count, with a velocity.</summary>
    public static List<SmShot> VelocityShots(SmString s) =>
        [.. s.Shots.Where(sh => !sh.IsFlyer && sh.VelocityMps is > 0 && double.IsFinite(sh.VelocityMps.Value))];

    /// <summary>The string's velocities as a &lt;charge&gt; (mass 0), or null when no shot that counts has one.</summary>
    public static XElement? Charge(SmString s)
    {
        var shots = VelocityShots(s);
        if (shots.Count == 0) return null;
        var charge = MeasurementEdit.NewCharge(s.Name, Source, ChargeNote(s));
        foreach (var sh in shots)
            charge.Add(MeasurementEdit.NewShot($"Shot #{sh.Number.ToString(CultureInfo.InvariantCulture)}", sh.VelocityMps!.Value, ShotNote(sh)));
        return charge;
    }

    /// <summary>A new Measurement tab holding <paramref name="charge"/>, titled after the string.</summary>
    public static XElement MeasurementTab(SmString s, XElement charge) =>
        MeasurementEdit.SetTitle(MeasurementEdit.AppendCharges(MeasurementEdit.NewTab(), [charge]), Title(s));

    /// <summary>"ShotMarker &lt;string&gt;, &lt;date time&gt;, &lt;distance&gt;", then the score when there is one.</summary>
    public static string ChargeNote(SmString s)
    {
        var ic = CultureInfo.InvariantCulture;
        var parts = new List<string> { $"{Source} {s.Name}", s.Timestamp.ToString("yyyy-MM-dd HH:mm", ic) };
        if (s.DistanceValue > 0) parts.Add(s.DistanceText);
        if (s.ScoreText is { Length: > 0 } score) parts.Add(score);
        return string.Join(", ", parts);
    }

    /// <summary>The shot's time and temperature, as far as the export gives them.</summary>
    public static string ShotNote(SmShot sh)
    {
        var parts = new List<string>();
        if (sh.Time is { Length: > 0 } t) parts.Add(t.Trim());
        if (sh.TempC is { } c && double.IsFinite(c)) parts.Add($"{c.ToString("0.#", CultureInfo.InvariantCulture)} °C");
        return string.Join(", ", parts);
    }

    /// <summary>The Shot group tab for <paramref name="s"/> drawn as <paramref name="picture"/> (the app's
    /// rendering with <see cref="RenderOptions.ForGrt"/>), or null when no shot but a sighter has a position.
    /// <paramref name="loadBulletMm"/>: the load's bullet diameter, for the point size when the export has none.</summary>
    public static ShotGroupSheet? Sheet(SmString s, TargetFace face, RenderedTarget picture, double loadBulletMm = 0)
    {
        var proj = picture.Projection;
        var shots = s.Shots.Where(sh => sh.IsImported).ToList();
        if (shots.Count == 0 || !(proj.WidthMm > 0) || !(proj.HeightMm > 0)) return null;

        int top = TopScore(face);
        var points = shots.Select(sh =>
        {
            var (x, y) = proj.ToFraction(sh.XMm, sh.YMm);
            return new ShotPoint(x, y) { Flyer = sh.IsFlyer, Score = Score(sh.Score, top) };
        }).ToList();

        // the reference: the midline, 10 % in from each side; its length in mm is the scale
        var (x1, y1) = proj.ToFraction(proj.LeftMm + proj.WidthMm * RefInset, proj.TopMm - proj.HeightMm / 2);
        var (x2, y2) = proj.ToFraction(proj.LeftMm + proj.WidthMm * (1 - RefInset), proj.TopMm - proj.HeightMm / 2);
        var reference = new ShotReference(x1, y1, x2, y2, proj.WidthMm * (1 - 2 * RefInset));

        // a note's text is drawn at its size on screen, whatever the zoom (as in Gordon's), so the box is sized for
        // the picture shown NoteViewPx tall, about what a Shot group tab shows; a larger view leaves room to spare
        var note = NoteText(s);
        var lines = note.Split('\n').Length;
        double h = Math.Min(0.6, (lines * NoteTextSize * 1.35 + 8) / NoteViewPx);
        var group = new ShotGroup(s.Name)
        {
            Points = points,
            Reference = reference,
            Notes = [new ShotNote(0.02, 0.98 - h, NoteWidth, h) { Text = note, TextSize = NoteTextSize }],
        };
        double bullet = s.BulletDiameterMm is > 0 and var b && double.IsFinite(b) ? b
            : loadBulletMm > 0 && double.IsFinite(loadBulletMm) ? loadBulletMm : DefaultBulletMm;
        return new ShotGroupSheet(Title(s))
        {
            Ref1X = reference.X1, Ref1Y = reference.Y1, Ref2X = reference.X2, Ref2Y = reference.Y2,
            RefDistanceMm = reference.DistanceMm,
            ShootDistanceM = s.DistanceMetres > 0 && double.IsFinite(s.DistanceMetres) ? s.DistanceMetres : new ShotGroupSheet("").ShootDistanceM,
            PointSize = bullet,
            ShowQuickHelp = false,
            Picture = new ShotGroupPicture(FileName(s) + ".png", "png", picture.Width, picture.Height, picture.Png),
            Groups = [group],
        };
    }

    /// <summary>The note's text size (screen pixels, Gordon's default), the picture height on screen its box is sized
    /// for, and its width as a share of the picture.</summary>
    internal const double NoteTextSize = 12, NoteViewPx = 400, NoteWidth = 0.62;

    /// <summary>The &lt;shotgroup&gt; element of <see cref="Sheet"/>, ready for the load's appendix.</summary>
    public static XElement? ShotGroupTab(SmString s, TargetFace face, RenderedTarget picture, double loadBulletMm = 0) =>
        Sheet(s, face, picture, loadBulletMm) is { } sheet ? ShotGroupFile.Element(sheet, 0) : null;

    /// <summary>The note on the picture: the string, when and where it was shot, the score, the sighters and shots
    /// left out, then ShotMarker's own figures (mean radius, group size, centre-to-centre, velocity average, SD, ES).</summary>
    public static string NoteText(SmString s)
    {
        var ic = CultureInfo.InvariantCulture;
        static string List(IEnumerable<int> n) => string.Join(", ", n.Select(i => i.ToString(CultureInfo.InvariantCulture)));
        var lines = new List<string>
        {
            $"{Source} {s.Name}",
            $"{s.Timestamp.ToString("yyyy-MM-dd HH:mm", ic)}, {s.DistanceText}, {s.FaceId}",
        };
        if (s.ScoreText is { Length: > 0 } score) lines.Add($"Score {score}");
        var sighters = s.Shots.Where(sh => sh.IsSighter).Select(sh => sh.Number).ToList();
        if (sighters.Count > 0) lines.Add($"Sighters (left out): {List(sighters)}");
        var noPosition = s.Shots.Where(sh => !sh.IsSighter && !sh.IsPlottable).Select(sh => sh.Number).ToList();
        if (noPosition.Count > 0) lines.Add($"No position (left out): {List(noPosition)}");
        if (s.Stats is { } st)
        {
            if (st.MeanRadiusMm is { } mr) lines.Add($"Mean radius {mr.ToString("0.0", ic)} mm");
            if (st.GroupSizeMm is { } g) lines.Add($"Group size {g.ToString("0.0", ic)} mm");
            if (st.CtcMm is { } ctc) lines.Add($"CTC {ctc.ToString("0.0", ic)} mm");
            var v = new List<string>();
            if (st.VelocityAvgMps is { } avg) v.Add($"avg {avg.ToString("0.0", ic)}");
            if (st.VelocitySdMps is { } sd) v.Add($"SD {sd.ToString("0.0", ic)}");
            if (st.VelocityEsMps is { } es) v.Add($"ES {es.ToString("0.0", ic)}");
            if (v.Count > 0) lines.Add($"Velocity {string.Join(", ", v)} m/s");
        }
        return string.Join("\n", lines);
    }

    /// <summary>The face's highest numeric ring score; 10 when it gives none.</summary>
    static int TopScore(TargetFace face)
    {
        int top = 0;
        foreach (var r in face.Rings)
            if (int.TryParse(r.Score, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > top) top = n;
        return top is > 0 and <= 10 ? top : 10;
    }

    /// <summary>ShotMarker's score as the shot group's popup has it ("" none, "0" miss, "1".."10", "10X"): a number up
    /// to 10 as it is, X as "10X" on a face scored to 10 (else as the face's top score), a miss as "0", a V bull as the
    /// face's top score, anything else none.</summary>
    internal static string Score(string? score, int top = 10)
    {
        var t = (score ?? "").Trim().ToUpperInvariant();
        if (t.Length == 0) return "";
        if (t is "X" or "10X") return top == 10 ? "10X" : top.ToString(CultureInfo.InvariantCulture);
        if (t is "M" or "MISS") return "0";
        var m = ScoreNumber().Match(t);
        if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n <= 10)
            return n.ToString(CultureInfo.InvariantCulture);
        if (t == "V") return top.ToString(CultureInfo.InvariantCulture);
        return "";
    }

    static string FileName(SmString s)
    {
        var name = string.Concat(s.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' ? '_' : c)).Trim();
        return name.Length > 0 ? "ShotMarker " + name : "ShotMarker";
    }

    // "10", "5", "5V" (a V bull counts its number)
    [GeneratedRegex(@"^(\d+)V?$")]
    private static partial Regex ScoreNumber();
}
