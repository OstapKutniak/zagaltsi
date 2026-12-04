# A listening reel of the reworked sounds, in the order they happen in the game:
#   running on grass, jump + landing, roll, dash | the Gel: hops, wind-up + jump, hit, death + burst |
#   the bat: wings, squeak, charge + bite, death + thud + burst.
# python -I scripts/sfx_reel2.py  ->  out/sfx_reel_v2.wav
import os
import numpy as np
from scipy.io import wavfile

SRC = r"D:\Temp\Work_Process\Rigulite_Archer\out\sfx"
SR = 44100


def clip(name):
    sr, x = wavfile.read(os.path.join(SRC, name + ".wav"))
    assert sr == SR, name
    return x.astype(np.float32) / 32768.0


events = []      # (time, clip name, volume)
t = 0.3


def at(dt, name, vol=1.0):
    events.append((t + dt, name, vol))


def gap(d):
    global t
    t += d


for i in range(8):                       # the run: a step every 0.3 s
    at(0, "step_%d" % (i % 4 + 1), 0.9)
    gap(0.3)
gap(0.5)
at(0, "jump"); at(0.55, "land"); gap(1.5)
at(0, "roll"); gap(1.2)
at(0, "dash"); gap(1.1)

for i in range(3):
    at(0, "gel_hop_%d" % (i % 2 + 1)); gap(0.55)
gap(0.3)
at(0, "gel_windup"); at(0.67, "gel_lunge"); gap(1.7)
at(0, "gel_hit_1"); gap(0.6)
at(0, "gel_hit_2"); gap(0.8)
at(0, "gel_die"); at(0.7, "gel_burst"); at(1.1, "gel_plip_1", 0.8); at(1.25, "gel_plip_3", 0.8); at(1.33, "gel_plip_2", 0.8); gap(2.4)

for i in range(8):                       # the bat's wings, 2 beats in 0.8 s
    at(0, "bat_flap_%d" % (i % 3 + 1), 0.35)
    gap(0.4)
at(0, "bat_squeak_1", 0.6); gap(0.7)
at(0, "bat_charge", 0.8); at(0.4, "bat_bite"); gap(1.3)
at(0, "bat_hit"); gap(0.7)
at(0, "bat_die"); at(20 / 30, "bat_thud", 0.8); at(26 / 30, "bat_burst"); gap(3.2)

out = np.zeros(int((t + 0.5) * SR), np.float32)
for when, name, vol in events:
    path = os.path.join(SRC, name + ".wav")
    if not os.path.exists(path):
        print("missing", name)
        continue
    x = clip(name) * vol
    a = int(when * SR)
    out[a:a + len(x)] += x[:max(0, len(out) - a)]
peak = float(np.abs(out).max())
if peak > 0.98:
    out *= 0.98 / peak
dst = r"D:\Temp\Work_Process\Rigulite_Archer\out\sfx_reel_v2.wav"
wavfile.write(dst, SR, (out * 32767).astype(np.int16))
print("reel %.1f s, peak %.2f -> %s" % (len(out) / SR, peak, dst))
