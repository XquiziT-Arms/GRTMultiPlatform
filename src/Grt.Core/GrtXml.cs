// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Xml;
using System.Xml.Linq;

namespace Grt.Core;

/// <summary>The one XML policy for GRT-format files (user DB tables, projects, powder search configs, shot groups, gun
/// data, .xlsx parts): GRT writes no DTD, so one is refused (XmlException) and nothing is resolved or fetched, as
/// GrtLoadFile and LocaleFile already do. Otherwise as XDocument.Parse / Load.</summary>
public static class GrtXml
{
    static XmlReaderSettings Settings(LoadOptions options) => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreWhitespace = (options & LoadOptions.PreserveWhitespace) == 0,   // as XDocument.Parse
    };

    public static XDocument Parse(string text, LoadOptions options = LoadOptions.None)
    {
        using var reader = XmlReader.Create(new StringReader(text), Settings(options));
        return XDocument.Load(reader, options);
    }

    /// <summary>The stream's encoding declaration or BOM is honored, as XDocument.Load(Stream).</summary>
    public static XDocument Load(Stream stream, LoadOptions options = LoadOptions.None)
    {
        using var reader = XmlReader.Create(stream, Settings(options));
        return XDocument.Load(reader, options);
    }
}
