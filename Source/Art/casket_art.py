"""Draws the damage overlays for wrecked cryptosleep caskets (CC0, original art).

    python3 Source/Art/casket_art.py

The wrecked caskets are drawn from the game's own casket textures (vanilla's ship cryptosleep casket, or
Save Our Ship 2's sleep pod), referenced by path and never copied into this mod, with one of these
transparent overlays printed on top: a smashed screen, a burst, torn canopy, cracks, soot and dents.
Each overlay is laid out to fit the casket it goes over. Writes Graphic_Multi sets (north/east/south/west)
under Textures/Things/Building/. 1x2 cells at 128 px a cell. Needs cairocffi and Pillow.
"""
import math, os, random, io
import cairocffi as cairo
from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..")
W, H = 128, 256

# Where each casket's screen and canopy sit on its north texture (x0, y0, x1, y1), in pixels.
LAYOUTS = {
    "CLE_CasketDamage": dict(screen=(34, 26, 94, 92), canopy=(30, 96, 98, 200), seed=7),       # vanilla
    "CLE_ShipCasketDamage": dict(screen=(30, 124, 100, 178), canopy=(26, 30, 102, 120), seed=19),  # Save Our Ship 2
}


def jagged(rng, pts_in, amp):
    out = []
    for (ax, ay), (bx, by) in zip(pts_in, pts_in[1:] + pts_in[:1]):
        steps = max(2, int(math.hypot(bx - ax, by - ay) / 7))
        for i in range(steps):
            t = i / steps
            out.append((ax + (bx - ax) * t + rng.uniform(-amp, amp), ay + (by - ay) * t + rng.uniform(-amp, amp)))
    return out


def poly(cr, pts):
    cr.move_to(*pts[0])
    for p in pts[1:]:
        cr.line_to(*p)
    cr.close_path()


def soot(cr, x, y, r, a):
    g = cairo.RadialGradient(x, y, 0, x, y, r)
    g.add_color_stop_rgba(0, 0.04, 0.03, 0.02, a)
    g.add_color_stop_rgba(1, 0.04, 0.03, 0.02, 0)
    cr.set_source(g)
    cr.arc(x, y, r, 0, 2 * math.pi)
    cr.fill()


def crack(cr, rng, x, y, length, angle):
    pts = [(x, y)]
    for _ in range(int(length / 6)):
        angle += rng.uniform(-0.6, 0.6)
        x += math.cos(angle) * 6
        y += math.sin(angle) * 6
        pts.append((x, y))
    for width, colour in ((2.4, (0.05, 0.05, 0.06, 0.85)), (0.9, (1, 1, 1, 0.35))):
        cr.set_source_rgba(*colour)
        cr.set_line_width(width)
        cr.move_to(*pts[0])
        for p in pts[1:]:
            cr.line_to(p[0] + (0.8 if width < 1 else 0), p[1] + (0.8 if width < 1 else 0))
        cr.stroke()


