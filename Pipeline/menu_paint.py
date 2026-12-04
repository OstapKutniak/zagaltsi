# The menu landscape: one generated 2D painting (out/menu/paint_final.png, see menu_pit.py) cut into the layers the menu
# hangs behind each other - sky with mountains, forest, clearing - plus a check picture with the invisible masks
# (log, stump) drawn over the painting. Run: python scripts/menu_paint.py   (from the work folder)
import math
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "out", "menu", "paint_final.png")
OUT = os.path.join(ROOT, "out", "menu", "final")
W, H = 1920, 1080

# the menu camera (Unity axes) - the same numbers as in ArcherMenu
CAM_POS = np.array([0.0, 1.30, -5.0])
CAM_AT = np.array([0.0, 0.62, 0.0])
CAM_FOV = 28.0
# the invisible shapes that hide what is behind the painted log and stump - the same numbers as in ArcherMenu
LOG_FROM = (-1.74, -0.36)
LOG_TO = (-1.17, 0.54)
LOG_R = 0.15
STUMP = (0.415, 0.16)
STUMP_R = 0.21
STUMP_H = 0.20
FIRE = (-0.491, -0.296)


def project(p):
    f = CAM_AT - CAM_POS
    f = f / np.linalg.norm(f)
    r = np.cross(np.array([0.0, 1.0, 0.0]), f)
    r = r / np.linalg.norm(r)
    u = np.cross(f, r)
    d = np.asarray(p, dtype=float) - CAM_POS
    z = d @ f
    t = math.tan(math.radians(CAM_FOV * 0.5))
    return ((d @ r) / (z * t * 16.0 / 9.0) * 0.5 + 0.5) * W, (0.5 - (d @ u) / (z * t) * 0.5) * H


def hull(pts):
    pts = sorted(set((round(x, 1), round(y, 1)) for x, y in pts))

    def half(seq):
        out = []
        for p in seq:
            while len(out) >= 2 and (out[-1][0] - out[-2][0]) * (p[1] - out[-2][1]) - (out[-1][1] - out[-2][1]) * (p[0] - out[-2][0]) <= 0:
                out.pop()
            out.append(p)
        return out[:-1]

    return half(pts) + half(pts[::-1])


def cylinder(a, b, radius):
    a, b = np.asarray(a, float), np.asarray(b, float)
    axis = (b - a) / np.linalg.norm(b - a)
    side = np.cross(axis, [0.0, 1.0, 0.0])
    if np.linalg.norm(side) < 1e-4:
        side = np.array([1.0, 0.0, 0.0])
    side = side / np.linalg.norm(side)
    other = np.cross(axis, side)
    pts = []
    for end in (a, b):
        for i in range(32):
            ang = i / 32.0 * math.tau
            pts.append(project(end + (side * math.cos(ang) + other * math.sin(ang)) * radius))
    return hull(pts)


def main():
    os.makedirs(OUT, exist_ok=True)
    img = Image.open(SRC).convert("RGB").resize((W, H), Image.LANCZOS)
    a = np.asarray(img).astype(np.float32)
    lum = a[..., 0] * 0.30 + a[..., 1] * 0.59 + a[..., 2] * 0.11
    ys = np.arange(H, dtype=np.float32)[:, None]

    # ---- forest: everything from the first dark tree pixel of a column downward
    dark = ((lum < 26.0) & (ys > 130)).astype(np.uint8) * 255
    dark = Image.fromarray(dark).filter(ImageFilter.MinFilter(5)).filter(ImageFilter.MaxFilter(5))
    solid = np.maximum.accumulate(np.asarray(dark) > 0, axis=0)
    solid |= ys > 590
    forest_a = Image.fromarray(solid.astype(np.uint8) * 255).filter(ImageFilter.GaussianBlur(1.1))
    forest = img.copy()
    forest.putalpha(forest_a)
    forest.save(os.path.join(OUT, "T_Menu_Forest.png"))

    # ---- sky and mountains: what the forest covered is continued downward from just above the tree line
    wide = np.asarray(Image.fromarray(solid.astype(np.uint8) * 255).filter(ImageFilter.MaxFilter(9))) > 0
    wide = np.maximum.accumulate(wide, axis=0)
    first = np.argmax(wide, axis=0)                      # first covered row of every column
    sky = a.copy()
    for x in range(W):
        y = int(first[x])
        if wide[y, x]:
            sky[y:, x] = a[max(y - 2, 0), x]
    filled = Image.fromarray(sky.astype(np.uint8)).filter(ImageFilter.GaussianBlur(9))
    sky_img = Image.fromarray(a.astype(np.uint8))
    sky_img.paste(filled, (0, 0), Image.fromarray(wide.astype(np.uint8) * 255).filter(ImageFilter.GaussianBlur(2)))
    sky_img.save(os.path.join(OUT, "T_Menu_Sky.jpg"), quality=95)

    # ---- clearing: the grass with everything that stands on it (lit bushes and rocks at its far edge too)
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    lit = (((g - b > 10) & (g > 33)) | ((r > 62) & (r > b))) & (ys > 330)
    lit = Image.fromarray(lit.astype(np.uint8) * 255).filter(ImageFilter.MinFilter(3)).filter(ImageFilter.MaxFilter(9))
    edge = np.clip((ys - 528.0) / 26.0, 0.0, 1.0) * np.ones((1, W), np.float32)
    clear_a = np.maximum(np.asarray(lit.filter(ImageFilter.GaussianBlur(2)), np.float32) / 255.0, edge)
    clearing = img.copy()
    clearing.putalpha(Image.fromarray((clear_a * 255).astype(np.uint8)))
    clearing.save(os.path.join(OUT, "T_Menu_Clearing.png"))

    # ---- check picture: the layers shifted apart + the masks
    check = Image.new("RGB", (W, H), (255, 0, 255))
    check.paste(sky_img, (0, 0))
    check.paste(forest, (22, 0), forest)
    check.paste(clearing, (0, 0), clearing)
    d = ImageDraw.Draw(check)
    log = cylinder((LOG_FROM[0], LOG_R, LOG_FROM[1]), (LOG_TO[0], LOG_R, LOG_TO[1]), LOG_R)
    d.line(log + [log[0]], fill=(255, 60, 60), width=2)
    stump = cylinder((STUMP[0], 0.0, STUMP[1]), (STUMP[0], STUMP_H, STUMP[1]), STUMP_R)
    d.line(stump + [stump[0]], fill=(255, 60, 60), width=2)
    x, y = project((FIRE[0], 0.0, FIRE[1]))
    d.ellipse((x - 6, y - 6, x + 6, y + 6), outline=(255, 255, 0), width=2)
    check.resize((1440, 810), Image.LANCZOS).save(os.path.join(ROOT, "out", "menu", "paint_check.png"))
    Image.fromarray((clear_a * 255).astype(np.uint8)).resize((480, 270)).save(os.path.join(ROOT, "out", "menu", "paint_check_clearing.png"))
    for old in ("T_Menu_Plate.jpg", "T_Menu_Back.jpg", "T_Menu_Trees_A.png", "T_Menu_Trees_B.png", "T_Menu_Trees_C.png"):
        if os.path.exists(os.path.join(OUT, old)):
            os.remove(os.path.join(OUT, old))
    print("layers written to", OUT)


if __name__ == "__main__":
    main()
