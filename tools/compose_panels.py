"""Compose the README window screenshots on a neutral preview background."""
from PIL import Image
import numpy as np


def gradient(w, h, top, bottom):
    y = np.linspace(0.0, 1.0, h)[:, None]
    x = np.linspace(0.0, 1.0, w)[None, :]
    t = np.clip(0.6 * y + 0.4 * x, 0, 1) ** 0.9
    arr = np.zeros((h, w, 3), dtype=np.float32)
    for i in range(3):
        arr[:, :, i] = top[i] + (bottom[i] - top[i]) * t
    return Image.fromarray(arr.astype(np.uint8), "RGB").convert("RGBA")


for src, dst in [
    ("out/panel-transparent.png", "docs/panel.png"),
    ("out/horizontal-transparent.png", "docs/horizontal.png"),
]:
    img = Image.open(src).convert("RGBA")
    pad = 22
    canvas = gradient(img.width + pad * 2, img.height + pad * 2, (16, 22, 43), (43, 58, 96))
    canvas.alpha_composite(img, (pad, pad))
    canvas.convert("RGB").save(dst, optimize=True)
    print(dst, canvas.size)
