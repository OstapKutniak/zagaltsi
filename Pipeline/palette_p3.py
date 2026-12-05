"""The third player's atlas (pink): Assets/RiguliteArcher/Resources/ArcherPalette/T_RiguliteArcher_Atlas_P3.png.

The parts that change are exactly the ones the second player's (purple) atlas changes: the pixels where _P2
differs from the character's atlas (the teal hood, cape, cuffs, trousers). Those get their hue turned by 150 degrees
(teal 185 -> pink 335), a little less saturation and more light; the rest of the atlas stays as it is.

    python3.10 Pipeline/palette_p3.py      (from the project folder)
"""
import os

import numpy as np
from matplotlib.colors import hsv_to_rgb, rgb_to_hsv
from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "RiguliteArcher")
BASE = os.path.join(ROOT, "Textures", "T_RiguliteArcher_Atlas.png")
P2 = os.path.join(ROOT, "Resources", "ArcherPalette", "T_RiguliteArcher_Atlas_P2.png")
OUT = os.path.join(ROOT, "Resources", "ArcherPalette", "T_RiguliteArcher_Atlas_P3.png")

HUE_TURN = 150 / 360
SATURATION = 0.72
LIGHT_MUL, LIGHT_ADD = 1.22, 0.06


def main():
    a = np.asarray(Image.open(BASE).convert("RGBA")).astype(np.float32) / 255
    b = np.asarray(Image.open(P2).convert("RGBA")).astype(np.float32) / 255
    mask = np.abs(a[..., :3] - b[..., :3]).max(-1) > 0.02
    hsv = rgb_to_hsv(a[..., :3])
    out_hsv = hsv.copy()
    out_hsv[..., 0] = np.where(mask, (hsv[..., 0] + HUE_TURN) % 1, hsv[..., 0])
    out_hsv[..., 1] = np.where(mask, np.clip(hsv[..., 1] * SATURATION, 0, 1), hsv[..., 1])
    out_hsv[..., 2] = np.where(mask, np.clip(hsv[..., 2] * LIGHT_MUL + LIGHT_ADD, 0, 1), hsv[..., 2])
    out = a.copy()
    out[..., :3] = hsv_to_rgb(out_hsv)
    Image.fromarray((out * 255 + 0.5).astype(np.uint8), "RGBA").save(OUT)
    print("written", OUT, "changed pixels:", int(mask.sum()))


if __name__ == "__main__":
    main()
