"""Draws the wrecked cryptosleep casket textures (CC0, original art).

    python3 Source/Art/casket_art.py

Writes Graphic_Multi sets (north/east/south/west) for two looks:
  Textures/Things/Building/CLE_WreckedCasket/...      gravship / vanilla style: white shell, blue glass
  Textures/Things/Building/CLE_WreckedShipCasket/...  Save Our Ship 2 style: gunmetal shell, amber trim
The casket is 1x2 cells, drawn at 128 px a cell. Needs cairocffi and Pillow.
"""
import math, os, random, io
import cairocffi as cairo
from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
W, H = 128, 256

PALETTES = {
    "CLE_WreckedCasket": dict(
        shell=(0.86, 0.87, 0.88), shell_dark=(0.62, 0.64, 0.67), outline=(0.13, 0.13, 0.15),
        trim=(0.36, 0.55, 0.78), glass=(0.55, 0.80, 0.95), inside=(0.08, 0.10, 0.14), cushion=(0.30, 0.36, 0.44),
        light=(0.95, 0.25, 0.20), seed=11),
    "CLE_WreckedShipCasket": dict(
        shell=(0.46, 0.49, 0.53), shell_dark=(0.30, 0.32, 0.35), outline=(0.09, 0.09, 0.10),
        trim=(0.88, 0.58, 0.18), glass=(0.45, 0.85, 0.78), inside=(0.06, 0.07, 0.08), cushion=(0.24, 0.26, 0.24),
        light=(0.95, 0.55, 0.15), seed=23),
}


def rounded(cr, x, y, w, h, r):
    cr.new_sub_path()
    cr.arc(x + w - r, y + r, r, -math.pi / 2, 0)
    cr.arc(x + w - r, y + h - r, r, 0, math.pi / 2)
    cr.arc(x + r, y + h - r, r, math.pi / 2, math.pi)
    cr.arc(x + r, y + r, r, math.pi, 3 * math.pi / 2)
    cr.close_path()


def jagged(rng, x0, y0, x1, y1, steps, amp):
    """Points along a torn edge from (x0,y0) to (x1,y1)."""
    pts = []
    for i in range(steps + 1):
        t = i / steps
        x = x0 + (x1 - x0) * t
        y = y0 + (y1 - y0) * t
        if 0 < i < steps:
            nx, ny = -(y1 - y0), (x1 - x0)
            l = math.hypot(nx, ny) or 1
            off = rng.uniform(-amp, amp)
            x += nx / l * off
            y += ny / l * off
        pts.append((x, y))
    return pts


