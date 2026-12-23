# Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.
"""Draws GMP's own pictures: the toolbar icons that are specific to GMP (cartridges, databases, cannon, target ...)
as a coloured one in src/Grt.App/Assets/Icons and a plain dark-grey one in Icons/mono, the small list/arrow glyphs,
and the 13 bullet-type pictures in src/Grt.App/Assets/Bullets. The generic shapes (save, open, print ...) come from
Lucide, see tools/make-lucide-icons.py. Run: python3 -I tools/make-extra-icons.py (Pillow only)"""
import math
import os
from PIL import Image, ImageDraw

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "Grt.App", "Assets", "Icons")
N = 512                      # drawn this size, then shrunk to 32 for smooth edges
K = N / 32                   # one 32-px pixel


def box(cx, cy, r):
    return [cx - r, cy - r, cx + r, cy + r]


def ring(d, cx, cy, r_out, r_in, fill):
    d.ellipse(box(cx, cy, r_out), fill=fill)
    d.ellipse(box(cx, cy, r_in), fill=(0, 0, 0, 0))


def shaded_disc(img, cx, cy, r, top, bottom):
    """A disc lit from the top: a vertical blend from top to bottom colour."""
    grad = Image.new("RGBA", (N, N))
    gd = ImageDraw.Draw(grad)
    for y in range(N):
        t = min(max((y - (cy - r)) / (2 * r), 0), 1)
        gd.line([(0, y), (N, y)], fill=tuple(int(a + (b - a) * t) for a, b in zip(top, bottom)) + (255,))
    mask = Image.new("L", (N, N))
    ImageDraw.Draw(mask).ellipse(box(cx, cy, r), fill=255)
    img.paste(grad, (0, 0), mask)


def ballistic(mono):
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    c = N / 2
    ink = (34, 34, 34, 255) if mono else (0, 0, 0, 255)
    if mono:
        ring(d, c, c, 15 * K, 12.4 * K, ink)
    else:
        shaded_disc(img, c, c, 15 * K, (110, 180, 245), (25, 95, 180))      # blue scope ring, lit from the top
        shaded_disc(img, c, c, 12.4 * K, (250, 252, 255), (200, 215, 230))  # the lens
        d = ImageDraw.Draw(img)
    post, wire = 2.2 * K, 0.9 * K                                            # duplex reticle: thick posts, thin centre
    d.rectangle([c - post / 2, 3.5 * K, c + post / 2, 10.5 * K], fill=ink)
    d.rectangle([c - post / 2, 21.5 * K, c + post / 2, 28.5 * K], fill=ink)
    d.rectangle([3.5 * K, c - post / 2, 10.5 * K, c + post / 2], fill=ink)
    d.rectangle([21.5 * K, c - post / 2, 28.5 * K, c + post / 2], fill=ink)
    d.rectangle([c - wire / 2, 10.5 * K, c + wire / 2, 21.5 * K], fill=ink)
    d.rectangle([10.5 * K, c - wire / 2, 21.5 * K, c + wire / 2], fill=ink)
    d.ellipse(box(c, c, 2.1 * K), fill=ink if mono else (225, 35, 30, 255))  # red aim dot
    return img


# ---------------------------------------------------------------------------------------------------------------
# A tiny drawing kit: coordinates are output pixels, everything is drawn 16x larger and shrunk for smooth edges.

INK = (34, 34, 34)           # mono set: one dark grey, shown through its alpha
BLUE, ORANGE, GREEN, RED = (41, 121, 214), (235, 125, 35), (52, 168, 83), (212, 60, 55)
BRASS, COPPER, STEEL, STEEL_L = (214, 164, 60), (196, 108, 70), (96, 108, 124), (176, 186, 198)
DARK, WHITE, DBBLUE, BLUE_L = (52, 60, 72), (255, 255, 255), (66, 96, 150), (178, 208, 240)
GUNMETAL = (118, 130, 146)    # at least 3:1 on the dark theme's toolbar (#2B313A) and on white
SS = 16


