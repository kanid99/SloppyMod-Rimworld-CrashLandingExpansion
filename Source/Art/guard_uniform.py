"""The ship's guards' uniform and helmet, from the owner's picture (Source/Art/source/guard_uniform.png), wrapped onto the
game's five body shapes. The navy parts are grey here and marked in a mask, so the game dyes them.
   python3 Source/Art/guard_uniform.py <the game's "Game art source - RimWorld" folder>   (only measured from, never copied)"""
import os, sys
import numpy as np
from PIL import Image
from scipy import ndimage as nd
ART = sys.argv[1]; SRC = np.asarray(Image.open("Source/Art/source/guard_uniform.png").convert("RGB")).astype(np.float32)
OUT = "Textures/Things/Apparel/"; W, N = 1024, 256; NAVY = np.array([50, 61, 77.])/.80
BOX = {"south": (130, 235, 590, 1055), "east": (745, 235, 1190, 1055), "north": (1345, 235, 1805, 1055)}
HEL = {"south": (80, 1235, 640, 1690), "east": (690, 1235, 1245, 1700), "north": (1295, 1235, 1855, 1690)}
r, g, b = SRC[..., 0], SRC[..., 1], SRC[..., 2]
solid = ~((g > 90) & (g > r*1.35) & (g > b*1.35))                  # everything that isn't the green
solid = nd.binary_fill_holes(nd.binary_opening(solid, iterations=2))
def cut(box): x0, y0, x1, y1 = box; return SRC[y0:y1, x0:x1].copy(), nd.binary_erosion(solid[y0:y1, x0:x1], iterations=3)
def spans(m):
    y = np.where(m.any(1))[0]; l = np.array([np.where(m[i])[0][0] for i in y]); q = np.array([np.where(m[i])[0][-1] for i in y]); return y, l, q
def body(name):
    a = Image.open(os.path.join(ART, "Things/Pawn/Humanlike/Bodies/Naked_%s.png" % name)).convert("RGBA").split()[3].resize((W, W), Image.BICUBIC)
    return nd.gaussian_filter(np.asarray(a).astype(np.float32), 5) > 110
def dye(rgb):
    """How much each pixel is navy cloth, and the picture with that cloth turned to grey."""
    lum = rgb @ [.3, .59, .11]; blue = rgb[..., 2] - rgb[..., 0]
    k = np.clip((blue-7)/6, 0, 1)*np.clip((rgb[..., 2]/np.maximum(rgb[..., 0], 1)-1.24)/.12, 0, 1)*np.clip((118-lum)/14, 0, 1)*np.clip((lum-20)/12, 0, 1)
    grey = np.clip((rgb/NAVY).mean(-1), 0, 1)*255
    return k, rgb*(1-k[..., None]) + grey[..., None]*k[..., None]
def save(path, rgb, a, k):
    im = Image.fromarray(np.dstack([rgb, a*255]).clip(0, 255).astype(np.uint8), "RGBA"); p = np.asarray(im).astype(np.float32); p[..., :3] *= p[..., 3:]/255   # shrink without dark fringes
    s = np.dstack([np.asarray(Image.fromarray(p[..., i]).resize((N, N), Image.LANCZOS)) for i in range(4)]); s[..., :3] /= np.maximum(s[..., 3:], 1)/255
    Image.fromarray(s.clip(0, 255).astype(np.uint8), "RGBA").save(path+".png")
    m = np.asarray(Image.fromarray((k*255).astype(np.float32)).resize((N, N), Image.LANCZOS)).clip(0, 255).astype(np.uint8); Image.fromarray(np.dstack([m, m*0, m*0])).save(path+"m.png")

