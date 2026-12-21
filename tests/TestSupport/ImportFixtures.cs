// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace TestSupport;

/// <summary>The minimal chronograph exports of.</summary>
public static class ImportFixtures
{
    public const string Caldwell = """
        "Caldwell Ballistic Precision Chronograph","Session 1",""
        "#","FPS","Time"
        "1","2750.3","10:01:02"
        "2","2761.0","10:01:40"
        "3","95.0","10:02:10"
        "AVG","2755.6",""
        "4","2799.9","ignored"
        "#","MPS","Time"
        "1","840.2","10:05:00"
        """;

    public const string MagnetoSpeed = """
        Series,Shot,Speed,Units
        1,1,2650.4,ft/s
        1,2,807.5,m/s
        2,1,2701,fps
        1,3,1000,km/h
        1,4,2600,ft/s,extra
        """;

    public const string ProChrono = """
        name,Load A
        Shot List,Index,velocity,Temperature,Pressure,Weight,Energy,PF,Note
        2026-10-15 10:01,1,2750.3,68F,29.92 inHg,168,2821,462,first
        2026-10-15 10:02,2,2755.0,68F,29.92 inHg,168,2832,463,
        2026-10-15 10:03,3,2760.0,68F,29.92 inHg,168,2840,464
        """;

    /// <summary>A cut-down .grtrace as GRTrace writes it: JSON, every value a string, URL-encoded trace names, three
    /// traces (49, 49, 50 grain) with a short Record each.</summary>
    public const string GRTrace = """
        {"Type":"GRTrace","GRTraceVersion":"2021.203-NIGHTLY","Device":"PressureTrace II",
         "Info":{"Designation":"30-06 03A4","BriefDescription":"DEVA Clone","Notes":"Temp 55F"},
         "AvgTrace":{"Designation":"Average from all traces","pmax_bar":"3720"},
         "Traces":[
          {"Designation":"30-06%2003A4","BriefDescription":"DEVA%20Clone","Notes":"","PowderCharge":"49",
           "Velocity":"784.25040000000558","pmax_bar":"3720.268221753498","pmax_psi":"53957.928663275583",
           "Record":[{"time":"0","value":"63"},{"time":"1","value":"64"}]},
          {"Designation":"30-06%2003A4","BriefDescription":"DEVA%20Clone","Notes":"","PowderCharge":"49",
           "Velocity":"793.3944000000057","pmax_bar":"3690.719826340232","Record":[]},
          {"Designation":"30-06%2003A4","BriefDescription":"DEVA%20Clone","Notes":"","PowderCharge":"50",
           "Velocity":"801.5","pmax_bar":"3800.5","Record":[]}
         ]}
        """;

    /// <summary>A cut-down .ptc as PressureTrace II writes it: CRLF, header, two shots with trace lines, notes at the end.</summary>
    public const string PressureTrace =
        "5.0\r\n\r\n3/1/2020 1:37:52 PM\r\nBarrel = Rem 03A4 30-06 24 inch\r\nGage Factor = 2.155\r\nPressure Correction = 14000\r\n\r\n" +
        "PSI Average = 46606\r\nAmbient Temperature = 59\r\n\r\n" +
        "Shot Number = 1\r\nPeak Pressure = 46929.25\r\nPeak Time = 51\r\nMuzzle Velocity = 2733\r\nBullet Weight = 150\r\n" +
        "Area Under Curve = 3887740\r\nRise Time = 230\r\nLoad Efficiency = 96.94621\r\n0             1.42628E-03\r\n2.675639      3915.226\r\n" +
        "Shot Number = 2\r\nPeak Pressure = 46319.86\r\nPeak Time = 50\r\nMuzzle Velocity = 2719\r\nBullet Weight = 150\r\n" +
        "0             2.1E-03\r\n2.675639      3800.5\r\n[End Data]\r\n\r\n[Chart Notes]\r\nShot Number = 9\r\n";

    /// <summary>An FX Connect (FX Chronograph Pro) CSV in the app's layout: two strings in one file; the first has a
    /// tagged shot with a quoted note holding a comma, an excluded shot with its reason, and a simulated, manual shot.</summary>
    public const string FxConnect = """"
        date,time,string_id,string,gun,ammo,shot,fps,mps,joules,ftlbs,weight_gr,excluded,exclude_reason,tag,simulated,manual,notes
        2026-10-15,18:14:49,111-8,2026-10-15 18:12,Bergara B14R,Federal 22LR 510,1,1257.1,383.16,190.27,140.40,40.00,no,,cold,no,no,"a, ""b"""
        2026-10-15,18:15:06,111-8,2026-10-15 18:12,Bergara B14R,Federal 22LR 510,2,1269.5,386.94,194.04,143.18,40.00,yes,flyer,,no,no,
        2026-10-15,18:15:28,111-8,2026-10-15 18:12,Bergara B14R,Federal 22LR 510,3,1245.0,379.48,186.62,137.71,40.00,no,,,yes,yes,
        2026-10-08,18:22:34,222-2,2026-10-08 18:21,Bergara B14R,Sellier & Bellot Subsonic HP,1,1086.7,331.23,142.18,104.91,40.00,no,,,no,no,
        """";

    /// <summary>A Garmin Xero C1 Pro (ShotView) CSV, without the BOMs: shot 2
    /// has clean bore, cold bore and a quoted note with a comma; a session note.</summary>
    public const string GarminXero = """"
        #,SPEED (FPS),Δ AVG (FPS),KE (FT-LB),POWER FACTOR (KGR⋅FT/S),TIME,CLEAN BORE,COLD BORE,SHOT NOTES
        1, 2835.8, 2.8, 1339.0, 212.7, 6:01:01 PM, , , "" 
        2, 2830.1, -2.8, 1333.6, 212.3, 6:01:15 PM, Yes, Yes, "a, ""b""" 
        -,,,,,,
        AVERAGE,2833.0,,,,,,,
        STD DEV,2.9,,,,,,,
        SPREAD,5.7,,,,,,,
        Session Note,"windy",,,,,,,
        -,,,,,,
        All shots included in the calculations,,,,,,,,
        """";

    public const string LabradarReport = """
        sep=;
        Device ID;LBR-0012345;;
        Series No;0001;;
        Total number of shots;0002;;
        Units velocity;fps;;
        Units distances;yd;;
        Units kinetic energy;ft-lbs;;
        Units weight;grain;;
        Shot ID;V0;V10;Date;Time
        0001;2750.3;2740.1;10-15-2026;10:01:02
        0002;2760.0;2749.5;10-15-2026;10:01:40
        0003;2770.0;2760.0
        """;

    public const string LabradarTrack = """
        sep=;
        Shot No;0001
        Time (s);Velocity (fps);Distance (yd)
        0.000;2750.3;0.00
        0.001;2748.0;0.92
        """;

    /// <summary>Writes LBR/SR0001/SR0001 Report.csv and LBR/SR0001/TRK/SR0001 Shot0001 Track.csv under
    /// <paramref name="root"/>; returns the LBR folder.</summary>
    public static string WriteLabradar(string root)
    {
        var series = Path.Combine(root, "LBR", "SR0001");
        Directory.CreateDirectory(Path.Combine(series, "TRK"));
        File.WriteAllText(Path.Combine(series, "SR0001 Report.csv"), LabradarReport);
        File.WriteAllText(Path.Combine(series, "TRK", "SR0001 Shot0001 Track.csv"), LabradarTrack);
        return Path.Combine(root, "LBR");
    }
}
