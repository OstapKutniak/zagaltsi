# Archer_Revive (30 fps, 96 frames = 3.2 s): kneel by a fallen friend, channel blue magic into him, push, get up.
#   f0-4 counter-anticipation (rise, look down at the friend), f4-10 drop onto the right knee (squash on contact),
#   f10-16 settle, f16-70 channel (hands over the friend, a moving hold that grows: pulses get bigger and closer),
#   f70-74 gather (hands pulled to the chest), f75 = 2.5 s PUSH (the friend is up), f75-95 follow-through and stand up.
# Armature space: +X = character's left, -Y = forward, +Z = up. ("X", +) tilts an upward bone forward.
import math
from pose_lib import keyed, resolve
from anims import idle_spec, planted_legs, smooth, bump

S, C, PI = math.sin, math.cos, math.pi
PUSH = 75
LEN = 96


def kneel_legs(sp, drop=0.0):
    # left foot planted forward (knee up), right knee on the ground, right foot behind on its toes
    sp["iklL"] = {"target": (0.085, -0.22, 0.065), "pole": (0.12, -0.9, 0.5)}
    sp["LeftFoot"] = {"dir": (0.15, -1, -0.5)}
    sp["iklR"] = {"target": (-0.08, 0.095, 0.045 - drop * 0.3), "pole": (-0.09, -0.3, -0.6)}
    sp["RightFoot"] = {"dir": (-0.05, 0.55, -1)}
    return sp


def base():
    return idle_spec(0)


def antic():
    sp = {
        "loc": (0, 0.015, 0.025), "squash": 1.05,
        "Hips": [("X", -5), ("Z", -4)], "Spine": [("X", -4)], "Chest": [("X", -7)],
        "Neck": [("X", 4)], "Head": [("X", 14)],
        "ikL": {"target": (0.26, -0.06, 0.46), "pole": (0.5, 0.25, 0.6)},
        "LeftHand": [("Y", 10)],
        "ikR": {"target": (-0.25, -0.03, 0.46), "pole": (-0.5, 0.3, 0.6)},
        "RightHand": [("Y", -10)],
    }
    return planted_legs(sp, al=(0.10, -0.09, 0.065), ar=(-0.10, 0.03, 0.065), fdl=(0.25, -1, -0.45), fdr=(-0.4, -1, -0.45))


def drop():
    # contact: overshoots down, torso thrown forward, arms trail behind (they come forward next)
    sp = {
        "loc": (0, 0.02, -0.165), "squash": 0.92,
        "Hips": [("X", 16), ("Z", -6)], "Spine": [("X", 12)], "Chest": [("X", 18), ("Z", 4)],
        "Neck": [("X", 2)], "Head": [("X", 4)],
        "ikL": {"target": (0.22, -0.02, 0.27), "pole": (0.5, 0.3, 0.5)},
        "LeftHand": [("Y", 20)],
        "ikR": {"target": (-0.21, 0.0, 0.26), "pole": (-0.5, 0.3, 0.5)},
        "RightHand": [("Y", -20)],
    }
    return kneel_legs(sp, 0.02)


def settle():
    sp = {
        "loc": (0, 0.02, -0.14), "squash": 1.02,
        "Hips": [("X", 7), ("Z", -4)], "Spine": [("X", 5)], "Chest": [("X", 6), ("Z", 2)],
        "Neck": [("X", 3)], "Head": [("X", 13)],
        "ikL": {"target": (0.20, -0.17, 0.33), "pole": (0.5, 0.25, 0.25)},
        "LeftHand": {"frame": ((0.4, -1, -0.4), (0.1, -0.3, 1))},
        "ikR": {"target": (-0.19, -0.17, 0.325), "pole": (-0.5, 0.25, 0.25)},
        "RightHand": {"frame": ((-0.4, -1, -0.4), (-0.1, -0.3, 1))},
    }
    return kneel_legs(sp)


