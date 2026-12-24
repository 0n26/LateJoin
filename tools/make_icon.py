#!/usr/bin/env python3
"""Generate icon.png (256x256) for LateJoinRevived.

Drawn programmatically with PIL, no game assets: a glowing open door/portal
on a dark background with a bold arrow entering it, plus a small clock badge
("late"). Rendered at 4x and downscaled for clean edges.
"""
from pathlib import Path

from PIL import Image, ImageDraw

S = 4  # supersample factor
W = 256 * S

img = Image.new("RGB", (W, W), (16, 18, 28))  # dark blue-black
d = ImageDraw.Draw(img, "RGBA")

# subtle vignette-ish panel
d.rounded_rectangle([10 * S, 10 * S, 246 * S, 246 * S], radius=28 * S,
                    fill=(24, 28, 42), outline=(52, 60, 88), width=3 * S)

# door frame (right side): bright teal portal
frame = (118 * S, 34 * S, 214 * S, 222 * S)
d.rounded_rectangle(frame, radius=10 * S, fill=(10, 60, 66),
                    outline=(45, 226, 205), width=9 * S)
# inner glow
d.rounded_rectangle([132 * S, 48 * S, 200 * S, 208 * S], radius=7 * S,
                    fill=(16, 110, 112))
d.rounded_rectangle([146 * S, 62 * S, 186 * S, 194 * S], radius=5 * S,
                    fill=(64, 224, 200))
# door knob
d.ellipse([192 * S, 120 * S, 206 * S, 134 * S], fill=(255, 209, 102))

# bold orange arrow entering the door from the left
arrow_y = 128 * S
d.rectangle([30 * S, arrow_y - 17 * S, 118 * S, arrow_y + 17 * S],
            fill=(255, 140, 40))
d.polygon([(112 * S, arrow_y - 42 * S), (112 * S, arrow_y + 42 * S),
           (162 * S, arrow_y)], fill=(255, 140, 40))
d.rectangle([30 * S, arrow_y - 17 * S, 118 * S, arrow_y - 6 * S],
            fill=(255, 176, 92))

# clock badge bottom-left ("late")
cx, cy, r = 62 * S, 192 * S, 34 * S
d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=(250, 248, 240),
          outline=(30, 34, 52), width=6 * S)
# hands: ~ 11:55, almost too late
d.line([cx, cy, cx, cy - 20 * S], fill=(30, 34, 52), width=7 * S)
d.line([cx, cy, cx + 15 * S, cy + 9 * S], fill=(230, 60, 60), width=7 * S)
d.ellipse([cx - 5 * S, cy - 5 * S, cx + 5 * S, cy + 5 * S],
          fill=(30, 34, 52))

out = Path(__file__).resolve().parent.parent / "icon.png"
img.resize((256, 256), Image.LANCZOS).save(out)
print(f"wrote {out} (256x256)")
