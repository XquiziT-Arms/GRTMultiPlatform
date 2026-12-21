// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;

namespace Grt.Core;

/// <summary>A propellant's two pictures, as GRT keeps them: the Picture (var imageUuid) and the Detail picture
/// (var imageDetailUuid). A GRT picture lives in the DB's image table; a user's own picture is nested in the
/// propellant's user entry as &lt;imagefile&gt; / &lt;imagedetailfile&gt; with its JPEG as base64 in var data.</summary>
public static class PropellantPhoto
{
    /// <summary>The nested entry tags ("file" left off), one per picture.</summary>
    public const string Picture = "image", Detail = "imagedetail";

    /// <summary>The propellant var that names the picture's uuid.</summary>
    public static string UuidVar(string tag) => tag == Detail ? "imageDetailUuid" : "imageUuid";

    /// <summary>The JPEG bytes: the nested user picture first, else GRT's DB picture by uuid. Null when there is
    /// none, it is missing from the DB, or its data is not base64.</summary>
    public static byte[]? Get(UserEntry entry, string tag, ReloadingDb? db) =>
        entry.Child(tag) is { } own ? Decode(own.Get("data")) : db?.Image(entry.Get(UuidVar(tag)));

    /// <summary>A user picture from a JPEG file, with the image vars GRT writes, in GRT's order.</summary>
    public static UserEntry Set(UserEntry entry, string tag, string fileName, byte[] jpeg, DateTime now, string by) =>
        entry.With(UuidVar(tag), Guid.NewGuid().ToString("N")).WithChild(tag, UserEntry.FromValues([
            ("name", fileName), ("descr", ""), ("scale", "0"), ("scaleunit", ""),
            ("cdate", now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)), ("cby", by),
            ("type", "jpg"), ("mode", ""), ("status", ""), ("data", Convert.ToBase64String(jpeg))]));

    /// <summary>One of GRT's DB pictures (ReloadingDb.Images).</summary>
    public static UserEntry Select(UserEntry entry, string tag, string uuid) =>
        entry.With(UuidVar(tag), uuid).WithChild(tag, null);

    public static UserEntry Delete(UserEntry entry, string tag) => entry.With(UuidVar(tag), "").WithChild(tag, null);

    public static byte[]? Decode(string? base64)
    {
        if (string.IsNullOrEmpty(base64)) return null;
        try { return Convert.FromBase64String(base64); }
        catch (FormatException) { return null; }
    }
}
