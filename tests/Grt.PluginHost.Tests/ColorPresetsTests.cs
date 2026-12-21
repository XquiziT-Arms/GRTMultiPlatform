// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Xunit;

namespace Grt.PluginHost.Tests;

public class ColorPresetsTests
{
    [Fact]
    public void Default_HasTheTwoShippedPresets_DarkActive()
    {
        var c = ColorPresets.Default();
        Assert.Equal(new[] { "Default", "DefaultDark" }, c.All.Select(p => p.Name));
        Assert.Equal(new[] { 0, 1 }, c.All.Select(p => p.Id));
        Assert.Equal(1, c.CurrentId);
        Assert.Equal("color_bar_bg", c.Current.Values[0].Key);
        Assert.Matches("^#[0-9a-f]{6}$", c.Current.Values[0].Value);
        Assert.Equal((false, false, false), (c.All[0].ColoredTabPanel, c.All[0].ColoredScrollbars, c.All[0].ColoredWindowBg));
        Assert.Equal((true, true, true), (c.All[1].ColoredTabPanel, c.All[1].ColoredScrollbars, c.All[1].ColoredWindowBg));
        Assert.All(c.All, p => Assert.Null(p.Light));
    }

    /// <summary>Every colour key either of GRT 2020.1892's two presets has; plugins and the app read them.</summary>
    static readonly string[] GrtKeys =
    [
        "color_bar_bg", "color_bar_border", "color_bar_title_bg", "color_bar_title_border", "color_bar_title_stripes",
        "color_bar_title_stripes_dark", "color_bar_title_stripes_light", "color_bar_title_symbol",
        "color_bar_title_symbol_focus",
        "color_burnchart_fast", "color_burnchart_line", "color_burnchart_mid", "color_burnchart_slow",
        "color_burnchart_text", "color_burnchart_text_highlight",
        "color_button_bg_dark", "color_button_bg_dark_focus", "color_button_bg_light", "color_button_bg_light_focus",
        "color_button_border", "color_button_border_focus", "color_button_text", "color_button_text_disabled",
        "color_button_text_focus", "color_button_update_bg", "color_button_update_text",
        "color_deviation_00", "color_deviation_01", "color_deviation_03", "color_deviation_05", "color_deviation_10",
        "color_deviation_20",
        "color_diagram_area_pmax", "color_diagram_area_pmax15", "color_diagram_area_pmax25", "color_diagram_bg",
        "color_diagram_bg_diagram", "color_diagram_bg_graph", "color_diagram_border_dark",
        "color_diagram_border_light", "color_diagram_burn_info", "color_diagram_cursor_bg",
        "color_diagram_cursor_border", "color_diagram_cursor_line", "color_diagram_default_div",
        "color_diagram_energy", "color_diagram_energy_alt", "color_diagram_factor", "color_diagram_force",
        "color_diagram_graph_highlight", "color_diagram_graph_legend_text", "color_diagram_graph_part1",
        "color_diagram_graph_part2", "color_diagram_graph_part3", "color_diagram_graph_phys",
        "color_diagram_graph_point", "color_diagram_graph_point_line", "color_diagram_graph_real",
        "color_diagram_graph_tcc", "color_diagram_graph_tch", "color_diagram_highlight", "color_diagram_ladder_bg",
        "color_diagram_ladder_border", "color_diagram_ladder_sel_bg", "color_diagram_ladder_sel_text",
        "color_diagram_ladder_text", "color_diagram_light_div", "color_diagram_mousetip_bg",
        "color_diagram_mousetip_border", "color_diagram_mousetip_text", "color_diagram_pressure",
        "color_diagram_pressure_alt", "color_diagram_pressure_div", "color_diagram_pressure_info",
        "color_diagram_pressure_loss", "color_diagram_range", "color_diagram_range_div", "color_diagram_text",
        "color_diagram_text_bg", "color_diagram_text_error", "color_diagram_text_highlight",
        "color_diagram_text_inactive", "color_diagram_text_warning", "color_diagram_velocity",
        "color_diagram_velocity_alt",
        "color_doku_bg", "color_doku_block_bg", "color_doku_block_border", "color_doku_block_text",
        "color_doku_border", "color_doku_code_comment", "color_doku_code_directive", "color_doku_code_float",
        "color_doku_code_heading", "color_doku_code_number", "color_doku_code_parenthesis", "color_doku_code_pragma",
        "color_doku_code_string", "color_doku_code_symbol", "color_doku_code_text", "color_doku_code_url",
        "color_doku_linkextern", "color_doku_linkinvalid", "color_doku_linkpage", "color_doku_listindex",
        "color_doku_notetext", "color_doku_quote", "color_doku_search_highlight", "color_doku_selection_bg",
        "color_doku_selection_text", "color_doku_separator", "color_doku_source_comment",
        "color_doku_source_directive", "color_doku_source_number", "color_doku_source_parenthesis",
        "color_doku_source_string", "color_doku_source_symbol", "color_doku_table_border",
        "color_doku_table_heading_bg", "color_doku_table_heading_text", "color_doku_table_text", "color_doku_text",
        "color_doku_text_disabled", "color_doku_text_highlight", "color_doku_title_text",
        "color_drawing_bg", "color_drawing_border", "color_drawing_case", "color_drawing_case_shot",
        "color_drawing_centerline", "color_drawing_chamber_bolt", "color_drawing_chamber_edge",
        "color_drawing_chamber_line", "color_drawing_chamber_stock", "color_drawing_dimensions",
        "color_drawing_highlight", "color_drawing_line", "color_drawing_projectile", "color_drawing_selected",
        "color_drawing_shape_area", "color_drawing_table_bg", "color_drawing_table_border", "color_drawing_text",
        "color_drawing_text_highlight", "color_drawing_text_label", "color_drawing_text_value",
        "color_editor_ac_bg", "color_editor_ac_prev", "color_editor_ac_prev_highlight", "color_editor_ac_text",
        "color_editor_bg", "color_editor_border", "color_editor_dark", "color_editor_folding",
        "color_editor_folding_bg", "color_editor_folding_highlight", "color_editor_folding_sel",
        "color_editor_info_bg", "color_editor_info_border", "color_editor_info_text", "color_editor_light",
        "color_editor_parenthesis_match_bg", "color_editor_parenthesis_match_text", "color_editor_sb_bg",
        "color_editor_sb_highlight", "color_editor_sb_text", "color_editor_sel", "color_editor_struct",
        "color_editor_struct_bg", "color_editor_struct_highlight", "color_editor_struct_sel", "color_editor_text",
        "color_gallery_bg", "color_gallery_border", "color_gallery_highlight", "color_gallery_selected",
        "color_gallery_text", "color_gallery_thumbnail_bg", "color_gallery_thumbnail_border",
        "color_gallery_thumbnail_text",
        "color_icon_disabled", "color_icon_focus", "color_icon_hover", "color_icon_hover_fade", "color_icon_normal",
        "color_icon_normal_fade",
        "color_inspector_bg", "color_inspector_border", "color_inspector_border_highlight",
        "color_inspector_border_light", "color_inspector_progress_bg", "color_inspector_progress_text",
        "color_inspector_text",
        "color_listbox_bg", "color_listbox_bg_alt", "color_listbox_bg_disabled", "color_listbox_border",
        "color_listbox_border_dark", "color_listbox_disclosure", "color_listbox_disclosure_active",
        "color_listbox_folder1_bg", "color_listbox_folder1_bg_alt", "color_listbox_folder1_text",
        "color_listbox_folder_bg", "color_listbox_folder_bg_alt", "color_listbox_folder_text",
        "color_listbox_gridlines", "color_listbox_highlight_bg", "color_listbox_highlight_border",
        "color_listbox_highlight_text", "color_listbox_rubberband", "color_listbox_rubberband_border",
        "color_listbox_selected_alt_bg", "color_listbox_selected_alt_border", "color_listbox_selected_alt_text",
        "color_listbox_selected_bg", "color_listbox_selected_border", "color_listbox_selected_focus",
        "color_listbox_selected_text", "color_listbox_text", "color_listbox_text_changed", "color_listbox_text_cue",
        "color_listbox_text_disabled", "color_listbox_text_error", "color_listbox_text_important",
        "color_listbox_title_bg", "color_listbox_title_border", "color_listbox_title_text", "color_listbox_type_a0",
        "color_listbox_type_aeff", "color_listbox_type_b", "color_listbox_type_ba", "color_listbox_type_caselen",
        "color_listbox_type_casevol", "color_listbox_type_dbul", "color_listbox_type_dz", "color_listbox_type_gdepth",
        "color_listbox_type_gdepthc", "color_listbox_type_gfriction", "color_listbox_type_glen",
        "color_listbox_type_gmaterial", "color_listbox_type_gtaildiaa", "color_listbox_type_gtaildiab",
        "color_listbox_type_gtailh", "color_listbox_type_gtailtype", "color_listbox_type_k",
        "color_listbox_type_laddercnt", "color_listbox_type_laddermc", "color_listbox_type_mc",
        "color_listbox_type_mp", "color_listbox_type_oal", "color_listbox_type_pc", "color_listbox_type_pcd",
        "color_listbox_type_pmaxzul", "color_listbox_type_pmethod", "color_listbox_type_po", "color_listbox_type_ps",
        "color_listbox_type_pt", "color_listbox_type_qex", "color_listbox_type_sebert", "color_listbox_type_vb",
        "color_listbox_type_xe", "color_listbox_type_xeeff", "color_listbox_type_xeeff1", "color_listbox_type_z1",
        "color_listbox_type_z2",
        "color_progress_bar_bg", "color_progress_bar_border", "color_progress_bg", "color_progress_border_lefttop",
        "color_progress_border_rightbottom", "color_progress_textcolor",
        "color_rating_border", "color_rating_high", "color_rating_low", "color_rating_mid",
        "color_scroll_active", "color_scroll_bg", "color_scroll_bg_active", "color_scroll_bg_selected",
        "color_scroll_border", "color_scroll_border_active", "color_scroll_border_selected", "color_scroll_button",
        "color_scroll_button_active", "color_scroll_button_selected", "color_scroll_selected", "color_scroll_symbol",
        "color_scroll_symbol_active", "color_scroll_symbol_selected",
        "color_separator_dark", "color_separator_light",
        "color_shotgroup_bg", "color_shotgroup_border", "color_shotgroup_darkenimage", "color_shotgroup_es",
        "color_shotgroup_flyer", "color_shotgroup_group", "color_shotgroup_group_default",
        "color_shotgroup_group_flyer", "color_shotgroup_group_inactive", "color_shotgroup_group_poa",
        "color_shotgroup_group_poa_distance", "color_shotgroup_group_size", "color_shotgroup_group_size_border",
        "color_shotgroup_group_text", "color_shotgroup_highlight", "color_shotgroup_linecolor",
        "color_shotgroup_note_bg", "color_shotgroup_note_border", "color_shotgroup_note_text",
        "color_shotgroup_oscillation", "color_shotgroup_poa_default", "color_shotgroup_sd1", "color_shotgroup_sd2",
        "color_shotgroup_sd3", "color_shotgroup_selected", "color_shotgroup_text", "color_shotgroup_text_bg",
        "color_shotgroup_text_border", "color_shotgroup_title",
        "color_tabpanel_bg", "color_tabpanel_bg_inactive", "color_tabpanel_border", "color_tabpanel_border_hover",
        "color_tabpanel_border_selected", "color_tabpanel_border_selected_project", "color_tabpanel_btn",
        "color_tabpanel_btn_inactive", "color_tabpanel_btn_mousedown", "color_tabpanel_btn_mouseover",
        "color_tabpanel_project_bg", "color_tabpanel_project_bg_inactive", "color_tabpanel_project_border_selected",
        "color_tabpanel_text", "color_tabpanel_text_chg", "color_tabpanel_text_chg_inactive",
        "color_tabpanel_text_inactive",
        "color_window_bg", "color_window_border", "color_window_border_alt", "color_window_border_light",
        "color_window_border_notify", "color_window_edit_bg", "color_window_infotext", "color_window_text",
        "color_window_text_disabled"
    ];