class Cv:
    """Draws in colour, or, in mono, in INK. m= says what a shape does in mono: 'ink' (default), 'cut' (erases)
    or 'skip' (colour only). a= is the alpha, kept in mono through ma=."""

    def __init__(self, w, h, mono, ss=SS):
        self.w, self.h, self.mono, self.ss = w, h, mono, ss
        self.im = Image.new("RGBA", (int(w * ss), int(h * ss)), (0, 0, 0, 0))
        self.d = ImageDraw.Draw(self.im)

    def _p(self, pts):
        return [(x * self.ss, y * self.ss) for x, y in pts]

    def _fill(self, col, m, a, ma):
        if self.mono:
            if m == "skip":
                return None
            if m == "cut":
                return (0, 0, 0, 0)
            return INK + (ma if ma is not None else a,)
        return tuple(col) + (a,)

    def poly(self, pts, col, m="ink", a=255, ma=None):
        f = self._fill(col, m, a, ma)
        if f is not None:
            self.d.polygon(self._p(pts), fill=f)

    def rect(self, x0, y0, x1, y1, col, r=0, **kw):
        f = self._fill(col, kw.get("m", "ink"), kw.get("a", 255), kw.get("ma"))
        if f is not None:
            self.d.rounded_rectangle([x0 * self.ss, y0 * self.ss, x1 * self.ss, y1 * self.ss],
                                     radius=r * self.ss, fill=f)

    def ell(self, cx, cy, rx, ry, col, m="ink", a=255, ma=None):
        f = self._fill(col, m, a, ma)
        if f is not None:
            self.d.ellipse([(cx - rx) * self.ss, (cy - ry) * self.ss, (cx + rx) * self.ss, (cy + ry) * self.ss], fill=f)

    def circ(self, cx, cy, r, col, **kw):
        self.ell(cx, cy, r, r, col, **kw)

    def line(self, pts, wd, col, m="ink", a=255, ma=None, caps=True):
        f = self._fill(col, m, a, ma)
        if f is None:
            return
        P = self._p(pts)
        self.d.line(P, fill=f, width=int(wd * self.ss), joint="curve")
        if caps:
            for x, y in (P[0], P[-1]):
                r = wd * self.ss / 2
                self.d.ellipse([x - r, y - r, x + r, y + r], fill=f)

    def out(self, w=None, h=None):
        return self.im.resize((int(w or self.w), int(h or self.h)), Image.LANCZOS)


def rot(pts, ang, ox, oy):
    c, s = math.cos(math.radians(ang)), math.sin(math.radians(ang))
    return [(ox + x * c - y * s, oy + x * s + y * c) for x, y in pts]


def mix(c1, c2, t):
    return tuple(int(a + (b - a) * t) for a, b in zip(c1, c2))


# ---- shared parts ----------------------------------------------------------------------------------------------

def cartridge(cv, cx, top, sc=1.0, bullet_col=COPPER):
    """A rifle cartridge standing up, bullet at the top; 26 units tall at sc=1."""
    def T(pts):
        return [(cx + x * sc, top + y * sc) for x, y in pts]
    nose = [(0, 0), (1.0, 0.7), (1.9, 2.0), (2.6, 3.8), (3.0, 6), (3.1, 8.2)]
    cv.poly(T(nose + [(-x, y) for x, y in reversed(nose)]), bullet_col)
    case = [(-3.4, 7.2), (3.4, 7.2), (3.4, 10), (5.2, 13), (5.2, 24), (6.2, 24), (6.2, 26.2), (-6.2, 26.2),
            (-6.2, 24), (-5.2, 24), (-5.2, 13), (-3.4, 10)]
    cv.poly(T(case), BRASS)
    cv.line(T([(-3.4, 7.2), (3.4, 7.2)]), 0.9 * sc, WHITE, m="cut", caps=False)     # bullet / case seam
    cv.line(T([(-5.2, 24), (5.2, 24)]), 0.9 * sc, WHITE, m="cut", caps=False)       # rim groove
    cv.circ(cx, top + 25.1 * sc, 0.0, WHITE, m="skip")


