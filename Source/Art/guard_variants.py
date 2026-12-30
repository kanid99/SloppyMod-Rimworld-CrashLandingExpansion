"""The liner's, freighter's, warship's and smuggler's guards, from the owner's picture (Source/Art/source/guard_variants.png),
fitted like the navy uniform (guard_uniform.py). Shoulder plates and pouches may stand out from the body.
   python3 Source/Art/guard_variants.py <the game's "Game art source - RimWorld" folder>"""
import os
import numpy as np
from PIL import Image
from scipy import ndimage as nd
import guard_uniform as G
W, OUT, Z = G.W, G.OUT, 2                                              # the picture is worked on at twice its size
SRC = np.asarray(Image.open("Source/Art/source/guard_variants.png").convert("RGB").resize((1932*Z, 1932*Z), Image.BICUBIC)).astype(np.float32).clip(0, 255)
# rows: what sits at each share of the way down the body. torso: left and right edges, where something sticks out past them.
KIT = {
 "Liner": dict(rows=([0, .22, .60, .69, 1], [250, 300, 398, 431, 528]), dye=(100, 24, 38), hole=(458, 300, 39, 49, (100, 24, 38)),
    body=dict(south=(75, 185, 316, 550), east=(370, 185, 590, 550), north=(650, 185, 893, 550)), torso={}, out=0,
    hat=dict(south=(63, 613, 327, 886), east=(355, 613, 612, 886), north=(640, 613, 902, 886)), open=(118, 272, 738, 38), mid=(128, 262), cut=826, side=(489, 812), back=792),
 "Freighter": dict(rows=([0, .22, .60, .74, 1], [240, 300, 424, 482, 520]), dye=(216, 98, 30), hole=(1438, 304, 42, 53, (68, 70, 75)),
    body=dict(south=(1030, 183, 1291, 538), east=(1330, 183, 1556, 538), north=(1606, 183, 1867, 538)), torso=dict(south=(1066, 1254), east=(1378, 1532), north=(1644, 1828)), out=30,
    hat=dict(south=(1028, 609, 1292, 886), east=(1318, 609, 1582, 886), north=(1605, 609, 1868, 886)), open=(1082, 1238, 738, 52), mid=(1092, 1228), cut=828, side=(1451, 815), back=796),
 "Warship": dict(rows=([0, .22, .50, .62, .76, 1], [1196, 1228, 1328, 1384, 1442, 1494]), dye=None, hole=(466, 1296, 46, 22, (62, 65, 73)),
    body=dict(south=(27, 1146, 362, 1512), east=(363, 1146, 602, 1512), north=(603, 1146, 939, 1512)), torso=dict(south=(98, 292), east=(392, 566), north=(674, 868)), out=74,
    hat=dict(south=(62, 1574, 328, 1850), east=(349, 1574, 616, 1850), north=(638, 1574, 904, 1850)), open=(112, 280, 1698, 40), mid=(149, 241), cut=1813, side=(534, 1768), back=1748),
 "Smuggler": dict(rows=([0, .24, .62, .74, 1], [1200, 1262, 1374, 1424, 1488]), dye=None, hole=None,
    body=dict(south=(994, 1150, 1282, 1504), east=(1346, 1150, 1560, 1504), north=(1605, 1150, 1902, 1504)), torso=dict(south=(1068, 1264), east=(1374, 1548), north=(1636, 1832)), out=74,
    hat=dict(south=(1028, 1578, 1292, 1864), east=(1318, 1578, 1582, 1864), north=(1605, 1578, 1870, 1864)), open=(1084, 1238, 1698, 32), mid=(1094, 1228), cut=1789, side=(1453, 1780), back=1760),
}
LINE = 11*Z                                                            # how thick the picture's own outline is
def cut(box): x0, y0, x1, y1 = [v*Z for v in box]; return SRC[y0:y1, x0:x1].copy(), nd.binary_erosion(G.shape(SRC[y0:y1, x0:x1]), iterations=LINE)
def dye(rgb, base):
    """The main cloth, turned to grey and marked, so it can be dyed."""
    if base is None: return np.zeros(rgb.shape[:2]), rgb
    b = np.array(base, float); d = np.abs(rgb/np.maximum(rgb.sum(-1, keepdims=True), 1) - b/b.sum()).sum(-1); k = np.clip((.17-d)/.05, 0, 1)*np.clip((rgb.sum(-1)-40)/30, 0, 1)
    g = np.clip((rgb @ [.3, .59, .11])/(b @ [.3, .59, .11])*.85, 0, 1)*255; return k, rgb*(1-k[..., None]) + g[..., None]*k[..., None]
