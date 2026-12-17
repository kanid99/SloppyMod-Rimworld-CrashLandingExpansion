"""Turns the painted wrecked-casket images into game textures.

    python3 Source/Art/import_caskets.py

Sources (Source/Art/source/, painted with Gemini from the game's casket art; see LICENSE-ART.md):
  WreckedCasket_gemini.png      vanilla ship cryptosleep casket, wrecked; on black
  WreckedShipCasket_gemini.png  Save Our Ship 2's sleep pod, wrecked; on brown
Each is cut out of its background (flood fill from the edges, then grown back over the casket's own black
outline), scaled to 128x256 with premultiplied alpha, and written as a Graphic_Multi set: north as painted,
south turned round, east turned a quarter, west mirrored. Needs Pillow and numpy.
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


def is_brown_bg(a):
    r, g, b = a[:, :, 0], a[:, :, 1], a[:, :, 2]
    return (abs(r - 92) < 14) & (abs(g - 72) < 14) & (abs(b - 57) < 14)


SOURCES = [
    ("WreckedCasket_gemini.png", "CLE_WreckedCasket", is_black_bg, 41),
    ("WreckedShipCasket_gemini.png", "CLE_WreckedShipCasket", is_brown_bg, 3),
]


def cut_out(path, background, grow):
    im = Image.open(path).convert("RGB")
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


def main():
    for src, name, background, grow in SOURCES:
        north = fit(cut_out(os.path.join(HERE, "source", src), background, grow), SIZE)
        out = os.path.join(ROOT, "Textures", "Things", "Building", name)
        os.makedirs(out, exist_ok=True)
        north.save(os.path.join(out, name + "_north.png"))
        north.rotate(180).save(os.path.join(out, name + "_south.png"))
        east = north.rotate(-90, expand=True)
        east.save(os.path.join(out, name + "_east.png"))
        east.transpose(Image.FLIP_LEFT_RIGHT).save(os.path.join(out, name + "_west.png"))
        print("wrote", out)


if __name__ == "__main__":
    main()