def draw_north(p):
    rng = random.Random(p["seed"])
    surf = cairo.ImageSurface(cairo.FORMAT_ARGB32, W, H)
    cr = cairo.Context(surf)
    sx, sy, sw, sh = 9, 6, 110, 244

    # Shell: a rounded tub with a darker rim.
    rounded(cr, sx, sy, sw, sh, 26)
    g = cairo.LinearGradient(sx, 0, sx + sw, 0)
    g.add_color_stop_rgb(0, *p["shell_dark"])
    g.add_color_stop_rgb(0.25, *p["shell"])
    g.add_color_stop_rgb(0.75, *p["shell"])
    g.add_color_stop_rgb(1, *p["shell_dark"])
    cr.set_source(g)
    cr.fill_preserve()
    cr.set_source_rgb(*p["outline"])
    cr.set_line_width(4)
    cr.stroke()

    # Trim stripes down both sides.
    cr.set_source_rgb(*p["trim"])
    for x in (sx + 8, sx + sw - 14):
        rounded(cr, x, sy + 30, 6, sh - 70, 3)
        cr.fill()

    # The opening where the canopy was: dark interior with a torn edge.
    ox0, oy0, ox1, oy1 = sx + 20, sy + 18, sx + sw - 20, sy + 168
    top = jagged(rng, ox0, oy0 + 6, ox1, oy0 + 2, 9, 5)
    right = jagged(rng, ox1, oy0 + 2, ox1 + 2, oy1, 10, 4)
    bottom = jagged(rng, ox1 + 2, oy1, ox0 - 2, oy1 + 6, 9, 7)
    left = jagged(rng, ox0 - 2, oy1 + 6, ox0, oy0 + 6, 10, 4)
    opening = top + right[1:] + bottom[1:] + left[1:]
    cr.move_to(*opening[0])
    for pt in opening[1:]:
        cr.line_to(*pt)
    cr.close_path()
    cr.set_source_rgb(*p["inside"])
    cr.fill_preserve()
    cr.set_source_rgb(*p["outline"])
    cr.set_line_width(3)
    cr.stroke()

    # The empty, torn cushion inside.
    cr.save()
    rounded(cr, ox0 + 10, oy0 + 22, (ox1 - ox0) - 20, (oy1 - oy0) - 40, 12)
    cr.set_source_rgb(*p["cushion"])
    cr.fill()
    cr.set_source_rgba(0, 0, 0, 0.55)
    cr.set_line_width(2)
    for _ in range(4):
        x = rng.uniform(ox0 + 16, ox1 - 16)
        y = rng.uniform(oy0 + 30, oy1 - 30)
        cr.move_to(x, y)
        cr.rel_line_to(rng.uniform(-14, 14), rng.uniform(8, 22))
        cr.stroke()
    cr.restore()

    # Shards of the canopy still stuck in the frame.
    for edge in (top, right, left):
        for i in range(0, len(edge) - 1, 2):
            (ax, ay), (bx, by) = edge[i], edge[i + 1]
            cx = (ax + bx) / 2 + rng.uniform(-6, 6)
            cy = (ay + by) / 2 + rng.uniform(-6, 6)
            mx, my = (ox0 + ox1) / 2, (oy0 + oy1) / 2
            tip = (cx + (mx - cx) * rng.uniform(0.15, 0.35), cy + (my - cy) * rng.uniform(0.15, 0.35))
            cr.move_to(ax, ay)
            cr.line_to(bx, by)
            cr.line_to(*tip)
            cr.close_path()
            cr.set_source_rgba(*p["glass"], 0.55)
            cr.fill_preserve()
            cr.set_source_rgba(1, 1, 1, 0.65)
            cr.set_line_width(1.2)
            cr.stroke()

    # Loose wiring hanging out of the frame.
    for colour, x in (((0.85, 0.2, 0.15), ox0 + 8), ((0.95, 0.8, 0.2), ox1 - 10), ((0.3, 0.6, 0.95), ox0 + 30)):
        cr.set_source_rgb(*colour)
        cr.set_line_width(2.2)
        cr.move_to(x, oy1 - 4)
        cr.curve_to(x + rng.uniform(-10, 10), oy1 - 30, x + rng.uniform(-18, 18), oy1 - 50, x + rng.uniform(-14, 14), oy1 - 66)
        cr.stroke()

    # The foot console: a cracked screen with a dying warning light.
    fx, fy = sx + 26, sy + 186
    rounded(cr, fx, fy, sw - 52, 40, 6)
    cr.set_source_rgb(*p["shell_dark"])
    cr.fill_preserve()
    cr.set_source_rgb(*p["outline"])
    cr.set_line_width(2.5)
    cr.stroke()
    rounded(cr, fx + 8, fy + 8, sw - 80, 24, 3)
    cr.set_source_rgb(0.05, 0.07, 0.07)
    cr.fill()
    cr.set_source_rgba(1, 1, 1, 0.5)
    cr.set_line_width(1)
    cx, cy = fx + 22, fy + 18
    for a in range(5):
        ang = a * 1.3 + 0.4
        cr.move_to(cx, cy)
        cr.line_to(cx + math.cos(ang) * 14, cy + math.sin(ang) * 9)
        cr.stroke()
    cr.arc(fx + sw - 62, fy + 20, 5, 0, 2 * math.pi)
    cr.set_source_rgb(*p["light"])
    cr.fill()

    # Dents, scorch and soot.
    for _ in range(6):
        x = rng.uniform(sx + 6, sx + sw - 6)
        y = rng.uniform(sy + 10, sy + sh - 10)
        r = rng.uniform(10, 26)
        g = cairo.RadialGradient(x, y, 0, x, y, r)
        g.add_color_stop_rgba(0, 0.05, 0.04, 0.03, 0.55)
        g.add_color_stop_rgba(1, 0.05, 0.04, 0.03, 0)
        cr.save()
        rounded(cr, sx, sy, sw, sh, 26)
        cr.clip()
        cr.set_source(g)
        cr.arc(x, y, r, 0, 2 * math.pi)
        cr.fill()
        cr.restore()
    cr.set_source_rgba(*p["outline"], 0.8)
    cr.set_line_width(2)
    for _ in range(3):
        x = rng.uniform(sx + 6, sx + sw - 20)
        y = rng.uniform(sy + 172, sy + sh - 14)
        cr.arc(x, y, rng.uniform(5, 9), math.pi * 1.1, math.pi * 1.9)
        cr.stroke()

    # A corner of the shell torn clean off, with its ragged edge.
    bite = jagged(rng, sx + sw + 4, sy + sh - 70, sx + sw - 46, sy + sh + 4, 8, 7)
    cr.move_to(sx + sw + 6, sy + sh + 6)
    for pt in bite:
        cr.line_to(*pt)
    cr.close_path()
    cr.save()
    cr.set_operator(cairo.OPERATOR_CLEAR)
    cr.fill()
    cr.restore()
    cr.move_to(*bite[0])
    for pt in bite[1:]:
        cr.line_to(*pt)
    cr.set_source_rgb(*p["outline"])
    cr.set_line_width(3.5)
    cr.stroke()

    buf = io.BytesIO()
    surf.write_to_png(buf)
    buf.seek(0)
    return Image.open(buf).convert("RGBA")


def main():
    for name, pal in PALETTES.items():
        out = os.path.join(ROOT, "Textures", "Things", "Building", name)
        os.makedirs(out, exist_ok=True)
        north = draw_north(pal)
        north.save(os.path.join(out, name + "_north.png"))
        north.rotate(180).save(os.path.join(out, name + "_south.png"))
        east = north.rotate(-90, expand=True)
        east.save(os.path.join(out, name + "_east.png"))
        east.transpose(Image.FLIP_LEFT_RIGHT).save(os.path.join(out, name + "_west.png"))
        print("wrote", out)


if __name__ == "__main__":
    main()
