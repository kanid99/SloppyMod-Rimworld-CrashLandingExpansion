"""The mad computer, its burnt core and the signal console, from the owner's generated pictures (green background).
Each is squared up (their sides taper toward the top), reduced to a few flat colours, traced to vector shapes,
stripped of small marks, given one even outline, and drawn at the size the game uses. The vectors are kept as
Source/Art/svg/*.svg: edit one and run with --from-svg to redraw it.
Needs opencv, vtracer, cairosvg, svgpathtools."""
import io, os, re, sys, cv2, numpy as np, vtracer, cairosvg
from PIL import Image
from svgpathtools import parse_path
SRC, SVG = "Source/Art/source/", "Source/Art/svg/"
INK = (24, 24, 26)

def cut(name, loose):
    """The object without its background; loose: width in pixels of wires and sparks to drop from its edge."""
    im = cv2.imread(SRC + name + ".png")
    b, g, r = [c.astype(np.int16) for c in cv2.split(im)]
    m = ((g - np.maximum(r, b)) < 80).astype(np.uint8) * 255
    if loose:
        m = cv2.morphologyEx(m, cv2.MORPH_OPEN, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (loose, loose)))
    n, lab, st, _ = cv2.connectedComponentsWithStats(m)
    m = np.where(lab == 1 + np.argmax(st[1:, 4]), 255, 0).astype(np.uint8)
    inv = 255 - m
    n, lab = cv2.connectedComponents(inv)
    m[(inv > 0) & (lab != lab[0, 0])] = 255
    spill = (g > np.maximum(r, b) + 60) & (m > 0)
    im[spill] = INK[::-1]
    return im, m

def square(im, m, taper):
    """Widens the top to the width of the bottom, where the picture is drawn in perspective."""
    ys, xs = np.where(m > 0)
    x0, x1, y0, y1 = xs.min(), xs.max(), ys.min(), ys.max()
    t = taper * (x1 - x0)
    M = cv2.getPerspectiveTransform(np.float32([[x0 + t, y0], [x1 - t, y0], [x1, y1], [x0, y1]]), np.float32([[x0, y0], [x1, y0], [x1, y1], [x0, y1]]))
    return cv2.warpPerspective(im, M, (1024, 1024), borderValue=INK[::-1]), cv2.warpPerspective(m, M, (1024, 1024))

def flatten(im, m, colours, blur, seed=3):
    im = cv2.medianBlur(im, blur)
    im = cv2.pyrMeanShiftFiltering(im, 10, 24)
    lab = cv2.cvtColor(im, cv2.COLOR_BGR2LAB)
    # Strong colours (the eye, the screens) weigh more, or they are averaged into the grey.
    px = lab[m > 0].astype(np.float32)
    sat = np.hypot(px[:, 1] - 128, px[:, 2] - 128) > 26
    fit = np.vstack([px[::7], np.repeat(px[sat][::3], 3, 0)]) if sat.any() else px[::7]
    cv2.setRNGSeed(seed)
    _, _, cen = cv2.kmeans(fit, colours, None, (3, 40, 0.5), 4, cv2.KMEANS_PP_CENTERS)
    idx = np.argmin(((px[:, None, :] - cen[None]) ** 2).sum(2), 1)
    out = np.zeros_like(lab); out[m > 0] = cen[idx].astype(np.uint8)
    out = cv2.cvtColor(out, cv2.COLOR_LAB2BGR)
    dark = out.sum(2) < 130
    out[dark] = INK[::-1]
    return out

