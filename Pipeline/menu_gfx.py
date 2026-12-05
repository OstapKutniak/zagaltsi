# The GRAPHICS row of the menu's settings scroll, in the hand of menu_art.py (same font and ink):
#  - writes "GRAPHICS" on the scroll at row 0.67 (from the top);
#  - T_Menu_Gfx_Low / _Medium / _High: the three options, words on a transparent ground (clickable in the menu);
#    ArcherMenu.cs puts them on the line below (row 0.745), from the left edge of the captions.
# The scroll without the row is kept in menu_src/T_Menu_Panel_base.png, so running this again changes nothing.
#   python3.10 Pipeline/menu_gfx.py      (from the project folder)
import os
import shutil

from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.join(HERE, "..", "Assets", "RiguliteArcher", "Resources", "ArcherMenu")
BASE = os.path.join(HERE, "menu_src", "T_Menu_Panel_base.png")
FONT = r"C:\Windows\Fonts\palab.ttf"
INK = (58, 34, 16)
ROW = 0.67


def main():
    panel_path = os.path.join(ART, "T_Menu_Panel.png")
    if not os.path.exists(BASE):
        shutil.copy(panel_path, BASE)
    panel = Image.open(BASE).convert("RGBA")
    layer = Image.new("RGBA", panel.size, (0, 0, 0, 0))
    font = ImageFont.truetype(FONT, 36)
    ImageDraw.Draw(layer).text((panel.width * 0.25, panel.height * ROW - 18), "GRAPHICS", font=font, fill=INK + (235,))
    panel.alpha_composite(layer)
    panel.save(panel_path)

    font = ImageFont.truetype(FONT, 32)
    for name, text in (("Low", "LOW"), ("Medium", "MEDIUM"), ("High", "HIGH")):
        box = font.getbbox(text)
        pad = 10
        im = Image.new("RGBA", (box[2] - box[0] + pad * 2, box[3] - box[1] + pad * 2), (0, 0, 0, 0))
        ImageDraw.Draw(im).text((pad - box[0], pad - box[1]), text, font=font, fill=INK + (245,))
        im.save(os.path.join(ART, "T_Menu_Gfx_%s.png" % name))
        print(name, im.size)


if __name__ == "__main__":
    main()
