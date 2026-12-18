"""Imports the falling-ship paintings (Source/Art/source/, painted with Gemini, supplied by the owner) as the
textures drawn while a piece of ship falls (Textures/Things/Skyfaller/):

  FallingShip_gemini.png     a whole wrecked ship         -> CLE_FallingHull   (ship sections, Colony Ship's hull)
  FallingModules_gemini.png  a 2x2 sheet of ship pieces:
      top left     command bridge                       -> CLE_FallingBridge
      top right    habitation and cryopods              -> CLE_FallingHabitat
      bottom left  engine and thrusters                 -> CLE_FallingEngine
      bottom right cargo bay                            -> CLE_FallingCargo

Each is cut from its quarter of the sheet, its baked-in soft shadow dropped (the game draws its own), stray
specks and the sheet's captions removed (only large pieces kept), trimmed and scaled: the whole ship to at most 1024 wide (it covers up to ~70 cells), the module pieces to 512
(a module is at most ~13 cells across).
Prints each texture's width:height, which CrashFall.cs keeps in step. Needs Pillow, numpy and scipy."""
import os
import numpy as np
from PIL import Image, ImageFilter
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "Textures", "Things", "Skyfaller")


def clean(im):
    a = np.asarray(im.convert("RGBA")).copy()
    solid = a[..., 3] >= 200                     # the soft drop shadow is only partly opaque
    lab, n = ndimage.label(solid)
    sizes = ndimage.sum(solid, lab, range(1, n + 1))
    keep = np.zeros_like(solid)
    big = max(sizes) if n else 0
    for i, s in enumerate(sizes, 1):
        if s >= max(4000, big * 0.004):          # captions and specks are small; detached panels are not
            keep |= lab == i
    alpha = Image.fromarray((keep * 255).astype("uint8")).filter(ImageFilter.GaussianBlur(0.8))
    a[..., 3] = np.minimum(a[..., 3], np.asarray(alpha))
    out = Image.fromarray(a, "RGBA")
    return out.crop(out.getbbox())


def save(im, name, width=1024):
    if im.width > width:
        im = im.resize((width, round(im.height * width / im.width)), Image.LANCZOS)
    im.save(os.path.join(OUT, name + ".png"))
    print("%s %dx%d aspect %.3f" % (name, im.width, im.height, im.width / im.height))


def main():
    os.makedirs(OUT, exist_ok=True)
    save(clean(Image.open(os.path.join(HERE, "source", "FallingShip_gemini.png"))), "CLE_FallingHull")
    sheet = Image.open(os.path.join(HERE, "source", "FallingModules_gemini.png"))
    w, h = sheet.size
    quads = {"CLE_FallingBridge": (0, 0, w // 2, h // 2), "CLE_FallingHabitat": (w // 2, 0, w, h // 2),
             "CLE_FallingEngine": (0, h // 2, w // 2, h), "CLE_FallingCargo": (w // 2, h // 2, w, h)}
    for name, box in quads.items():
        save(clean(sheet.crop(box)), name, 512)


if __name__ == "__main__":
    main()
