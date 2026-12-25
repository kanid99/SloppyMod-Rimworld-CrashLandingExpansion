"""Draws the mad computer's burnt core: a dark cracked block with a dying red eye. Own art, CC0."""
from PIL import Image, ImageDraw, ImageFilter
S = 512
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
OUT = (18, 18, 20, 255)
for x in (150, 220, 290, 360):                                                      # torn leads
    d.line([x, 380, x - 8, 452], fill=OUT, width=20)
    d.line([x, 380, x - 8, 446], fill=(168, 112, 52, 255), width=9)
d.polygon([(130, 84), (382, 84), (440, 142), (440, 350), (382, 408), (130, 408), (72, 350), (72, 142)], fill=OUT)
d.polygon([(137, 102), (375, 102), (422, 149), (422, 343), (375, 390), (137, 390), (90, 343), (90, 149)], fill=(92, 98, 106, 255))
d.polygon([(137, 102), (375, 102), (422, 149), (422, 190), (90, 190), (90, 149)], fill=(122, 129, 137, 255))
for x, y in ((128, 146), (384, 146), (128, 346), (384, 346)):
    d.ellipse([x - 13, y - 13, x + 13, y + 13], fill=OUT)
d.ellipse([160, 150, 352, 342], fill=OUT)
d.ellipse([176, 166, 336, 326], fill=(48, 20, 20, 255))
d.ellipse([208, 198, 304, 294], fill=(176, 38, 30, 255))
d.ellipse([234, 224, 278, 268], fill=(255, 128, 92, 255))
glow = Image.new("RGBA", (S, S), (255, 60, 40, 0))
gm = Image.new("L", (S, S), 0)
ImageDraw.Draw(gm).ellipse([186, 176, 326, 316], fill=110)
glow.putalpha(gm.filter(ImageFilter.GaussianBlur(16)))
img.alpha_composite(glow)
d = ImageDraw.Draw(img)
d.line([(398, 108), (352, 168), (366, 214), (318, 262), (330, 330), (296, 388)], fill=OUT, width=9)
d.line([(366, 214), (416, 240)], fill=OUT, width=7)
img.resize((128, 128), Image.LANCZOS).save("Textures/Things/Item/CLE_MadCore.png")
