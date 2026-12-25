"""The mad computer and the signal console (its burnt core is mad_core.py).
Both start from the owner's generated pictures (green background), simplified toward the game's flat look:
fine scratches and rivets smoothed away, few tones, a heavy even outline."""
import sys, cv2, numpy as np
from PIL import Image
OUT = (26, 26, 28)

def simplify(path, out, canvas, fill, tones=5):
    im = cv2.imread(path, cv2.IMREAD_COLOR)
    im = cv2.resize(im, (1024, 1024), interpolation=cv2.INTER_AREA)
    b, g, r = [c.astype(np.int16) for c in cv2.split(im)]
    mask = ((g - np.maximum(r, b)) < 60).astype(np.uint8) * 255
    mask = cv2.morphologyEx(mask, cv2.MORPH_OPEN, np.ones((17, 17), np.uint8))      # drops loose wires and sparks
    n, lab, st, _ = cv2.connectedComponentsWithStats(mask)
    mask = np.where(lab == 1 + np.argmax(st[1:, 4]), 255, 0).astype(np.uint8)
    mask = cv2.morphologyEx(mask, cv2.MORPH_CLOSE, np.ones((25, 25), np.uint8))
    im[..., 1] = np.minimum(g, np.maximum(r, b) + 6).clip(0, 255).astype(np.uint8)   # no green spill
    # Wipe thin dark lines and specks, then flatten to broad areas of tone.
    flat = cv2.morphologyEx(im, cv2.MORPH_CLOSE, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9)))
    flat = cv2.medianBlur(flat, 21)
    flat = cv2.pyrMeanShiftFiltering(flat, 16, 26)
    # Keep the big shapes' lines: dark in the picture even after a small blur.
    grey = cv2.cvtColor(cv2.GaussianBlur(im, (0, 0), 2.2), cv2.COLOR_BGR2GRAY)
    lines = ((grey < 44) & (mask > 0)).astype(np.uint8) * 255
    n, lab, st, _ = cv2.connectedComponentsWithStats(lines)
    keep = np.zeros_like(lines)
    for i in range(1, n):
        if st[i, 4] > 900:
            keep[lab == i] = 255
    keep = cv2.GaussianBlur(keep, (0, 0), 1.5)
    a = (keep.astype(np.float32) / 255 * 0.9)[..., None]
    flat = (flat * (1 - a) + np.array(OUT[::-1], np.float32) * a).astype(np.uint8)
    # Heavy outline.
    ring = cv2.dilate(mask, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (15, 15)))
    flat[(ring > 0) & (cv2.erode(mask, np.ones((9, 9), np.uint8)) == 0)] = OUT[::-1]
    rgba = np.dstack([flat, cv2.GaussianBlur(ring, (0, 0), 1.0)])
    ys, xs = np.where(ring > 0)
    pic = Image.fromarray(cv2.cvtColor(rgba, cv2.COLOR_BGRA2RGBA)).crop((xs.min() - 2, ys.min() - 2, xs.max() + 3, ys.max() + 3))
    k = fill * canvas / max(pic.size)
    pic = pic.resize((round(pic.width * k), round(pic.height * k)), Image.LANCZOS)
    o = Image.new("RGBA", (canvas, canvas), (0, 0, 0, 0))
    o.alpha_composite(pic, ((canvas - pic.width) // 2, (canvas - pic.height) // 2))
    o.save(out)

def lighten_up(path, out, width):
    """Already the right view and outline: only the scratches, rust and rivets are smoothed, the screens kept."""
    im = cv2.resize(cv2.imread(path, cv2.IMREAD_COLOR), (1024, 1024), interpolation=cv2.INTER_AREA)
    b, g, r = [c.astype(np.int16) for c in cv2.split(im)]
    mask = ((g - np.maximum(r, b)) < 90).astype(np.uint8) * 255
    n, lab, st, _ = cv2.connectedComponentsWithStats(mask)
    mask = np.where(lab == 1 + np.argmax(st[1:, 4]), 255, 0).astype(np.uint8)
    holes = 255 - mask
    n, lab = cv2.connectedComponents(holes)
    mask[(holes > 0) & (lab != lab[0, 0])] = 255                                    # green lamps and screens are not background
    edge = cv2.erode(mask, np.ones((9, 9), np.uint8)) == 0
    im[edge] = OUT[::-1]
    flat = cv2.pyrMeanShiftFiltering(cv2.bilateralFilter(im, 9, 40, 7), 7, 22)
    rgba = np.dstack([flat, cv2.GaussianBlur(mask, (0, 0), 0.8)])
    ys, xs = np.where(mask > 0)
    pic = Image.fromarray(cv2.cvtColor(rgba, cv2.COLOR_BGRA2RGBA)).crop((xs.min() - 1, ys.min() - 1, xs.max() + 2, ys.max() + 2))
    pic = pic.resize((width, round(pic.height * width / pic.width)), Image.LANCZOS)
    pic.save(out)
    print("draw size for 3 cells wide: 3 x", round(3 * pic.height / pic.width, 2))

if __name__ == "__main__":
    T = sys.argv[1] if len(sys.argv) > 1 else "Textures/Things"
    simplify("Source/Art/source/mad_computer.png", T + "/Building/CLE_MadComputer.png", 256, 0.98)
    lighten_up("Source/Art/source/signal_console.png", T + "/Building/CLE_SignalConsole.png", 384)