soft = lambda M, s=1.6: np.clip(nd.gaussian_filter(M.astype(np.float32), s), 0, 1)

def uniform(n, q):
    d = OUT+"CLE_GuardUniform_"+n; os.makedirs(d, exist_ok=True)
    for view, box in q["body"].items():
        rgb, m = cut(box); x0, y0 = box[:2]
        if view == "east" and q["hole"]:                                # no arms, so no hole for one
            cx, cy, rx, ry, c = q["hole"]; yy, xx = np.mgrid[0:rgb.shape[0], 0:rgb.shape[1]]
            h = (((xx/Z+x0-cx)/rx)**2 + ((yy/Z+y0-cy)/ry)**2 < 1) & (rgb.mean(-1) < np.mean(c)*.86); f = np.clip(soft(nd.binary_dilation(h, iterations=3), 2)*1.3, 0, 1)[..., None]; rgb = rgb*(1-f) + np.array(c, float)*f
        full = nd.binary_erosion(m, iterations=2); near = nd.distance_transform_edt(~full, return_distances=False, return_indices=True); rgb = rgb[near[0], near[1]]      # nothing but cloth to draw from
        sy, sl, sr = G.spans(full); sl, sr = sl.astype(float), sr.astype(float)
        if view in q["torso"]: a, b = [(v-x0)*Z for v in q["torso"][view]]; sl, sr = np.maximum(sl, a), np.minimum(sr, b)
        sl, sr = nd.gaussian_filter1d(sl, 6), nd.gaussian_filter1d(sr, 6)
        for t in ("Male", "Female", "Thin", "Hulk", "Fat"):
            B = nd.binary_dilation(G.body("%s_%s" % (t, view)), iterations=7); I = nd.binary_erosion(B, iterations=22); ty, tl, tr = G.spans(I); k = len(ty)
            f = np.interp(np.arange(k)/(k-1), q["rows"][0], [(v-y0)*Z for v in q["rows"][1]]); f = np.minimum(f, sy[-1]-2)
            l, r = np.interp(f, sy, sl), np.interp(f, sy, sr); wl, wr = nd.gaussian_filter1d(tl.astype(float), 5), nd.gaussian_filter1d(tr.astype(float), 5)
            X, Y, cols = np.zeros((W, W)), np.zeros((W, W)), np.arange(W)
            for i, row in enumerate(ty): X[row] = l[i] + (cols-wl[i])/max(wr[i]-wl[i], 1)*(r[i]-l[i]); Y[row] = f[i]
            X[:ty[0]], Y[:ty[0]], X[ty[-1]:], Y[ty[-1]:] = X[ty[0]], Y[ty[0]], X[ty[-1]], Y[ty[-1]]
            pic = np.dstack([nd.map_coordinates(rgb[..., c], [Y, X], order=1, mode="nearest") for c in range(3)])
            if q["out"]:                                                # whatever stands out from the body
                o = nd.map_coordinates(full.astype(np.float32), [Y, X], order=1, mode="constant") > .5; o[:ty[0]+6] = False; o[ty[0]+int(k*.86):] = False
                o &= nd.binary_dilation(I, iterations=q["out"]); o = nd.binary_opening(o | I, iterations=6); I = o | I; B = B | nd.binary_dilation(I, iterations=20)
            c, pic = dye(pic, q["dye"]); i = soft(I)[..., None]; G.save("%s/CLE_GuardUniform_%s_%s_%s" % (d, n, t, view), pic*i, soft(B), c*i[..., 0])

