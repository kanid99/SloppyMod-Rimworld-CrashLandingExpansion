"""The modelling kit these pictures share with SloppyMods Medical Solutions (its machines are in here too).
Fixed RimWorld camera, light and colours; only the model turns. Front = -Y, 1 unit = 1 cell.
Needs bpy, scipy and Slopkea Furniture's Source/Art3D/scene3d.py."""
import os
import sys, math
sys.path.insert(0, "/home/claude/sloppymod-rimworld-slopkeafurniture/Source/Art3D")
import bpy, bmesh
import numpy as np
from mathutils import Vector
from PIL import Image
from scipy import ndimage as nd
import scene3d as S
FRAME, UP = 3.2, .32
OUTLINE = .045                                       # of a cell: the black line round everything

def light(name, c, strength=1.0):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; nt.nodes.clear()
    e = nt.nodes.new("ShaderNodeEmission"); e.inputs[0].default_value = (*S.srgb(c), 1); e.inputs[1].default_value = strength
    w = nt.nodes.new("ShaderNodeOutputMaterial"); nt.links.new(e.outputs[0], w.inputs[0]); return m

wave = lambda p: .5 - .5*math.cos(2*math.pi*p)

# every patient lies on the same size of bed, the MRI's: pad .66 of a tile wide and long enough for a pawn (1.32), rim .80, pillow .44 x .26
PAD, RIM, PIL = .33, .40, .22

