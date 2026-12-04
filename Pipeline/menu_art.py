# Turns the generated drafts (out/menu/gen*, out/menu/plate) into the menu's textures: out/menu/final/T_Menu_*.
#   python menu_art.py
# Drafts on black are cut out by brightness inside the area connected to the image border; tree rows on white are
# keyed by whiteness. Button and panel captions are drawn here (no font file goes into the project).
import glob, os, math
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
from scipy import ndimage

W = r"D:\Temp\Work_Process\Rigulite_Archer\out\menu"
GEN = [g for g in glob.glob(os.path.join(W, "gen*")) if glob.glob(os.path.join(g, "*.png"))]
OUT = os.path.join(W, "final")
os.makedirs(OUT, exist_ok=True)
FONT = r"C:\Windows\Fonts\palab.ttf"


def find(seed):
    for g in GEN:
        p = os.path.join(g, "flux_ckpt_s%d.png" % seed)
        if os.path.exists(p):
            return p
    raise IOError(seed)


def smooth(a, b, x):
    t = np.clip((x - a) / float(b - a), 0, 1)
    return t * t * (3 - 2 * t)


def cut_black(path, lo=14, hi=70, pad=8):
    im = np.asarray(Image.open(path).convert("RGB")).astype(np.float32)
    mx = im.max(axis=2)
    lab, n = ndimage.label(mx < hi)
    edge = np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))
    bg = np.isin(lab, edge[edge > 0])
    a = np.where(bg, smooth(lo, hi, mx), 1.0)
    a = ndimage.gaussian_filter(a, 0.7)
    rgb = np.clip(im / np.maximum(a, 0.25)[..., None] * np.where(bg, 1.0, a)[..., None] / np.maximum(np.where(bg, 1.0, a), 1e-3)[..., None], 0, 255)
    out = np.dstack([rgb, a * 255]).astype(np.uint8)
    ys, xs = np.where(a > 0.05)
    box = (max(0, xs.min() - pad), max(0, ys.min() - pad), min(a.shape[1], xs.max() + pad), min(a.shape[0], ys.max() + pad))
    return Image.fromarray(out, "RGBA").crop(box)


def cut_white(path):
    im = np.asarray(Image.open(path).convert("RGB")).astype(np.float32) / 255.0
    w = im.min(axis=2)
    a = 1.0 - smooth(0.80, 0.97, w)
    rgb = np.clip((im - (1 - a)[..., None]) / np.maximum(a, 0.05)[..., None], 0, 1)
    return Image.fromarray((np.dstack([rgb, a]) * 255).astype(np.uint8), "RGBA")


def caption(img, text, size, y=None, fill=(52, 28, 12), light=(255, 226, 170), track=0.06, alpha=235):
    """carved lettering: a dark face with a light edge below it"""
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


def save(im, name):
    p = os.path.join(OUT, name)
    if name.endswith(".jpg"):
        im.convert("RGB").save(p, quality=93)
    else:
        im.save(p)
    print("%-28s %s" % (name, im.size))


# ------------------------------------------------------------------ the clearing and the forest
plate = sorted(glob.glob(os.path.join(W, "plate", "*.png")))[int(os.environ.get("PLATE", "0"))]
save(Image.open(plate).convert("RGB").resize((1920, 1080), Image.LANCZOS), "T_Menu_Plate.jpg")
save(Image.open(find(235787807)).convert("RGB"), "T_Menu_Back.jpg")
save(cut_white(find(1301686858)), "T_Menu_Trees_A.png")          # near: dense firs
save(cut_white(find(1301686859)), "T_Menu_Trees_B.png")          # middle: round crowns
save(cut_white(find(1301686857)), "T_Menu_Trees_C.png")          # far: a row of firs

