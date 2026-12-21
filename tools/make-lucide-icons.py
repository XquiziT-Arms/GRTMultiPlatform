# Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
"""Renders GMP's generic toolbar pictures (save, open, print, home, arrows ...) from Lucide's SVGs (tools/icon-src/lucide,
Lucide 1.70.0, ISC licence; arrow-down/arrow-up come from Feather, MIT; both licences are in NOTICE) into
src/Grt.App/Assets/Icons (coloured) and Icons/mono. The shapes that belong to GMP alone (cartridges, databases,
cannon, target ...) are drawn by tools/make-extra-icons.py.
Needs cairosvg and Pillow (pip install cairosvg pillow). Run: python3 tools/make-lucide-icons.py"""
import io
import os
import re

import cairosvg
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, "icon-src", "lucide")
OUT = os.path.join(HERE, "..", "src", "Grt.App", "Assets", "Icons")

BLUE, ORANGE, GREEN, RED = "#2979d6", "#eb7d23", "#34a853", "#d43c37"
AMBER, SLATE, TEAL, PURPLE = "#d99a1e", "#5f6c7e", "#1f9a9a", "#6a5acd"
INK = "#222222"            # the mono set: one dark grey; the app tints it through the alpha channel


def inner(name):
    """The drawing elements of a Lucide svg, without the <svg> wrapper."""
    text = open(os.path.join(SRC, name + ".svg"), encoding="utf-8").read()
    body = re.search(r">\s*(<(?:path|circle|rect|line|polyline|ellipse).*)</svg>", text, re.S).group(1)
    return body


def g(name, transform=""):
    return f'<g transform="{transform}">{inner(name)}</g>' if transform else inner(name)


PDF_LETTERS = ('<path d="M6.2 18.4v-5h1.9a1.6 1.6 0 0 1 0 3.2H6.2M10.6 13.4h1.5a2.5 2.5 0 0 1 0 5h-1.5z'
               'M15.6 18.4v-5h3M15.6 15.8h2.4" stroke-width="1.3"/>')

# the unit converter: "kg" over "lb", drawn as strokes, and an up and a down arrow beside them
KG = '<path d="M2.6 2v8.6M6.6 5.2 2.8 8M4.3 7l2.6 3.6M12.6 5.2v5.8a2.2 2.2 0 0 1-3.9 1.3" stroke-width="1.9"/><circle cx="10.4" cy="7.9" r="2.3" stroke-width="1.9"/>'
LB = '<path d="M2.6 13.4V22M6 13.4V22" stroke-width="1.9"/><circle cx="8.3" cy="19.6" r="2.3" stroke-width="1.9"/>'
UP_DOWN = '<path d="M16 21.5V2.6M13 5.6l3-3 3 3M20.6 2.6v18.9M17.6 18.5l3 3 3-3"/>'

# name: (pixels, colour, filled, layers); a layer is (svg elements, colour override or None)
ICONS = {
    "arrow_left":     (32, BLUE, True, [(g("circle-arrow-left"), None)]),
    "arrow_right":    (32, BLUE, True, [(g("circle-arrow-right"), None)]),
    "home":           (32, RED, True, [(g("house"), None)]),
    "printer":        (32, SLATE, True, [(g("printer"), None)]),
    "disk":           (32, BLUE, True, [(g("save"), None)]),
    "disk_go":        (32, BLUE, True, [(g("save", "scale(.74)"), None),
                                        (g("arrow-right", "translate(11.2 11.2) scale(.55)")
                                         .replace("<path", '<path stroke-width="3.4"'), GREEN)]),
    "document_empty": (32, SLATE, True, [(g("file"), None)]),
    "file_pdf":       (32, RED, True, [(g("file"), None), (PDF_LETTERS, None)]),
    "folder_page":    (32, AMBER, True, [(g("folder-open"), None)]),
    "folder_win":     (32, TEAL, True, [(g("app-window"), None)]),
    "refresh":        (32, GREEN, False, [(g("refresh-cw"), None)]),
    "textdoc_dia":    (32, PURPLE, True, [(g("file-chart-line"), None)]),
    "converter":      (32, BLUE, False, [(KG, BLUE), (LB, ORANGE), (UP_DOWN, SLATE)]),
    "icn_plus_16x16": (16, GREEN, False, [(g("circle-plus"), None)]),
    "icn_table_16x16": (16, BLUE, True, [(g("table"), None)]),
}
MONO = {"arrow_left", "arrow_right", "home", "printer", "disk", "disk_go", "document_empty", "file_pdf",
        "folder_page", "folder_win", "refresh", "textdoc_dia", "converter"}


def svg(px, colour, filled, layers, mono):
    stroke_w = 2 if px >= 32 else 2.5
    parts = []
    for body, override in layers:
        c = INK if mono else (override or colour)
        if filled and not mono and override is None:
            parts.append(f'<g fill="{c}" fill-opacity=".16" stroke="none">{body}</g>')
        parts.append(f'<g fill="none" stroke="{c}" stroke-width="{stroke_w}" stroke-linecap="round" '
                     f'stroke-linejoin="round">{body}</g>')
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" width="{px * 16}" height="{px * 16}">'
            + "".join(parts) + "</svg>")


def render(px, colour, filled, layers, mono):
    png = cairosvg.svg2png(bytestring=svg(px, colour, filled, layers, mono).encode())
    return Image.open(io.BytesIO(png)).convert("RGBA").resize((px, px), Image.LANCZOS)


if __name__ == "__main__":
    for name, (px, colour, filled, layers) in ICONS.items():
        render(px, colour, filled, layers, False).save(os.path.join(OUT, name + ".png"))
        print("wrote", name)
        if name in MONO:
            render(px, colour, filled, layers, True).save(os.path.join(OUT, "mono", name + ".png"))
            print("wrote mono/" + name)