def channel(t):
    # 0..1 over the channel; the pulse (about 1.1 s, faster towards the end) grows, the body leans in and sways.
    # Upright enough that the big hood does not hide the hands from the game's camera: the arms reach forward and
    # out to the sides, palms down over the friend; the hands circle out of step (not mirrored).
    k = smooth((t - 16) / 48.0)
    ph = 2 * PI * (t - 16) / (22 - 6 * k)
    amp = 0.35 + 0.65 * k
    pulse = S(ph)
    tremble = 0.008 * k * S(t * 2.9)
    lean = 10 * k
    sway = 4 * amp * S(ph * 0.5)
    sp = {
        "loc": (0.01 * amp * S(ph * 0.5 - 0.5), -0.03 - 0.012 * k, -0.14 - 0.01 * amp * (0.5 + 0.5 * pulse)),
        "squash": 1.0 + 0.02 * amp * S(ph - 0.6),
        "Hips": [("X", 6 + lean * 0.3), ("Y", sway * 0.6), ("Z", -4 + 1.5 * S(ph * 0.5))],
        "Spine": [("X", 4 + lean * 0.4 + 2 * amp * pulse)],
        "Chest": [("X", 5 + lean + 6 * amp * S(ph - 0.5)), ("Y", sway), ("Z", 2 + 2 * S(ph * 0.5 - 0.4))],
        "Neck": [("X", 3)],
        "Head": [("X", 9 - 6 * smooth((t - 52) / 12.0) + 3 * amp * S(ph - 1.1)), ("Y", -0.5 * sway), ("Z", 4 * S(ph * 0.5 - 0.9))],
    }
    for side, sgn, off in (("L", 1, 0.0), ("R", -1, PI * 0.8)):
        r = 0.03 + 0.05 * amp
        cx, cy = r * C(ph + off) * sgn, r * S(ph + off)
        x = sgn * (0.19 - 0.025 * k + 0.04 * k) + cx * 0.7 + tremble * sgn
        y = -0.27 - 0.02 * k + cy * 0.6
        z = 0.35 - 0.06 * k + 0.04 * amp * S(ph - 0.3 + off) + tremble
        sp["ik" + side] = {"target": (x, y, z), "pole": (0.5 * sgn, 0.25, 0.2)}
        tilt = 10 * amp * S(ph - 0.8 + off)
        sp[("Left" if sgn > 0 else "Right") + "Hand"] = {
            "frame": ((0.35 * sgn, -1, -0.3 - 0.01 * tilt), (0.1 * sgn + 0.02 * tilt * sgn, -0.25, 1))}
    return kneel_legs(sp)


def gather():
    # anticipation of the push: hands drawn back to the chest, torso rises, a breath in
    sp = {
        "loc": (0, 0.0, -0.135), "squash": 1.05,
        "Hips": [("X", 6)], "Spine": [("X", 0)], "Chest": [("X", -6)],
        "Neck": [("X", 0)], "Head": [("X", -4)],
        "ikL": {"target": (0.08, -0.15, 0.48), "pole": (0.6, 0.2, 0.3)},
        "LeftHand": {"frame": ((-0.2, -1, 0.5), (1, 0, 0.3))},
        "ikR": {"target": (-0.08, -0.15, 0.475), "pole": (-0.6, 0.2, 0.3)},
        "RightHand": {"frame": ((0.2, -1, 0.5), (-1, 0, 0.3))},
    }
    return kneel_legs(sp)


def push():
    # the release: both palms thrown down at the friend, the body follows the hands, squashes
    sp = {
        "loc": (0, -0.04, -0.155), "squash": 0.93,
        "Hips": [("X", 10)], "Spine": [("X", 6)], "Chest": [("X", 6), ("Z", 0)],
        "Neck": [("X", 2)], "Head": [("X", 4)],
        "ikL": {"target": (0.22, -0.45, 0.27), "pole": (0.5, 0.1, 0.25)},
        "LeftHand": {"frame": ((0.2, -1, -0.8), (0.1, -0.6, 1))},
        "ikR": {"target": (-0.22, -0.45, 0.265), "pole": (-0.5, 0.1, 0.25)},
        "RightHand": {"frame": ((-0.2, -1, -0.8), (-0.1, -0.6, 1))},
    }
    return kneel_legs(sp, 0.01)


def recoil():
    # the magic kicks back: hands spring up and open, torso back, head up (relief)
    sp = {
        "loc": (0, 0.03, -0.13), "squash": 1.03,
        "Hips": [("X", 6)], "Spine": [("X", 0)], "Chest": [("X", -6)],
        "Neck": [("X", -2)], "Head": [("X", -6), ("Z", 6)],
        "ikL": {"target": (0.30, -0.22, 0.50), "pole": (0.5, 0.1, 0.3)},
        "LeftHand": {"frame": ((0.8, -0.4, 0.5), (0.6, 0.2, 0.8))},
        "ikR": {"target": (-0.30, -0.21, 0.49), "pole": (-0.5, 0.1, 0.3)},
        "RightHand": {"frame": ((-0.8, -0.4, 0.5), (-0.6, 0.2, 0.8))},
    }
    return kneel_legs(sp)


