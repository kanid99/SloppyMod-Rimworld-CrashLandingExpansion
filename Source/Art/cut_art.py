"""Cuts the green-screen pictures in Source/Art/source out and scales them to game textures.
   python3 Source/Art/cut_art.py [output folder]     (needs Pillow and numpy)"""
import os, sys
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, "..", "..", "Textures", "Things")
# name, texture, canvas (w, h or None to follow the picture), share of the width filled, brightness,
# plain bands of the picture (first row, last row, new height) made taller or shorter to suit the footprint
JOBS = [
    ("mad_computer",   "Building/CLE_MadComputer.png",   256, 256,  .985, 1.00, [(572, 678, 211), (1333, 1351, 123)]),
    ("mad_core",       "Item/CLE_MadCore.png",           128, 128,  .90, 1.12, []),
    ("signal_console", "Building/CLE_SignalConsole.png", 384, None, .985, 1.00, [(945, 1198, 40)]),
]

def bands(im, rows):
    for y0, y1, new in sorted(rows, reverse=True):
        im = np.vstack([im[:y0], np.asarray(Image.fromarray(im[y0:y1]).resize((im.shape[1], new), Image.BILINEAR)), im[y1:]])
    return im

def cut(path, rows):
    """Alpha from how green a pixel is; the green is then taken back out of the edge."""
    im = bands(np.asarray(Image.open(path).convert("RGB")), rows).astype(np.float32)
    r, g, b = im[..., 0], im[..., 1], im[..., 2]
    spill = g - np.maximum(r, b)
    a = np.clip(1 - (spill - 70) / 130, 0, 1)            # the green screens on the console stay under 70
    edge = np.asarray(Image.fromarray(((a < .5) * 255).astype(np.uint8)).resize((im.shape[1] // 4, im.shape[0] // 4), Image.BOX)
                      .resize((im.shape[1], im.shape[0]), Image.BILINEAR)) > 0
    im[..., 1] = np.where(edge, np.minimum(g, np.maximum(r, b)), g)
    ys, xs = np.where(a > .5)
    box = (slice(ys.min() - 3, ys.max() + 4), slice(xs.min() - 3, xs.max() + 4))
    return im[box], a[box]

def scale(rgb, a, w, h):
    """Premultiplied, so no dark or green fringe creeps in."""
    f = lambda c: np.asarray(Image.fromarray(c.astype(np.float32), "F").resize((w, h), Image.LANCZOS))
    al = np.clip(f(a), 0, 1)
    out = [np.clip(f(rgb[..., i] * a) / np.maximum(al, 1e-3), 0, 255) for i in range(3)]
    return Image.fromarray(np.dstack(out + [al * 255]).round().astype(np.uint8), "RGBA")

if __name__ == "__main__":
    out = sys.argv[1] if len(sys.argv) > 1 else ROOT
    for name, tex, W, H, fill, bright, rows in JOBS:
        rgb, a = cut(os.path.join(HERE, "source", name + ".png"), rows)
        rgb = np.clip(rgb * bright, 0, 255)
        h, w = a.shape
        k = W * fill / w
        if H is None:
            H = int(round(h * k)) + 4
        k = min(k, H * .98 / h)
        s = scale(rgb, a, int(round(w * k)), int(round(h * k)))
        c = Image.new("RGBA", (W, H), (30, 30, 30, 0))
        c.paste(s, ((W - s.width) // 2, (H - s.height) // 2))
        p = os.path.join(out, tex)
        os.makedirs(os.path.dirname(p), exist_ok=True)
        c.save(p)
        print(name, c.size, "height for 3 wide: %.2f" % (3 * H / W))
