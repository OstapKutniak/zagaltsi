# T_BatSwarm.png: two frames (wings up / wings down) of a small black bat with a faint purple edge, for the
# particles that fly out of a dead bat.  python -I scripts/bat_swarm_tex.py
from PIL import Image, ImageDraw, ImageFilter
import os

S = 4                      # supersampling
W = 128                    # one frame


def frame(up):
    im = Image.new("L", (W * S, W * S), 0)
    d = ImageDraw.Draw(im)

    def poly(pts):
        d.polygon([(x * S, y * S) for x, y in pts], fill=255)

    cx, cy = 64, (66 if up else 60)
    d.ellipse([(cx - 11) * S, (cy - 12) * S, (cx + 11) * S, (cy + 14) * S], fill=255)           # body
    poly([(cx - 10, cy - 8), (cx - 13, cy - 24), (cx - 3, cy - 12)])                             # ears
    poly([(cx + 10, cy - 8), (cx + 13, cy - 24), (cx + 3, cy - 12)])
    for s in (-1, 1):
        if up:
            wing = [(cx + s * 8, cy - 4), (cx + s * 30, cy - 30), (cx + s * 58, cy - 34), (cx + s * 50, cy - 8),
                    (cx + s * 40, cy - 14), (cx + s * 33, cy + 2), (cx + s * 23, cy - 5), (cx + s * 16, cy + 9),
                    (cx + s * 8, cy + 6)]
        else:
            wing = [(cx + s * 8, cy - 6), (cx + s * 32, cy - 10), (cx + s * 54, cy + 30), (cx + s * 44, cy + 34),
                    (cx + s * 37, cy + 22), (cx + s * 30, cy + 32), (cx + s * 23, cy + 18), (cx + s * 15, cy + 24),
                    (cx + s * 8, cy + 8)]
        poly(wing)
    return im.resize((W, W), Image.LANCZOS), (cx, cy)


out = Image.new("RGBA", (W * 2, W), (0, 0, 0, 0))
for i, up in enumerate((True, False)):
    shape, (cx, cy) = frame(up)
    halo = shape.filter(ImageFilter.GaussianBlur(3.2))
    px = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    hp, sp, pp = halo.load(), shape.load(), px.load()
    r, g, b = 150, 60, 235            # the purple edge
    br, bg, bb = 20, 10, 30           # the near-black body
    for y in range(W):
        for x in range(W):
            a = sp[x, y] / 255.0
            h = min(1.0, hp[x, y] / 255.0 * 1.6) * 0.55
            al = a + h * (1 - a)
            if al > 0:
                pp[x, y] = (int((br * a + r * h * (1 - a)) / al), int((bg * a + g * h * (1 - a)) / al),
                            int((bb * a + b * h * (1 - a)) / al), int(al * 255))
            else:
                pp[x, y] = (r, g, b, 0)
    for s in (-1, 1):                 # eyes
        ex, ey = cx + s * 4, cy - 3
        for dy in range(-2, 3):
            for dx in range(-2, 3):
                if dx * dx + dy * dy <= 3:
                    pp[ex + dx, ey + dy] = (225, 120, 255, 255)
    out.paste(px, (i * W, 0))

dst = r"D:\Temp\Work_Process\Rigulite_Archer\out\bat"
os.makedirs(dst, exist_ok=True)
out.save(os.path.join(dst, "T_BatSwarm.png"))
big = Image.new("RGBA", (W * 4, W * 2), (120, 150, 80, 255))
big.alpha_composite(out.resize((W * 4, W * 2), Image.LANCZOS))
big.save(os.path.join(dst, "_swarm_preview.png"))
print("ok")