def uniform():
    os.makedirs(OUT+"CLE_GuardUniform", exist_ok=True)
    for view, box in BOX.items():
        rgb, m = cut(box); x0, y0 = box[:2]
        if view == "east":                                          # no arms, so no hole for one
            yy, xx = np.mgrid[0:rgb.shape[0], 0:rgb.shape[1]]; e = ((xx-(937-x0))/76.)**2 + ((yy-(468-y0))/94.)**2; f = np.clip((1.06-e)*8, 0, 1)[..., None]
            shade = np.array([50, 61, 77.])*(1.0-.10*np.clip((xx-(937-x0))/-76., 0, 1))[..., None]; rgb = rgb*(1-f) + shade*f
        inner = nd.binary_erosion(m, iterations=17); sy, sl, sr = spans(inner); sl, sr = nd.gaussian_filter1d(sl.astype(float), 6), nd.gaussian_filter1d(sr.astype(float), 6)
        for t in ("Male", "Female", "Thin", "Hulk", "Fat"):
            B = nd.binary_dilation(body("%s_%s" % (t, view)), iterations=7); line = 22; I = nd.binary_erosion(B, iterations=line); ty, tl, tr = spans(I); n = len(ty)
            # what goes where down the body: the head hides the top, so the chest plate sits a little lower
            f = np.interp(np.arange(n)/(n-1), [0, .19, .50, .61, .73, .90, 1], [330-y0, 412-y0, 612-y0, 695-y0, 795-y0, 915-y0, min(1012-y0, sy[-1])])
            l, q = np.interp(f, sy, sl), np.interp(f, sy, sr); X = np.zeros((W, W)); Y = np.zeros((W, W)); cols = np.arange(W)
            wl, wr = nd.gaussian_filter1d(tl.astype(float), 5), nd.gaussian_filter1d(tr.astype(float), 5)
            for i, row in enumerate(ty): X[row] = l[i] + (cols-wl[i])/max(wr[i]-wl[i], 1)*(q[i]-l[i]); Y[row] = f[i]
            for row in range(W):
                if row < ty[0]: X[row], Y[row] = X[ty[0]], Y[ty[0]]
                if row > ty[-1]: X[row], Y[row] = X[ty[-1]], Y[ty[-1]]
            pic = np.dstack([nd.map_coordinates(rgb[..., c], [Y, X], order=1, mode="nearest") for c in range(3)])
            soft = lambda M: np.clip(nd.gaussian_filter(M.astype(np.float32), 1.6), 0, 1); k, pic = dye(pic); i = soft(I)[..., None]
            save(OUT+"CLE_GuardUniform/CLE_GuardUniform_%s_%s" % (t, view), pic*i, soft(B), k*i[..., 0])

def place(rgb, a, width, cx, top, path):
    """The cut-out picture, so many 128ths wide, on a square."""
    y, x = np.where(a > .5); x0, x1, y0, y1 = x.min(), x.max()+1, y.min(), y.max()+1; s = width*W/128/(x1-x0); k, pic = dye(rgb)
    size = (round((x1-x0)*s), round((y1-y0)*s)); f = lambda c: np.asarray(Image.fromarray(c[y0:y1, x0:x1].astype(np.float32)).resize(size, Image.BICUBIC))
    L, T = round(cx*W/128-size[0]/2), round(top*W/128 if top is not None else (W-size[1])/2); full = lambda c: (lambda z: (z.__setitem__((slice(T, T+size[1]), slice(L, L+size[0])), f(c)), z)[1])(np.zeros((W, W), np.float32))
    save(path, np.dstack([full(pic[..., i]) for i in range(3)]), np.clip(full(a), 0, 1), np.clip(full(k*a), 0, 1))

def helmet():
    os.makedirs(OUT+"CLE_GuardHelmet", exist_ok=True)
    for view, box in HEL.items():
        rgb, m = cut(box); a = nd.gaussian_filter(m.astype(np.float32), 1.2)
        if view == "south":                                         # the face shows through the front
            lum = rgb.mean(-1); lab, _ = nd.label((lum > 24) & (lum < 52) & m); lab = lab == lab[1580-box[1], 358-box[0]]
            for x in np.where(lab.any(0))[0]: a[np.where(lab[:, x])[0][0]:, x] = 0
        place(rgb, a, {"south": 56, "north": 56, "east": 57}[view], {"south": 64, "north": 64, "east": 63.5}[view], 33.5, OUT+"CLE_GuardHelmet/CLE_GuardHelmet_"+view)
    rgb, m = cut(HEL["south"]); place(rgb, nd.gaussian_filter(m.astype(np.float32), 1.2), 100, 64, None, OUT+"CLE_GuardHelmet/CLE_GuardHelmet")
    rgb, m = cut(BOX["south"]); place(rgb, nd.gaussian_filter(m.astype(np.float32), 1.2), 66, 64, None, OUT+"CLE_GuardUniform/CLE_GuardUniform")
uniform(); helmet()
