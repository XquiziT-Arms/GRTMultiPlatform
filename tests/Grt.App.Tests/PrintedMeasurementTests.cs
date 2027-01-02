// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Fields;
using Grt.App.ViewModels;
using Grt.Core;
using TestSupport;
using Xunit;

namespace Grt.App.Tests;

/// <summary>A printed Measurement tab follows each charge's Show Shots / Show Summary, as the tab shows
/// it: the shot table only with Show Shots on, the AVG/SD/ES table only with Show Summary on.</summary>
public sealed class PrintedMeasurementTests
{
    const string Xml = """
        <appendix>
          <Note index="1" title="n" />
          <Measurement index="2" title="Imported Measurement" showinreport="true">
            <charge name="Both" value="0" expanded="true" expandedstats="true"><shot name="b1" velocity="801" /><shot name="b2" velocity="803" /></charge>
            <charge name="ShotsOnly" value="0" expanded="true" sourceoptions="%7B%22ShowSummary%22%3Afalse%7D"><shot name="s1" velocity="811" /><shot name="s2" velocity="813" /></charge>
            <charge name="SummaryOnly" value="0" expanded="false" expandedstats="true"><shot name="u1" velocity="821" /><shot name="u2" velocity="823" /></charge>
            <charge name="Neither" value="0" expanded="false" sourceoptions="%7B%22ShowSummary%22%3Afalse%7D" note="kept"><shot name="n1" velocity="831" /><shot name="n2" velocity="833" /></charge>
          </Measurement>
        </appendix>
        """;

    static string Part(string tabs, string from, string? to) =>
        tabs[tabs.IndexOf("**%%" + from, StringComparison.Ordinal)..(to is null ? tabs.Length : tabs.IndexOf("**%%" + to, StringComparison.Ordinal))];

    [SampleFact]
    public void PrintedMeasurement_FollowsShowShotsAndShowSummary()
    {
        var doc = AppendixFixture.Doc(Samples.First, Xml);
        foreach (var key in new[] { "Tabs", "gmp.tabs" })
        {
            var tabs = key == "Tabs" ? new ReportValues(doc, null, UnitSet.Metric).Get("result", "Tabs", null)!
                : new ReportValues(doc, null, UnitSet.Metric).Get("gmp", "tabs", null)!;
            var both = Part(tabs, "Both", "ShotsOnly");
            Assert.Contains("|  %%b1%%  |  801.0 m/s  |", both);
            Assert.Contains("^  Velocity  |  802.0 m/s  |", both);

            var shots = Part(tabs, "ShotsOnly", "SummaryOnly");
            Assert.Contains("|  %%s2%%  |  813.0 m/s  |", shots);
            Assert.DoesNotContain("AVG", shots);
            Assert.DoesNotContain("^  Velocity  |", shots);

            var summary = Part(tabs, "SummaryOnly", "Neither");
            Assert.DoesNotContain("%%u1%%", summary);
            Assert.DoesNotContain("^  Shot  ^", summary);
            Assert.Contains("^  Velocity  |  822.0 m/s  |", summary);

            var neither = Part(tabs, "Neither", null);
            Assert.StartsWith("**%%Neither%%**\n\n%%kept%%", neither);
            Assert.DoesNotContain("%%n1%%", neither);
            Assert.DoesNotContain("832.0", neither);
            Assert.DoesNotContain("^", neither);
        }
    }
}
