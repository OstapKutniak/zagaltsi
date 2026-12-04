# Clips for the main menu: the archer sits by the campfire (no weapon in hand: the menu hides them).
# Armature space: +X = character's left, -Y = forward, +Z = up. The seat's top is SEAT above the ground; the
# character's origin stands SEAT_FRONT in front of the seat's middle, so the shins hang down in front of it.
#   Archer_Menu_Sit      loop: leaning forward, fists on the knees, looking into the fire, a glance to the right
#   Archer_Menu_SitBack  loop: leaning back on both hands, looking up at the sky, a glance to the left
from anims import planted_legs, smooth, bump, S, C, PI

SEAT = 0.17
SIT_LEN = 150


def sit_spec(t, back):
    ph = 2 * PI * t / SIT_LEN
    br = 0.5 - 0.5 * C(2 * ph)                    # two slow breaths a loop
    sway = S(ph)
    if back:
        look = bump(t, 82, 132)                   # a long look to the side
        nod = 0.0
    else:
        look = bump(t, 60, 104)
        nod = bump(t, 118, 140)                   # a small nod at the fire afterwards
    if back:
        sp = {
            "loc": (0.004 * sway, 0.012, -0.088 - 0.003 * br),
            "squash": 1.0 + 0.008 * br,
            "Hips": [("X", -15), ("Y", 1.0 * sway)],
            "Spine": [("X", -5 - 1.0 * br), ("Y", -1.0 * sway)],
            "Chest": [("X", -3 - 2.5 * br)],
            "Neck": [("X", 2), ("Z", 14 * look)],
            "Head": [("X", -10 + 2 * S(ph - 1.0) + 9 * look), ("Z", 30 * look), ("Y", 3 * sway - 4 * look)],
            "ikL": {"target": (0.150, 0.085, 0.292 - 0.002 * br), "pole": (0.55, 0.9, 0.5)},
            "LeftHand": {"frame": ((0.12, 0.05, -1.0), (1.0, 0.0, 0.1))},
            "ikR": {"target": (-0.150, 0.085, 0.292 - 0.002 * br), "pole": (-0.55, 0.9, 0.5)},
            "RightHand": {"frame": ((-0.12, 0.05, -1.0), (-1.0, 0.0, 0.1))},
            "bowgrip": False,
        }
        feet = dict(al=(0.082, -0.185 - 0.008 * S(ph * 2 - 0.6), 0.068), ar=(-0.090, -0.165, 0.065),
                    fdl=(0.30, -1, -0.30), fdr=(-0.35, -1, -0.40), pole_l=(0.12, -0.6, 0.7), pole_r=(-0.14, -0.6, 0.7))
    else:
        sp = {
            "loc": (0.003 * sway, -0.004, -0.086 - 0.003 * br),
            "squash": 1.0 + 0.008 * br,
            "Hips": [("X", -5)],
            "Spine": [("X", 8 + 1.5 * br), ("Y", 1.0 * sway)],
            "Chest": [("X", 9 + 2.5 * br), ("Z", -3 * look)],
            "Neck": [("X", -3), ("Z", -12 * look)],
            "Head": [("X", 5 - 9 * look + 7 * nod), ("Z", -26 * look), ("Y", 2.5 * S(ph + 0.6) + 4 * look)],
            "ikL": {"target": (0.108, -0.118, 0.292 + 0.004 * br), "pole": (0.7, 0.35, 0.38)},
            "LeftHand": {"frame": ((-0.25, -1.0, -0.42), (0.15, -0.3, 1.0))},
            "ikR": {"target": (-0.108, -0.118, 0.292 + 0.004 * br), "pole": (-0.7, 0.35, 0.38)},
            "RightHand": {"frame": ((0.25, -1.0, -0.42), (-0.15, -0.3, 1.0))},
            "bowgrip": False,
        }
        feet = dict(al=(0.090, -0.160, 0.065), ar=(-0.090, -0.160, 0.065),
                    fdl=(0.32, -1, -0.45), fdr=(-0.32, -1, -0.45), pole_l=(0.14, -0.6, 0.7), pole_r=(-0.14, -0.6, 0.7))
    return planted_legs(sp, **feet)


def _clip(back):
    from pose_lib import proc
    return lambda: proc(lambda t: sit_spec(t, back))


ACTIONS = {
    # name: (fn, (start, end), loop)
    "Archer_Menu_Sit": (_clip(False), (0, SIT_LEN), True),
    "Archer_Menu_SitBack": (_clip(True), (0, SIT_LEN), True),
}