def db_badge(cv, x0=17.5, y1=30.5, w=12.5, h=11.5):
    """A small database cylinder in the lower right corner, with a clear halo around it."""
    rx, ry = w / 2, 2.4
    cx, cy0 = x0 + rx, y1 - h + ry
    cv.rect(x0 - 1.6, cy0 - ry - 1.6, x0 + w + 1.6, y1 + 1.6, WHITE, r=3, m="cut")
    cv.rect(x0, cy0, x0 + w, y1 - ry, DBBLUE)
    cv.ell(cx, y1 - ry, rx, ry, DBBLUE)
    for yy in (cy0 + (y1 - ry - cy0) / 2,):
        pts = [(cx + rx * math.cos(t / 20 * math.pi), yy + ry * math.sin(t / 20 * math.pi)) for t in range(21)]
        cv.line(pts, 0.9, BLUE_L, m="cut", caps=False)
    cv.ell(cx, cy0, rx, ry, DBBLUE)
    cv.ell(cx, cy0, rx - 0.9, ry - 0.8, BLUE_L, m="cut")
    cv.line([(x0 + 0.5, cy0), (x0 + 0.5, y1 - ry)], 0.1, DBBLUE, m="skip")


def frame_axes(cv, x0=4, y0=3, x1=29, y1=28, wd=1.9):
    cv.line([(x0, y0), (x0, y1), (x1, y1)], wd, DARK)


# ---- the GMP icons -----------------------------------------------------------------------------------------------

def caliber_db(mono):
    cv = Cv(32, 32, mono)
    cartridge(cv, 11, 3.2, 0.95)
    db_badge(cv)
    return cv.out()


def projectile_db(mono):
    cv = Cv(32, 32, mono)
    nose = [(0, 0), (1.2, 1.0), (2.4, 3.0), (3.6, 6.2), (4.6, 10.5), (5.0, 14.5)]
    body = [(cx, y) for cx, y in nose]
    sh = [(11 + x, 3.5 + y * 1.45) for x, y in body] + [(11 + 5.0, 3.5 + 25.5), (11 + 4.0, 3.5 + 27)] \
        + [(11 - 4.0, 3.5 + 27), (11 - 5.0, 3.5 + 25.5)] + [(11 - x, 3.5 + y * 1.45) for x, y in reversed(body)]
    cv.poly(sh, COPPER)
    cv.rect(6.0, 24.6, 16.0, 28, STEEL_L, r=0.8, m="skip")
    cv.line([(6.3, 20.5), (15.7, 20.5)], 0.9, WHITE, m="cut", caps=False)
    db_badge(cv)
    return cv.out()


def propellant_db(mono):
    cv = Cv(32, 32, mono)
    cv.rect(6.5, 3.5, 15.5, 8, STEEL_L, r=1.2, m="ink")
    cv.rect(4.5, 7.5, 17.5, 28.5, RED, r=2.2)
    cv.rect(6.2, 12.5, 15.8, 22.5, WHITE, r=1, m="cut")
    for y in (15.2, 17.5, 19.8):
        cv.line([(8, y), (14, y)], 1.0, DARK, m="ink", caps=False)
    db_badge(cv)
    return cv.out()


def cartridge_drawing(mono):
    cv = Cv(32, 32, mono)
    cartridge(cv, 11, 3.0, 1.0)
    x = 24.5
    cv.line([(x, 3.5), (x, 28.5)], 1.5, DARK)
    for yy, sgn in ((3.5, 1), (28.5, -1)):
        cv.line([(x - 3.2, yy), (x + 3.2, yy)], 1.5, DARK)
        cv.poly([(x, yy), (x - 2.4, yy + sgn * 4.2), (x + 2.4, yy + sgn * 4.2)], DARK)
    cv.line([(17.5, 3.5), (x - 3.2, 3.5)], 0.9, DARK, a=150, ma=150, caps=False)
    cv.line([(17.5, 28.5), (x - 3.2, 28.5)], 0.9, DARK, a=150, ma=150, caps=False)
    return cv.out()


def cartridge_draft(mono):
    cv = Cv(32, 32, mono)
    sq = [(2.5, 3), (2.5, 29), (29, 29)]                                    # a set square
    cv.poly(sq, BLUE_L, a=200, ma=255)
    cv.poly([(6.7, 11.4), (6.7, 24.9), (20.0, 24.9)], WHITE, m="cut")
    for i in range(1, 6):                                                    # scale ticks along the short sides
        cv.line([(2.5, 3 + i * 4.3), (2.5 + (2.8 if i % 2 else 4.2), 3 + i * 4.3)], 0.9, DARK, m="cut", caps=False)
    cartridge(cv, 19, 3.2, 0.9)
    return cv.out()


