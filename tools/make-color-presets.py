# Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
"""Writes GMP's two shipped colour presets, "Default" (light) and "DefaultDark", into
src/Grt.PluginHost/ColorPresets.cfg (GRT's cfg format, empty descriptions), and a short plain-English label per colour
key into src/Grt.PluginHost/ColorPresetLabels.txt (the descriptions a .colortheme export carries).
Each preset is a small palette of roles (window, panel, text, accent, pressure, ...); every colour key is given a role.
The script checks that every text role reads on the backgrounds it is drawn on (WCAG contrast 4.5:1 or more, in both
presets) and stops without writing when one does not.
Standard library only. Run: python3 -I tools/make-color-presets.py   (--check: compare with the files, write nothing)"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "src", "Grt.PluginHost")
CFG = os.path.join(OUT, "ColorPresets.cfg")
LABELS = os.path.join(OUT, "ColorPresetLabels.txt")

# the toolbar icon colours (tools/make-lucide-icons.py)
BLUE, ORANGE, GREEN, RED = "#2979d6", "#eb7d23", "#34a853", "#d43c37"
AMBER, SLATE, TEAL, PURPLE = "#d99a1e", "#5f6c7e", "#1f9a9a", "#6a5acd"

# role: (light, dark). The dark surfaces, text and accent are Themes/GrtTheme.axaml's; the diagram roles are the
# chart's palettes (ChartPainter reads them back from the presets).
ROLES = {
    # surfaces
    "window":           ("#f5f6f8", "#16191e"),
    "panel":            ("#eceef1", "#232830"),
    "header":           ("#dde2e8", "#353c47"),
    "raised":           ("#f9fafb", "#303741"),   # a button
    "raised_hover":     ("#e3eefa", "#3a4350"),
    "sunken":           ("#d5dae0", "#262c35"),
    "pressed":          ("#c9dcf2", "#44505f"),
    "input":            ("#ffffff", "#2b313a"),
    "paper":            ("#ffffff", "#1e2229"),   # a diagram, a report page
    "plot":             ("#ffffff", "#262b33"),   # a diagram's plot area, a drawing
    "block":            ("#f4f6f8", "#2a3038"),   # a code block, a structure
    "tip":              ("#fbfcfd", "#12151a"),   # a mouse tip, the inspector
    "note":             ("#fff8d6", "#3a3524"),
    "note_border":      ("#e8d98a", "#5c5230"),
    "list":             ("#ffffff", "#262b33"),
    "list_alt":         ("#f4f6f8", "#2a3038"),
    "group":            ("#e3e8ee", "#1d2128"),   # a charge row
    "group_alt":        ("#e8ecf1", "#20252c"),
    "stats":            ("#eef2f6", "#2c323b"),
    "stats_alt":        ("#f1f4f8", "#2f353f"),
    "sel_focus":        ("#cfe2f7", "#2c5687"),   # the selected row, focused
    "sel_idle":         ("#dfe3e8", "#3a4250"),
    "mark":             ("#fff1b8", "#5c4d1e"),   # a marked row
    "rubber":           ("#fbe3cc", "#5a3a1c"),
    "selection":        ("#1f6bc4", "#2f6fb0"),   # strong selection, white text on it
    "on_selection":     ("#ffffff", "#ffffff"),
    "update":           (PURPLE, PURPLE),
    "inactive_tab":     ("#e4e7eb", "#16191e"),
    "project_tab":      ("#d6e6f7", "#1f3a5a"),
    "project_tab_off":  ("#e9f0f8", "#12161b"),
    "scroll_track":     ("#e9ecef", "#1b1f25"),
    "scroll_track_hi":  ("#dde1e6", "#22272e"),
    "scroll_border":    ("#d5dae0", "#2a3038"),
    "scroll_button":    ("#dde1e6", "#2b313a"),
    "scroll_button_hi": ("#cdd3da", "#3a4350"),
    "scroll_thumb":     ("#b7bec7", "#4a5462"),
    "scroll_thumb_hi":  ("#8c96a3", "#6b7685"),
    "thumbnail":        ("#c3c9d1", "#12151a"),
    # lines
    "border":           ("#c3c9d1", "#3a414c"),
    "border_strong":    ("#8c96a3", "#59626f"),
    "border_light":     ("#ffffff", "#2b313a"),
    "grid":             ("#dde1e6", "#30363f"),
    "grid_strong":      ("#b7bec7", "#4a525e"),
    "stripe_dark":      ("#26313d", "#26313d"),
    "stripe_light":     ("#e8eef5", "#e8eef5"),
    # text
    "text":             ("#1f2328", "#e6e6e6"),
    "text_strong":      ("#000000", "#ffffff"),
    "muted":            ("#545e6b", "#9aa3ae"),
    "derived":          ("#6b7480", "#7c8590"),   # lines: the diagram's cursor and markers
    "band_text":        ("#464e5a", "#c8c8c8"),   # the diagram's Pmax lines' text
    "disabled":         ("#9aa3ae", "#6b7480"),
    "accent":           (BLUE, "#4fa3e0"),
    "link":             ("#1a5fb4", "#4ea1ff"),
    "geometry":         ("#1d4f8f", "#ffffff"),   # a length or volume in a list
    "error":            ("#c62828", "#f07272"),
    "warning":          ("#8a6100", "#f2c94c"),
    "changed":          ("#9a5200", "#f2a93b"),
    "changed_dim":      ("#b8742d", "#b07a35"),
    "good":             ("#2a7330", "#6cc070"),
    "notify":           (ORANGE, ORANGE),
    "highlight":        (ORANGE, "#f2a93b"),
    "quote":            ("#6a4c93", "#c5a3e6"),
    # what the diagrams draw
    "pressure":         ("#b3261e", "#e87c7c"),
    "pressure_soft":    ("#f4c3c0", "#6b3a3a"),
    "velocity":         ("#2b50aa", "#8c8cf0"),
    "velocity_soft":    ("#c3cdee", "#3e3e78"),
    "energy":           ("#136f6f", "#50c0c0"),
    "energy_soft":      ("#b4dcdc", "#2c5c5c"),
    "force":            ("#8a4b14", "#d9a77a"),
    "time":             ("#5c5340", "#d8d0a0"),
    "zone_over":        ("#fbdada", "#4d2c33"),   # above Pmax
    "zone_15":          ("#fde6d4", "#4a3529"),
    "zone_25":          ("#fdf3d3", "#403d2a"),
    "series_red":       (RED, "#f07272"),
    "series_green":     (GREEN, "#6cc070"),
    "series_blue":      (BLUE, "#6fb3ea"),
    "series_purple":    (PURPLE, "#b39ddb"),
    "series_pink":      ("#c2185b", "#f48fb1"),
    "series_cyan":      ("#0b84b5", "#7fd6f5"),
    "ink_black":        ("#000000", "#000000"),
    "ink_white":        ("#ffffff", "#ffffff"),
    # the burn rate chart and ratings
    "burn_fast":        ("#fbe0de", "#5a2f33"),
    "burn_mid":         ("#fbf1d0", "#545030"),
    "burn_slow":        ("#ddf1df", "#2f5233"),
    "rating_low":       ("#e8736f", "#8f3431"),
    "rating_mid":       ("#ecc94b", "#8f7a1c"),
    "rating_high":      ("#6cc070", "#3c7f3f"),
    # the powder search's deviation steps, best to worst
    "dev_00":           ("#1b7a19", "#8fe08c"),
    "dev_01":           ("#377a14", "#a3dc86"),
    "dev_03":           ("#557311", "#c8dc8a"),
    "dev_05":           ("#8c6009", "#e8c88c"),
    "dev_10":           ("#b03030", "#ec9a9a"),
    "dev_20":           ("#7a3fb5", "#c9a3f2"),
    # the cartridge drawing
    "brass":            ("#d9b26f", "#9c7330"),
    "copper":           ("#e8a990", "#8f4a2c"),
    "case_shot":        ("#3b5bdb", "#3553b0"),
    "chamber_line":     ("#1f2328", "#a9cdf0"),
    "stock":            ("#1d4f8f", "#1d3f66"),
    "dim":              ("#4a5a6e", "#a7b0bb"),
    "pick":             (GREEN, "#6fdc8c"),
    "shape":            ("#3a414c", "#6b7480"),
    # code and help pages
    "code_comment":     ("#5f6875", "#959ea8"),
    "code_keyword":     ("#7a3fb5", "#d2a8ff"),
    "code_number":      ("#5b3fb5", "#7cc6d6"),
    "code_float":       ("#a3369e", "#e6a0dc"),
    "code_string":      ("#7a5c00", "#e6d27a"),
    "code_symbol":      ("#c62828", "#f28b82"),
    "code_paren":       ("#1a5fb4", "#f2b06b"),
    "code_pragma":      ("#157a7a", "#9fe0dc"),
    "autocomplete":     ("#fff8d6", "#3a3524"),
    "icon":             (BLUE, "#e6e6e6"),
    "icon_fade":        ("#1d4f8f", "#2c4560"),
    "icon_hover":       (ORANGE, "#f2a93b"),
    "icon_hover_fade":  ("#a3501a", ORANGE),
    # shot groups are drawn on target pictures: the same in both
    "shot_ok":          ("#2e9d47", "#5fd068"),   # a shot's mark in the measurement list
    "shot_flyer":       (RED, "#ff6b66"),
    "shot_bg":          ("#20252c", "#20252c"),
    "shot_border":      ("#4a525e", "#4a525e"),
    "shot_group":       ("#4cd964", "#4cd964"),
    "shot_out":         ("#ff5a52", "#ff5a52"),
    "shot_es":          ("#ffd23f", "#ffd23f"),
    "shot_inactive":    ("#b7bec7", "#b7bec7"),
    "shot_poa":         ("#ff7ad9", "#ff7ad9"),
    "shot_soft":        ("#c3c9d1", "#c3c9d1"),
    "shot_highlight":   ("#ffb35c", "#ffb35c"),
    "shot_line":        ("#eef0f3", "#eef0f3"),
    "shot_note":        ("#2f5fb3", "#2f5fb3"),
    "shot_wave":        ("#7fd6f5", "#7fd6f5"),
    "shot_sd1":         ("#cfd5dc", "#cfd5dc"),
    "shot_sd2":         ("#b7bec7", "#b7bec7"),
    "shot_sd3":         ("#9aa3ae", "#9aa3ae"),
    "shot_selected":    ("#ffe680", "#ffe680"),
    "shot_text":        ("#dde1e6", "#dde1e6"),
}

# every colour key the app and plugins read, and its role
KEYS = {
    "color_bar_bg": "panel", "color_bar_border": "accent", "color_bar_title_bg": "header",
    "color_bar_title_border": "border_strong", "color_bar_title_stripes": "border",
    "color_bar_title_stripes_dark": "stripe_dark", "color_bar_title_stripes_light": "stripe_light",
    "color_bar_title_symbol": "muted", "color_bar_title_symbol_focus": "text_strong",

    "color_burnchart_fast": "burn_fast", "color_burnchart_mid": "burn_mid", "color_burnchart_slow": "burn_slow",
    "color_burnchart_line": "derived", "color_burnchart_text": "text", "color_burnchart_text_highlight": "text_strong",

    "color_button_bg_dark": "sunken", "color_button_bg_dark_focus": "pressed", "color_button_bg_light": "raised",
    "color_button_bg_light_focus": "raised_hover", "color_button_border": "border_strong",
    "color_button_border_focus": "accent", "color_button_text": "text", "color_button_text_disabled": "disabled",
    "color_button_text_focus": "text_strong", "color_button_update_bg": "update", "color_button_update_text": "on_selection",

    "color_deviation_00": "dev_00", "color_deviation_01": "dev_01", "color_deviation_03": "dev_03",
    "color_deviation_05": "dev_05", "color_deviation_10": "dev_10", "color_deviation_20": "dev_20",

    "color_diagram_area_pmax": "zone_over", "color_diagram_area_pmax15": "zone_15", "color_diagram_area_pmax25": "zone_25",
    "color_diagram_bg": "paper", "color_diagram_bg_diagram": "plot", "color_diagram_bg_graph": "plot",
    "color_diagram_border_dark": "border_strong", "color_diagram_border_light": "border",
    "color_diagram_burn_info": "good", "color_diagram_cursor_bg": "ink_black", "color_diagram_cursor_border": "ink_white",
    "color_diagram_cursor_line": "derived", "color_diagram_default_div": "grid_strong",
    "color_diagram_energy": "energy", "color_diagram_energy_alt": "energy_soft", "color_diagram_factor": "series_cyan",
    "color_diagram_force": "force", "color_diagram_graph_highlight": "highlight",
    "color_diagram_graph_legend_text": "muted", "color_diagram_graph_part1": "series_red",
    "color_diagram_graph_part2": "series_green", "color_diagram_graph_part3": "series_blue",
    "color_diagram_graph_phys": "derived", "color_diagram_graph_point": "text_strong",
    "color_diagram_graph_point_line": "accent", "color_diagram_graph_real": "series_purple",
    "color_diagram_graph_tcc": "series_cyan", "color_diagram_graph_tch": "series_pink",
    "color_diagram_highlight": "highlight", "color_diagram_ladder_bg": "plot", "color_diagram_ladder_border": "border",
    "color_diagram_ladder_sel_bg": "selection", "color_diagram_ladder_sel_text": "on_selection",
    "color_diagram_ladder_text": "text", "color_diagram_light_div": "grid", "color_diagram_mousetip_bg": "tip",
    "color_diagram_mousetip_border": "border_strong", "color_diagram_mousetip_text": "text",
    "color_diagram_pressure": "pressure", "color_diagram_pressure_alt": "pressure_soft",
    "color_diagram_pressure_div": "grid_strong", "color_diagram_pressure_info": "band_text",
    "color_diagram_pressure_loss": "series_pink", "color_diagram_range": "time", "color_diagram_range_div": "border_strong",
    "color_diagram_text": "text", "color_diagram_text_bg": "header", "color_diagram_text_error": "error",
    "color_diagram_text_highlight": "text_strong", "color_diagram_text_inactive": "muted",
    "color_diagram_text_warning": "warning", "color_diagram_velocity": "velocity",
    "color_diagram_velocity_alt": "velocity_soft",

    "color_doku_bg": "paper", "color_doku_block_bg": "block", "color_doku_block_border": "border",
    "color_doku_block_text": "text", "color_doku_border": "border",
    "color_doku_code_comment": "code_comment", "color_doku_code_directive": "code_keyword",
    "color_doku_code_float": "code_float", "color_doku_code_heading": "text_strong",
    "color_doku_code_number": "code_number", "color_doku_code_parenthesis": "code_paren",
    "color_doku_code_pragma": "code_pragma", "color_doku_code_string": "code_string",
    "color_doku_code_symbol": "code_symbol", "color_doku_code_text": "text", "color_doku_code_url": "link",
    "color_doku_linkextern": "link", "color_doku_linkinvalid": "error", "color_doku_linkpage": "link",
    "color_doku_listindex": "link", "color_doku_notetext": "link", "color_doku_quote": "quote",
    "color_doku_search_highlight": "highlight", "color_doku_selection_bg": "selection",
    "color_doku_selection_text": "on_selection", "color_doku_separator": "border",
    "color_doku_source_comment": "code_comment", "color_doku_source_directive": "code_keyword",
    "color_doku_source_number": "code_number", "color_doku_source_parenthesis": "code_paren",
    "color_doku_source_string": "code_string", "color_doku_source_symbol": "code_symbol",
    "color_doku_table_border": "border", "color_doku_table_heading_bg": "header",
    "color_doku_table_heading_text": "text", "color_doku_table_text": "text", "color_doku_text": "text",
    "color_doku_text_disabled": "disabled", "color_doku_text_highlight": "text_strong",
    "color_doku_title_text": "text_strong",

    "color_drawing_bg": "plot", "color_drawing_border": "border", "color_drawing_case": "brass",
    "color_drawing_case_shot": "case_shot", "color_drawing_centerline": "derived",
    "color_drawing_chamber_bolt": "border_strong", "color_drawing_chamber_edge": "ink_black",
    "color_drawing_chamber_line": "chamber_line", "color_drawing_chamber_stock": "stock",
    "color_drawing_dimensions": "dim", "color_drawing_highlight": "highlight", "color_drawing_line": "derived",
    "color_drawing_projectile": "copper", "color_drawing_selected": "pick", "color_drawing_shape_area": "shape",
    "color_drawing_table_bg": "paper", "color_drawing_table_border": "border_strong", "color_drawing_text": "text",
    "color_drawing_text_highlight": "link", "color_drawing_text_label": "muted", "color_drawing_text_value": "text",

    "color_editor_ac_bg": "autocomplete", "color_editor_ac_prev": "muted", "color_editor_ac_prev_highlight": "link",
    "color_editor_ac_text": "text", "color_editor_bg": "input", "color_editor_border": "border",
    "color_editor_dark": "border_strong", "color_editor_folding": "muted", "color_editor_folding_bg": "input",
    "color_editor_folding_highlight": "text_strong", "color_editor_folding_sel": "changed",
    "color_editor_info_bg": "note", "color_editor_info_border": "note_border", "color_editor_info_text": "text",
    "color_editor_light": "border", "color_editor_parenthesis_match_bg": "sel_focus",
    "color_editor_parenthesis_match_text": "text_strong", "color_editor_sb_bg": "panel",
    "color_editor_sb_highlight": "accent", "color_editor_sb_text": "muted", "color_editor_sel": "sel_focus",
    "color_editor_struct": "muted", "color_editor_struct_bg": "block", "color_editor_struct_highlight": "text_strong",
    "color_editor_struct_sel": "error", "color_editor_text": "text",

    "color_gallery_bg": "panel", "color_gallery_border": "border", "color_gallery_highlight": "highlight",
    "color_gallery_selected": "selection", "color_gallery_text": "text", "color_gallery_thumbnail_bg": "thumbnail",
    "color_gallery_thumbnail_border": "border_strong", "color_gallery_thumbnail_text": "text",

    "color_icon_disabled": "disabled", "color_icon_focus": "highlight", "color_icon_hover": "icon_hover",
    "color_icon_hover_fade": "icon_hover_fade", "color_icon_normal": "icon", "color_icon_normal_fade": "icon_fade",

    "color_inspector_bg": "tip", "color_inspector_border": "border_strong", "color_inspector_border_highlight": "accent",
    "color_inspector_border_light": "border", "color_inspector_progress_bg": "selection",
    "color_inspector_progress_text": "on_selection", "color_inspector_text": "text",

    "color_listbox_bg": "list", "color_listbox_bg_alt": "list_alt", "color_listbox_bg_disabled": "list_alt",
    "color_listbox_border": "border", "color_listbox_border_dark": "border_strong", "color_listbox_disclosure": "muted",
    "color_listbox_disclosure_active": "text_strong", "color_listbox_folder1_bg": "stats",
    "color_listbox_folder1_bg_alt": "stats_alt", "color_listbox_folder1_text": "text", "color_listbox_folder_bg": "group",
    "color_listbox_folder_bg_alt": "group_alt", "color_listbox_folder_text": "text", "color_listbox_gridlines": "grid",
    "color_listbox_highlight_bg": "sel_idle", "color_listbox_highlight_border": "border_strong",
    "color_listbox_highlight_text": "text", "color_listbox_rubberband": "rubber",
    "color_listbox_rubberband_border": "notify", "color_listbox_selected_alt_bg": "mark",
    "color_listbox_selected_alt_border": "border_strong", "color_listbox_selected_alt_text": "text",
    "color_listbox_selected_bg": "sel_idle", "color_listbox_selected_border": "border_strong",
    "color_listbox_selected_focus": "sel_focus", "color_listbox_selected_text": "text", "color_listbox_text": "text",
    "color_listbox_text_changed": "changed", "color_listbox_text_cue": "disabled", "color_listbox_text_disabled": "disabled",
    "color_listbox_text_error": "error", "color_listbox_text_important": "link", "color_listbox_title_bg": "header",
    "color_listbox_title_border": "border_strong", "color_listbox_title_text": "text",

    "color_progress_bar_bg": "accent", "color_progress_bar_border": "panel", "color_progress_bg": "border",
    "color_progress_border_lefttop": "border_strong", "color_progress_border_rightbottom": "border_strong",
    "color_progress_textcolor": "text",

    "color_rating_border": "border_strong", "color_rating_high": "rating_high", "color_rating_low": "rating_low",
    "color_rating_mid": "rating_mid",

    "color_scroll_active": "scroll_thumb_hi", "color_scroll_bg": "scroll_track", "color_scroll_bg_active": "scroll_track_hi",
    "color_scroll_bg_selected": "scroll_thumb", "color_scroll_border": "scroll_border",
    "color_scroll_border_active": "scroll_thumb_hi", "color_scroll_border_selected": "border_strong",
    "color_scroll_button": "scroll_button", "color_scroll_button_active": "scroll_button_hi",
    "color_scroll_button_selected": "scroll_thumb", "color_scroll_selected": "scroll_thumb_hi",
    "color_scroll_symbol": "muted", "color_scroll_symbol_active": "text", "color_scroll_symbol_selected": "text_strong",

    "color_separator_dark": "border_strong", "color_separator_light": "border_light",

    "color_shotgroup_bg": "shot_bg", "color_shotgroup_border": "shot_border", "color_shotgroup_darkenimage": "ink_black",
    "color_shotgroup_es": "shot_es", "color_shotgroup_flyer": "shot_out", "color_shotgroup_group": "shot_group",
    "color_shotgroup_group_default": "shot_ok", "color_shotgroup_group_flyer": "shot_flyer",
    "color_shotgroup_group_inactive": "shot_inactive", "color_shotgroup_group_poa": "ink_white",
    "color_shotgroup_group_poa_distance": "shot_soft", "color_shotgroup_group_size": "shot_es",
    "color_shotgroup_group_size_border": "ink_white", "color_shotgroup_group_text": "ink_white",
    "color_shotgroup_highlight": "shot_highlight", "color_shotgroup_linecolor": "shot_line",
    "color_shotgroup_note_bg": "shot_note", "color_shotgroup_note_border": "ink_white",
    "color_shotgroup_note_text": "ink_white", "color_shotgroup_oscillation": "shot_wave",
    "color_shotgroup_poa_default": "shot_poa", "color_shotgroup_sd1": "shot_sd1", "color_shotgroup_sd2": "shot_sd2",
    "color_shotgroup_sd3": "shot_sd3", "color_shotgroup_selected": "shot_selected", "color_shotgroup_text": "shot_text",
    "color_shotgroup_text_bg": "ink_black", "color_shotgroup_text_border": "shot_border",
    "color_shotgroup_title": "ink_white",

    "color_tabpanel_bg": "panel", "color_tabpanel_bg_inactive": "inactive_tab", "color_tabpanel_border": "border",
    "color_tabpanel_border_hover": "border_strong", "color_tabpanel_border_selected": "accent",
    "color_tabpanel_border_selected_project": "accent", "color_tabpanel_btn": "muted",
    "color_tabpanel_btn_inactive": "disabled", "color_tabpanel_btn_mousedown": "error",
    "color_tabpanel_btn_mouseover": "text_strong", "color_tabpanel_project_bg": "project_tab",
    "color_tabpanel_project_bg_inactive": "project_tab_off", "color_tabpanel_project_border_selected": "accent",
    "color_tabpanel_text": "text", "color_tabpanel_text_chg": "changed", "color_tabpanel_text_chg_inactive": "changed_dim",
    "color_tabpanel_text_inactive": "muted",

    "color_window_bg": "window", "color_window_border": "border", "color_window_border_alt": "border_strong",
    "color_window_border_light": "border_light", "color_window_border_notify": "notify", "color_window_edit_bg": "input",
    "color_window_infotext": "error", "color_window_text": "text", "color_window_text_disabled": "disabled",
}

# the property grid's per-value text colours (listbox_type_<name>)
for name in ("a0", "aeff", "b", "ba", "gdepthc", "gtaildiaa", "gtaildiab", "gtailh", "k", "laddercnt", "laddermc", "pc",
             "pcd", "pmethod", "qex", "vb", "xeeff", "xeeff1", "z1", "z2"):
    KEYS["color_listbox_type_" + name] = "text"
for name in ("gdepth", "gmaterial", "gtailtype", "mc", "mp", "xe"):
    KEYS["color_listbox_type_" + name] = "text_strong"
for name in ("caselen", "casevol", "dbul", "dz", "glen", "oal"):
    KEYS["color_listbox_type_" + name] = "geometry"
for name in ("pmaxzul", "ps"):
    KEYS["color_listbox_type_" + name] = "pressure"
for name in ("po", "pt", "sebert"):
    KEYS["color_listbox_type_" + name] = "good"
KEYS["color_listbox_type_gfriction"] = "force"

# text role: the backgrounds it is drawn on
READS_ON = {
    "text": ["window", "panel", "header", "raised", "raised_hover", "sunken", "pressed", "input", "paper", "plot",
             "block", "tip", "note", "list", "list_alt", "group", "group_alt", "stats", "stats_alt", "sel_focus",
             "sel_idle", "mark", "inactive_tab", "project_tab", "project_tab_off", "autocomplete", "burn_fast",
             "burn_mid", "burn_slow", "scroll_track", "scroll_button", "thumbnail"],
    "muted": ["window", "panel", "paper", "plot", "list", "list_alt", "inactive_tab", "block", "input", "tip"],
    "band_text": ["paper", "plot"],
    "error": ["window", "panel", "input", "paper", "list", "list_alt", "block", "inactive_tab"],
    "warning": ["window", "panel", "paper", "plot", "list"],
    "changed": ["panel", "list", "list_alt", "group", "stats", "inactive_tab"],
    "good": ["panel", "paper", "plot", "list", "list_alt"],
    "pressure": ["panel", "paper", "plot", "list", "list_alt"],
    "velocity": ["panel", "paper", "plot", "list"],
    "energy": ["panel", "paper", "plot", "list"],
    "force": ["panel", "paper", "plot", "list"],
    "time": ["panel", "paper", "plot"],
    "link": ["panel", "paper", "plot", "block", "list", "input"],
    "geometry": ["list", "list_alt"],
    "dim": ["plot", "paper"],
    "on_selection": ["selection", "update"],
    "quote": ["paper", "block"],
    **{r: ["list", "list_alt"] for r in ("dev_00", "dev_01", "dev_03", "dev_05", "dev_10", "dev_20")},
    **{r: ["block", "paper"] for r in ("code_comment", "code_keyword", "code_number", "code_float", "code_string",
                                        "code_symbol", "code_paren", "code_pragma")},
    "shot_text": ["shot_bg"],
}

# the words of a colour key, for its label
WORDS = {
    "bg": "background", "alt": "alternate", "sel": "selection", "sb": "sidebar", "ac": "autocomplete",
    "prev": "preview", "btn": "close button", "chg": "changed", "doku": "page", "listbox": "list", "tabpanel": "tab",
    "burnchart": "burn rate chart", "shotgroup": "shot group", "pmax": "over Pmax", "pmax15": "within 15 % of Pmax",
    "pmax25": "within 25 % of Pmax", "div": "lines", "poa": "point of aim", "es": "extreme spread",
    "sd1": "1 SD", "sd2": "2 SD", "sd3": "3 SD", "tcc": "TCC", "tch": "TCH", "dz": "Ø", "linkextern": "web link",
    "linkpage": "page link", "linkinvalid": "broken link", "listindex": "list number", "notetext": "note text",
    "folder": "group", "folder1": "statistics", "mousetip": "mouse tip", "darkenimage": "picture shade",
    "lefttop": "top left", "rightbottom": "bottom right", "infotext": "info text", "struct": "structure",
    "ladder": "ladder", "linecolor": "line", "rubberband": "selection frame", "xeeff1": "xeeff 1",
    "focus": "focused", "mousedown": "pressed", "mouseover": "under the mouse", "hover": "under the mouse",
    "edit": "edit field", "cue": "hint", "fade": "shade",
}


def label(key):
    """A colour key's plain-English label: "color_listbox_bg_alt" -> "list background alternate"."""
    parts = key[len("color_"):].split("_")
    if parts[:2] == ["listbox", "type"]:
        return "list value " + " ".join(parts[2:])
    return " ".join(WORDS.get(w, w) for w in parts)


