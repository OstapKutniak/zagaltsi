# The "START GAME" plank for the Host screen, made from the buttons already in the project
# (the plank draft that menu_art.py starts from is on the work PC only).
#   python menu_btn_start.py
# All buttons are the same plank with another caption. Per pixel, the median of the five is the bare plank except
# where most captions overlap; there the buttons whose caption is not on that pixel are averaged. The caption is
# then drawn the way menu_art.py draws it (same font, size, colours).
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage

ART = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "RiguliteArcher", "Resources", "ArcherMenu")
FONT = r"C:\Windows\Fonts\palab.ttf"
NAMES = ("Host", "Find", "Settings", "Quit", "Back")


def caption(img, text, size, y=None, fill=(52, 28, 12), light=(255, 226, 170), track=0.06, alpha=235):
    """carved lettering: a dark face with a light edge below it (as in menu_art.py)"""
    font = ImageFont.truetype(FONT, size)
    widths = [font.getlength(c) for c in text]
    gap = size * track
    total = sum(widths) + gap * (len(text) - 1)
    box = font.getbbox(text)
    x = (img.width - total) / 2.0
    y = (img.height - (box[3] + box[1])) / 2.0 if y is None else y
    for off, col, a in (((0, max(1, size // 22)), light, 110), ((0, 0), fill, alpha)):
        layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
        d = ImageDraw.Draw(layer)
        cx = x
        for c, w in zip(text, widths):
            d.text((cx + off[0], y + off[1]), c, font=font, fill=col + (a,))
            cx += w + gap
        img.alpha_composite(layer)
    return img


def text_mask(img, text, size=78):
    """where caption() would paint this text, a little grown"""
    m = Image.new("RGBA", img.size, (0, 0, 0, 0))
    caption(m, text, size, fill=(255, 255, 255), light=(255, 255, 255), alpha=255)
    a = np.asarray(m)[..., 3] > 8
    return ndimage.binary_dilation(a, iterations=5)


TEXTS = {"Host": "HOST GAME", "Find": "FIND GAME", "Settings": "SETTINGS", "Quit": "QUIT", "Back": "BACK"}
imgs = [Image.open(os.path.join(ART, "T_Menu_Btn_%s.png" % n)).convert("RGBA") for n in NAMES]
size = imgs[0].size
assert all(i.size == size for i in imgs), [i.size for i in imgs]
stack = np.stack([np.asarray(i).astype(np.float32) for i in imgs])          # n, h, w, 4
masks = np.stack([text_mask(i, TEXTS[n]) for i, n in zip(imgs, NAMES)])      # n, h, w: caption there
free = ~masks
count = free.sum(axis=0)
mean_free = (stack * free[..., None]).sum(axis=0) / np.maximum(count, 1)[..., None]
plank = mean_free
# where every button has a caption, take the nearest clean pixel along the same row (the grain runs sideways)
hole = ndimage.binary_dilation(count == 0, iterations=3)
print("pixels under every caption:", int(hole.sum()))
_, (iy, ix) = ndimage.distance_transform_edt(hole, sampling=(12.0, 1.0), return_indices=True)
plank = np.where(hole[..., None], plank[iy, ix], plank)
soft = ndimage.gaussian_filter(hole.astype(np.float32), 2.0)[..., None]
plank = plank * (1 - soft) + ndimage.gaussian_filter(plank, (1.5, 1.5, 0)) * soft
bare = Image.fromarray(np.clip(plank, 0, 255).astype(np.uint8), "RGBA")
out = os.path.join(ART, "T_Menu_Btn_Start.png")
caption(bare, "START GAME", 78).save(out)
print("written", os.path.normpath(out), bare.size)