def hat(n, q):
    d = OUT+"CLE_GuardHelmet_"+n; os.makedirs(d, exist_ok=True)
    for view, box in q["hat"].items():
        rgb, C = cut(box); x0, y0 = box[:2]; yy, xx = np.mgrid[0:rgb.shape[0], 0:rgb.shape[1]]; xx, yy = xx/Z+x0, yy/Z+y0; lum = rgb.mean(-1); icon = C.copy()
        if view == "south":                                             # open at the face; no strap under the chin
            a, b, top, dark = q["open"]; gap = (lum < dark) & (xx > a) & (xx < b) & (yy > top); gap = nd.binary_opening(gap, iterations=3)
            for x in np.where(gap.any(0))[0]:
                if q["mid"][0] < x/Z+x0 < q["mid"][1]: gap[np.where(gap[:, x])[0][0]:, x] = True
            C &= ~nd.binary_dilation(gap, iterations=2) & (yy < q["cut"]); icon &= yy < q["cut"]
        elif view == "east": C &= ~((xx > q["side"][0]) & (yy > q["side"][1]))
        else:
            for x in range(C.shape[1]):                                 # each column ends where the rim's outline does
                e = np.where((lum[:, x] < 14) & (yy[:, x] > q["back"]))[0]
                if len(e): C[e[0]:, x] = False
        def finish(C, width, cx, top, path):
            lab, k = nd.label(C); C = np.isin(lab, [i+1 for i, v in enumerate(nd.sum(C, lab, range(1, k+1))) if v > C.sum()*.02]); C = np.pad(C, 40); pic = np.pad(rgb, ((40, 40), (40, 40), (0, 0)))
            A = soft(nd.binary_dilation(C, iterations=LINE), 1.5); c, pic = dye(pic, q["dye"]); i = soft(C, 1.5)[..., None]; pic = pic*i; y, x = np.where(A > .5); xa, xb, ya, yb = x.min(), x.max()+1, y.min(), y.max()+1; s = width*W/128/(xb-xa); size = (round((xb-xa)*s), round((yb-ya)*s))
            L, T = round(cx*W/128-size[0]/2), round(top*W/128 if top is not None else (W-size[1])/2)
            def put(v): z = np.zeros((W, W), np.float32); z[T:T+size[1], L:L+size[0]] = np.asarray(Image.fromarray(v[ya:yb, xa:xb].astype(np.float32)).resize(size, Image.BICUBIC)); return z
            G.save(path, np.dstack([put(pic[..., j]) for j in range(3)]), np.clip(put(A), 0, 1), np.clip(put(c*i[..., 0]), 0, 1))
        finish(C, {"south": 56, "north": 56, "east": 57}[view], {"south": 64, "north": 64, "east": 63.5}[view], 33.5, "%s/CLE_GuardHelmet_%s_%s" % (d, n, view))
        if view == "south": finish(C, 104, 64, None, "%s/CLE_GuardHelmet_%s" % (d, n))
    rgb, m = cut(q["body"]["south"]); m = np.pad(m, 40); rgb = np.pad(rgb, ((40, 40), (40, 40), (0, 0))); A = soft(nd.binary_dilation(m, iterations=LINE), 1.5); c, pic = dye(rgb, q["dye"]); i = soft(m, 1.5)[..., None]
    y, x = np.where(A > .5); h = (y.max()-y.min()); s = 118*W/128/h; size = (round(A.shape[1]*s), round(A.shape[0]*s)); cx, cy = (x.min()+x.max())/2*s, (y.min()+y.max())/2*s
    def put(v): z = Image.new("F", (W, W)); z.paste(Image.fromarray(v.astype(np.float32)).resize(size, Image.BICUBIC), (round(W/2-cx), round(W/2-cy))); return np.asarray(z)
    G.save("%sCLE_GuardUniform_%s/CLE_GuardUniform_%s" % (OUT, n, n), np.dstack([put((pic*i)[..., j]) for j in range(3)]), np.clip(put(A), 0, 1), np.clip(put(c*i[..., 0]), 0, 1))

for n, q in KIT.items(): uniform(n, q); hat(n, q)
