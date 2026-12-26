"""The lifeboat's three facings (west is the game's mirror of east), hatch closed and hatch open, cut out of the two
   green-screen sheets, and the flame of its engines. Seven cells a side.
   python3 Source/Art/cut_lifeboat.py [output folder]     (needs Pillow, numpy, scipy)"""
import os, sys
import numpy as np
from PIL import Image
from scipy import ndimage
from cut_art import HERE, ROOT, scale

SIZE, FILL = 896, .985

def sheet(name):
    im = np.asarray(Image.open(os.path.join(HERE, "source", name)).convert("RGB")).astype(np.float32)
    r, g, b = im[..., 0], im[..., 1], im[..., 2]
    a = np.clip(1 - (g - np.maximum(r, b) - 70) / 130, 0, 1)
    im[..., 1] = np.minimum(g, np.maximum(r, b))        # no green anywhere on it
    return im, a

def lower_edge(rgb, mine, box, facing, side):
    """The game looks down from a little to the south, so the hull shows a thin darker side along its lower edge.
       The nose-up picture has its own (the engines); this gives the other facings theirs. Not the fins: they are flat."""
    core = ndimage.binary_erosion(ndimage.binary_fill_holes(mine), iterations=int(side * .026))   # inside the outline
    top, h = box[0].start, box[0].stop - box[0].start
    rows = np.zeros(core.shape[0], bool)
    if facing == "south":
        rows[top + int(h * .50):] = True        # below the fins
    else:
        rows[top + int(h * .50):top + int(h * .842)] = True       # down to where the lower fin leaves the hull
    deep, seam = int(side * .045), max(2, int(side * .005))
    def band(k):
        up = np.zeros_like(core); up[:-k] = core[k:]
        return core & ~up & rows[:, None]
    shade = np.where(band(deep), .64, np.where(band(deep + seam), .52, 1.)).astype(np.float32)
    return rgb * ndimage.gaussian_filter(shade, 1.0)[..., None]

if __name__ == "__main__":
    out = sys.argv[1] if len(sys.argv) > 1 else ROOT
    boxes = None
    for name, tex in (("lifeboat_closed.png", "CLE_Lifeboat"), ("lifeboat_open.png", "CLE_LifeboatOpen")):
        rgb, a = sheet(name)
        lab, n = ndimage.label(a > .5)
        if boxes is None:                               # both sheets are cut at the same places, so the boat doesn't jump
            found = [s for s in ndimage.find_objects(lab) if (s[1].stop - s[1].start) > 400]
            assert len(found) == 3, len(found)
            boxes = sorted(found, key=lambda s: s[1].start)
            side = max(max(s[0].stop - s[0].start, s[1].stop - s[1].start) for s in boxes)
        for box, facing in zip(boxes, ("north", "south", "east")):
            mine = lab == np.bincount(lab[box][lab[box] > 0]).argmax()
            keep = ndimage.binary_dilation(mine, iterations=3)
            h, w = box[0].stop - box[0].start, box[1].stop - box[1].start
            pad = 3
            pic = rgb if facing == "north" else lower_edge(rgb, mine, box, facing, side)
            sl = (slice(box[0].start - pad, box[0].stop + pad), slice(box[1].start - pad, box[1].stop + pad))
            k = SIZE * FILL / side
            s = scale(pic[sl], (a * keep)[sl], int(round((w + 2 * pad) * k)), int(round((h + 2 * pad) * k)))
            c = Image.new("RGBA", (SIZE, SIZE), (30, 30, 30, 0))
            c.paste(s, ((SIZE - s.width) // 2, (SIZE - s.height) // 2))
            p = os.path.join(out, "Building", tex, "%s_%s.png" % (tex, facing))
            os.makedirs(os.path.dirname(p), exist_ok=True)
            c.save(p)
            print(p, w, h)
    # The flame, hottest where it leaves the nozzle (the top of the picture).
    y, x = np.mgrid[0:128, 0:64].astype(np.float32)
    t = y / 127; wide = (.30 + .55 * t) * (1 - t) ** .6 + .02
    d = np.abs((x - 31.5) / 32) / wide
    f = np.clip(1 - d ** 2, 0, 1) * (1 - t) ** .8 * np.clip(t * 14, 0, 1)
    core = np.clip(1.6 * f - .5, 0, 1)[..., None]
    col = np.array([255, 132, 40], np.float32) * (1 - core) + np.array([255, 244, 214], np.float32) * core
    p = os.path.join(out, "Skyfaller", "CLE_LifeboatFlame.png")
    os.makedirs(os.path.dirname(p), exist_ok=True)
    Image.fromarray(np.dstack([col, f * 255]).round().astype(np.uint8), "RGBA").save(p)
