# python sheet_revive.py [cols] -> out/Archer_Revive_<view>.png (one sheet per view) + gifs
import sys, os, glob
from PIL import Image, ImageDraw
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
d = os.path.join(ROOT, "out", "render")
cols = int(sys.argv[1]) if len(sys.argv) > 1 else 10
tile = 200
views = sorted({os.path.basename(p).split("_")[0] for p in glob.glob(os.path.join(d, "*_*.png"))})
for v in views:
    fs = sorted(glob.glob(os.path.join(d, f"{v}_*.png")))
    ims = [Image.open(f).convert("RGB") for f in fs]
    rows = (len(ims) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * tile, rows * tile), (30, 30, 30))
    dr = ImageDraw.Draw(sheet)
    for i, (f, im) in enumerate(zip(fs, ims)):
        x, y = (i % cols) * tile, (i // cols) * tile
        sheet.paste(im.resize((tile, tile)), (x, y))
        dr.text((x + 4, y + 3), "f" + os.path.basename(f)[-7:-4], fill=(255, 255, 0))
    out = os.path.join(ROOT, "out", f"Archer_Revive_{v}.png")
    sheet.save(out)
    ims[0].save(os.path.join(ROOT, "out", f"Archer_Revive_{v}.gif"), save_all=True, append_images=ims[1:], duration=100, loop=0)
    print("sheet", out)