def draw_north(layout):
    rng = random.Random(layout["seed"])
    surf = cairo.ImageSurface(cairo.FORMAT_ARGB32, W, H)
    cr = cairo.Context(surf)

    # Soot and scorch over the shell.
    for _ in range(7):
        soot(cr, rng.uniform(14, 114), rng.uniform(14, 242), rng.uniform(14, 30), rng.uniform(0.35, 0.6))

    # The canopy burst open: a ragged dark hole with glass shards round its rim.
    cx0, cy0, cx1, cy1 = layout["canopy"]
    soot(cr, (cx0 + cx1) / 2, (cy0 + cy1) / 2, max(cx1 - cx0, cy1 - cy0) * 0.75, 0.55)
    hole = jagged(rng, [(cx0 + 6, cy0 + 4), (cx1 - 4, cy0 + 8), (cx1 - 8, cy1 - 6), (cx0 + 4, cy1 - 10)], 5)
    poly(cr, hole)
    cr.set_source_rgba(0.04, 0.05, 0.07, 0.92)
    cr.fill_preserve()
    cr.set_source_rgba(0.05, 0.05, 0.06, 1)
    cr.set_line_width(2.5)
    cr.stroke()
    mx, my = (cx0 + cx1) / 2, (cy0 + cy1) / 2
    for i in range(0, len(hole) - 1, 2):
        (ax, ay), (bx, by) = hole[i], hole[i + 1]
        k = rng.uniform(0.15, 0.32)
        tip = ((ax + bx) / 2 + (mx - (ax + bx) / 2) * k, (ay + by) / 2 + (my - (ay + by) / 2) * k)
        poly(cr, [(ax, ay), (bx, by), tip])
        cr.set_source_rgba(0.65, 0.85, 0.95, 0.4)
        cr.fill_preserve()
        cr.set_source_rgba(1, 1, 1, 0.7)
        cr.set_line_width(1)
        cr.stroke()
    # Torn cushion and loose wiring inside the hole.
    cr.save()
    poly(cr, hole)
    cr.clip()
    cr.set_source_rgba(0.25, 0.28, 0.32, 0.8)
    cr.rectangle(cx0 + 16, cy0 + 18, (cx1 - cx0) - 32, (cy1 - cy0) - 36)
    cr.fill()
    for colour in ((0.6, 0.18, 0.14), (0.7, 0.6, 0.2), (0.25, 0.45, 0.7)):
        x = rng.uniform(cx0 + 12, cx1 - 12)
        cr.set_source_rgb(*colour)
        cr.set_line_width(2)
        cr.move_to(x, cy1 - 8)
        cr.curve_to(x + rng.uniform(-12, 12), my + 10, x + rng.uniform(-14, 14), my - 10, x + rng.uniform(-10, 10), cy0 + 14)
        cr.stroke()
    cr.restore()

    # The screen smashed: dark, starred with cracks.
    sx0, sy0, sx1, sy1 = layout["screen"]
    cr.rectangle(sx0, sy0, sx1 - sx0, sy1 - sy0)
    cr.set_source_rgba(0.02, 0.02, 0.03, 0.45)
    cr.fill()
    px, py = rng.uniform(sx0 + 12, sx1 - 12), rng.uniform(sy0 + 10, sy1 - 10)
    cr.set_source_rgba(1, 1, 1, 0.55)
    cr.set_line_width(1)
    for a in range(9):
        ang = a * 0.7 + rng.uniform(-0.2, 0.2)
        r = rng.uniform(10, 30)
        cr.move_to(px, py)
        cr.line_to(px + math.cos(ang) * r, py + math.sin(ang) * r)
        cr.stroke()

    # Cracks running through the shell, and dents.
    for _ in range(4):
        crack(cr, rng, rng.uniform(12, 116), rng.uniform(16, 240), rng.uniform(24, 54), rng.uniform(0, 2 * math.pi))
    cr.set_source_rgba(0.05, 0.05, 0.06, 0.7)
    cr.set_line_width(2)
    for _ in range(4):
        cr.arc(rng.uniform(16, 112), rng.uniform(20, 236), rng.uniform(5, 9), math.pi * 1.1, math.pi * 1.9)
        cr.stroke()

    buf = io.BytesIO()
    surf.write_to_png(buf)
    buf.seek(0)
    return Image.open(buf).convert("RGBA")


def main():
    for name, layout in LAYOUTS.items():
        out = os.path.join(ROOT, "Textures", "Things", "Building", name)
        os.makedirs(out, exist_ok=True)
        north = draw_north(layout)
        north.save(os.path.join(out, name + "_north.png"))
        north.rotate(180).save(os.path.join(out, name + "_south.png"))
        east = north.rotate(-90, expand=True)
        east.save(os.path.join(out, name + "_east.png"))
        east.transpose(Image.FLIP_LEFT_RIGHT).save(os.path.join(out, name + "_west.png"))
        print("wrote", out)


if __name__ == "__main__":
    main()
