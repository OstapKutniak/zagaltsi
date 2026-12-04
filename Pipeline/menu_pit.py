# The menu landscape, step 2: the firewood and the painted flames leave the fire pit (the fire is a VFX in Unity).
# The pit itself comes from a repaint of the crop (out/menu/pit/flux_ckpt_s12.png: an empty ring of stones with
# embers); the grass behind it, where the wood was, is rebuilt from the light around it + the texture of other grass.
# Writes out/menu/paint_final.png (1920x1080) - the picture menu_paint.py cuts into layers.
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MENU = os.path.join(ROOT, "out", "menu")
CROP = (352, 568, 1120, 1080)            # the part of the painting that was repainted
RING = (381, 258, 262, 100)              # the new pit in the crop: centre, radii of what is taken from the repaint
BOX = (215, 50, 600, 190)                # the grass behind the pit that has to be rebuilt
TEXTURE = (215, 345)                     # where clean grass of the same size is (its top left)


def blur(arr, radius):
    """gaussian blur in floats (8-bit blurring breaks the division below)"""
    n = int(radius * 3)
    k = np.exp(-0.5 * (np.arange(-n, n + 1) / float(radius)) ** 2)
    k /= k.sum()
    pad = np.pad(arr.astype(np.float64), ((n, n), (n, n)), mode="edge")
    pad = np.apply_along_axis(lambda v: np.convolve(v, k, mode="valid"), 1, pad)
    pad = np.apply_along_axis(lambda v: np.convolve(v, k, mode="valid"), 0, pad)
    return pad.astype(np.float32)


def main():
    full = Image.open(os.path.join(MENU, "paint2", "flux_ckpt_s9100.png")).convert("RGB").resize((1920, 1080), Image.LANCZOS)
    crop = full.crop(CROP)
    size = crop.size
    pit = Image.open(os.path.join(MENU, "pit", "flux_ckpt_s12.png")).convert("RGB").resize(size, Image.LANCZOS)

    ring = Image.new("L", size, 0)
    cx, cy, rx, ry = RING
    ImageDraw.Draw(ring).ellipse((cx - rx, cy - ry, cx + rx, cy + ry), fill=255)
    crop.paste(pit, (0, 0), ring.filter(ImageFilter.GaussianBlur(7)))

    a = np.asarray(crop, np.float32)
    # where to rebuild: the box, without the stones
    hole = Image.new("L", size, 0)
    ImageDraw.Draw(hole).rounded_rectangle(BOX, radius=40, fill=255)
    ImageDraw.Draw(hole).ellipse((cx - 246, cy - 90, cx + 246, cy + 90), fill=0)
    hole_f = np.asarray(hole.filter(ImageFilter.GaussianBlur(10)), np.float32) / 255.0
    # the light: a smooth continuation of the grass around (only grass counts - not stones, not wood)
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    grass = ((g > r) & (g > b + 10)).astype(np.float32)
    grass *= 1.0 - (np.asarray(hole.filter(ImageFilter.MaxFilter(31)), np.float32) / 255.0)
    weight = blur(grass, 45)
    light = np.stack([blur(a[..., c] * grass, 45) for c in range(3)], axis=-1) / np.maximum(weight[..., None], 1e-4)
    # the texture: blades of grass from a clean piece, without its own light
    w, h = BOX[2] - BOX[0], BOX[3] - BOX[1]
    piece = a[TEXTURE[1]:TEXTURE[1] + h, TEXTURE[0]:TEXTURE[0] + w]
    detail = np.zeros_like(a)
    detail[BOX[1]:BOX[3], BOX[0]:BOX[2]] = piece - np.stack([blur(piece[..., c], 14) for c in range(3)], axis=-1)
    rebuilt = np.clip(light + detail, 0, 255)
    out = a * (1.0 - hole_f[..., None]) + rebuilt * hole_f[..., None]
    crop = Image.fromarray(out.astype(np.uint8))

    full.paste(crop, CROP[:2])
    full.save(os.path.join(MENU, "paint_final.png"))
    crop.save(os.path.join(MENU, "pit_fixed.png"))
    print("written", os.path.join(MENU, "paint_final.png"))


if __name__ == "__main__":
    main()