def cannon(mono):
    cv = Cv(32, 32, mono)
    ang = -33
    tube = [(-1, -3.4), (13, -2.7), (18.5, -2.2), (18.5, -3.8), (21, -3.8), (21, 3.8), (18.5, 3.8), (18.5, 2.2), (13, 2.7),
            (-1, 3.4)]
    cv.poly(rot(tube, ang, 7.5, 18.5), STEEL)
    cv.circ(*rot([(-1.2, 0)], ang, 7.5, 18.5)[0], 3.7, STEEL)
    cv.poly(rot([(7, -1.3), (16, -0.9), (16, 0.9), (7, 1.3)], ang, 7.5, 18.5), WHITE, m="cut", a=140)
    cv.ell(10, 22.5, 7.6, 7.6, (150, 98, 58))                                # wheel
    cv.ell(10, 22.5, 5.0, 5.0, WHITE, m="cut")
    for k in range(4):
        a = math.radians(k * 45 + 10)
        cv.line([(10 - 5.2 * math.cos(a), 22.5 - 5.2 * math.sin(a)), (10 + 5.2 * math.cos(a), 22.5 + 5.2 * math.sin(a))],
                1.1, (150, 98, 58))
    cv.circ(10, 22.5, 1.9, DARK)
    cv.circ(25.5, 25.8, 2.8, DARK)                                           # ball
    cv.line([(1.5, 30.3), (30.5, 30.3)], 1.2, STEEL_L, ma=140, a=160, m="ink")
    return cv.out()


def gun_stg(mono):
    cv = Cv(32, 32, mono)
    r = [(1, 8.2), (8, 7.4), (9, 6), (11.2, 6), (11.8, 7.2), (17, 7.2), (17.5, 6.4), (18.8, 6.4), (19, 7.5), (27, 7.5),
         (27.4, 4.7), (28.4, 4.7), (28.8, 7.6), (31, 7.6), (31, 9.9), (27.6, 9.9), (27.6, 11.3), (19, 11.3), (18.2, 12),
         (15.4, 12), (16.4, 19.4), (13.4, 19.9), (11.4, 12.2), (9.4, 12.2), (8.4, 18.6), (5.4, 18.6), (6.2, 11.8), (5, 11.8),
         (3.4, 13.3), (1, 13.3)]
    cv.poly(r, GUNMETAL)                                                     # mid-tone: reads on dark and light toolbars
    cv.rect(11.8, 8.3, 16.4, 9.2, WHITE, r=0.4, m="cut")                    # ejection port
    cv.line([(20, 8.9), (26, 8.9)], 0.8, STEEL_L, m="cut", caps=False)
    db_badge(cv)
    return cv.out()


def obt(mono):
    cv = Cv(32, 32, mono)
    cv.rect(13.3, 2.4, 18.7, 5.2, DARK, r=0.8)                              # crown
    cv.line([(16, 5), (16, 7)], 2.4, DARK)
    cv.line([(25.4, 7.4), (27.2, 5.6)], 2.8, DARK)                           # side button
    cv.circ(16, 18.5, 12.6, ORANGE)
    cv.circ(16, 18.5, 9.9, WHITE, m="cut")
    for k in range(12):
        a = math.radians(k * 30)
        r0, r1 = (8.7, 6.8) if k % 3 == 0 else (8.7, 7.7)
        cv.line([(16 + r0 * math.sin(a), 18.5 - r0 * math.cos(a)), (16 + r1 * math.sin(a), 18.5 - r1 * math.cos(a))],
                1.0 if k % 3 == 0 else 0.7, DARK, caps=False)
    cv.line([(16, 18.5), (21.4, 13.6)], 2.0, DARK)                           # hand
    cv.line([(16, 18.5), (16, 12.6)], 1.2, BLUE, m="ink")
    cv.circ(16, 18.5, 1.7, DARK)
    return cv.out()