def rise():
    # pushing up off the front knee: weight forward over the left foot, then up past rest (overshoot)
    sp = {
        "loc": (0, -0.03, -0.11), "squash": 0.97,
        "Hips": [("X", 14)], "Spine": [("X", 4)], "Chest": [("X", 2)],
        "Neck": [("X", 0)], "Head": [("X", -3), ("Z", 4)],
        "ikL": {"target": (0.09, -0.15, 0.21), "pole": (0.5, 0.2, 0.5)},
        "LeftHand": {"frame": ((0.1, -1, -0.6), (0, -0.4, 1))},
        "ikR": {"target": (-0.22, -0.04, 0.34), "pole": (-0.5, 0.3, 0.5)},
    }
    sp["iklL"] = {"target": (0.09, -0.13, 0.065), "pole": (0.12, -0.9, 0.5)}
    sp["LeftFoot"] = {"dir": (0.2, -1, -0.45)}
    sp["iklR"] = {"target": (-0.09, 0.05, 0.08), "pole": (-0.1, -0.8, 0.2)}
    sp["RightFoot"] = {"dir": (-0.2, -0.2, -1)}
    return sp


def up():
    sp = idle_spec(0)
    sp = dict(sp)
    sp["loc"] = (-0.022, 0.0, -0.005)
    sp["squash"] = 1.04
    sp["Head"] = [("X", -10), ("Z", 8)]
    sp["Hips"] = [("Y", 4), ("Z", -6)]
    sp["Chest"] = [("Y", -2), ("X", -4)]
    return sp


def revive():
    keys = [(0, base(), "io"), (3, antic(), "out"), (5, antic(), "lin"), (10, drop(), "in"), (15, settle(), "out")]
    keys.append((18, channel(18), "io"))
    for t in range(20, 65, 2):
        keys.append((t, channel(t), "lin"))      # a continuous moving hold: no stop at every key
    keys += [(68, gather(), "io"), (71, gather_hold(), "lin"), (74, push_arc(), "in"), (PUSH, push(), "out"),
             (77, push_hold(), "lin"), (80, recoil(), "out"), (84, rise(), "io"), (92, up(), "io"), (LEN - 1, up_settle(), "io")]
    return keyed(keys, delays={"Head": 1.5, "Neck": 1.0, "Chest": 0.4, "Spine": 0.2,
                               "LeftHand": 0.3, "RightHand": 0.5, "LeftLowerArm": -0.6, "RightLowerArm": -0.4,
                               "LeftUpperArm": -0.3, "RightUpperArm": -0.2})


def gather_hold():
    sp = gather()
    sp["loc"] = (0, 0.005, -0.135)
    sp["Chest"] = [("X", -7)]
    sp["Head"] = [("X", -6)]
    return sp


def push_arc():
    # on the way out: the hands travel over an arc (up and forward, then down onto the friend)
    sp = push()
    sp["ikL"] = {"target": (0.12, -0.25, 0.40), "pole": (0.5, 0.1, 0.25)}
    sp["ikR"] = {"target": (-0.12, -0.25, 0.395), "pole": (-0.5, 0.1, 0.25)}
    sp["Chest"] = [("X", 0)]
    sp["Head"] = [("X", 0)]
    sp["squash"] = 1.0
    sp["loc"] = (0, -0.02, -0.14)
    return sp


def push_hold():
    sp = push()
    sp["ikL"] = {"target": (0.23, -0.46, 0.26), "pole": (0.5, 0.1, 0.25)}
    sp["ikR"] = {"target": (-0.23, -0.46, 0.255), "pole": (-0.5, 0.1, 0.25)}
    sp["Chest"] = [("X", 8)]
    sp["squash"] = 0.95
    return sp


def up_settle():
    sp = dict(idle_spec(0))
    sp["loc"] = (-0.022, 0.0, -0.012)
    sp["squash"] = 0.99
    return sp