    [Fact]
    public void Shipped_BothPresetsHaveEveryGrtKey_OnceEach()
    {
        Assert.Equal(347, GrtKeys.Distinct().Count());
        foreach (var p in ColorPresets.Default().All)
        {
            var keys = p.Values.Select(kv => kv.Key).ToList();
            Assert.Equal(keys.Count, keys.Distinct().Count());
            Assert.Equal(GrtKeys.Order(StringComparer.Ordinal), keys.Order(StringComparer.Ordinal));
            Assert.All(p.Values, kv => Assert.Matches("^#[0-9a-f]{6}$", kv.Value));
        }
    }

    /// <summary>The shipped lines are what CfgLine writes (empty descriptions), and ParseLine reads them back.</summary>
    [Fact]
    public void Shipped_LinesAreCfgLines_AndRoundTrip()
    {
        var lines = File.ReadAllLines(ShippedCfg()).Where(l => l.StartsWith("ColorPreset =")).ToList();
        var all = ColorPresets.Default().All;
        Assert.Equal(lines.Count, all.Count);
        for (int i = 0; i < all.Count; i++)
        {
            Assert.Equal(lines[i], "ColorPreset = " + ColorPresets.CfgLine(all[i]));
            var back = ColorPresets.ParseLine(i, ColorPresets.CfgLine(all[i]));
            Assert.Equal(all[i], back with { Values = all[i].Values });
            Assert.Equal(all[i].Values, back.Values);
        }
    }

