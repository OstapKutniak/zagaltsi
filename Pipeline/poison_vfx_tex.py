# Textures for the plant turret's poison splash (Resources/ArcherVfx):
#   T_PoisonSplat.png - a splat of thick liquid seen from above: a lobed blob, droplets and streaks thrown out of it.
#                       Alpha = shape; RGB = grey shading (darker middle, bright meniscus rim, a few bubble glints),
#                       tinted by the material colour (Alpha Sprite shader: rgba * colour).
#   T_PoisonRing.png  - a soft ring with a faint fill: the edge of the area that is hit (Additive Glow uses alpha only).
# python -I Pipeline/poison_vfx_tex.py   (run from the repository root)
import os
import numpy as np
from PIL import Image, ImageFilter

OUT = os.path.join("Assets", "RiguliteArcher", "Resources", "ArcherVfx")
N = 256
S = 4                      # supersampling
rng = np.random.default_rng(20261205)


def grid(n):
    y, x = np.mgrid[0:n, 0:n]
    u = (x + 0.5) / n * 2 - 1
    v = (y + 0.5) / n * 2 - 1
    return u, v, np.hypot(u, v), np.arctan2(v, u)


def splat():
    n = N * S
    u, v, r, a = grid(n)
    # the main blob: a radius that wobbles round the circle in a few lobes
    edge = 0.5 + sum(rng.uniform(0.02, 0.06) * np.sin(k * a + rng.uniform(0, 2 * np.pi)) for k in (3, 5, 7, 11))
    inside = r < edge
    mask = inside.astype(float)
    # streaks: thin tongues thrown straight out of the blob, ending in a drop
    for _ in range(9):
        ang = rng.uniform(0, 2 * np.pi)
        length = rng.uniform(0.18, 0.36)
        width = rng.uniform(0.025, 0.05)
        d = np.cos(a - ang) * r            # along the streak
        side = np.abs(np.sin(a - ang) * r)  # across
        base = 0.42
        t = np.clip((d - base) / length, 0, 1)
        w = width * (1 - 0.7 * t)
        mask = np.maximum(mask, ((d > base) & (d < base + length) & (side < w)).astype(float))
        tip = base + length + width * 0.6
        cx, cy = np.cos(ang) * tip, np.sin(ang) * tip
        mask = np.maximum(mask, (np.hypot(u - cx, v - cy) < width * 1.5).astype(float))
    # loose droplets around
    for _ in range(16):
        ang = rng.uniform(0, 2 * np.pi)
        dist = rng.uniform(0.6, 0.9)
        rad = rng.uniform(0.015, 0.045)
        cx, cy = np.cos(ang) * dist, np.sin(ang) * dist
        mask = np.maximum(mask, (np.hypot(u - cx, v - cy) < rad).astype(float))
    alpha = Image.fromarray((mask * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(S * 1.2))
    alpha = np.asarray(alpha.resize((N, N), Image.LANCZOS)).astype(float) / 255

    # shading: distance from the edge -> a bright meniscus at the rim, a darker, deeper middle
    from scipy import ndimage
    inner = ndimage.distance_transform_edt(np.asarray(Image.fromarray((mask * 255).astype(np.uint8)).resize((N, N))) > 127)
    depth = np.clip(inner / 14.0, 0, 1)
    shade = 1.0 - 0.45 * depth ** 0.7
    # a few bubble glints
    uu, vv, _, _ = grid(N)
    for _ in range(7):
        ang = rng.uniform(0, 2 * np.pi)
        dist = rng.uniform(0.05, 0.38)
        rad = rng.uniform(0.02, 0.05)
        cx, cy = np.cos(ang) * dist, np.sin(ang) * dist
        dd = np.hypot(uu - cx, vv - cy) / rad
        ring = np.exp(-((dd - 1.0) / 0.25) ** 2) * 0.5 + np.exp(-((np.hypot(uu - cx + rad * 0.35, vv - cy + rad * 0.35) / rad) / 0.25) ** 2) * 0.6
        shade = shade + ring * (depth > 0.2)
    shade = np.clip(shade, 0, 1)
    rgb = (np.stack([shade] * 3, -1) * 255).astype(np.uint8)
    img = np.dstack([rgb, (alpha * 255).astype(np.uint8)])
    Image.fromarray(img, "RGBA").save(os.path.join(OUT, "T_PoisonSplat.png"))


def ring():
    u, v, r, a = grid(N)
    band = np.exp(-((r - 0.86) / 0.045) ** 2)
    glow = np.exp(-((r - 0.86) / 0.13) ** 2) * 0.35
    fill = np.clip(1 - r / 0.86, 0, 1) ** 0.6 * 0.12 * (r < 0.86)
    alpha = np.clip(band + glow + fill, 0, 1)
    img = np.dstack([np.full((N, N, 3), 255, np.uint8), (alpha * 255).astype(np.uint8)])
    Image.fromarray(img, "RGBA").save(os.path.join(OUT, "T_PoisonRing.png"))


splat()
ring()
print("ok", OUT)
