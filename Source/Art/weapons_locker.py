"""The weapons locker, shut and open, on four sides.   python3 Source/Art/weapons_locker.py   (run from the repository root)"""
import os
import kit3d as K
S = K.S

def locker(open_):
    def make(k):
        M = lambda n, c, r=.7: S.mat(n, c, rough=r)
        steel, lite, edge, deep = M("steel", (118, 126, 128)), M("lite", (140, 148, 149)), M("edge", (84, 90, 92)), M("deep", (46, 49, 51), .9)
        red, bone, foam = M("red2", (168, 58, 50)), M("bone", (222, 216, 200)), M("foam", (66, 69, 70), .95)
        H = 1.16
        k.box(edge, -.45, -.27, 0, .45, .33, .10, .015)
        if not open_:
            k.box(steel, -.46, -.26, .08, .46, .34, H, .035)
            for s in (-1, 1): k.box(lite, s*.02, -.31, .14, s*.42, -.25, H-.09, .02, "door%d" % s)
            for s in (-1, 1):                               # vents at the top, a red band with its sign, the handles
                for i in range(3): k.box(edge, s*.13, -.325, .90+.055*i, s*.32, -.30, .925+.055*i, .004)
                k.box(red, s*.02, -.322, .56, s*.42, -.30, .76, .006, "band")
                k.box(k.mid, s*.05, -.36, .34, s*.095, -.30, .52, .012)
            k.box(bone, -.24, -.335, .665, .24, -.31, .70, .004, "gun"); k.box(bone, .08, -.335, .60, .15, -.31, .69, .004, "gun"); k.box(bone, .19, -.335, .615, .30, -.31, .70, .004, "gun")
        else:
            k.box(steel, -.455, .24, .08, .455, .335, H-.04, .02); k.box(steel, -.46, -.26, H-.08, .46, .34, H, .025, "top")
            for s in (-1, 1): k.box(steel, s*.40, -.255, .08, s*.455, .30, H-.04, .015)
            k.box(deep, -.41, .20, .10, .41, .25, H-.07, .004, "back"); k.box(foam, -.41, -.24, .10, .41, .22, .16, .006, "floor")
            for z in (.40, .78): k.box(foam, -.40, .10, z, .40, .21, z+.06, .01)     # the empty racks
            for z in (.40, .78):
                for x in (-.27, -.09, .09, .27): k.box(deep, x-.035, .085, z+.02, x+.035, .16, z+.075, .004)
            for s in (-1, 1):                               # the doors, swung wide
                k.box(lite, s*.42, -.60, .14, s*.47, -.25, H-.09, .015, "door%d" % s); k.box(red, s*.465, -.59, .56, s*.478, -.27, .76, .003, "band%d" % s); k.box(red, s*.412, -.59, .56, s*.425, -.27, .76, .003, "bandi%d" % s)
        # a crate of cartridges left on top
        k.box(M("olive", (104, 108, 78)), -.32, -.06, H-.01, .02, .20, H+.13, .02); k.box(bone, -.24, -.072, H+.03, -.06, -.055, H+.08, .003)
    return make

if __name__ == "__main__":
    os.makedirs("/tmp/med/raw", exist_ok=True)
    for name, o in (("CLE_WeaponsLocker", False), ("CLE_WeaponsLockerOpen", True)):
        K.MACHINES[name] = locker(o); K.BIG[name] = (2.2, .34); out = "Textures/Things/Building/" + name; os.makedirs(out, exist_ok=True)
        for v in ("south", "east", "north", "west"): K.shoot(name, v, out, 384)
