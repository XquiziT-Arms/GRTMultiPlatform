// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;

namespace TestSupport;

/// <summary>An appendix whose Measurement tab sits at position 1, after a gallery, for the editing tests. Masses are
/// 40.0, 39.5 and 39.5 grain in kg; velocities m/s (800, 810, 900 = 2624.7, 2657.5, 2952.8 ft/s); pressures bar.
/// It carries what GRTMultiPlatform does not use (madeup attribute and child, menu*, source*, datetime, track) and every edit
/// must keep. The third shot of the first charge is excluded; "Charge 3" has no shots and no expandedstats.</summary>
public static class MeasurementFixture
{
    public const int Position = 1;

    public const string Xml = """
        <appendix>
          <gallery index="2" hasfocus="false" showinreport="true" title="Pictures" />
          <Measurement index="1" hasfocus="true" showinreport="true" title="Imported%20Sessions" madeup="keep">
            <charge name="40.0%20gr" showinreport="true" expanded="true" expandedstats="true" note="hot%20day" value="0.0025919564" menu="m" menuvalue="40" menuunit="grain" source="Labradar" sourceoptions="o">
              <shot name="" velocity="800" pressure="0" note="" datetime="2026-10-07T21:10:00" showtrackdiagraminreport="false">
                <track time="0" velo="800" dist="0" />
              </shot>
              <shot name="" velocity="810" pressure="0" note="" />
              <shot name="" velocity="900" pressure="0" note="flyer" excludefromsummary="true" />
            </charge>
            <madeup kind="child" />
            <charge name="39.5%20gr" showinreport="true" expanded="false" expandedstats="false" note="" value="0.002559556945" sourceoptions="%7B%22ShowSummary%22%3Afalse%7D">
              <shot name="" velocity="790" pressure="3500" note="" />
              <shot name="" velocity="794" pressure="3600" note="" />
            </charge>
            <charge name="Charge%203" showinreport="true" expanded="true" note="" value="0.002559556945" />
          </Measurement>
        </appendix>
        """;

    /// <summary>A fresh copy of the Measurement element.</summary>
    public static XElement Tab() => XElement.Parse(Xml).Elements().ElementAt(Position);
}