def laufprofil(mono):
    """The Aeff calculator: a barrel seen from the muzzle, its rifled bore (6 grooves) filled as the area."""
    cv = Cv(32, 32, mono)
    cv.circ(16, 16, 15.2, STEEL)                                             # barrel
    cv.circ(16, 16, 11.6, DARK, m="cut")                                     # crown edge
    cv.circ(16, 16, 10.8, STEEL_L)                                           # muzzle face
    groove = []
    for k in range(6):
        t = math.radians(k * 60 - 90)
        u = (math.cos(t), math.sin(t))
        n = (-u[1], u[0])
        groove.append([(16 + r * u[0] + w * n[0], 16 + r * u[1] + w * n[1])
                       for r, w in ((5.0, -1.25), (8.4, -1.25), (8.4, 1.25), (5.0, 1.25))])
    for g in groove:                                                         # bore and grooves: cut through,
        cv.poly(g, BLUE, m="cut")                                            # then filled as the area (grey in mono)
    cv.circ(16, 16, 6.9, BLUE, m="cut")
    for g in groove:
        cv.poly(g, BLUE, ma=120)
    cv.circ(16, 16, 6.9, BLUE, ma=120)
    return cv.out()


def powder_calibration(mono):
    cv = Cv(32, 32, mono)
    frame_axes(cv)
    pts = [(7 + 22 * t / 24, 25 - 19 * (1 - (1 - t / 24) ** 2)) for t in range(25)]
    cv.line(pts, 2.4, BLUE)
    for t in (2, 7, 12, 17, 22):                                             # measured points
        x, y = 7 + 22 * t / 24, 25 - 19 * (1 - (1 - t / 24) ** 2)
        off = (-1.5, 1.2, -1.0, 1.4, -0.8)[(t // 5) % 5]
        cv.circ(x, y + off, 2.1, WHITE, m="cut")
        cv.circ(x, y + off, 1.5, ORANGE)
    return cv.out()


def chart_propellant(mono):
    cv = Cv(32, 32, mono)
    frame_axes(cv)
    c1 = [(7 + 22 * t / 24, 26 - 2 - 20 * (t / 24) ** 2.2) for t in range(25)]            # progressive
    c2 = [(7 + 22 * t / 24, 25.5 - 6 - 14 * math.sin(math.pi * t / 24 * 0.9)) for t in range(25)]    # peaks early
    c3 = [(7 + 22 * t / 24, 25 - 16 * (1 - (1 - t / 24) ** 3)) for t in range(25)]           # degressive
    cv.line(c1, 2.1, RED)
    cv.line(c2, 2.1, BLUE)
    cv.line(c3, 2.1, GREEN)
    return cv.out()


def target_holes(mono):
    cv = Cv(32, 32, mono)
    cv.circ(16, 16, 14.6, RED)
    cv.circ(16, 16, 12.4, WHITE, m="cut")
    cv.circ(16, 16, 9.8, (240, 242, 246), m="skip")
    cv.circ(16, 16, 9.6, RED, m="ink")
    cv.circ(16, 16, 7.6, WHITE, m="cut")
    cv.circ(16, 16, 4.0, RED, m="skip")
    cv.circ(16, 16, 2.4, WHITE, m="skip")
    for x, y in ((14.2, 13.6), (18.2, 15.4), (15.4, 18.4)):
        cv.circ(x, y, 1.8, DARK)
    return cv.out()


def table_heatmap(mono):
    cv = Cv(32, 32, mono)
    low, mid, high = (70, 175, 90), (240, 205, 70), (214, 60, 55)
    for j in range(4):
        for i in range(4):
            v = (i + j) / 6
            col = mix(low, mid, v * 2) if v < .5 else mix(mid, high, (v - .5) * 2)
            x, y = 2.5 + i * 7, 2.5 + j * 7
            cv.rect(x, y, x + 6, y + 6, col, r=1.2, ma=int(70 + 185 * v))
    return cv.out()


# ---- small glyphs (colour set only) --------------------------------------------------------------------------

def edit_value():
    cv = Cv(16, 16, False)
    cv.circ(8, 8, 7.2, BLUE)
    for x in (4.7, 8, 11.3):
        cv.circ(x, 8, 1.2, WHITE)
    return cv.out()


def arrow_down():
    cv = Cv(16, 16, False)
    cv.poly([(3.5, 5.5), (12.5, 5.5), (8, 11.5)], (110, 120, 134))
    return cv.out()


def arrow_right():
    cv = Cv(16, 16, False)
    cv.poly([(5.5, 3.5), (5.5, 12.5), (11.5, 8)], (110, 120, 134))
    return cv.out()


def info_rhombus(px):
    cv = Cv(16, 16, False)
    cv.poly([(8, 0.8), (15.2, 8), (8, 15.2), (0.8, 8)], BLUE)
    cv.circ(8, 4.9, 1.2, WHITE)
    cv.rect(6.9, 6.7, 9.1, 11.7, WHITE, r=0.4)
    return cv.out(px, px)


def pen_narrow():
    cv = Cv(8, 16, False)
    cv.poly(rot([(-1.3, -6.5), (1.3, -6.5), (1.3, 3.2), (0, 6.2), (-1.3, 3.2)], 28, 4, 8.2), ORANGE)
    cv.poly(rot([(-1.3, 3.2), (1.3, 3.2), (0, 6.2)], 28, 4, 8.2), (240, 214, 160))
    cv.poly(rot([(-0.45, 5.2), (0.45, 5.2), (0, 6.2)], 28, 4, 8.2), DARK)
    return cv.out()


def shotpoint():
    cv = Cv(16, 16, False)
    cv.circ(8, 8, 6.6, DARK)
    cv.circ(8, 8, 4.8, WHITE)
    cv.circ(8, 8, 1.9, DARK)
    return cv.out()


# ---- bullet-type pictures (256 x 512) ------------------------------------------------------------------------------

BW, BH, BS = 256, 512, 4
LEAD, JACKET, BRASS_B, COPPER_B, POLY = (132, 138, 150), (206, 122, 52), (206, 168, 74), (204, 116, 82), (52, 190, 206)


class Profile:
    """Half-width of a bullet along y (nose tip at y0, base at y1): a tangent ogive of length lo to the radius w,
    a flat meplat of half-width m, straight body, optional boat tail and grooves [(ya, yb, depth)]."""

    def __init__(self, y0, y1, w, lo, m=0, grooves=(), tail=0):
        self.y0, self.y1, self.w, self.lo, self.m, self.grooves, self.tail = y0, y1, w, lo, m, grooves, tail

    def half(self, y):
        if y < self.y0 or y > self.y1:
            return 0
        t = y - self.y0
        if t < self.lo:
            rho = (self.w ** 2 + self.lo ** 2) / (2 * self.w)
            h = math.sqrt(max(rho ** 2 - (self.lo - t) ** 2, 0)) + self.w - rho
            h = max(h, 0) + self.m * (1 - t / self.lo) ** 2
        else:
            h = self.w
        if self.tail and y > self.y1 - self.tail:
            h -= (y - (self.y1 - self.tail)) / self.tail * self.w * 0.2
        for ya, yb, dp in self.grooves:
            e = 7
            if ya - e < y < yb + e:
                h -= dp * min(1, (y - (ya - e)) / e, ((yb + e) - y) / e)
        return max(h, 0.6) if t < 1 else h

    def poly(self, inset=0.0, base_cut=0.0, y_from=None, y_to=None):
        ya = y_from if y_from is not None else self.y0
        yb = y_to if y_to is not None else self.y1 - base_cut
        left, right, y = [], [], ya
        while y <= yb:
            h = self.half(y) - inset
            if h > 0.5:
                left.append((BW / 2 - h, y))
                right.append((BW / 2 + h, y))
            y += 1
        return left + right[::-1]


def shade(base):
    """The metal's colour across the bullet: darker edges, a bright band left of centre."""
    col = []
    for x in range(BW * BS):
        u = x / (BW * BS - 1) * 2 - 1
        f = 0.74 + 0.3 * math.cos((u + 0.25) * 1.25) ** 2 if abs(u) < 1.2 else 0.7
        col.append(tuple(min(255, int(c * f)) for c in base))
    return col


def paint(img, poly, base):
    if len(poly) < 3:
        return
    mask = Image.new("L", img.size, 0)
    ImageDraw.Draw(mask).polygon([(x * BS, y * BS) for x, y in poly], fill=255)
    grad = Image.new("RGBA", img.size)
    gd = ImageDraw.Draw(grad)
    for x, c in enumerate(shade(base)):
        gd.line([(x, 0), (x, img.size[1])], fill=c + (255,))
    img.paste(grad, (0, 0), mask)


def bullet(kind):
    img = Image.new("RGBA", (BW * BS, BH * BS), (0, 0, 0, 0))
    y0, y1 = 36, 478
    if kind in ("jacketed_a", "thickwall"):
        p = Profile(y0, y1, 74, 190, m=4)
        t, tb = (13, 24) if kind == "jacketed_a" else (31, 58)
        paint(img, p.poly(), JACKET)
        paint(img, p.poly(inset=t, base_cut=tb, y_from=y0 + t * 1.5), LEAD)
    elif kind == "jacketed_b":
        p = Profile(96, y1, 80, 120, m=14)
        paint(img, p.poly(), JACKET)
        paint(img, p.poly(inset=14, y_from=96 + 24, y_to=y1), LEAD)       # open base: the lead shows
    elif kind == "multicore":
        p = Profile(y0, y1, 76, 180, m=4)
        paint(img, p.poly(), JACKET)
        paint(img, p.poly(inset=17, base_cut=0, y_from=y0 + 30, y_to=262), LEAD)
        paint(img, p.poly(inset=17, y_from=300, y_to=y1 - 22), LEAD)
    elif kind == "lead_a":
        p = Profile(70, y1, 78, 125, m=6, grooves=[(300, 326, 13), (352, 378, 13)])
        paint(img, p.poly(), LEAD)
    elif kind in ("lead_b", "lead_c"):
        p = Profile(80, y1, 78, 105, m=34)
        paint(img, p.poly(), JACKET if kind == "lead_b" else POLY)
        paint(img, p.poly(inset=9, base_cut=9, y_from=80 + 12), LEAD)
    else:
        metal = BRASS_B if "brass" in kind else COPPER_B
        grooves = {"a": [], "b": [(300, 336, 15), (362, 398, 15)], "c": [(286, 302, 12), (322, 338, 12), (358, 374, 12)]}[kind[-1]]
        p = Profile(y0, y1, 74, 200, m=5, grooves=grooves, tail=30 if kind[-1] == "a" else 0)
        paint(img, p.poly(), metal)
    return img.resize((BW, BH), Image.LANCZOS)


BULLETS = ["jacketed_a", "jacketed_b", "lead_a", "lead_b", "lead_c", "multicore", "solid_brass_a", "solid_brass_b",
           "solid_brass_c", "solid_copper_a", "solid_copper_b", "solid_copper_c", "thickwall"]


# ---- writing ---------------------------------------------------------------------------------------------------------

ASSETS = os.path.join(ROOT, "..")


def save(name, draw):
    for mono, sub in ((False, ""), (True, "mono")):
        path = os.path.join(ROOT, sub, name + ".png")
        img = draw(mono)
        img = img if img.size == (32, 32) else img.resize((32, 32), Image.LANCZOS)
        img.save(path)
        print("wrote", os.path.relpath(path))


def save_colour(name, img):
    img.save(os.path.join(ROOT, name + ".png"))
    print("wrote", name)


if __name__ == "__main__":
    save("ballistic", ballistic)
    for fn in (caliber_db, projectile_db, propellant_db, cartridge_drawing, cartridge_draft, cannon, gun_stg, obt,
               laufprofil, powder_calibration, chart_propellant, target_holes, table_heatmap):
        save(fn.__name__, fn)
    save_colour("icnEditValue", edit_value())
    save_colour("icnPfeilB", arrow_down())
    save_colour("icnPfeilR", arrow_right())
    save_colour("icn_info_rhombus_32x32", info_rhombus(32))
    save_colour("icn_pen_narrow_8x16", pen_narrow())
    save_colour("icn_shotpoint_mono_16x16", shotpoint())
    for b in BULLETS:
        bullet(b).save(os.path.join(ASSETS, "Bullets", f"icn_bullet_type_{b}.png"))
        print("wrote Bullets", b)
