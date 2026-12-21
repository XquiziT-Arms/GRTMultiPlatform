// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text;
using Xunit;

namespace Grt.Core.Tests;

public sealed class UserDbFileTests
{
    /// <summary>Shaped like the files GRT writes (synthetic values): CRLF, 2/4-space indent, no final newline.</summary>
    static readonly string Grt = string.Join("\r\n",
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>",
        "<GordonsReloadingTool>",
        "  <projectilefile>",
        "    <var name=\"mname\" value=\"Test%20Maker\" />",
        "    <var name=\"pname\" value=\"Test%20Bullet%20Copy1\" />",
        "    <var name=\"gdia\" value=\"7.8199999999999994\" />",
        "    <var name=\"futurefield\" value=\"x%2Fy\" />",
        "  </projectilefile>",
        "  <projectilefile>",
        "    <var name=\"mname\" value=\"Other\" />",
        "  </projectilefile>",
        "</GordonsReloadingTool>");

    [Fact]
    public void Parse_DecodesValues_KeepsOrderAndUnknownFields()
    {
        var all = UserDbFile.Parse(Grt);
        Assert.Equal(2, all.Count);
        var (table, e) = all[0];
        Assert.Equal("projectile", table);
        Assert.Equal(new[] { "mname", "pname", "gdia", "futurefield" }, e.Names);
        Assert.Equal("Test Bullet Copy1", e.Get("pname"));
        Assert.Equal("x/y", e.Get("futurefield"));
        Assert.Equal("", e.Get("lotid"));
        Assert.False(e.Has("lotid"));
    }

    [Fact]
    public void ReadThenWrite_ReproducesGrtsFileByteForByte()
    {
        var bytes = UserDbFile.Encode(UserDbFile.Write(UserDbFile.Parse(Grt)));
        Assert.Equal(Encoding.UTF8.GetBytes(Grt), bytes);
    }

    [Fact]
    public void Encode_HasNoBom()
    {
        Assert.Equal((byte)'<', UserDbFile.Encode("<x/>")[0]);
    }

    [Fact]
    public void With_ReplacesInPlace_AppendsMissing_KeepsRawWhenUnchanged()
    {
        var e = UserDbFile.Parse(Grt)[0].Entry;
        Assert.Same(e, e.With("gdia", "7.8199999999999994"));
        var changed = e.With("pname", "New Name").With("lotid", "L 1");
        Assert.Equal(new[] { "mname", "pname", "gdia", "futurefield", "lotid" }, changed.Names);
        Assert.Equal("New%20Name", changed.Fields[1].Raw);
        Assert.Equal("7.8199999999999994", changed.Fields[2].Raw);
        Assert.Equal("L 1", changed.Get("lotid"));
        Assert.False(changed.SameAs(e));
        Assert.True(e.SameAs(UserDbFile.Parse(Grt)[0].Entry));
    }

    [Theory]
    [InlineData("<Other><projectilefile /></Other>")]
    [InlineData("not xml at all")]
    [InlineData("<GordonsReloadingTool><junk /></GordonsReloadingTool>")]
    [InlineData("<GordonsReloadingTool><projectilefile><x /></projectilefile></GordonsReloadingTool>")]
    [InlineData("<GordonsReloadingTool><propellantfile><imagefile><imagefile /></imagefile></propellantfile></GordonsReloadingTool>")]
    public void Parse_NotAGrtUserFile_ThrowsFormatException(string xml)
    {
        Assert.Throws<FormatException>(() => UserDbFile.Parse(xml));
    }

    [Fact]
    public void Read_AcceptsBom()
    {
        var path = Path.Combine(Path.GetTempPath(), $"grt-bom-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllBytes(path, [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Grt)]);
            Assert.Equal("Test Maker", UserDbFile.Read(path)[0].Entry.Get("mname"));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Write_EscapesXml_AndReadsBack()
    {
        var e = UserEntry.FromRaw([("a\"b", "x&y<z>")]);
        var text = UserDbFile.Write([("gun", e)]);
        Assert.Contains("<var name=\"a&quot;b\" value=\"x&amp;y&lt;z&gt;\" />", text);
        Assert.True(UserDbFile.Parse(text)[0].Entry.SameAs(e));
    }

    [Fact]
    public void FromValues_EncodesLikeGrt()
    {
        var e = UserEntry.FromValues([("pname", "Hybrid Target 28407")]);
        Assert.Equal("Hybrid%20Target%2028407", e.Fields[0].Raw);
    }

    /// <summary>GRT nests a user picture in its propellant: &lt;imagefile&gt; / &lt;imagedetailfile&gt; after the vars,
    /// two spaces deeper.</summary>
    static readonly string WithPicture = string.Join("\r\n",
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>",
        "<GordonsReloadingTool>",
        "  <propellantfile>",
        "    <var name=\"mname\" value=\"Test\" />",
        "    <var name=\"imageUuid\" value=\"abc\" />",
        "    <imagefile>",
        "      <var name=\"name\" value=\"Test%20S.jpg\" />",
        "      <var name=\"type\" value=\"jpg\" />",
        "      <var name=\"data\" value=\"%2F9j%2F\" />",
        "    </imagefile>",
        "    <imagedetailfile>",
        "      <var name=\"name\" value=\"Test%20D.jpg\" />",
        "    </imagedetailfile>",
        "  </propellantfile>",
        "</GordonsReloadingTool>");

    [Fact]
    public void NestedPicture_ParsesAsChildren_AndWritesBackByteForByte()
    {
        var all = UserDbFile.Parse(WithPicture);
        var e = Assert.Single(all).Entry;
        Assert.Equal(new[] { "mname", "imageUuid" }, e.Names);
        Assert.Equal(new[] { "image", "imagedetail" }, e.Children.Select(c => c.Tag));
        Assert.Equal("/9j/", e.Child("image")!.Get("data"));
        Assert.Equal("Test D.jpg", e.Child("imagedetail")!.Get("name"));
        Assert.Equal(WithPicture, UserDbFile.Write(all));
    }

    [Fact]
    public void WithChild_ReplacesAppendsRemoves_AndWithKeepsChildren()
    {
        var e = UserDbFile.Parse(WithPicture)[0].Entry;
        var pic = UserEntry.FromValues([("name", "New.jpg")]);
        var replaced = e.WithChild("image", pic);
        Assert.Equal(new[] { "image", "imagedetail" }, replaced.Children.Select(c => c.Tag));
        Assert.Equal("New.jpg", replaced.Child("image")!.Get("name"));
        Assert.False(replaced.SameAs(e));
        var removed = e.WithChild("imagedetail", null);
        Assert.Equal(new[] { "image" }, removed.Children.Select(c => c.Tag));
        Assert.Same(removed, removed.WithChild("imagedetail", null));
        Assert.Equal(2, e.With("mname", "Other").Children.Count);
        Assert.True(e.SameAs(UserDbFile.Parse(WithPicture)[0].Entry));
    }
}