    /// <summary>A preset line as GRT writes it (descriptions, a description with a colon, a colour without '#') still
    /// loads as a user preset; its line written back has empty descriptions.</summary>
    [Fact]
    public void GrtStyleLine_WithDescriptions_LoadsAsAUserPreset()
    {
        const string grt = "Mine:1:0:1;color_bar_bg:Bar background:#123456;"
            + "color_window_text:Window: text colour:#ABCDEF;color_listbox_disclosure_active:Disclosure:000000";
        var c = ColorPresets.Default();
        c.SetUser([ColorPresets.ParseLine(0, grt)]);
        var mine = c.Find(2)!;
        Assert.Equal(("Mine", true, false, true, (bool?)null), (mine.Name, mine.ColoredTabPanel, mine.ColoredScrollbars, mine.ColoredWindowBg, mine.Light));
        Assert.Equal(new[] { "color_bar_bg=#123456", "color_window_text=#ABCDEF", "color_listbox_disclosure_active=000000" },
            mine.Values.Select(kv => kv.Key + "=" + kv.Value));
        Assert.Equal("Mine:1:0:1;color_bar_bg::#123456;color_window_text::#ABCDEF;color_listbox_disclosure_active::000000",
            ColorPresets.CfgLine(mine));
    }

    /// <summary>The colour keys' labels: every shipped key has one, plain words.</summary>
    [Fact]
    public void Description_IsTheKeysLabel()
    {
        Assert.Equal("list background alternate", ColorPresets.Description("color_listbox_bg_alt"));
        Assert.Equal("", ColorPresets.Description("color_no_such_key"));
        Assert.All(GrtKeys, k => Assert.Matches("^[a-zA-Z0-9 %Ø]+$", ColorPresets.Description(k)));
    }