# drifting fog: cloudy noise that tiles sideways
rng = np.random.default_rng(5)
fw, fh = 1024, 512
fog = np.zeros((fh, fw), np.float32)
amp = 1.0
for cells in (4, 8, 16, 32, 64):
    g = rng.random((max(2, cells // 2) + 1, cells)).astype(np.float32)
    g = np.concatenate([g, g[:, :1]], axis=1)                  # wraps in x
    layer = np.asarray(Image.fromarray((g * 255).astype(np.uint8)).resize((fw + fw // cells, fh), Image.BICUBIC)).astype(np.float32)[:, :fw] / 255.0
    fog += layer * amp
    amp *= 0.5
fog = (fog - fog.min()) / (fog.max() - fog.min())
fog = smooth(0.25, 0.85, fog)
save(Image.fromarray(np.dstack([np.full((fh, fw, 3), 255, np.uint8), (fog * 255).astype(np.uint8)]), "RGBA"), "T_Menu_Fog.png")

# one flame: a soft teardrop
s = 128
yy, xx = np.mgrid[0:2 * s, 0:s].astype(np.float32)
u = (xx - s / 2) / (s / 2)
v = 1 - yy / (2 * s)                                             # 0 at the bottom, 1 at the tip
half = 0.78 * np.sqrt(np.clip(v * 1.15, 0, 1)) * np.clip(1 - v, 0, 1) ** 0.75 * 1.9
d = np.abs(u) / np.maximum(half, 1e-3)
fl = np.clip(1 - d * d, 0, 1) ** 0.8 * smooth(0.0, 0.12, v)
save(Image.fromarray(np.dstack([np.full((2 * s, s, 3), 255, np.uint8), (fl * 255).astype(np.uint8)]), "RGBA"), "T_Menu_Flame.png")

# darkness closing in from the corners
vw, vh = 256, 144
yy, xx = np.mgrid[0:vh, 0:vw].astype(np.float32)
r = np.sqrt(((xx - vw / 2) / (vw / 2)) ** 2 + ((yy - vh / 2) / (vh / 2)) ** 2)
vig = smooth(0.55, 1.35, r) * 0.92
save(Image.fromarray(np.dstack([np.zeros((vh, vw, 3), np.uint8), (vig * 255).astype(np.uint8)]), "RGBA"), "T_Menu_Vignette.png")

# ------------------------------------------------------------------ logo, buttons, the settings scroll
logo = cut_black(find(int(os.environ.get("LOGO", "423248161"))))
save(logo, "T_Menu_Logo.png")
plank = cut_black(find(int(os.environ.get("PLANK", "837810090"))))
plank = plank.resize((720, int(plank.height * 720.0 / plank.width)), Image.LANCZOS)
for name, text in (("Host", "HOST GAME"), ("Find", "FIND GAME"), ("Settings", "SETTINGS"), ("Quit", "QUIT"), ("Back", "BACK")):
    save(caption(plank.copy(), text, 78), "T_Menu_Btn_%s.png" % name)

parch = sorted(glob.glob(os.path.join(GEN[0], "*.png")), key=os.path.getmtime)[-2:]
panel = cut_black(parch[int(os.environ.get("PARCH", "0"))])
panel = panel.resize((820, int(panel.height * 820.0 / panel.width)), Image.LANCZOS)
ink = (58, 34, 16)
PANEL_ROWS = {"title": 0.25, "sound": 0.43, "full": 0.58}        # shared with ArcherMenu.cs (from the top)
caption(panel, "SETTINGS", 64, y=panel.height * PANEL_ROWS["title"] - 32, fill=ink, light=(255, 240, 200))
for key, text in (("sound", "SOUND"), ("full", "FULL SCREEN")):
    layer = Image.new("RGBA", panel.size, (0, 0, 0, 0))
    ImageDraw.Draw(layer).text((panel.width * 0.25, panel.height * PANEL_ROWS[key] - 18), text, font=ImageFont.truetype(FONT, 36), fill=ink + (235,))
    panel.alpha_composite(layer)
save(panel, "T_Menu_Panel.png")


def shape(draw_fn, n=96):
    im = Image.new("RGBA", (n * 4, n * 4), (0, 0, 0, 0))
    draw_fn(ImageDraw.Draw(im), n * 4)
    return im.resize((n, n), Image.LANCZOS)


save(shape(lambda d, n: d.ellipse((n * 0.14, n * 0.14, n * 0.86, n * 0.86), fill=ink + (255,))), "T_Menu_Pip.png")
save(shape(lambda d, n: d.rounded_rectangle((n * 0.12, n * 0.12, n * 0.88, n * 0.88), radius=n * 0.12, outline=ink + (255,), width=int(n * 0.09))), "T_Menu_Box.png")
save(shape(lambda d, n: d.line([(n * 0.24, n * 0.52), (n * 0.44, n * 0.74), (n * 0.80, n * 0.24)], fill=ink + (255,), width=int(n * 0.13), joint="curve")), "T_Menu_Tick.png")
note = Image.new("RGBA", (720, 90), (0, 0, 0, 0))
save(caption(note, "CO-OP IS ON ITS WAY", 44, fill=(255, 232, 190), light=(0, 0, 0), alpha=255), "T_Menu_Note_Soon.png")

# a look at everything on a dark card
card = Image.new("RGBA", (1700, 1000), (14, 22, 30, 255))
x = y = 10
rowh = 0
for f in ("T_Menu_Logo.png", "T_Menu_Btn_Host.png", "T_Menu_Btn_Find.png", "T_Menu_Btn_Settings.png", "T_Menu_Btn_Quit.png", "T_Menu_Panel.png",
          "T_Menu_Trees_A.png", "T_Menu_Fog.png", "T_Menu_Flame.png", "T_Menu_Pip.png", "T_Menu_Box.png", "T_Menu_Tick.png", "T_Menu_Note_Soon.png"):
    im = Image.open(os.path.join(OUT, f)).convert("RGBA")
    im.thumbnail((520, 420))
    if x + im.width > card.width:
        x, y, rowh = 10, y + rowh + 10, 0
    card.alpha_composite(im, (x, y))
    x += im.width + 10
    rowh = max(rowh, im.height)
card.convert("RGB").save(os.path.join(W, "sheet_final.png"))