class Kit:
    def __init__(k, p=0.0, on=True, lock=0.0):
        k.lock = lock                        # door wheels: 0 to 1 while they are being turned shut
        k.p, k.on = p, on                    # where in its loop the machine is, and whether it is running
        k.Lamber, k.Lblue, k.Lgreen, k.Lred, k.Lwarm, k.Lwhite = [light("L%d" % i, c) for i, c in enumerate(((255, 176, 60), (96, 214, 255), (96, 236, 130), (255, 86, 70), (255, 214, 140), (255, 250, 226)))]
        M = lambda n, c, r=.7: S.mat(n, c, rough=r)
        k.white, k.shell, k.panel = M("white", (226, 225, 223)), M("shell", (216, 215, 213)), M("panel", (196, 197, 196))
        k.mid, k.dark, k.skirt = M("mid", (160, 160, 158)), M("dark", (92, 92, 92)), M("skirt", (128, 136, 137))
        k.black, k.amber, k.blue = M("screen", (30, 30, 30)), M("amber", (224, 150, 40)), M("blue", (110, 185, 215))
        k.cream, k.red, k.hose = M("cream", (222, 212, 190), .9), M("red", (176, 62, 58)), M("hose", (176, 176, 174))
        k.cable, k.lamp, k.glass, k.seam = M("cable", (70, 70, 72)), M("lamp", (250, 244, 214)), M("glass", (150, 190, 212), .3), M("seam", (180, 181, 180))
        k.P = []; k.n = 0
    def add(k, o, g=None):
        if g is None: k.n += 1; g = "p%d" % k.n
        o["grp"] = g; k.P.append(o); return o
    def box(k, m, x0, y0, z0, x1, y1, z1, b=.03, g=None): return k.add(S.box("b", min(x0, x1), min(y0, y1), z0, max(x0, x1), max(y0, y1), z1, m, bevel=b), g)
    def cyl(k, m, a, b, r, g=None, v=48):
        o = S.cylinder("c", a, b, r, m, v); o.data.set_sharp_from_angle(angle=math.radians(40))
        q = o.modifiers.new("bev", "BEVEL"); q.width = min(.012, r*.2); q.segments = 2; q.limit_method = "ANGLE"; q.angle_limit = math.radians(50)
        return k.add(o, g)
    def rod(k, m, pts, r, g=None): return k.add(S.curve_path("r", pts, r, m), g)
    def bead(k, m, pts, s0, s1, r, g):
        """The stretch s0..s1 of the same smooth rod."""
        from scipy.interpolate import BSpline
        P = np.array(pts, float); d = min(3, len(P)-1); n = len(P)-d; kn = np.r_[[0]*d, np.linspace(0, 1, n+1), [1]*d]; b = BSpline(kn, P, d)
        q = b(np.linspace(max(s0, 0), min(s1, 1), 7)); return k.rod(m, [tuple(v) for v in q], r, g)
    def lite(k, m, a, b, r, g="lit_lamp"): return k.cyl(m if k.on else k.dark, a, b, r, g, 24)
    def ring(k, m, c, R, r, rot=(0, 0, 0), g=None): return k.add(S.torus("t", c, R, r, m, rot), g)
    def prism(k, m, x0, x1, prof, b=.03, g=None):
        """A side profile of (y, z), run from x0 to x1."""
        bm = bmesh.new(); A = [bm.verts.new((x0, y, z)) for y, z in prof]; B = [bm.verts.new((x1, y, z)) for y, z in prof]
        bm.faces.new(A); bm.faces.new(B[::-1])
        for i in range(len(prof)): j = (i+1) % len(prof); bm.faces.new((A[j], A[i], B[i], B[j]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces); me = bpy.data.meshes.new("prism"); bm.to_mesh(me); bm.free(); me.materials.append(m)
        for f in me.polygons: f.use_smooth = True
        o = bpy.data.objects.new("prism", me); q = o.modifiers.new("bev", "BEVEL"); q.width = b; q.segments = 3; q.limit_method = "ANGLE"; q.angle_limit = math.radians(20)
        return k.add(S._link(o), g)
    def bar(k, m, a, b, w, h, g=None):
        """A squared beam between two joints."""
        a, b = Vector(a), Vector(b); d = b-a; o = S.box("bar", -w/2, -h/2, 0, w/2, h/2, d.length, m, bevel=min(w, h)*.22)
        o.rotation_mode = "QUATERNION"; o.rotation_quaternion = d.to_track_quat("Z", "Y"); o.location = a; return k.add(o, g)
    def plinth(k, x, y0, y1): k.box(k.skirt, -x, y0, 0, x, y1, .12, .02)

class Slope:
    """Work on a sloping panel: u across, v up the slope, w out of it. tilt 0 lies flat, 90 stands up facing the front."""
    def __init__(s, k, x, y, z, tilt): s.k, s.o, s.t = k, Vector((x, y, z)), math.radians(tilt)
    def at(s, u, v, w=0): c, n = math.cos(s.t), math.sin(s.t); return tuple(s.o + Vector((u, v*c - w*n, v*n + w*c)))
    def box(s, m, u0, v0, w0, u1, v1, w1, b=.01, g=None):
        o = s.k.box(m, u0, v0, w0, u1, v1, w1, b, g); o.rotation_euler = (s.t, 0, 0); o.location = s.o; return o
    def disc(s, m, u, v, w0, w1, r, g=None): return s.k.cyl(m, s.at(u, v, w0), s.at(u, v, w1), r, g)
    def ring(s, m, u, v, w, R, r, g=None): return s.k.ring(m, s.at(u, v, w), R, r, (s.t, 0, 0), g)
    def screen(s, w, h, ink, mode="bars"):
        k = s.k; s.box(k.mid, -w/2-.03, -h/2-.03, -.02, w/2+.03, h/2+.03, .014, .012); s.box(k.black, -w/2, -h/2, 0, w/2, h/2, .02, .004, "scr")
        if not k.on: return
        L = {id(k.amber): k.Lamber, id(k.blue): k.Lblue}.get(id(ink), ink); p = k.p; g = "lit_scr"; t = max(.018, h*.085)
        if mode == "ecg":
            def y(x):
                q = (x - p) % 1.0
                return .34*math.exp(-((q-.5)/.045)**2) - .20*math.exp(-((q-.60)/.05)**2) + .07*math.exp(-((q-.30)/.07)**2)
            X = np.linspace(-.44, .44, 23)
            for a, b in zip(X, X[1:]): k.bar(L, s.at(a*w, h*y(a+.5), .026), s.at(b*w, h*y(b+.5), .026), t, .012, g)
        elif mode == "charge":
            n = int(round(min(p/.6, 1)*6))
            for i in range(6): 
                if i < n: s.box(L if n < 6 else k.Lred, w*(-.42+.145*i), -h*.12, .01, w*(-.42+.145*i+.11), h*.26, .028, 0, g)
            s.box(L, -w*.42, -h*.36, .01, w*(-.42+.84*(p if p < .6 else 1)), -h*.27, .028, 0, g)
        else:
            for i in range(3):
                l = .30+.50*(.5+.5*math.sin(2*math.pi*(p*(1+i % 2)+i*.37))); v = h*(.27-.25*i); s.box(L, -w*.42, v-t/2, .01, w*(-.42+l*.84), v+t/2, .028, 0, g)
            if (p*4) % 1 < .5: s.disc(L, w*.36, -h*.34, .01, .028, t*.6, g)

def life_support(k):
    k.plinth(.95, -.45, .46)
    k.box(k.shell, -.97, -.47, .10, .97, .47, .42, .035)
    # left: the control cabinet, its screen on a sloping face
    k.prism(k.white, -.97, -.36, [(.47, .40), (.47, 1.0), (.10, 1.0), (-.16, .62), (-.16, .40)], .035)
    Slope(k, -.665, -.03, .81, 55.6).screen(.36, .24, k.amber, "ecg")
    k.cyl(k.panel, (-.66, -.31, .42), (-.66, -.31, .50), .10); k.lite(k.Lblue if (k.p*2) % 1 < .5 else k.blue, (-.66, -.31, .49), (-.66, -.31, .525), .065); c = wave(k.p)*k.on
    # middle: the breathing bellows, lying under an arch
    k.box(k.panel, -.32, .20, .40, .36, .42, .62, .03)
    k.cyl(k.white, (.02, .20, .56), (.02, .455, .56), .325)
    for i in range(6): y = .16-.085*i*(1-.44*c); k.ring(k.cream, (.02, y, .56), .205, .052, (math.pi/2, 0, 0), "mv_bellows")
    k.cyl(k.cream, (.02, -.30+.18*c, .56), (.02, .18, .56), .20, "mv_bellows")
    k.cyl(k.panel, (.02, -.41+.185*c, .56), (.02, -.31+.185*c, .56), .27, "mv_cap")
    k.box(k.mid, -.16, -.44, .40, .20, .15, .45, .02)
    # right: the ports and the patient's hoses
    k.box(k.white, .40, .10, .40, .97, .47, .92, .035)
    for x in (.54, .82): k.cyl(k.mid, (x, .05, .74), (x, .12, .74), .072)
    k.rod(k.hose, [(.54, .08, .74), (.54, -.02, .74), (.54, -.10, .62), (.54, -.16, .47), (.55, -.34, .465), (.68, -.42, .465), (.81, -.34, .465), (.82, -.16, .47), (.82, -.10, .62), (.82, -.02, .74), (.82, .08, .74)], .045)

def dialysis(k):
    k.plinth(.44, -.45, .46)
    k.box(k.shell, -.47, -.47, .10, .47, .47, .52, .035)
    k.box(k.white, -.47, .12, .50, .47, .47, .92, .035)
    k.prism(k.white, -.43, .10, [(.47, .90), (.47, 1.22), (.24, 1.22), (.04, .92), (.04, .88)], .03)
    Slope(k, -.165, .13, 1.07, 56).screen(.36, .22, k.blue, "bars")
    # the blood pump, turning on the front deck
    k.cyl(k.panel, (-.22, -.19, .51), (-.22, -.19, .57), .19)
    k.cyl(k.mid, (-.22, -.19, .57), (-.22, -.19, .60), .13, "mv_rotor"); q = 2*math.pi*k.p+.46; u, w = .115*math.cos(q), .115*math.sin(q)
    k.bar(k.white, (-.22-u, -.19-w, .625), (-.22+u, -.19+w, .625), .055, .05, "mv_rotor2")
    for e in (-1, 1): k.cyl(k.dark, (-.22+e*u, -.19+e*w, .60), (-.22+e*u, -.19+e*w, .665), .036, "mv_roller", 20)
    # the filter and the lines
    k.cyl(k.white, (.25, .03, .52), (.25, .03, .60), .10); k.cyl(k.cream, (.25, .03, .60), (.25, .03, .96), .075); k.cyl(k.white, (.25, .03, .96), (.25, .03, 1.05), .10)
    lines = []
    lines.append([(-.06, -.16, .57), (.02, -.17, .56), (.05, -.30, .555), (.16, -.38, .555), (.28, -.33, .555), (.30, -.18, .56), (.27, -.08, .57), (.26, -.04, .60)])
    lines.append([(.25, .06, 1.03), (.30, .10, 1.12), (.42, .08, 1.12), (.50, .02, .98), (.51, -.06, .70), (.51, -.14, .40), (.50, -.22, .30), (.45, -.24, .30)])
    for pts in lines:
        k.rod(k.red, pts, .030)
        if k.on:
            for i in range(4): a = (i+k.p)/4*.94+.02; k.bead(k.Lred, pts, a, a+.085, .033, "lit_blood")

def surgical_robot(k):
    k.plinth(.95, -.45, .46)
    k.box(k.shell, -.97, -.47, .10, .97, .47, .42, .035)
    cx = -.24
    k.box(k.panel, cx-.27, -.10, .40, cx+.27, .36, .56, .03)
    k.box(k.white, cx-.19, .0, .54, cx+.19, .32, 1.30, .05)
    w = 2*math.pi*k.p; go = 1.0 if k.on else 0.0
    for s in (-1, 1):                                    # two arms working at the sides
        f = w + (0 if s < 0 else 2.2)
        a = (cx+s*.19, .16, 1.10); b = (cx+s*(.56-.05*go*math.sin(f)), .06-.05*go*math.cos(f), .98+.05*go*math.sin(f)); c = (cx+s*(.36-.10*go*math.sin(f+.6)), -.26+.07*go*math.cos(2*f), .66-.05*go*math.sin(f+.4))
        g = "mv_arm%s" % ("L" if s < 0 else "R")
        k.bar(k.white, a, b, .13, .13, g+"1"); k.bar(k.shell, b, c, .11, .11, g+"2")
        for i, (p, r) in enumerate(((a, .10), (b, .095), (c, .07))): k.cyl(k.mid, (p[0], p[1], p[2]-.075), (p[0], p[1], p[2]+.085), r, g+"j%d" % i)
        k.cyl(k.dark, c, (c[0]-s*.03, c[1]-.10, c[2]-.16), .022, g+"t")
    d = .07*go*math.sin(2*w); e = .06*go*math.cos(w)
    k.bar(k.white, (cx, -.02, 1.02), (cx+e*.5, -.22, .88+d*.4), .15, .13, "mv_arm3"); k.cyl(k.mid, (cx+e*.5, -.22, .92+d*.4), (cx+e, -.27, .72+d), .055, "mv_arm3b"); k.cyl(k.dark, (cx+e, -.27, .72+d), (cx+e, -.29, .54+d), .020, "mv_arm3t")
    if k.on: k.add(S.ellipsoid("tip", (cx+e, -.29, .53+d), (.035, .035, .035), k.Lblue), "lit_tip")
    # the lamp on its own arm, turned out to the room
    k.bar(k.panel, (cx+.17, .24, 1.18), (.42, .34, 1.22), .075, .075, "mv_lampa"); k.bar(k.panel, (.42, .34, 1.22), (.66, .14, 1.02), .075, .075, "mv_lampb")
    k.cyl(k.mid, (.42, .34, 1.15), (.42, .34, 1.29), .065, "mv_lampj")
    s = Slope(k, .68, .02, .98, 38); s.disc(k.shell, 0, 0, -.09, .0, .23, "mv_lamp"); s.disc(k.Lwhite if k.on else k.lamp, 0, 0, -.01, .012, .175, "lit_big")
    Slope(k, .66, -.31, .43, 0).screen(.30, .15, k.amber)

def defibrillator(k):
    for x in (-.34, .34):
        for y in (-.34, .32): k.cyl(k.dark, (x-.03, y, .06), (x+.03, y, .06), .06)
    k.box(k.shell, -.41, -.38, .11, .41, .40, .62, .03)
    for z in (.17, .39):
        k.box(k.white, -.36, -.405, z, .36, -.36, z+.18, .012); k.box(k.mid, -.12, -.43, z+.10, .12, -.40, z+.135, .008)
    k.box(k.white, -.47, -.46, .60, .47, .46, .72, .035)
    k.prism(k.white, -.43, .06, [(.42, .70), (.42, 1.10), (.20, 1.10), (-.06, .80), (-.06, .70)], .03)
    Slope(k, -.185, .07, .95, 49).screen(.32, .22, k.amber, "charge"); up = .13*math.sin(math.pi*min(max((k.p-.64)/.30, 0), 1))*k.on
    for i, x in enumerate((.185, .375)):                 # the paddles in their holders
        s = Slope(k, x, .10, .80, 35); h = up; s.box(k.mid, -.085, -.16, -.10, .085, .19, .02, .02); s.box(k.white, -.06, -.11, .01+h, .06, .15, .07+h, .02, "mv_pad%d" % i); s.box(k.panel, -.035, -.04, .06+h, .035, .10, .13+h, .015, "mv_grip%d" % i)
    k.rod(k.cable, [(.185, -.02, .80+up), (.18, -.12, .78+up*.6), (.17, -.24, .745), (.20, -.36, .745), (.28, -.40, .745), (.36, -.36, .745), (.385, -.24, .745), (.38, -.12, .78+up*.6), (.375, -.02, .80+up)], .026)
    k.lite(k.Lred if k.p > .58 else k.Lamber, (-.05, -.30, .715), (-.05, -.30, .745), .05)

def sterilizer(k):
    k.plinth(.95, -.45, .46)
    k.prism(k.shell, -.97, .97, [(.47, .10), (.47, 1.0), (.06, 1.0), (-.47, .46), (-.47, .10)], .04)
    t = math.degrees(math.atan2(.54, .53)); f = Slope(k, 0, -.205, .73, t)
    for i, u in enumerate((-.50, .20)):                  # two pressure doors with wheels
        f.disc(k.panel, u, -.0, -.02, .03, .305); f.disc(k.white, u, -.0, .02, .075, .25, "mv_door%d" % i)
        for a in range(3):
            q = math.radians(90+120*a+(120*k.lock*(1 if i else -1))); k.bar(k.mid, f.at(u, 0, .125), f.at(u+.14*math.cos(q), .14*math.sin(q), .125), .034, .034, "mv_wheel%d" % i)
        f.ring(k.mid, u, 0, .125, .15, .026, "mv_wheel%d" % i); f.disc(k.mid, u, 0, .06, .15, .045, "mv_hub%d" % i)
        f.box(k.mid, u-.335, -.07, .0, u-.24, .07, .06, .015); f.disc(k.Lamber if k.on else k.dark, u, .345, .0, .025, .036, "lit_lamp")
    nq = math.radians(200 if not k.on else 60+22*math.sin(2*math.pi*k.p)); f.disc(k.mid, .74, .16, -.01, .03, .115); f.disc(k.white, .74, .16, .02, .036, .09); k.bar(k.red, f.at(.74, .16, .045), f.at(.74+.075*math.cos(nq), .16+.075*math.sin(nq), .045), .016, .012, "mv_needle")
    Slope(k, *f.at(.74, -.11, 0), t).screen(.24, .13, k.amber)
    # wrapped, sterile packs on top
    for x0, x1 in ((-.80, -.42), (-.36, .02)): k.box(k.cream, x0, .16, .99, x1, .40, 1.08, .03); k.box(k.blue, (x0+x1)/2-.03, .155, 1.0, (x0+x1)/2+.03, .405, 1.088, .01)

def incubator(k):
    k.plinth(.38, -.38, .40)
    k.box(k.shell, -.42, -.42, .10, .42, .43, .50, .035)
    k.box(k.white, -.47, -.47, .48, .47, .47, .62, .035)
    k.box(k.cream, -.34, -.24, .61, .34, .33, .68, .03)
    k.box(k.white, -.20, .17, .67, .20, .31, .71, .03)
    s = Slope(k, 0, -.425, .305, 90); s.screen(.34, .15, k.amber, "ecg")
    k.box(k.Lwarm if k.on else k.panel, -.30, .355, .74, .30, .39, .80, .01, "lit_warm")
    # the dome: its own layer, drawn over whoever is inside
    k.prism(k.glass, -.42, .42, [(.41, .62), (.41, .98), (.26, 1.10), (-.12, 1.10), (-.34, .82), (-.38, .62)], .06, "dome")
    f = Slope(k, 0, -.235, .955, 52)
    for u in (-.19, .19): f.ring(k.white, u, -.02, .02, .105, .026, "dome_port")

def radiotherapy(k):
    # the shielded housing behind
    k.prism(k.shell, -1.22, 1.22, [(1.40, 0), (1.40, 1.35), (.62, 1.35), (.62, 0)], .06)
    k.box(k.white, -.92, .52, .0, .92, 1.44, 1.72, .10)
    k.box(k.panel, -1.0, -.06, 0, 1.0, .60, .34, .04)
    k.cyl(k.dark, (0, .47, 1.10), (0, .54, 1.10), .80)
    first = len(k.P)
    # the gantry ring, and the beam head it carries round the patient
    for y0, y1, R, m in ((.08, .46, 1.10, k.white),):
        o = tube(k, m, y0, y1, 1.10, R, .82, "mv_ring")
    for a in (52, -52, 118, -118):
        q = math.radians(a); k.bar(k.panel, (1.09*math.sin(q), .02, 1.10+1.09*math.cos(q)), (1.09*math.sin(q), .50, 1.10+1.09*math.cos(q)), .26, .12, "mv_block%d" % a)
    k.box(k.panel, -.30, -.06, 1.66, .30, .50, 2.12, .06, "mv_head"); k.cyl(k.white, (0, .20, 1.44), (0, .20, 1.72), .25, "mv_head2")
    f = Slope(k, 0, -.13, 1.62, 48); f.disc(k.white, 0, 0, -.16, .02, .29, "mv_head3"); f.disc(k.Lblue if k.on else k.blue, 0, 0, .0, .035, .215, "lit_beam" if k.on else "mv_beam"); f.disc(k.dark, 0, 0, .01, .045, .145, "mv_beam2")
    if k.on:                                             # swings from side to side about the patient
        from mathutils import Matrix
        T = Matrix.Translation((0, 0, 1.10)) @ Matrix.Rotation(math.radians(-72+144*k.p), 4, "Y") @ Matrix.Translation((0, 0, -1.10)); bpy.context.view_layer.update()
        for o in k.P[first:]: o.rotation_mode = "QUATERNION"; o.matrix_world = T @ o.matrix_world.copy()
    k.box(k.Lblue if k.on else k.dark, -.55, .505, 1.60, .55, .525, 1.64, .004, "lit_lamp")
    # the patient's table
    k.box(k.mid, -.24, -1.18, 0, .24, .10, .62, .04); k.box(k.skirt, -.34, -1.30, 0, .34, -.10, .12, .03)
    k.box(k.white, -.40, -1.44, .60, .40, .42, .74, .045, "table"); k.box(k.panel, -PAD, -1.37, .73, PAD, .36, .80, .035, "mat"); k.box(k.white, -PIL, -.12, .79, PIL, .14, .87, .035, "pillow")
    # the back: a service door, vents and a running light
    k.box(k.shell, -.62, 1.42, .22, .30, 1.465, 1.02, .02, "door"); k.box(k.mid, .16, 1.46, .55, .22, 1.49, .75, .01, "door_h")
    for i in range(4): k.box(k.dark, -.62, 1.43, 1.16+.09*i, .30, 1.458, 1.205+.09*i, .006, "vent%d" % i)
    k.box(k.Lblue if k.on else k.dark, .46, 1.43, .30, .54, 1.443, 1.46, .004, "lit_back")

def tube(k, m, y0, y1, cz, R, r0, g, seg=96):
    """A thick ring round the y axis."""
    b = .04; prof = [(R-b, y0), (R, y0+b), (R, y1-b), (R-b, y1), (r0+b, y1), (r0, y1-b), (r0, y0+b), (r0+b, y0)]
    bm = bmesh.new(); V = [[bm.verts.new((q*math.sin(2*math.pi*i/seg), y, cz+q*math.cos(2*math.pi*i/seg))) for i in range(seg)] for q, y in prof]
    for a, c in zip(V, V[1:]+V[:1]):
        for i in range(seg): bm.faces.new((a[i], a[(i+1) % seg], c[(i+1) % seg], c[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); me = bpy.data.meshes.new("tube"); bm.to_mesh(me); bm.free(); me.materials.append(m)
    for f in me.polygons: f.use_smooth = True
    me.set_sharp_from_angle(angle=math.radians(35)); return k.add(S._link(bpy.data.objects.new("tube", me)), g)

def hyperbaric(k):
    cz = .82
    for y in (-1.10, .0, 1.05): k.box(k.mid, -.66, y-.10, 0, .66, y+.10, .60, .03)
    k.cyl(k.shell, (0, -1.24, cz), (0, 1.30, cz), .72, None, 96)
    for y0, y1 in ((-1.30, -1.08), (1.12, 1.34)): k.cyl(k.white, (0, y0, cz), (0, y1, cz), .80, None, 96)
    for y in (-.96, 1.03): k.cyl(k.panel, (0, y-.03, cz), (0, y+.03, cz), .745, None, 96)
    # the hatch, leaning back a little so its wheel shows
    k.cyl(k.panel, (0, -1.36, cz), (0, -1.29, cz), .66, "mv_hatch", 96)
    for a in range(3): q = math.radians(90+120*a+120*k.lock); k.bar(k.mid, (0, -1.41, cz), (.26*math.cos(q), -1.41, cz+.26*math.sin(q)), .06, .05, "mv_hwheel")
    k.ring(k.mid, (0, -1.41, cz), .28, .045, (math.pi/2, 0, 0), "mv_hwheel"); k.cyl(k.mid, (0, -1.46, cz), (0, -1.36, cz), .08, "mv_hhub")
    # the window in the roof, with the bed under it
    k.box(k.white, -.50, -.90, 1.30, .50, .97, 1.60, .06); k.box(k.dark, -.41, -.77, 1.40, .41, .88, 1.605, .012)
    k.box(k.cream, -PAD, -.74, 1.56, PAD, .85, 1.625, .012); k.box(k.white, -PIL, .53, 1.60, PIL, .79, 1.65, .02)
    for x in (-.375, .375): k.box(k.Lblue if k.on else k.mid, x-.022, -.74, 1.60, x+.022, .85, 1.635, .004, "lit_strip")
    for i in range(3): k.lite(k.Lblue if k.on and int(k.p*3+1e-6) == i else k.dark, (-.20+.2*i, -.835, 1.59), (-.20+.2*i, -.835, 1.62), .032)
    k.box(k.glass, -.415, -.775, 1.655, .415, .885, 1.68, .01, "dome")
    # gas lines
    for y in (.62, -.34): k.cyl(k.panel, (.66, y, .92), (.78, y, .92), .10)
    k.rod(k.hose, [(.72, .62, .92), (.86, .62, .92), (.90, .60, .90), (.90, .50, .86), (.90, -.30, .86), (.90, -.90, .86), (.90, -1.0, .78), (.90, -1.0, .10)], .062)
    k.rod(k.hose, [(.72, -.34, .92), (.82, -.34, .92), (.90, -.36, .88)], .055)
    for y in (.20, -.62): k.cyl(k.mid, (.90, y-.05, .86), (.90, y+.05, .86), .09)

M2 = lambda k: S.mat("tread", (122, 122, 122), rough=.8)

def rehab(k):
    # the walking track
    k.box(k.shell, -.97, -1.45, .0, .43, 1.45, .17, .05); k.box(k.dark, -.63, -1.40, .10, .09, 1.18, .185, .02, "belt")
    k.box(k.white, -.72, 1.12, .10, .18, 1.44, .30, .04)
    for x in (-.80, .26):
        for y in (-1.15, .0, 1.10): k.cyl(k.mid, (x, y, .14), (x, y, .80), .042); k.cyl(k.panel, (x, y, .16), (x, y, .21), .085)
        k.rod(k.hose, [(x, -1.30, .72), (x, -1.26, .80), (x, -1.10, .82), (x, 0, .82), (x, 1.0, .82), (x, 1.22, .82)], .055)
    k.cyl(k.mid, (-.27, 1.28, .25), (-.27, 1.28, .98), .05)
    k.box(k.white, -.52, 1.20, .92, -.02, 1.36, 1.24, .03); Slope(k, -.27, 1.18, 1.10, 62).screen(.40, .24, k.amber)
    tread = M2(k)
    for i in range(13): y = -1.38+.2*((i-k.p) % 13)*.98; k.box(tread, -.60, y, .184, .06, min(y+.05, 1.17), .192, 0, "belt")
    # weights
    k.prism(k.panel, .70, .80, [(-.70, 0), (-.70, .20), (.92, .52), (.92, 0)], .02); k.box(k.shell, .56, -.80, 0, .94, -.62, .10, .02); k.box(k.shell, .56, .84, 0, .94, 1.02, .10, .02)
    for i in range(4):
        y = -.50+.40*i; z = .30+.079*i; g = "bell%d" % i; k.cyl(k.mid, (.62, y, z), (.88, y, z), .035, g)
        for x in (.56, .84): k.cyl(k.dark, (x, y, z), (x+.11, y, z), .125, g+"%.2f" % x, 6)

def vaccine_lab(k):
    k.box(k.skirt, -1.44, -.88, 0, 1.44, .94, .10, .02)
    k.box(k.shell, -1.46, -.86, .08, 1.46, .95, .70, .03); k.box(k.white, -.74, -.96, .68, 1.47, .96, .79, .035)
    for x0, x1 in ((-.62, -.20), (-.16, .26)): k.box(k.white, x0, -.885, .16, x1, -.85, .62, .012); k.box(k.mid, (x1-.07 if x0 < -.5 else x0+.04), -.905, .30, (x1-.04 if x0 < -.5 else x0+.07), -.88, .50, .006)
    for z in (.16, .40): k.box(k.white, .36, -.885, z, 1.36, -.85, z+.21, .012); k.box(k.mid, .72, -.905, z+.11, 1.00, -.88, z+.145, .006)
    # the cold cabinet, its glass door sloping back
    k.prism(k.white, -1.47, -.72, [(.96, .08), (.96, 1.52), (.05, 1.52), (-.92, .52), (-.92, .08)], .04)
    t = math.degrees(math.atan2(1.0, .97)); f = Slope(k, -1.095, -.435, 1.02, t)
    f.box(k.mid, -.31, -.56, -.02, .31, .56, .02, .02); f.box(k.glass, -.26, -.51, .0, .26, .51, .03, .01); f.box(k.Lblue if k.on else k.panel, -.24, .455, .01, .24, .485, .04, .004, "lit_lamp")
    for v in (-.18, .16): f.box(k.panel, -.26, v-.014, .01, .26, v+.014, .036, 0)
    for i in range(6): f.box(k.amber if i % 3 else k.cream, -.20+.075*i, -.16+.34*(i % 2), .01, -.155+.075*i, -.04+.34*(i % 2), .038, .004)
    f.box(k.panel, .325, -.20, .0, .355, .20, .05, .01)
    # microscope
    mx, my = -.18, .16
    k.box(k.white, mx-0.246, my-0.348, 0.780, mx+0.246, my+0.290, 0.901, .03); k.box(k.panel, mx-0.087, my+0.087, 0.888, mx+0.087, my+0.275, 1.428, .025)
    k.box(k.dark, mx-0.217, my-0.290, 1.036, mx+0.217, my+0.072, 1.104, .01); k.cyl(k.mid, (mx, my-0.102, 1.131), (mx, my-0.102, 1.347), 0.051); k.box(k.white, mx-0.109, my-0.203, 1.320, mx+0.109, my+0.290, 1.496, .03)
    k.cyl(k.dark, (mx, my-0.116, 1.455), (mx, my-0.392, 1.752), 0.075); k.cyl(k.mid, (mx+0.087, my+0.174, 1.077), (mx+0.174, my+0.174, 1.077), 0.072)
    k.lite(k.Lwarm, (mx, my-.10, 1.03), (mx, my-.10, 1.055), .05)
    # centrifuge
    k.cyl(k.white, (.95, .42, .78), (.95, .42, 1.02), .33); k.cyl(k.panel, (.95, .42, 1.01), (.95, .42, 1.06), .26, "mv_lid")
    for i in range(4): q = math.radians(90*i+90*k.p); k.cyl(k.dark, (.95+.165*math.cos(q), .42+.165*math.sin(q), 1.05), (.95+.165*math.cos(q), .42+.165*math.sin(q), 1.072), .05, "mv_hole%d" % i, 20)
    k.cyl(k.mid, (.95, .42, 1.05), (.95, .42, 1.10), .06, "mv_knob")
    Slope(k, .95, .02, .84, 40).screen(.26, .12, k.blue)
    # vials
    k.box(k.panel, .30, -.66, .78, .92, -.42, .86, .015)
    for i in range(5): x = .38+.115*i; k.cyl(k.Lamber if k.on and int(k.p*5) == i else k.amber, (x, -.54, .84), (x, -.54, 1.00), .042, "lit_vial" if k.on and int(k.p*5) == i else "vial%d" % i, 20); k.cyl(k.dark, (x, -.54, 1.00), (x, -.54, 1.05), .044, "cap%d" % i, 20)
    k.box(k.cream, 1.08, -.72, .785, 1.36, -.36, .80, .006)

BIG = {"radiotherapy": (5.0, .55), "hyperbaric": (4.4, .45), "rehab": (4.4, .40), "vaccine_lab": (4.4, .42)}      # their own frames
def bed(k):
    """Only for the preview: a plain bed with somebody in it."""
    k.box(k.mid, -.44, -.94, 0, .44, .94, .30, .03); k.box(k.shell, -.47, .86, 0, .47, .97, .74, .04); k.box(k.shell, -.47, -.97, 0, .47, -.88, .46, .04)
    k.box(k.white, -.42, -.88, .28, .42, .88, .44, .05, "bmat"); k.box(k.panel, -.24, .50, .42, .24, .80, .52, .05, "bpil")
    if k.on: k.box(S.mat("blanket", (112, 146, 158), rough=.9), -.44, -.90, .30, .44, .22, .58, .07, "blanket"); k.box(k.white, -.445, .16, .30, .445, .32, .59, .07, "fold")

MACHINES = {"bed": bed, "radiotherapy": radiotherapy, "hyperbaric": hyperbaric, "rehab": rehab, "vaccine_lab": vaccine_lab, "life_support": life_support, "dialysis": dialysis, "surgical_robot": surgical_robot, "defibrillator": defibrillator, "sterilizer": sterilizer, "incubator": incubator}

def layer(sc, parts, on, name, PX, H, samples=40, pos=False):
    """Draw some of the parts: colour, silhouette, line work, the name of the part at each pixel (and where it is)."""
    for o in parts: o.hide_render = not on(o)
    sc.render.image_settings.file_format = "PNG"; sc.render.image_settings.color_depth = "8"
    sc.view_settings.view_transform = "Standard"; sc.cycles.samples = samples; sc.cycles.use_denoising = True; sc.render.filter_size = 1.2; sc.render.dither_intensity = 1
    f = "/tmp/med/raw/%s%d.png" % (name, os.getpid()); sc.render.filepath = f; bpy.ops.render.render(write_still=True)
    im = np.asarray(Image.open(f).convert("RGBA").resize((PX, PX), Image.LANCZOS)).astype(np.float32)
    groups = sorted({o["grp"] for o in parts}); keep = {o.name: list(o.data.materials) for o in parts}
    def flat(make):
        for o in parts:
            m = bpy.data.materials.new("id"); m.use_nodes = True; nt = m.node_tree; nt.nodes.clear()
            e = nt.nodes.new("ShaderNodeEmission"); w = nt.nodes.new("ShaderNodeOutputMaterial"); nt.links.new(e.outputs[0], w.inputs[0]); make(nt, e, o)
            o.data.materials.clear(); o.data.materials.append(m)
    sc.view_settings.view_transform = "Raw"; sc.cycles.samples = 1; sc.cycles.use_denoising = False; sc.render.filter_size = .01; sc.render.dither_intensity = 0
    P = None
    if pos:
        def where(nt, e, o):
            g = nt.nodes.new("ShaderNodeNewGeometry"); a = nt.nodes.new("ShaderNodeVectorMath"); a.inputs[1].default_value = (5, 5, 5); nt.links.new(g.outputs["Position"], a.inputs[0]); nt.links.new(a.outputs[0], e.inputs[0])
        flat(where); sc.render.image_settings.file_format = "OPEN_EXR"; sc.render.image_settings.color_depth = "32"; g = f[:-4]+".exr"; sc.render.filepath = g; bpy.ops.render.render(write_still=True)
        i = bpy.data.images.load(g, check_existing=False); i.colorspace_settings.name = "Non-Color"; a = np.empty(PX*H*4, np.float32); i.pixels.foreach_get(a); bpy.data.images.remove(i)
        P = a.reshape(H, PX, 4)[::-1][(np.arange(PX)*H/PX).astype(int)][..., :3] - 5
        sc.render.image_settings.file_format = "PNG"; sc.render.image_settings.color_depth = "8"
    for o in parts:
        if not o["grp"]: o.hide_render = True
    flat(lambda nt, e, o: e.inputs[0].__setattr__("default_value", (0, (groups.index(o["grp"])+1)/255, 0, 1)))
    g = f[:-4]+"_id.png"; sc.render.filepath = g; bpy.ops.render.render(write_still=True)
    ids = np.asarray(Image.open(g).convert("RGBA").resize((PX, PX), Image.NEAREST)).astype(np.int32)
    for o in parts:
        o.data.materials.clear()
        for m in keep[o.name]: o.data.materials.append(m)
    key, sil = ids[..., 1], nd.binary_opening(ids[..., 3] > 127, iterations=1); cell = PX/FRAME
    names = np.array([""]+groups)[np.minimum(key, len(groups))]
    same = {"lit_scr": "scr", "lit_strip": "strip"}; ek = np.array([0]+[1+groups.index(same[g]) if same.get(g) in groups else i+1 for i, g in enumerate(groups)])[np.minimum(key, len(groups))]
    edge = (nd.maximum_filter(ek, 3) != nd.minimum_filter(ek, 3)) & sil
    line = np.clip(cell*.0095 - nd.distance_transform_edt(~edge) + .5, 0, 1)[..., None]*.45
    lit = np.char.startswith(names.astype(str), "lit_") & sil
    line = np.where(nd.binary_dilation(names == "lit_scr", iterations=1)[..., None], 0, line)
    return im[..., :3]*(1-line) + 74*line, sil, line[..., 0]/.45, lit, P

def stage(name, view, p=0.0, on=True, lock=0.0):
    """Set the scene: the machine at one point of its loop, turned to one side."""
    global FRAME, UP
    FRAME, UP = BIG.get(name, (3.2, .32))
    sc = S.reset(); bpy.data.lights["sun"].energy = 1.15; k = Kit(p, on, lock); MACHINES[name](k); bpy.context.view_layer.update(); S.face(S.group(k.P), view)
    t = math.radians(S.TILT); up = Vector((0, math.cos(t), math.sin(t))); look = Vector((0, math.sin(t), -math.cos(t)))
    cam = bpy.data.cameras.new("cam"); cam.type = "ORTHO"; cam.sensor_fit = "HORIZONTAL"; cam.ortho_scale = FRAME; cam.clip_end = 100
    co = bpy.data.objects.new("cam", cam); sc.collection.objects.link(co); co.location = up*(UP*math.cos(t)) - look*30; co.rotation_euler = (t, 0, 0); sc.camera = co
    return sc, k

def shoot(name, view, OUT, PX):
    sc, k = stage(name, view); H = round(PX*math.cos(math.radians(S.TILT))); sc.render.resolution_x = PX; sc.render.resolution_y = H
    dome = lambda o: o["grp"].startswith("dome"); has = any(dome(o) for o in k.P)
    rgb, sil, _, _, _ = layer(sc, k.P, lambda o: not dome(o), name+"_"+view, PX, H); whole = sil
    if has: rd, sd, ld, _, _ = layer(sc, k.P, dome, name+"_"+view+"_dome", PX, H); whole = sil | sd
    cell = PX/FRAME; black = np.clip(cell*OUTLINE - nd.distance_transform_edt(~whole) + .5, 0, 1); soft = lambda m: nd.gaussian_filter(m.astype(np.float32), .7)
    def save(rgb, a, blk, tag):
        A = np.maximum(a, blk); c = rgb*a[..., None]/np.maximum(A, 1e-3)[..., None]
        im = Image.fromarray(np.dstack([c, A*255]).clip(0, 255).astype(np.uint8), "RGBA"); im.save("%s/%s%s_%s.png" % (OUT, name, tag, view)); return im
    a = soft(sil)
    if not has: save(rgb, a, black, ""); return
    save(rgb, a, black*0 if False else np.where(whole & ~sil, 0, black), "_base")
    edge = nd.distance_transform_edt(sd) < cell*.03; port = (rd.min(-1) > 175) & (rd.max(-1) - rd.min(-1) < 22)
    ad = soft(sd)*np.where(port | (ld > .4), .9, np.where(edge, .75, np.where(sil, .42, .82))); save(rd, ad, black*0, "_dome")
    comp = rgb*a[..., None]*(1-ad[..., None]) + rd*ad[..., None]; A = a + ad*(1-a); A2 = np.maximum(A, black)
    inside = whole & ~sil                               # nothing behind the dome there but the room
    Image.fromarray(np.dstack([comp/np.maximum(A2, 1e-3)[..., None], np.where(inside & (black < 1), A, A2)*255]).clip(0, 255).astype(np.uint8), "RGBA").save("%s/%s_%s.png" % (OUT, name, view))

if __name__ == "__main__":
    OUT, PX, VIEWS = sys.argv[1], int(sys.argv[2]), sys.argv[3].split(",")
    for n in sys.argv[4:] or MACHINES:
        for v in VIEWS: shoot(n, v, OUT, PX)
        print("done", n, flush=True)
