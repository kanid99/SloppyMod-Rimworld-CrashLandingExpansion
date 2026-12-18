"""Turns the painted wrecked-casket images into game textures.

    python3 Source/Art/import_caskets.py

Sources (Source/Art/source/, painted with Gemini from the game's casket art; see LICENSE-ART.md):
  WreckedCasket_sheet_gemini.png     vanilla ship cryptosleep casket, wrecked, on dark brown: a 3x2 sheet,
                                     top row lid on, bottom row lid torn off; columns east, south, north
  WreckedShipCasket_gemini.png       Save Our Ship 2's sleep pod, wrecked, upright; on brown
  WreckedShipCasket_east_gemini.png  the same pod lying sideways
Each view is cut out of its background (flood fill from the edges, then grown back over the casket's own black
outline), scaled into 128x256 (or 256x128 sideways) with premultiplied alpha, and written as a Graphic_Multi
set. A view with no painting of its own is made from another: south is north turned round (Save Our Ship 2's
pod: window moved to the head, vent kept at the foot, as its own art does), east is north
turned a quarter, west is east mirrored. Also writes a glow layer for each (the vanilla casket's amber screen
glyphs, the Save Our Ship 2 pod's red light) that the game flickers. Needs Pillow and numpy.
"""
import os
from collections import deque
import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, "..", "..")
SIZE = (128, 256)


def is_black_bg(a):
    blue = (a[:, :, 2] > a[:, :, 0] + 30) & (a[:, :, 2] > 60) & (a[:, :, 1] < 80)   # artefacts in the corners
    return (a.max(axis=2) < 40) | blue


def is_dark_brown_bg(a):
    r, g, b = a[:, :, 0], a[:, :, 1], a[:, :, 2]
    return (abs(r - 39) < 10) & (abs(g - 36) < 10) & (abs(b - 30) < 10)


def is_brown_bg(a):
    r, g, b = a[:, :, 0], a[:, :, 1], a[:, :, 2]
    return (abs(r - 90) < 14) & (abs(g - 72) < 14) & (abs(b - 55) < 14)


def cut_out(src, background, grow):
    im = src if isinstance(src, Image.Image) else Image.open(src)
    im = im.convert("RGB")
    a = np.asarray(im).astype(int)
    h, w, _ = a.shape
    cand = background(a)
    bg = np.zeros((h, w), bool)
    q = deque()
    for x in range(w):
        for y in (0, h - 1):
            if cand[y, x] and not bg[y, x]:
                bg[y, x] = True
                q.append((y, x))
    for y in range(h):
        for x in (0, w - 1):
            if cand[y, x] and not bg[y, x]:
                bg[y, x] = True
                q.append((y, x))
    while q:
        y, x = q.popleft()
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            ny, nx = y + dy, x + dx
            if 0 <= ny < h and 0 <= nx < w and cand[ny, nx] and not bg[ny, nx]:
                bg[ny, nx] = True
                q.append((ny, nx))
    mask = Image.fromarray((~bg * 255).astype("uint8"))
    if grow > 1:
        mask = mask.filter(ImageFilter.MaxFilter(grow))
    mask = mask.filter(ImageFilter.GaussianBlur(1.5))
    out = np.asarray(im.convert("RGBA")).copy()
    out[:, :, 3] = np.asarray(mask)
    blue = (out[:, :, 2].astype(int) > out[:, :, 0].astype(int) + 30) & (out[:, :, 2] > 60) & (out[:, :, 1] < 80)
    out[blue, 0:3] = [10, 10, 12]
    img = Image.fromarray(out)
    return img.crop(img.getbbox())


