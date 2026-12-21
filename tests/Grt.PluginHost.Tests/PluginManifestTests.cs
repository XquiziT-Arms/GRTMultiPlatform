// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.PluginHost.Tests;

public class PluginManifestTests
{
    const string Grtrace = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes" ?>
        <GordonsReloadingTool>
          <plugin name="GRTrace-Starter Plugin" id="com.grt.plugin.grtrace" version="1.0.0" provider="GRTools.de"
                  description="Starter" launch-windows="bin\plug.exe" launch-linux="bin/plug" launch-type="ondemand"
                  launch-args="" start-timeout="2.0" enabled="true">
            <registerevent>
              <event name="ColorPresetChange" enabled="true" />
              <event name="TabSwitch" enabled="false" />
              <event name="FileSave" enabled="true" />
            </registerevent>
            <menu autoenable="true" icon="media/icons/m.png">
              <menuitem id="start" label="GRTrace" enabled="true" checked="false" icon="media/icons/m.png"/>
              <menuitem id="more" label="More">
                <menuitem id="a" label="A" checked="true"/>
                <menuitem id="b" label="B" enabled="false"/>
              </menuitem>
            </menu>
            <toolbar>
              <toolbaritem id="toolbar_main" label="GRTrace-Starter plugin" tooltip="Starter tip" icon="media/icons/t.png" enabled="true"/>
            </toolbar>
          </plugin>
        </GordonsReloadingTool>
        """;

    static PluginManifest Load(TempDir dir, string xml) => PluginManifest.Load(dir.File("p/com.grt.plugin.xml", xml));

    [Fact]
    public void Load_ReadsPluginAttributes()
    {
        using var dir = new TempDir();
        var m = Load(dir, Grtrace);
        Assert.Equal("GRTrace-Starter Plugin", m.Name);
        Assert.Equal("com.grt.plugin.grtrace", m.Id);
        Assert.Equal("1.0.0", m.Version);
        Assert.Equal("GRTools.de", m.Provider);
        Assert.True(m.OnDemand);
        Assert.Equal("", m.LaunchArgs);
        Assert.Equal(2.0, m.StartTimeout);
        Assert.True(m.Enabled);
        Assert.Equal(Path.Combine(dir.Path, "p"), m.Dir);
    }

    [Fact]
    public void Defaults_PermanentEnabledFiveSeconds()
    {
        using var dir = new TempDir();
        var m = Load(dir, """<GordonsReloadingTool><plugin id="com.grt.plugin.x" launch-linux="x"/></GordonsReloadingTool>""");
        Assert.False(m.OnDemand);
        Assert.True(m.Enabled);
        Assert.Equal(5.0, m.StartTimeout);
        Assert.Empty(m.MenuItems);
        Assert.Empty(m.ToolbarItems);
    }

    [Fact]
    public void Disabled_IsRead()
    {
        using var dir = new TempDir();
        Assert.False(Load(dir, """<GordonsReloadingTool><plugin id="com.grt.plugin.x" enabled="false"/></GordonsReloadingTool>""").Enabled);
    }

    [Fact]
    public void Wants_FollowsRegisterEvent_AttachedDefaultsOn()
    {
        using var dir = new TempDir();
        var m = Load(dir, Grtrace);
        Assert.True(m.Wants("ColorPresetChange"));
        Assert.True(m.Wants("colorpresetchange"));
        Assert.True(m.Wants("FileSave"));
        Assert.False(m.Wants("TabSwitch"));
        Assert.False(m.Wants("TabComputed"));
        Assert.True(m.Wants("Attached"));
    }

    [Fact]
    public void Wants_AttachedCanBeTurnedOff()
    {
        using var dir = new TempDir();
        var m = Load(dir, """
            <GordonsReloadingTool><plugin id="com.grt.plugin.x">
              <registerevent><event name="Attached" enabled="false"/></registerevent>
            </plugin></GordonsReloadingTool>
            """);
        Assert.False(m.Wants("Attached"));
    }

    [Fact]
    public void MenuItems_AreTheLeaves_InDocumentOrder()
    {
        using var dir = new TempDir();
        var m = Load(dir, Grtrace);
        Assert.Equal(new[] { "start", "a", "b" }, m.MenuItems.Select(i => i.Id));
        Assert.Equal("com.grt.plugin.grtrace.a", m.MenuItems[1].FullId);
        Assert.True(m.MenuItems[1].Checked);
        Assert.False(m.MenuItems[2].Enabled);
        Assert.All(m.MenuItems, i => Assert.False(i.Toolbar));
    }

    [Fact]
    public void ToolbarItems_AreRead()
    {
        using var dir = new TempDir();
        var m = Load(dir, Grtrace);
        var t = Assert.Single(m.ToolbarItems);
        Assert.Equal(new PluginItem("toolbar_main", "com.grt.plugin.grtrace.toolbar_main", "GRTrace-Starter plugin",
            "Starter tip", "media/icons/t.png", true, false, true), t);
        Assert.Same(t, m.Item("com.grt.plugin.grtrace.toolbar_main"));
        Assert.Null(m.Item("com.grt.plugin.grtrace.nope"));
    }

    [Fact]
    public void Executable_ResolvesEitherSlashAgainstThePluginFolder()
    {
        using var dir = new TempDir();
        var m = Load(dir, Grtrace);
        Assert.Null(m.Executable());
        var exe = dir.File(OperatingSystem.IsWindows() ? "p/bin/plug.exe" : "p/bin/plug", "");
        Assert.Equal(exe, m.Executable());
    }

    [Fact]
    public void Executable_AcceptsAnAbsolutePath()
    {
        using var dir = new TempDir();
        var exe = dir.File("elsewhere/tool", "");
        var m = Load(dir, $"""<GordonsReloadingTool><plugin id="com.grt.plugin.x" launch-windows="{exe}" launch-linux="{exe}"/></GordonsReloadingTool>""");
        Assert.Equal(exe, m.Executable());
    }

    /// <summary>A launch path outside the plugin's folder still runs (as in GRT) but is known, so the host logs it.</summary>
    [Fact]
    public void IsInFolder_TellsAPathOutsideThePluginFolder()
    {
        using var dir = new TempDir();
        var m = Load(dir, Grtrace);
        Assert.True(m.IsInFolder(Path.Combine(m.Dir, "bin", "plug")));
        Assert.False(m.IsInFolder(Path.Combine(m.Dir, "..", "elsewhere", "tool")));
        Assert.False(m.IsInFolder(m.Dir + "-other" + Path.DirectorySeparatorChar + "tool"));
    }

    [Fact]
    public void Executable_MacosPrefersLaunchMacos()
    {
        if (!OperatingSystem.IsMacOS()) return;
        using var dir = new TempDir();
        var exe = dir.File("p/mac-plug", "");
        dir.File("p/linux-plug", "");
        var m = Load(dir, """<GordonsReloadingTool><plugin id="com.grt.plugin.x" launch-linux="linux-plug" launch-macos="mac-plug"/></GordonsReloadingTool>""");
        Assert.Equal(exe, m.Executable());
    }

    [Theory]
    [InlineData("""<GordonsReloadingTool/>""")]
    [InlineData("""<GordonsReloadingTool><plugin name="x"/></GordonsReloadingTool>""")]
    public void MissingPluginOrId_IsFormatException(string xml)
    {
        using var dir = new TempDir();
        var e = Assert.Throws<FormatException>(() => Load(dir, xml));
        Assert.Contains("com.grt.plugin.xml", e.Message);
    }

    [Fact]
    public void StartTimeout_CamelCase_IsRead_AndWinsOverTheHyphenatedOne()
    {
        // GRT reads "startTimeout"; the help documents "start-timeout".
        using var d = new TempDir();
        var camel = d.File("a/com.grt.plugin.xml", """
            <GordonsReloadingTool><plugin name="n" id="com.grt.plugin.a" startTimeout="12" start-timeout="3"/></GordonsReloadingTool>
            """);
        var hyphen = d.File("b/com.grt.plugin.xml", """
            <GordonsReloadingTool><plugin name="n" id="com.grt.plugin.b" start-timeout="3"/></GordonsReloadingTool>
            """);
        Assert.Equal(12.0, PluginManifest.Load(camel).StartTimeout);
        Assert.Equal(3.0, PluginManifest.Load(hyphen).StartTimeout);
    }
}
