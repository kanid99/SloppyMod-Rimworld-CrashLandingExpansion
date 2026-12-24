"""Draws the flight recorder: a scorched orange armored case, seen from above. Own art, CC0."""
from PIL import Image, ImageDraw, ImageFilter
import random
S = 512
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
OUT = (24, 20, 18, 255)
d.rounded_rectangle([196, 92, 316, 150], 20, outline=OUT, width=20)                 # handle
d.rounded_rectangle([60, 132, 452, 400], 34, fill=(214, 98, 34, 255), outline=OUT, width=18)
d.rounded_rectangle([82, 154, 430, 262], 18, fill=(232, 124, 52, 255))              # lit top
for x in (112, 340):                                                                # reflective straps
    d.rectangle([x, 142, x + 56, 390], fill=(226, 222, 208, 255))
    d.line([x, 142, x, 390], fill=OUT, width=8)
    d.line([x + 56, 142, x + 56, 390], fill=OUT, width=8)
d.rounded_rectangle([196, 206, 312, 316], 12, fill=(52, 58, 62, 255), outline=OUT, width=12)
d.rectangle([214, 226, 294, 262], fill=(74, 158, 120, 255))
d.ellipse([242, 276, 266, 300], fill=(226, 60, 44, 255))
for x, y in ((84, 156), (416, 156), (84, 366), (416, 366)):
    d.ellipse([x - 2, y - 2, x + 14, y + 14], fill=OUT)
rnd = random.Random(4)
soot = Image.new("L", (S, S), 0)
sd = ImageDraw.Draw(soot)
for _ in range(9):
    x, y, r = rnd.randint(70, 440), rnd.randint(300, 400), rnd.randint(18, 50)
    sd.ellipse([x - r, y - r // 2, x + r, y + r // 2], fill=130)
soot = soot.filter(ImageFilter.GaussianBlur(12))
a = img.getchannel("A")
dark = Image.new("RGBA", (S, S), (22, 18, 16, 255))
img = Image.composite(dark, img, soot)
img.putalpha(a)
img.resize((128, 128), Image.LANCZOS).save("Textures/Things/Item/CLE_FlightRecorder.png")
