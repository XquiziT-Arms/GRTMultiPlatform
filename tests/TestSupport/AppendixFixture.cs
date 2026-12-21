// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml.Linq;
using Grt.Core;

namespace TestSupport;

/// <summary>A synthetic appendix with one tab of each kind, attached to a sample load that has none.
/// File order differs from index order on purpose. Velocities are m/s for 2650.3/2647.3/2655.2 and
/// 2749.6/2769.6 ft/s; masses are 41.90 and 42.30 grain in kg; pressures are bar.</summary>
public static class AppendixFixture
{
    public const string Xml = """
        <appendix>
          <gallery index="3" hasfocus="false" showinreport="true" title="Pictures">
            <picture name="dot.png" type="png" width="1" height="1" data="iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==" />
            <picture name="sheet.xls" type="xls" width="0" height="0" data="AAECAw==" />
          </gallery>
          <note index="1" hasfocus="false" showinreport="true" title="My%20Note" text="Seated%2010%20thou%20off%0D%0Alands" />
          <Report index="5" title="Old%20Report" />
          <Measurement index="2" hasfocus="true" showinreport="false" title="Imported%20Measurement">
            <charge name="41.90%20gr" expanded="true" note="first" value="0.002715074329">
              <shot name="" velocity="807.81144" pressure="0" note="PF%3D344.5" />
              <shot name="" velocity="806.89704" pressure="0" note="" />
              <shot name="" velocity="809.30496" pressure="0" note="" />
            </charge>
            <charge name="42.30%20gr" expanded="false" note="" value="0.002740993893">
              <shot name="" velocity="838.07808" pressure="3000" note="" />
              <shot name="" velocity="844.17408" pressure="3100" note="" />
            </charge>
          </Measurement>
          <ShotGroup index="4" title="Group%201" />
        </appendix>
        """;

    /// <summary>The base load with its appendix replaced by <paramref name="appendixXml"/>, in memory.</summary>
    public static LoadDocument Doc(string baseLoad, string appendixXml = Xml) => new(With(baseLoad, appendixXml), baseLoad);

    /// <summary>The same, saved to <paramref name="path"/>; returns the path.</summary>
    public static string Write(string baseLoad, string path, string appendixXml = Xml)
    {
        With(baseLoad, appendixXml).Save(path);
        return path;
    }

    static XDocument With(string baseLoad, string appendixXml)
    {
        var x = XDocument.Load(baseLoad, LoadOptions.PreserveWhitespace);
        var inner = x.Root!.Element("InnerBallistikInput")!;
        inner.Elements("appendix").Remove();   // sample loads carry an empty one
        inner.Add(XElement.Parse(appendixXml));
        return x;
    }
}