def screens(im, m):
    """Clean screens in place of the traced ones: found by their green, each with one simple picture on it."""
    b, g, r = [c.astype(np.int16) for c in cv2.split(cv2.GaussianBlur(im, (0, 0), 2))]
    green = ((g > r + 14) & (g > b + 8) & (m > 0)).astype(np.uint8) * 255
    green = cv2.morphologyEx(cv2.morphologyEx(green, cv2.MORPH_CLOSE, np.ones((9, 9), np.uint8)), cv2.MORPH_OPEN, np.ones((9, 9), np.uint8))
    n, lab, st, _ = cv2.connectedComponentsWithStats(green)
    out, k = [], 0
    for x, y, w, h, a in sorted(st[1:].tolist(), key=lambda q: (q[1] // 60, q[0])):
        if w < 40 or h < 28:
            continue
        cx, cy = x + w / 2, y + h / 2
        out.append('<rect x="%d" y="%d" width="%d" height="%d" rx="6" fill="#2f5741" stroke="rgb%s" stroke-width="7"/>' % (x - 2, y - 2, w + 4, h + 4, INK))
        pen = 'fill="none" stroke="#86cf90" stroke-width="5" stroke-linecap="round" stroke-linejoin="round"'
        if k in (0, 2):
            q = min(w, h) * .32
            out.append('<circle cx="%.1f" cy="%.1f" r="%.1f" %s/><path d="M%.1f %.1fL%.1f %.1f" %s/>' % (cx, cy, q, pen, cx, cy, cx + q * .7, cy - q * .7, pen))
        else:
            pts = [(-.36, .05), (-.16, .05), (-.05, -.28), (.08, .28), (.18, .0), (.36, .0)]
            out.append('<path d="M%s" %s/>' % ("L".join("%.1f %.1f" % (cx + u * w, cy + v * h) for u, v in pts), pen))
        k += 1
    return out

def trace(name, im, m, speck, smallest, line, extra=()):
    rgba = np.dstack([cv2.cvtColor(im, cv2.COLOR_BGR2RGB), np.where(m > 127, 255, 0).astype(np.uint8)])
    buf = io.BytesIO(); Image.fromarray(rgba).save(buf, "PNG")
    svg = vtracer.Config(hierarchical="stacked", mode="spline", filter_speckle=speck, color_precision=7, layer_difference=6, corner_threshold=70,
        length_threshold=6.0, splice_threshold=50, path_precision=1, optimize=0).convert_bytes(buf.getvalue(), "png")
    keep = []
    for d, fill in re.findall(r'<path d="([^"]+)" fill="([^"]+)"', svg):
        pts = [p.start for p in parse_path(d.split("Z")[0] + "Z")]
        if len(pts) > 2 and cv2.contourArea(np.float32([[p.real, p.imag] for p in pts])) >= smallest:
            keep.append('<path d="%s" fill="%s"/>' % (d, fill))
    cs, _ = cv2.findContours(m, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)
    o = cv2.approxPolyDP(max(cs, key=cv2.contourArea), 2.2, True)[:, 0]
    edge = '<path d="M%sZ" fill="%s" stroke="rgb%s" stroke-width="%d" stroke-linejoin="round"/>'
    pts = "L".join("%d %d" % tuple(p) for p in o)
    x, y, w, h = cv2.boundingRect(o); p = line // 2 + 2
    os.makedirs(SVG, exist_ok=True)
    open(SVG + name + ".svg", "w").write('<svg xmlns="http://www.w3.org/2000/svg" viewBox="%d %d %d %d">\n' % (x - p, y - p, w + 2 * p, h + 2 * p)
        + edge % (pts, "rgb%s" % (INK,), INK, line) + "\n" + "\n".join(keep + list(extra)) + "\n" + edge % (pts, "none", INK, line) + "\n</svg>\n")
    return len(keep)

def draw(name, out, size):
    """size: a square canvas (int), or a width with the height following (tuple)."""
    big = Image.open(io.BytesIO(cairosvg.svg2png(url=SVG + name + ".svg", output_width=1600))).convert("RGBA")
    w = size[0] if isinstance(size, tuple) else size
    k = w / big.width if isinstance(size, tuple) else w / max(big.size)
    pic = big.resize((round(big.width * k), round(big.height * k)), Image.LANCZOS)
    if not isinstance(size, tuple):
        c = Image.new("RGBA", (w, w), (0, 0, 0, 0)); c.alpha_composite(pic, ((w - pic.width) // 2, (w - pic.height) // 2)); pic = c
    pic.save(out); print(name, pic.size, "aspect", round(pic.height / pic.width, 3))

#        name            loose taper colours blur speck smallest line  file                              size
JOBS = [("mad_computer",   25, .055,   11,   11,  14,   260,   20, "/Building/CLE_MadComputer.png",    256),
        ("mad_core",       41, .0,     10,   11,  16,   380,   24, "/Item/CLE_MadCore.png",            128),
        ("signal_console",  0, .03,    12,    5,   8,    90,   16, "/Building/CLE_SignalConsole.png", (384,))]

if __name__ == "__main__":
    T = next((a for a in sys.argv[1:] if not a.startswith("-")), "Textures/Things")
    for name, loose, taper, colours, blur, speck, smallest, line, file, size in JOBS:
        if "--from-svg" not in sys.argv:
            im, m = square(*cut(name, loose), taper)
            extra = screens(im, m) if name == "signal_console" else ()
            if name == "mad_core":                                                  # reads as a black square at one tile otherwise
                im = cv2.convertScaleAbs(im, alpha=1.45, beta=8)
            print(name, trace(name, flatten(im, m, colours, blur), m, speck, smallest, line, extra), "shapes,", len(extra), "extra")
        draw(name, T + file, size)