def fit(img, size):
    """Scale into size keeping the aspect ratio, centred, premultiplied so edges don't fringe."""
    arr = np.asarray(img).astype(float)
    al = arr[:, :, 3:4] / 255
    pm = Image.fromarray(np.concatenate([arr[:, :, :3] * al, arr[:, :, 3:4]], 2).clip(0, 255).astype("uint8"), "RGBA")
    s = min(size[0] / img.width, size[1] / img.height)
    pm = pm.resize((max(1, round(img.width * s)), max(1, round(img.height * s))), Image.LANCZOS)
    p = np.asarray(pm).astype(float)
    al = p[:, :, 3:4] / 255
    rgb = np.where(al > 0, p[:, :, :3] / np.maximum(al, 1e-6), 0)
    small = Image.fromarray(np.concatenate([rgb, p[:, :, 3:4]], 2).clip(0, 255).astype("uint8"), "RGBA")
    canvas = Image.new("RGBA", size, (0, 0, 0, 0))
    canvas.alpha_composite(small, ((size[0] - small.width) // 2, (size[1] - small.height) // 2))
    return canvas


def glow_screen(view):
    """The vanilla casket's screens: amber glyphs on black glass, lit up, for the flicker. Amber on dark
    surroundings only, so the brass handles on grey metal stay unlit."""
    a = np.asarray(view).astype(int)
    r, g, b, al = a[..., 0], a[..., 1], a[..., 2], a[..., 3]
    amber = (r > 120) & (g > 95) & (b < 120) & (r - b > 45) & (al > 200)
    lum = Image.fromarray(a[..., :3].mean(axis=2).astype("uint8")).filter(ImageFilter.BoxBlur(4))
    glyph = amber & (np.asarray(lum) < 75)
    out = np.zeros_like(a)
    out[glyph] = [255, 214, 130, 255]
    img = Image.fromarray(out.astype("uint8"), "RGBA")
    halo = img.filter(ImageFilter.GaussianBlur(2.5))
    halo.alpha_composite(img)
    return halo


def glow_light(view):
    """Save Our Ship 2's pod: its red warning light, lit up, for the blink."""
    a = np.asarray(view).astype(int)
    r, g, b, al = a[..., 0], a[..., 1], a[..., 2], a[..., 3]
    light = (r > 170) & (g < 90) & (b < 90) & (al > 200)
    out = np.zeros_like(a)
    out[light] = [255, 70, 50, 255]
    img = Image.fromarray(out.astype("uint8"), "RGBA")
    halo = img.filter(ImageFilter.GaussianBlur(4))
    halo = Image.fromarray((np.asarray(halo).astype(float) * [1, 1, 1, 3]).clip(0, 255).astype("uint8"), "RGBA")
    halo.alpha_composite(img)
    return halo


def source(name):
    return os.path.join(HERE, "source", name)


def upright(src, background, grow):
    return fit(cut_out(src, background, grow), SIZE)


def sideways(src, background, grow):
    return fit(cut_out(src, background, grow), (SIZE[1], SIZE[0]))


def sheet_cells(path, cols, rows):
    """Splits a sheet into cells at the given x and y boundaries: cells[row][col]."""
    im = Image.open(path).convert("RGB")
    return [[im.crop((cols[c], rows[r], cols[c + 1], rows[r + 1])) for c in range(len(cols) - 1)]
            for r in range(len(rows) - 1)]


def pod_south(north):
    """Save Our Ship 2's pod from the south: its vent stays at the foot and the window moves up to the head, with
    the light on the other side (as in its own art), so the window band is swapped with the plain band above it
    and the view mirrored."""
    img = north.copy()
    win, plain, x0, x1 = (110, 168), (40, 98), 14, north.width - 14   # inside the pod's edges, which stay put
    a = north.crop((x0, win[0], x1, win[1]))
    b = north.crop((x0, plain[0], x1, plain[1]))
    img.paste(a, (x0, plain[0]))
    img.paste(b, (x0, win[0]))
    return img.transpose(Image.FLIP_LEFT_RIGHT)


def save_set(name, views, glow):
    """views: north, and optionally south and east. Writes the set and its glow set."""
    north = views["north"]
    south = views.get("south") or north.rotate(180)
    east = views.get("east") or north.rotate(-90, expand=True)
    for set_name, maker in ((name, None), (name + "Glow", glow)):
        out = os.path.join(ROOT, "Textures", "Things", "Building", set_name)
        os.makedirs(out, exist_ok=True)
        for rot, img in (("north", north), ("south", south), ("east", east)):
            (maker(img) if maker else img).save(os.path.join(out, set_name + "_" + rot + ".png"))
        e = maker(east) if maker else east
        e.transpose(Image.FLIP_LEFT_RIGHT).save(os.path.join(out, set_name + "_west.png"))
        print("wrote", out)


def main():
    # Vanilla casket: a 3x2 sheet; columns east, south, north; top row lid on, bottom row lid torn off.
    cells = sheet_cells(source("WreckedCasket_sheet_gemini.png"), (0, 890, 1660, 2496), (0, 850, 1664))
    for row, name in ((0, "CLE_WreckedCasket"), (1, "CLE_WreckedCasketOpen")):
        e, s_, n = cells[row]
        save_set(name, {"east": sideways(e, is_dark_brown_bg, 3), "south": upright(s_, is_dark_brown_bg, 3),
                        "north": upright(n, is_dark_brown_bg, 3)}, glow_screen)
    # Save Our Ship 2's pod: upright and sideways paintings.
    pod = upright(source("WreckedShipCasket_gemini.png"), is_brown_bg, 3)
    save_set("CLE_WreckedShipCasket", {"north": pod, "south": pod_south(pod),
                                       "east": sideways(source("WreckedShipCasket_east_gemini.png"), is_brown_bg, 3)},
             glow_light)


if __name__ == "__main__":
    main()