    /// <summary>The shipped cfg and labels are what tools/make-color-presets.py writes (its --check run).</summary>
    [PythonFact]
    public void ShippedCfg_IsTheScriptsOutput()
    {
        var script = Path.Combine(Refs.Root, "tools", "make-color-presets.py");
        using var p = Process.Start(new ProcessStartInfo(PythonFactAttribute.Python!, $"-I \"{script}\" --check")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        var err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.True(p.ExitCode == 0, err);
    }

    static string ShippedCfg() => Path.Combine(Refs.Root, "src", "Grt.PluginHost", "ColorPresets.cfg");

    [Fact]
    public void Parse_KeepsRawValuesAndFlags()
    {
        var c = new ColorPresets(new[]
        {
            "ColorPresetActive = 0",
            "ColorPreset = Mine:1:0:1;a::#010203;b:desc: with colon:red;;c::000000",
        });
        var p = Assert.Single(c.All);
        Assert.Equal(new ColorPreset(0, "Mine", true, false, true, p.Values), p);
        Assert.Equal(new[] { "a=#010203", "b=red", "c=000000" }, p.Values.Select(kv => kv.Key + "=" + kv.Value));
    }

    [Theory]
    [InlineData("ColorPresetActive = 7")]
    [InlineData("ColorPresetActive = x")]
    [InlineData("SomethingElse = 1")]
    public void BadOrMissingActive_IsZero(string active)
    {
        var c = new ColorPresets(new[] { active, "ColorPreset = A:0:0:0;k::#000000", "ColorPreset = B:0:0:0;k::#ffffff" });
        Assert.Equal(0, c.CurrentId);
    }

    [Fact]
    public void Select_RaisesChangedOnlyOnChange()
    {
        var c = ColorPresets.Default();
        var seen = new List<int>();
        c.Changed += p => seen.Add(p.Id);

        c.Select(1);
        c.Select(0);
        c.Select(0);

        Assert.Equal(new[] { 0 }, seen);
        Assert.Equal("Default", c.Current.Name);
        Assert.Null(c.Find(5));
        Assert.Throws<ArgumentOutOfRangeException>(() => c.Select(5));
    }

    static IReadOnlyList<KeyValuePair<string, string>> Vals(params (string K, string V)[] v) =>
        v.Select(t => new KeyValuePair<string, string>(t.K, t.V)).ToList();

    /// <summary>GRT's Preset ▸ New / New with copy / Rename / Delete on the user's presets; the shipped ones stay.</summary>
    [Fact]
    public void UserPresets_AddReplaceRemove_ShippedStay()
    {
        var c = ColorPresets.Default();
        Assert.Equal(2, c.ShippedCount);
        Assert.True(c.IsShipped(1));
        var mine = c.Add("Mine", false, true, false, Vals(("a", "#010203")));
        Assert.Equal(2, mine.Id);
        Assert.False(c.IsShipped(2));
        Assert.Equal(new[] { "Default", "DefaultDark", "Mine" }, c.All.Select(p => p.Name));
        var other = c.Add("Other", false, false, false, Vals());
        c.Select(other.Id);

        var seen = new List<string>();
        c.Changed += p => seen.Add(p.Name);
        c.Replace(mine with { Name = "Renamed" });   // not the current one: no Changed
        Assert.Equal("Renamed", c.Find(2)!.Name);
        c.Replace(other with { Values = Vals(("b", "#ffffff")) });   // the current one: the plugins hear of it
        Assert.Equal(new[] { "Other" }, seen);
        Assert.Throws<InvalidOperationException>(() => c.Replace(c.All[1] with { Name = "X" }));

        c.Remove(2);   // the later ids close up; the current stays the same preset
        Assert.Equal(new[] { 0, 1, 2 }, c.All.Select(p => p.Id));
        Assert.Equal("Other", c.Current.Name);
        Assert.Equal(2, c.CurrentId);
        Assert.Throws<InvalidOperationException>(() => c.Remove(1));
        Assert.Throws<InvalidOperationException>(() => c.Remove(2));   // the current: pick another first
    }

    /// <summary>A user preset as GRT's cfg line ("Name:tab:scroll:winbg;key:description:#rrggbb;…"), and back.</summary>
    [Fact]
    public void CfgLine_RoundTrips()
    {
        var p = new ColorPreset(5, "Mine", true, false, true, Vals(("a", "#010203"), ("b", "#ffffff")));
        var line = ColorPresets.CfgLine(p);
        Assert.Equal("Mine:1:0:1;a::#010203;b::#ffffff", line);
        Assert.Equal(p with { Id = 7, Values = p.Values }, ColorPresets.ParseLine(7, line) with { Values = p.Values });
        Assert.Equal(p.Values, ColorPresets.ParseLine(7, line).Values);
    }

    [Fact]
    public void SetUser_ReplacesTheUserPresets_KeepsAValidCurrent()
    {
        var c = ColorPresets.Default();
        c.Add("Old", false, false, false, Vals());
        c.Select(2);
        c.SetUser([new ColorPreset(0, "A", false, false, false, Vals()), new ColorPreset(0, "B", false, false, false, Vals())]);
        Assert.Equal(new[] { "Default", "DefaultDark", "A", "B" }, c.All.Select(p => p.Name));
        Assert.Equal(new[] { 0, 1, 2, 3 }, c.All.Select(p => p.Id));
        c.Select(3);
        c.SetUser([]);
        Assert.Equal(1, c.CurrentId);   // its preset is gone: the standard, DefaultDark
    }

    /// <summary>A Remove below the current one moves its id, so the plugins hear the new id.</summary>
    [Fact]
    public void Remove_BelowTheCurrent_RaisesChangedWithTheNewId()
    {
        var c = ColorPresets.Default();
        c.Add("A", false, false, false, Vals());
        c.Add("B", false, false, false, Vals());
        c.Select(3);
        var seen = new List<(int, string)>();
        c.Changed += p => seen.Add((p.Id, p.Name));
        c.Remove(2);
        Assert.Equal(new[] { (2, "B") }, seen);
        c.Add("C", false, false, false, Vals());
        c.Remove(3);   // above the current: no Changed
        Assert.Single(seen);
    }

    /// <summary>Every change to the list (add, replace, remove, swap) is told, for the open editors.</summary>
    [Fact]
    public void ListChanged_OnEveryEdit()
    {
        var c = ColorPresets.Default();
        int n = 0;
        c.ListChanged += () => n++;
        var a = c.Add("A", false, false, false, Vals());
        c.Replace(a with { Name = "B" });
        c.Remove(2);
        c.SetUser([]);
        c.Select(0);   // a pick isn't a list change
        Assert.Equal(4, n);
    }

    /// <summary>A user preset's standard (Default or DefaultDark) is kept in its cfg line; a line without
    /// it (older builds) reads as unknown.</summary>
    [Fact]
    public void CfgLine_KeepsTheStandard()
    {
        var p = new ColorPreset(5, "Mine", true, false, true, Vals(("a", "#ffffff")), Light: false);
        Assert.Equal("Mine:1:0:1:0;a::#ffffff", ColorPresets.CfgLine(p));
        Assert.False(ColorPresets.ParseLine(0, "Mine:1:0:1:0;a::#ffffff").Light);
        Assert.True(ColorPresets.ParseLine(0, "Mine:1:0:1:1;a::#ffffff").Light);
        Assert.Null(ColorPresets.ParseLine(0, "Mine:1:0:1;a::#ffffff").Light);
        Assert.Equal("Mine:1:0:1;a::#ffffff", ColorPresets.CfgLine(p with { Light = null }));
        Assert.True(AddAndSetUserKeepIt());

        static bool AddAndSetUserKeepIt()
        {
            var c = ColorPresets.Default();
            var q = c.Add("Q", false, false, false, Vals(), light: true);
            c.SetUser(c.All.Skip(2));
            return q.Light == true && c.All[2].Light == true;
        }
    }
}

/// <summary>A test that runs Python 3 (python3, then the Windows launcher); skipped when there is none.</summary>
public sealed class PythonFactAttribute : FactAttribute
{
    public static readonly string? Python = Find();

    public PythonFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) { if (Python == null) Skip = "needs Python 3 (python3 or py -3) on PATH"; }

    static string? Find()
    {
        foreach (var (exe, args) in new[] { ("python3", ""), ("py", "-3 ") })
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(exe, args + "-I -c \"import sys;print(sys.executable)\"")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                })!;
                var path = p.StandardOutput.ReadToEnd().Trim();
                p.WaitForExit();
                if (p.ExitCode == 0 && File.Exists(path)) return path;
            }
            catch (Win32Exception) { }
        }
        return null;
    }
}
