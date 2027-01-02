// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace TestSupport;

/// <summary>ShotMarker's sample exports (a backup .tar and a shots log .csv of the same day), copied next to the
/// test binaries.</summary>
public static class ShotMarkerFixtures
{
    public const string Tar = "SM_export_Sep_21.tar";
    public const string Csv = "SM_shotslog_Sep_21.csv";

    public static string Path(string name) => System.IO.Path.Combine(AppContext.BaseDirectory, "ShotMarker", name);
}
