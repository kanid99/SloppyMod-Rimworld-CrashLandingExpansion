"""The salvagers' craft, after the owner's picture (Source/Art/source/salvager_craft.png), with a cargo container on its
bed in place of the loose load; shut, and with the container's doors open and the ramp down. Nose = -Y, 1 unit = 1 cell.
   python3 Source/Art/salvager_craft.py [pixels] [views,comma]      (run from the repository root)"""
import os, sys, math
import bpy, bmesh
import kit3d as K
S = K.S

def solid(k, m, rings, b=.03, g=None):
    """A closed shape through rings of points (all with the same number of points)."""
    bm = bmesh.new(); V = [[bm.verts.new(p) for p in r] for r in rings]; n = len(rings[0])
    bm.faces.new(V[0]); bm.faces.new(V[-1])
    for A, B in zip(V, V[1:]):
        for i in range(n): j = (i+1) % n; bm.faces.new((A[i], A[j], B[j], B[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); me = bpy.data.meshes.new("solid"); bm.to_mesh(me); bm.free(); me.materials.append(m)
    o = bpy.data.objects.new("solid", me)
    if b: q = o.modifiers.new("bev", "BEVEL"); q.width = b; q.segments = 2; q.limit_method = "ANGLE"; q.angle_limit = math.radians(15)
    return k.add(S._link(o), g)

def plan(k, m, levels, b=.03, g=None): return solid(k, m, [[(x, y, z) for x, y in pts] for z, pts in levels], b, g)
def along(k, m, y0, y1, prof, b=.02, g=None): return solid(k, m, [[(x, y, z) for x, z in prof] for y in (y0, y1)], b, g)
def pod(k, m, cx, cz, prof, n=8, b=.02, g=None):
    """Turned about a line running fore and aft: (y, radius) from front to back."""
    a = [math.pi/n + 2*math.pi*i/n for i in range(n)]; return solid(k, m, [[(cx+r*math.cos(t), y, cz+r*math.sin(t)) for t in a] for y, r in prof], b, g)

def craft(open_):
    def make(k):
        M = lambda n, c, r=.75: S.mat(n, c, rough=r)
        white, side, grey, dark, black = M("w", (226, 226, 226)), M("s", (176, 179, 183)), M("g", (140, 143, 147)), M("d", (92, 94, 97)), M("bk", (44, 46, 49), .9)
        orange, yellow, rust, rib, glass = M("o", (186, 92, 54)), M("y", (206, 164, 74)), M("r", (158, 88, 62)), M("rb", (134, 73, 51)), M("gl", (52, 60, 68), .25)
        # landing feet
        for s in (-1, 1):
            for y in (-1.9, 1.75): k.box(dark, s*1.25, y-.16, .10, s*1.55, y+.16, .55, .03); k.box(dark, s*1.12, y-.48, 0, s*1.72, y+.48, .13, .04)
        # the belly, and the forward hull: wide amidships, drawn in at the nose, its shoulders sloped
        front = lambda i: [(-1.42+i, -3.36+i*.7), (1.42-i, -3.36+i*.7), (1.98-i, -2.05+i*.2), (1.98-i, -.12), (-1.98+i, -.12), (-1.98+i, -2.05+i*.2)]
        back = lambda i: [(-1.84+i, -.2), (1.84-i, -.2), (1.84-i, 2.75), (1.52-i, 3.2-i*.5), (-1.52+i, 3.2-i*.5), (-1.84+i, 2.75)]
        plan(k, dark, [(.34, front(.42)), (.66, front(.1))], .03); plan(k, dark, [(.34, back(.36)), (.66, back(.06))], .03)
        plan(k, side, [(.62, front(.05)), (.80, front(0)), (1.32, front(0)), (1.70, front(.31))], .035, "hull")
        plan(k, white, [(1.66, front(.33)), (1.735, front(.36))], .015, "deck")
        plan(k, side, [(.62, back(.05)), (.80, back(0)), (1.22, back(0)), (1.36, back(.08))], .035, "bed"); plan(k, white, [(1.33, back(.10)), (1.40, back(.12))], .012, "rail")
        k.box(dark, -1.46, -.10, 1.37, 1.46, 3.02, 1.415, .01, "well")
        # the coloured bands round its flanks
        for s in (-1, 1):
            pr = lambda e: [(s*(1.98+e), .80), (s*(1.98+e), 1.32+e*.5), (s*(1.67+e*.6), 1.70+e), (s*1.55, 1.70+e), (s*1.55, .80)]
            along(k, yellow, -2.0, -1.17, pr(.018), .012, "band_y"); along(k, orange, -1.12, -.28, pr(.018), .012, "band_o")
            k.box(grey, s*1.985, -2.62 if False else .25, .90, s*1.86, .95, 1.12, .015)
        k.box(orange, 1.18, -1.12, 1.70, 1.62, -.30, 1.752, .008, "hatch_o"); k.box(white, .42, -1.10, 1.70, 1.17, -.32, 1.762, .02, "hatch")
        for y in (-.98, -.46): k.box(grey, 1.13, y-.05, 1.74, 1.23, y+.05, 1.785, .008)
        for s in (-1, 1): k.box(side, s*.42, -3.44, .95, s*1.02, -3.22, 1.42, .03)
        for i in range(5): k.box(dark, -1.18, -2.74+.13*i, 1.72, -.28, -2.69+.13*i, 1.75, .004, "vent%d" % i)
        # seams, and the plates that have been replaced
        seam, patch, worn = M("seam", (206, 207, 208)), M("patch", (164, 160, 150)), M("worn", (196, 188, 172), .95)
        k.box(seam, -1.60, -2.02, 1.72, .22, -1.995, 1.742, .002, "seam1"); k.box(seam, -.32, -1.995, 1.72, -.295, -.16, 1.742, .002, "seam2"); k.box(seam, -1.60, -.62, 1.72, -.32, -.595, 1.742, .002, "seam3")
        k.box(patch, -.24, -1.86, 1.72, .16, -1.28, 1.752, .008, "patch1"); k.box(worn, -.22, -.98, 1.72, .30, -.40, 1.748, .008, "patch2"); k.box(patch, -1.52, -.52, 1.72, -1.02, -.20, 1.75, .008, "patch3")
        for x, y in ((-.19, -1.80), (.11, -1.80), (-.19, -1.34), (.11, -1.34), (-1.46, -.46), (-1.08, -.46), (-1.46, -.26), (-1.08, -.26)): k.cyl(dark, (x, y, 1.74), (x, y, 1.765), .022, "rivet", 10)
        k.box(patch, -1.10, -3.40, .92, -.35, -3.33, 1.10, .006, "patch4") if False else None
        for s, y0, y1, m in ((1, 1.95, 2.55, worn), (-1, .30, .72, patch)): k.box(m, s*1.80, y0, .84, s*1.858, y1, 1.18, .006, "patchs%d" % s)
        # the cockpit, off to the left
        cp = lambda x, y0, y1, c: [(.86-x+c, y0), (.86+x-c, y0), (.86+x, y0+c*1.7), (.86+x, y1-c*.7), (.86+x-c, y1), (.86-x+c, y1), (.86-x, y1-c*.7), (.86-x, y0+c*1.7)]
        plan(k, side, [(1.70, cp(.60, -3.05, -1.22, .22)), (1.86, cp(.60, -3.02, -1.22, .22)), (2.26, cp(.42, -2.42, -1.42, .12))], .025, "cockpit")
        plan(k, white, [(2.24, cp(.40, -2.40, -1.44, .11)), (2.29, cp(.37, -2.36, -1.48, .10))], .012, "cockroof")
        solid(k, glass, [[(.86-w, y, z) for w, y, z in ((.30, -2.955, 1.94), (-.30, -2.955, 1.94), (-.27, -2.475, 2.255), (.27, -2.475, 2.255))], [(.86-w, y+.05, z-.06) for w, y, z in ((.30, -2.955, 1.94), (-.30, -2.955, 1.94), (-.27, -2.475, 2.255), (.27, -2.475, 2.255))]], 0, "glass")
        for s in (-1, 1):
            q = [(.86+s*.612, -2.62, 1.90), (.86+s*.612, -2.05, 1.90), (.86+s*.455, -2.05, 2.21), (.86+s*.455, -2.36, 2.21)]
            solid(k, glass, [q, [(x-s*.05, y, z-.03) for x, y, z in q]], 0, "glass%d" % s)
        k.cyl(M("lamp", (236, 176, 70), .4), (.86, -1.62, 2.28), (.86, -1.62, 2.38), .07)
        # engines on their pylons
        for s in (-1, 1):
            k.box(dark, s*1.80, .95, .90, s*2.30, 1.85, 1.16, .03)
            pod(k, white, s*2.50, 1.08, [(.42, .27), (.72, .41), (2.02, .41), (2.20, .36)], 8, .02, "pod%d" % s); pod(k, black, s*2.50, 1.08, [(.405, .19), (.45, .19)], 8, 0, "intake%d" % s)
            pod(k, dark, s*2.50, 1.08, [(2.16, .33), (2.30, .35), (2.72, .25)], 16, .015, "nozzle%d" % s); pod(k, black, s*2.50, 1.08, [(2.70, .19), (2.735, .19)], 16, 0, "hot%d" % s)
            k.box(grey, s*2.42, 1.55, 1.44, s*2.58, 2.12, 1.505, .02)
        # the container, strapped to the bed: ribbed sides, steel corners, its doors at the back
        X, Y0, Y1, Z0, Z1 = 1.28, .06, 3.02, 1.40, 2.42
        if not open_: k.box(rust, -X, Y0, Z0, X, Y1, Z1, .025, "box")
        else:
            k.box(rust, -X, Y0, Z1-.09, X, Y1, Z1, .02, "box"); k.box(rust, -X+.01, Y0+.01, Z0, X-.01, Y0+.10, Z1-.02, 0, "box")
            for s in (-1, 1): k.box(rust, s*(X-.09), Y0+.01, Z0, s*(X-.004), Y1-.006, Z1-.02, 0, "box")
            k.box(black, -X+.085, 1.9, Z0, X-.085, 1.95, Z1-.085, 0, "inside"); k.box(black, -X+.085, 1.9, Z0-.01, X-.085, Y1-.02, Z0+.03, 0, "infloor")
        for i in range(8):
            y = Y0+.30+.335*i
            k.box(rib, -X+.10, y-.055, Z1-.02, X-.10, y+.055, Z1+.028, .012, "rib%d" % i)
            for s in (-1, 1): k.box(rib, s*(X-.02), y-.055, Z0+.10, s*(X+.028), y+.055, Z1-.10, .012, "ribs%d%d" % (s, i))
        for x in (-1, 1):
            for y in (Y0, Y1):
                for z in (Z0, Z1): k.box(grey, x*(X-.13), y-.03 if y == Y0 else y-.13, z-.02 if z == Z0 else z-.11, x*(X+.035), y+.13 if y == Y0 else y+.03, z+.11 if z == Z0 else z+.035, .012)
        for y in (.72, 2.06): k.box(dark, -X-.05, y-.05, Z1+.03, X+.05, y+.05, Z1+.065, .01, "strap%.1f" % y); [k.box(dark, s*(X+.025), y-.05, Z0, s*(X+.065), y+.05, Z1+.06, .01, "strap%.1f" % y) for s in (-1, 1)]
        steel = M("steel2", (138, 136, 130)); k.box(steel, .30, 1.12, Z1-.01, 1.08, 1.66, Z1+.04, .008, "cpatch1"); k.box(yellow, -.10, 2.30, Z1-.01, .52, 2.62, Z1+.036, .008, "cpatch2")
        k.box(steel, X-.02, 1.16, Z0+.30, X+.04, 1.62, Z1-.22, .008, "cpatch3"); k.box(yellow, -X-.036, .30, Z0+.14, -X+.02, .58, Z1-.40, .008, "cpatch4")
        def leaf(s, w0, w1, y):                              # one door, flat against the back
            k.box(rust, s*w0, y, Z0+.06, s*w1, y+.05, Z1-.05, .012, "leaf%d" % s)
            for f in (.30, .72): x = w0+(w1-w0)*f; k.cyl(grey, (s*x, y+.075, Z0+.10), (s*x, y+.075, Z1-.09), .024, "bolt%d%.1f" % (s, f), 12)
            k.box(yellow, s*(w0+.03), y+.045, Z0+.12, s*(w1-.03), y+.058, Z0+.22, .004, "tape%d" % s)
        if not open_:
            for s in (-1, 1): leaf(s, .015, X-.10, Y1)
            k.box(side, -1.10, 3.14, .66, 1.10, 3.27, 1.38, .03, "gate"); [k.box(grey, -.95, 3.265, z, .95, 3.285, z+.05, .004, "tread%.2f" % z) for z in (.80, .95, 1.10, 1.25)]
        else:
            for s in (-1, 1): leaf(s, X+.02, X*2-.12, Y1-.06) if False else None
            for s in (-1, 1):                                # the doors stand straight out behind
                k.box(rust, s*(X-.02), Y1, Z0+.06, s*(X+.035), Y1+.78, Z1-.05, .012, "leaf%d" % s); k.box(yellow, s*(X-.028), Y1+.05, Z0+.12, s*(X+.043), Y1+.74, Z0+.22, .004, "tape%d" % s)
                for f in (.25, .55): k.cyl(grey, (s*(X+.06), Y1+f, Z0+.10), (s*(X+.06), Y1+f, Z1-.09), .024, "bolt%d%.2f" % (s, f), 12)
            a, z0, y0, y1 = 1.02, 1.36, 3.12, 4.25
            solid(k, side, [[(-a, y0, z0), (a, y0, z0), (a, y1, .10), (-a, y1, .10)], [(-a, y0, z0-.10), (a, y0, z0-.10), (a, y1-.04, 0), (-a, y1-.04, 0)]], .012, "ramp")
            for i in range(7): f = (i+.7)/7.4; y, z = y0+(y1-y0)*f, z0+(.10-z0)*f; k.bar(grey, (-a+.12, y, z+.012), (a-.12, y, z+.012), .055, .03, "tread%d" % i)
        # the crane, folded back over the container
        cx = -1.02
        k.box(side, cx-.32, -1.42, 1.70, cx+.32, -.72, 1.86, .04); k.cyl(grey, (cx-.34, -1.07, 2.12), (cx+.34, -1.07, 2.12), .25)
        for s in (-1, 1): k.box(white, cx+s*.17, -1.30, 1.84, cx+s*.27, -.84, 2.40, .03)
        z = 2.72
        k.bar(white, (cx, -1.07, 2.30), (cx, -.45, z), .24, .22, "boom0"); k.bar(white, (cx, -.50, z), (cx, 1.35, z), .24, .20, "boom"); k.cyl(grey, (cx-.18, -.47, z), (cx+.18, -.47, z), .15); k.cyl(grey, (cx-.18, 1.36, z), (cx+.18, 1.36, z), .14)
        k.bar(dark, (cx, -.75, 2.42), (cx, .15, 2.60), .09, .09, "ram"); k.bar(side, (cx, 1.36, z), (cx, 1.62, 2.58), .16, .14, "wrist")
        for s in (-1, 1): k.bar(dark, (cx+s*.06, 1.62, 2.60), (cx+s*.15, 1.86, 2.52), .07, .08, "claw%d" % s)
    return make

if __name__ == "__main__":
    PX = int(sys.argv[1]) if len(sys.argv) > 1 else 1024; VIEWS = sys.argv[2].split(",") if len(sys.argv) > 2 else ("south", "east", "north", "west")
    os.makedirs("/tmp/med/raw", exist_ok=True); K.OUTLINE = .10
    for name, o in (("CLE_SalvagerCraft", False), ("CLE_SalvagerCraftOpen", True)):
        K.MACHINES[name] = craft(o); K.BIG[name] = (10.4, .20); out = "Textures/Things/Building/" + name; os.makedirs(out, exist_ok=True)
        for v in VIEWS: K.shoot(name, v, out, PX)