def luminance(hex_):
    def c(i):
        v = int(hex_[i:i + 2], 16) / 255
        return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4
    return 0.2126 * c(1) + 0.7152 * c(3) + 0.0722 * c(5)


def contrast(a, b):
    la, lb = sorted((luminance(a), luminance(b)), reverse=True)
    return (la + 0.05) / (lb + 0.05)


def problems():
    found = []
    for key, role in KEYS.items():
        if role not in ROLES:
            found.append(f"{key}: no role {role}")
    for role, (light, dark) in ROLES.items():
        for v in (light, dark):
            if len(v) != 7 or v[0] != "#" or v != v.lower() or any(ch not in "0123456789abcdef" for ch in v[1:]):
                found.append(f"{role}: bad colour {v}")
    for text, backs in READS_ON.items():
        for back in backs:
            for theme, name in ((0, "light"), (1, "dark")):
                ratio = contrast(ROLES[text][theme], ROLES[back][theme])
                if ratio < 4.5:
                    found.append(f"{name}: {text} {ROLES[text][theme]} on {back} {ROLES[back][theme]} is {ratio:.2f}:1")
    return found


def preset(name, flags, theme):
    return f"ColorPreset = {name}:{flags};" + ";".join(f"{k}::{ROLES[KEYS[k]][theme]}" for k in sorted(KEYS))


def cfg_text():
    return "\n".join(["ColorPresetActive = 1", preset("Default", "0:0:0", 0), preset("DefaultDark", "1:1:1", 1)]) + "\n"


def labels_text():
    return "".join(f"{k}={label(k)}\n" for k in sorted(KEYS))


def main():
    found = problems()
    if found:
        print("\n".join(found), file=sys.stderr)
        return 1
    outputs = [(CFG, cfg_text()), (LABELS, labels_text())]
    if "--check" in sys.argv[1:]:
        stale = [p for p, text in outputs if not os.path.exists(p) or open(p, encoding="utf-8").read() != text]
        for p in stale:
            print(f"out of date: {os.path.relpath(p)}", file=sys.stderr)
        return 1 if stale else 0
    for path, text in outputs:
        with open(path, "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
    print(f"{len(KEYS)} keys, {len(ROLES)} roles")
    return 0


if __name__ == "__main__":
    sys.exit(main())
