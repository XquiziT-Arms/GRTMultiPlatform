"""Draw GRTMultiPlatform's app icon and write the committed icon files.

Usage: python3 -I packaging/grtmultiplatform/make_app_icon.py [preview.png [small-preview.png]]

The design is ours (not GRT's): a cartridge in front of a pressure curve, "GMP" underneath, on a dark rounded
square. Change the colours or shapes below and run it again; it rewrites
  src/Grt.App/Assets/GRTMultiPlatform.ico   (Windows exe and window icon, 16-256 px)
  packaging/grtmultiplatform/GRTMultiPlatform.icns   (the macOS app)
  packaging/grtmultiplatform/GRTMultiPlatform.png    (256 px, the Linux menu entry made by install-docker.sh)
  src/Grt.App/Assets/GRTMultiPlatform.png   (256 px, the in-app copy: powder photo watermark, drawing sheets)
and, when given, a 1024 px PNG to look at. Needs Pillow.
"""
import os
import sys

from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
ICO = os.path.join(ROOT, 'src', 'Grt.App', 'Assets', 'GRTMultiPlatform.ico')
ICNS = os.path.join(HERE, 'GRTMultiPlatform.icns')
PNG = os.path.join(HERE, 'GRTMultiPlatform.png')
APP_PNG = os.path.join(ROOT, 'src', 'Grt.App', 'Assets', 'GRTMultiPlatform.png')

N = 1024          # design size; everything below is in these units
SS = 4            # drawn at N*SS and scaled down, for smooth edges

BG_TOP, BG_BOTTOM = (28, 44, 66), (12, 18, 28)
GRID = (255, 255, 255, 22)
CURVE = (255, 140, 40)
BRASS_LIGHT, BRASS, BRASS_DARK = (246, 214, 128), (214, 168, 72), (150, 110, 40)
COPPER_LIGHT, COPPER, COPPER_DARK = (240, 160, 120), (196, 104, 64), (130, 64, 36)
TEXT = (240, 240, 240)
FONTS = ['/System/Library/Fonts/Supplemental/Arial Bold.ttf', '/Library/Fonts/Arial Bold.ttf',
         'C:/Windows/Fonts/arialbd.ttf', '/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf',
         '/usr/share/fonts/truetype/liberation/LiberationSans-Bold.ttf']


def s(v):
    return int(round(v * SS))


def gradient(size, top, bottom):
    img = Image.new('RGB', (1, size))
    for y in range(size):
        t = y / (size - 1)
        img.putpixel((0, y), tuple(int(a + (b - a) * t) for a, b in zip(top, bottom)))
    return img.resize((size, size))


def shaded(draw, box, light, mid, dark):
    """A cylinder lit from the left: vertical bands from light through mid to dark."""
    x0, y0, x1, y1 = box
    w = x1 - x0
    for i in range(w):
        t = i / max(w - 1, 1)
        if t < 0.3:
            c = tuple(int(a + (b - a) * t / 0.3) for a, b in zip(light, mid))
        else:
            c = tuple(int(a + (b - a) * (t - 0.3) / 0.7) for a, b in zip(mid, dark))
        draw.line([(x0 + i, y0), (x0 + i, y1)], fill=c)


def draw(small=False):
    """small: the 16-32 px version, without the grid and text (too fine there), the art centred and bolder."""
    size = N * SS
    dy = 82 if small else 0
    radius = s(200)
    mask = Image.new('L', (size, size), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, size - 1, size - 1], radius, fill=255)
    img = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    img.paste(gradient(size, BG_TOP, BG_BOTTOM), (0, 0), mask)

    over = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(over)
    for g in range(1, 8 if not small else 1):
        p = s(g * N / 8)
        d.line([(p, s(90)), (p, s(760))], fill=GRID, width=s(3))
        if g * N / 8 < 770:
            d.line([(s(90), p), (s(934), p)], fill=GRID, width=s(3))
    img = Image.alpha_composite(img, over)

    # Pressure over travel: a fast rise, a peak, a long falling tail.
    d = ImageDraw.Draw(img)
    pts = []
    for i in range(201):
        x = 110 + i * 4.1
        t = i / 200
        p = (t / 0.22) ** 2 * (2.718 ** (2 * (1 - t / 0.22))) if t > 0 else 0
        pts.append((s(x), s(dy + 740 - 560 * p * 0.92)))
    d.line(pts, fill=CURVE, width=s(70 if small else 44), joint='curve')
    r = s(35 if small else 22)
    for x, y in (pts[0], pts[-1]):
        d.ellipse([x - r, y - r, x + r, y + r], fill=CURVE)

    # The cartridge, standing in front of the curve's tail.
    cx, w, neck_w = 640, 150, 96
    y = lambda v: s(v + dy)
    shaded(d, (s(cx - w / 2), y(380), s(cx + w / 2), y(730)), BRASS_LIGHT, BRASS, BRASS_DARK)
    d.polygon([(s(cx - w / 2), y(380)), (s(cx + w / 2), y(380)), (s(cx + neck_w / 2), y(320)),
               (s(cx - neck_w / 2), y(320))], fill=BRASS)
    shaded(d, (s(cx - neck_w / 2), y(250), s(cx + neck_w / 2), y(320)), BRASS_LIGHT, BRASS, BRASS_DARK)
    shaded(d, (s(cx - w / 2 + 16), y(730), s(cx + w / 2 - 16), y(752)), BRASS, BRASS_DARK, BRASS_DARK)
    shaded(d, (s(cx - w / 2), y(752), s(cx + w / 2), y(790)), BRASS_LIGHT, BRASS, BRASS_DARK)
    bullet = Image.new('L', (size, size), 0)
    ImageDraw.Draw(bullet).ellipse([s(cx - neck_w / 2), y(70), s(cx + neck_w / 2), y(430)], fill=255)
    ImageDraw.Draw(bullet).rectangle([0, y(250), size, size], fill=0)
    copper = Image.new('RGBA', (size, size))
    shaded(ImageDraw.Draw(copper), (s(cx - neck_w / 2), y(70), s(cx + neck_w / 2), y(250)),
           COPPER_LIGHT, COPPER, COPPER_DARK)
    img.paste(copper, (0, 0), bullet)

    if small:
        return img.resize((N, N), Image.LANCZOS)
    font = next((ImageFont.truetype(f, s(190)) for f in FONTS if os.path.exists(f)), None)
    if font is None:
        sys.exit('no bold font found; add one to FONTS')
    d = ImageDraw.Draw(img)
    d.text((s(N / 2), s(905)), 'GMP', font=font, fill=TEXT, anchor='mm')

    return img.resize((N, N), Image.LANCZOS)


def main(argv):
    icon, small = draw(), draw(small=True)
    sizes = [16, 24, 32, 48, 64, 128, 256]
    icon.save(ICO, sizes=[(n, n) for n in sizes],
              append_images=[(small if n <= 32 else icon).resize((n, n), Image.LANCZOS) for n in sizes])
    icon.save(ICNS, append_images=[small.resize((n, n), Image.LANCZOS) for n in (16, 32)])
    for png in (PNG, APP_PNG):
        icon.resize((256, 256), Image.LANCZOS).save(png)
    if len(argv) > 2:
        small.save(argv[2])
    print('wrote', ICO, ICNS, PNG, 'and', APP_PNG)
    if len(argv) > 1:
        icon.save(argv[1])
        print('wrote', argv[1])


if __name__ == '__main__':
    main(sys.argv)
