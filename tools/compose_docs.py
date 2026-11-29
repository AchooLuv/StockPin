"""Compose the README settings / theme screenshots (full app context)."""
from PIL import Image, ImageDraw, ImageFont
import numpy as np

BG_TOP = (19, 37, 45)
BG_BOTTOM = (10, 20, 24)
PAD = 24
NAMES = ["蓝调", "深海", "暮紫", "雾灰"]


def gradient(w, h, top, bottom):
    y = np.linspace(0.0, 1.0, h)[:, None]
    x = np.linspace(0.0, 1.0, w)[None, :]
    t = np.clip(0.6 * y + 0.4 * x, 0, 1) ** 0.9
    arr = np.zeros((h, w, 3), dtype=np.float32)
    for i in range(3):
        arr[:, :, i] = top[i] + (bottom[i] - top[i]) * t
    return Image.fromarray(arr.astype(np.uint8), "RGB").convert("RGBA")


def font(size):
    for path in ("C:/Windows/Fonts/msyh.ttc", "C:/Windows/Fonts/msyhbd.ttc"):
        try:
            return ImageFont.truetype(path, size)
        except OSError:
            continue
    return ImageFont.load_default()


# 2 x 2 theme grid
panels = [Image.open(f"out/panel{i}.png").convert("RGBA") for i in range(4)]
cw, ch = panels[0].size
label_h = 46
canvas = gradient(cw * 2 + PAD * 3, (ch + label_h) * 2 + PAD * 3, BG_TOP, BG_BOTTOM)
draw = ImageDraw.Draw(canvas)
label_font = font(24)
for i, (img, name) in enumerate(zip(panels, NAMES)):
    col, row = i % 2, i // 2
    x = PAD + col * (cw + PAD)
    y = PAD + row * (ch + label_h + PAD)
    canvas.alpha_composite(img, (x, y))
    tw = draw.textlength(name, font=label_font)
    draw.text((x + (cw - tw) / 2, y + ch + 8), name, font=label_font, fill=(225, 232, 240))
canvas.convert("RGB").save("docs/themes.png", optimize=True)
print("themes", canvas.size)

# settings window + live panel
panel = Image.open("out/panel1.png").convert("RGBA")
settings = Image.open("out/settings.png").convert("RGBA")
w = panel.width + settings.width + PAD * 3
h = max(panel.height, settings.height) + PAD * 2
canvas = gradient(w, h, BG_TOP, BG_BOTTOM)
canvas.alpha_composite(panel, (PAD, (h - panel.height) // 2))
canvas.alpha_composite(settings, (PAD * 2 + panel.width, (h - settings.height) // 2))
canvas.convert("RGB").save("docs/settings.png", optimize=True)
print("settings", canvas.size)
