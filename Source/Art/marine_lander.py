"""The marines' lander, after the owner's picture (Source/Art/source/marine_lander.png); shut, and with its rear ramp down.
Nose = -Y, 1 unit = 1 cell.   python3 Source/Art/marine_lander.py [pixels] [views,comma]   (run from the repository root)"""
import os, sys, math
import numpy as np
import kit3d as K
from salvager_craft import solid, plan, along, pod
S = K.S

def craft(open_):
    def make(k):
        M = lambda n, c, r=.75: S.mat(n, c, rough=r)
        top, plate, side, dark, deep = M("t", (150, 152, 139)), M("p", (166, 168, 154)), M("s", (118, 122, 119)), M("d", (84, 87, 88)), M("bk", (40, 42, 44), .9)
        grey, seam, stripe, glass, worn = M("g", (112, 116, 117)), M("seam", (124, 126, 117)), M("st", (232, 233, 230)), M("gl", (46, 53, 60), .25), M("wn", (146, 138, 120), .95)
        for s in (-1, 1):                                    # skids
            for y in (-1.75, 1.6): k.box(dark, s*1.05, y-.16, .10, s*1.35, y+.16, .55, .03); k.box(dark, s*.95, y-.50, 0, s*1.50, y+.50, .13, .04)
        # the hull: its deck falls away to the nose
        Y = [-3.35, -1.60, 2.72, 3.06]; W, H = [1.16, 1.76, 1.76, 1.56], [1.02, 1.66, 1.66, 1.58]
        def prof(y, e=0.0, lo=None):
            w, h = np.interp(y, Y, W)+e, np.interp(y, Y, H)+e; m = .62*h if lo is None else lo; q = .66*h+.10
            return [(-w*.80, .42-e), (w*.80, .42-e), (w, .70), (w, q), (w-.32, h), (-w+.32, h), (-w, q), (-w, .70)]
        ring = lambda y, e=0.0: [(x, y, z) for x, z in prof(y, e)]
        solid(k, side, [ring(y) for y in Y], .035, "hull")
        def deck(m, y0, y1, x0, x1, t, g, b=.01):          # a plate lying on the sloping deck, x0..x1 as shares of its width
            R = []
            for y in (y0, y1): w, h = np.interp(y, Y, W)-.36, np.interp(y, Y, H); R.append([(x0*w, y, h-.03), (x1*w, y, h-.03), (x1*w, y, h+t), (x0*w, y, h+t)])
            return solid(k, m, R, b, g)
        deck(top, -3.30, -1.62, -1, 1, .022, "deck1"); deck(top, -1.60, 2.70, -1, 1, .022, "deck1")
        # the white band round the nose
        solid(k, stripe, [ring(y, .026) for y in (-2.94, -2.66)], .006, "stripe")
        for s in (-1, 1):
            for i in range(3): k.box(deep, s*.72, -.62+.13*i, 1.67, s*1.16, -.57+.13*i, 1.70, .004, "vent%d%d" % (s, i))
        # the troop compartment
        a = lambda i: [(-1.30+i, -.14+i), (1.30-i, -.14+i), (1.30-i, 2.78-i), (-1.30+i, 2.78-i)]
        plan(k, dark, [(1.64, a(-.03)), (1.71, a(-.03))], .01, "skirt"); plan(k, side, [(1.68, a(0)), (1.82, a(.02)), (2.16, a(.27))], .03, "troop"); plan(k, plate, [(2.13, a(.28)), (2.20, a(.31))], .02, "roof")
        k.box(seam, -.86, .30, 2.185, .86, 2.34, 2.212, .03, "hatch"); k.box(plate, -.83, .33, 2.19, .83, 2.31, 2.222, .03, "hatch2")
        for s in (-1, 1):
            k.box(grey, s*.80, .62, 2.19, s*.90, .84, 2.24, .01); k.box(grey, s*.80, 1.80, 2.19, s*.90, 2.02, 2.24, .01)
            k.box(seam, s*.44, .34, 2.2, s*.46, .90, 2.228, .002, "l%d" % s); k.box(seam, s*.44, .88, 2.2, s*.82, .90, 2.228, .002, "l%d" % s)
        k.box(worn, .10, 1.72, 2.2, .52, 2.10, 2.226, .01, "worn")
        # neck and cockpit, one spine running down to the nose
        k.box(plate, -.56, -.76, 1.64, .56, -.12, 1.735, .02, "neck")
        for x in (-.46, .46):
            for y in (-.68, -.24): k.cyl(dark, (x, y, 1.73), (x, y, 1.75), .025, "rivet", 10)
        C = lambda y, w, wt, h: [(-w, y, .62), (w, y, .62), (w, y, h-.24), (wt, y, h), (-wt, y, h), (-w, y, h-.24)]
        solid(k, side, [C(-3.46, .50, .42, 1.10), C(-2.44, .60, .46, 1.56), C(-2.00, .67, .44, 2.02), C(-1.16, .66, .42, 2.04), C(-.72, .54, .40, 1.80)], .025, "cockpit")
        f = lambda m, y0, y1, z0, z1, w0, w1, g, t=.02: solid(k, m, [[(-w0, y0, z0-.03), (w0, y0, z0-.03), (w1, y1, z1-.03), (-w1, y1, z1-.03)], [(-w0, y0, z0+t), (w0, y0, z0+t), (w1, y1, z1+t), (-w1, y1, z1+t)]], .006, g)
        f(plate, -3.40, -2.50, 1.125, 1.535, .38, .42, "spine"); f(stripe, -2.94, -2.66, 1.333, 1.461, .43, .445, "stripe", .035); f(glass, -2.40, -2.05, 1.60, 1.968, .40, .385, "glass"); f(plate, -1.94, -1.20, 2.022, 2.04, .37, .35, "croof"); f(plate, -1.12, -.80, 2.02, 1.845, .30, .28, "cback")
        for s in (-1, 1):
            solid(k, stripe, [[(s*.46, y, h) for y, h in ((-2.94, 1.32), (-2.66, 1.45))]+[(s*.60, y, h-.24) for y, h in ((-2.66, 1.44), (-2.94, 1.32))], [(s*.40, y, h) for y, h in ((-2.94, 1.32), (-2.66, 1.45))]+[(s*.52, y, h-.24) for y, h in ((-2.66, 1.44), (-2.94, 1.32))]], 0, "stripe")
            q = [(s*.655, -2.28, 1.56), (s*.690, -1.96, 1.80), (s*.685, -1.50, 1.82), (s*.50, -1.62, 1.985), (s*.50, -1.92, 1.985)]
            solid(k, glass, [q, [(x-s*.06, y, z-.03) for x, y, z in q]], 0, "glass%d" % s)
            # flank plates, and the side door
            k.box(dark, s*1.74, -.95, .52, s*1.785, -.15, 1.13, .02, "sd%d" % s); k.box(grey, s*1.75, -.90, .56, s*1.80, -.20, 1.09, .02, "sdoor%d" % s); k.box(plate, s*1.79, -.32, .78, s*1.815, -.25, .90, .006)
            k.box(top, s*1.74, 2.30, .78, s*1.782, 2.66, 1.06, .012, "fp%d" % s)
            # engines
            k.box(side, s*1.62, .36, .86, s*2.12, 1.62, 1.22, .04, "pyl%d" % s); k.box(plate, s*1.74, .68, 1.2, s*2.04, 1.30, 1.245, .01, "pylp%d" % s)
            pod(k, top, s*2.50, 1.08, [(-.12, .34), (.18, .46), (1.62, .46), (1.90, .40)], 8, .02, "pod%d" % s); pod(k, deep, s*2.50, 1.08, [(-.14, .27), (-.10, .27)], 8, 0, "intake%d" % s)
            pod(k, dark, s*2.50, 1.08, [(1.86, .36), (2.00, .38), (2.50, .27)], 16, .015, "nozzle%d" % s); pod(k, deep, s*2.50, 1.08, [(2.48, .20), (2.515, .20)], 16, 0, "hot%d" % s)
            k.box(plate, s*2.37, .72, 1.48, s*2.63, 1.42, 1.56, .03, "podp%d" % s)
        # the tail: a ramp as wide as the troop bay
        if not open_:
            solid(k, side, [[(-1.18, 2.98, 1.60), (1.18, 2.98, 1.60), (1.05, 3.22, .60), (-1.05, 3.22, .60)], [(-1.18, 3.12, 1.62), (1.18, 3.12, 1.62), (1.05, 3.38, .62), (-1.05, 3.38, .62)]], .02, "gate")
            for z in (.80, 1.00, 1.20): k.box(grey, -.88, 3.38-(z-.62)*.26-.05, z, .88, 3.38-(z-.62)*.26+.018, z+.05, .004, "tread%.1f" % z)
            for s in (-1, 1): k.box(grey, s*.62, 3.00, 1.56, s*.88, 3.18, 1.66, .02)
        else:
            k.box(deep, -1.12, 2.90, .60, 1.12, 3.09, 1.50, .01, "bay"); k.box(plate, -1.20, 2.86, 1.48, 1.20, 3.20, 1.60, .02, "lintel")
            for s in (-1, 1): k.box(plate, s*1.10, 2.90, .55, s*1.22, 3.14, 1.52, .02, "jamb%d" % s)
            for x in (-.5, .5): k.cyl(M("lamp", (240, 190, 92), .4), (x, 3.19, 1.54), (x, 3.215, 1.54), .045, "lamp", 14)
            w, y0, y1, z0 = 1.05, 3.06, 4.30, .66
            solid(k, side, [[(-w, y0, z0), (w, y0, z0), (w, y1, .10), (-w, y1, .10)], [(-w, y0, z0-.10), (w, y0, z0-.10), (w, y1-.04, 0), (-w, y1-.04, 0)]], .012, "ramp")
            for i in range(7): t = (i+.7)/7.4; k.bar(grey, (-w+.13, y0+(y1-y0)*t, z0+(.10-z0)*t+.012), (w-.13, y0+(y1-y0)*t, z0+(.10-z0)*t+.012), .055, .03, "tread%d" % i)
    return make

if __name__ == "__main__":
    PX = int(sys.argv[1]) if len(sys.argv) > 1 else 1024; VIEWS = sys.argv[2].split(",") if len(sys.argv) > 2 else ("south", "east", "north", "west")
    os.makedirs("/tmp/med/raw", exist_ok=True); K.OUTLINE = .10
    for name, o in (("CLE_MarineCraft", False), ("CLE_MarineCraftOpen", True)):
        K.MACHINES[name] = craft(o); K.BIG[name] = (10.4, .20); out = "Textures/Things/Building/" + name; os.makedirs(out, exist_ok=True)
        for v in VIEWS: K.shoot(name, v, out, PX)
