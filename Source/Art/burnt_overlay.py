"""Draws the EMP's burnt-out overlay: soot, char and heat-cracked streaks, transparent, laid over any machine the
pulse fried (CompBurntOut). Three variants; CC0 like the rest of this mod's own art."""
import math, random
from PIL import Image, ImageDraw, ImageFilter

OUT = "Textures/Things/Overlay/CLE_BurntOut_{}.png"
S = 256

def variant(seed):
    rnd = random.Random(seed)
    soot = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(soot)
    # Soot blooms: big soft blotches, darker where they overlap, thinning toward the edges.
    for _ in range(rnd.randint(9, 14)):
        r = rnd.randint(28, 70)
        x, y = rnd.randint(20, S - 20), rnd.randint(20, S - 20)
        d.ellipse([x - r, y - r * rnd.uniform(0.6, 1.0), x + r, y + r * rnd.uniform(0.6, 1.0)], fill=rnd.randint(60, 120))
    soot = soot.filter(ImageFilter.GaussianBlur(14))
    # Hard char spots where it burnt through.
    spots = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(spots)
    for _ in range(rnd.randint(14, 24)):
        r = rnd.randint(4, 14)
        x, y = rnd.randint(16, S - 16), rnd.randint(16, S - 16)
        pts = [(x + r * math.cos(a) * rnd.uniform(0.6, 1.3), y + r * math.sin(a) * rnd.uniform(0.6, 1.3)) for a in [i * math.pi / 5 for i in range(10)]]
        d.polygon(pts, fill=rnd.randint(150, 210))
    spots = spots.filter(ImageFilter.GaussianBlur(2))
    # Heat cracks: thin dark branching lines.
    cracks = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(cracks)
    for _ in range(rnd.randint(5, 8)):
        x, y = rnd.uniform(30, S - 30), rnd.uniform(30, S - 30)
        a = rnd.uniform(0, 2 * math.pi)
        for _ in range(rnd.randint(4, 9)):
            l = rnd.uniform(8, 22)
            nx, ny = x + l * math.cos(a), y + l * math.sin(a)
            d.line([x, y, nx, ny], fill=rnd.randint(140, 200), width=rnd.choice([1, 2]))
            x, y, a = nx, ny, a + rnd.uniform(-0.8, 0.8)
    cracks = cracks.filter(ImageFilter.GaussianBlur(0.6))
    # Fade everything out toward the edges so it sits on the machine, not a square on top of it.
    edge = Image.new("L", (S, S), 0)
    ImageDraw.Draw(edge).rounded_rectangle([10, 10, S - 10, S - 10], radius=40, fill=255)
    edge = edge.filter(ImageFilter.GaussianBlur(14))
    alpha = Image.new("L", (S, S), 0)
    ap, sp, pp, cp, ep = alpha.load(), soot.load(), spots.load(), cracks.load(), edge.load()
    for y in range(S):
        for x in range(S):
            a = 1 - (1 - sp[x, y] / 255) * (1 - pp[x, y] / 255) * (1 - cp[x, y] / 255)
            ap[x, y] = int(min(235, a * 255) * ep[x, y] / 255)
    img = Image.new("RGBA", (S, S), (22, 18, 15, 0))
    # Soot is brown-black; the char spots are a touch warmer, as if still cooling.
    col = Image.new("RGB", (S, S), (24, 20, 17))
    warm = Image.new("RGB", (S, S), (48, 26, 14))
    col = Image.composite(warm, col, spots.point(lambda v: min(255, v // 2)))
    img = Image.merge("RGBA", (*col.split(), alpha))
    return img

for i in range(3):
    variant(1001 + i * 17).save(OUT.format(chr(ord("a") + i)))
print("ok")
