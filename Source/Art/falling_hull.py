"""Draws the fire glow round a falling piece of ship as it burns through the atmosphere
(Textures/Things/Skyfaller/CLE_FallingHullGlow.png). The falling ship itself is painted (import_falling.py);
hull() is the old drawn stand-in, kept but no longer written. Needs cairocffi. Run: python3 Source/Art/falling_hull.py"""
import math, os, random
import cairocffi as cairo

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "Textures", "Things", "Skyfaller")
random.seed(7)


def hull(w=1024, h=512):
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, w, h)
    c = cairo.Context(s)
    m = 28
    # Ragged outline: a slab torn from a ship, edges bitten away.
    pts = []
    def edge(x0, y0, x1, y1, n):
        for i in range(n):
            t = i / n
            x = x0 + (x1 - x0) * t
            y = y0 + (y1 - y0) * t
            j = random.uniform(-1, 1) * 10 + (random.random() < 0.18) * random.uniform(6, 26)
            nx, ny = (y1 - y0), -(x1 - x0)
            l = math.hypot(nx, ny)
            pts.append((x - nx / l * j, y - ny / l * j))
    edge(m, m, w - m, m, 36); edge(w - m, m, w - m, h - m, 18); edge(w - m, h - m, m, h - m, 36); edge(m, h - m, m, m, 18)
    c.move_to(*pts[0])
    for p in pts[1:]:
        c.line_to(*p)
    c.close_path()
    path = c.copy_path()
    # Base plate
    g = cairo.LinearGradient(0, 0, w, h)
    g.add_color_stop_rgb(0, 0.46, 0.48, 0.52)
    g.add_color_stop_rgb(1, 0.32, 0.33, 0.36)
    c.set_source(g); c.fill_preserve()
    c.save(); c.clip()
    # Plating panels
    pw, ph = 96, 64
    for yy in range(0, h, ph):
        off = (yy // ph) % 2 * pw // 2
        for xx in range(-pw, w, pw):
            x = xx + off
            shade = random.uniform(-0.05, 0.05)
            c.set_source_rgba(0.5 + shade, 0.52 + shade, 0.56 + shade, 0.55)
            c.rectangle(x + 3, yy + 3, pw - 6, ph - 6); c.fill()
            c.set_source_rgba(0.12, 0.12, 0.14, 0.8); c.set_line_width(2.5)
            c.rectangle(x + 1.5, yy + 1.5, pw - 3, ph - 3); c.stroke()
            for rx, ry in ((x + 8, yy + 8), (x + pw - 8, yy + 8), (x + 8, yy + ph - 8), (x + pw - 8, yy + ph - 8)):
                c.set_source_rgba(0.2, 0.2, 0.22, 0.9); c.arc(rx, ry, 2.2, 0, 7); c.fill()
    # Ribs along the length
    for yy in (h * 0.33, h * 0.66):
        c.set_source_rgba(0.22, 0.23, 0.26, 0.9); c.rectangle(0, yy - 7, w, 14); c.fill()
        c.set_source_rgba(0.6, 0.62, 0.66, 0.5); c.rectangle(0, yy - 7, w, 3); c.fill()
    # Torn-open plates showing the dark decks below
    for _ in range(9):
        x, y = random.uniform(80, w - 160), random.uniform(60, h - 120)
        c.move_to(x, y)
        for _ in range(7):
            c.line_to(x + random.uniform(0, 110), y + random.uniform(0, 80))
        c.close_path()
        c.set_source_rgba(0.06, 0.05, 0.05, 0.92); c.fill_preserve()
        c.set_source_rgba(0.85, 0.35, 0.08, 0.55); c.set_line_width(3); c.stroke()
    # Scorching, heaviest at the leading (bottom) edge, which takes the heat of re-entry
    for _ in range(140):
        x, y = random.uniform(0, w), h - abs(random.gauss(0, h * 0.35))
        r = random.uniform(10, 46)
        rg = cairo.RadialGradient(x, y, 0, x, y, r)
        rg.add_color_stop_rgba(0, 0.05, 0.04, 0.03, 0.55)
        rg.add_color_stop_rgba(1, 0.05, 0.04, 0.03, 0)
        c.set_source(rg); c.arc(x, y, r, 0, 7); c.fill()
    c.restore()
    # Hot, glowing torn edges
    c.new_path(); c.append_path(path)
    c.set_source_rgba(1.0, 0.55, 0.15, 0.9); c.set_line_width(6); c.stroke_preserve()
    c.set_source_rgba(0.1, 0.08, 0.07, 1.0); c.set_line_width(2.5); c.stroke()
    s.write_to_png(os.path.join(OUT, "CLE_FallingHull.png"))


def glow(n=512):
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, n, n)
    c = cairo.Context(s)
    rg = cairo.RadialGradient(n / 2, n / 2, 0, n / 2, n / 2, n / 2)
    rg.add_color_stop_rgba(0, 1.0, 0.85, 0.5, 0.95)
    rg.add_color_stop_rgba(0.35, 1.0, 0.5, 0.12, 0.6)
    rg.add_color_stop_rgba(1, 0.9, 0.2, 0.02, 0)
    c.set_source(rg); c.paint()
    s.write_to_png(os.path.join(OUT, "CLE_FallingHullGlow.png"))


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    glow()
    print("wrote", OUT)
