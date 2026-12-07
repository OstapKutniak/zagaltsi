# Rigulite Archer: every sound effect of the game, synthesised (no samples, nothing downloaded).
# python -I scripts/sfx_gen.py  ->  out/sfx/*.wav  (44.1 kHz, mono, 16 bit) + out/sfx/_levels.txt
# Timings inside the clips follow the animations (scripts/anim_contacts.py, scripts/foot_contacts.py).
import os, wave
import numpy as np
import scipy.signal as sg

SR = 44100
OUT = r"D:\Temp\Work_Process\Rigulite_Archer\out\sfx"
rng = np.random.default_rng(20261204)
os.makedirs(OUT, exist_ok=True)


# ------------------------------------------------------------------ toolkit
def n_(d):
    return max(1, int(round(SR * d)))

def tt(d):
    return np.arange(n_(d)) / SR

def noise(d):
    return rng.standard_normal(n_(d))

def lp(x, f, order=2):
    return sg.sosfilt(sg.butter(order, min(f, SR * 0.45) / (SR / 2), 'low', output='sos'), x)

def hp(x, f, order=2):
    return sg.sosfilt(sg.butter(order, f / (SR / 2), 'high', output='sos'), x)

def bp(x, f1, f2, order=2):
    return sg.sosfilt(sg.butter(order, [f1 / (SR / 2), min(f2, SR * 0.45) / (SR / 2)], 'band', output='sos'), x)

def svf(x, fc, q=0.8, mode='bp'):
    """State variable filter whose cut-off may change over the sound (fc: number or array, Hz)."""
    n = len(x)
    fc = np.broadcast_to(np.asarray(fc, dtype=float), (n,))
    g = np.tan(np.pi * np.clip(fc, 20, SR * 0.45) / SR)
    k = 1.0 / q
    out = np.empty(n)
    ic1 = ic2 = 0.0
    lpm, bpm, hpm = mode == 'lp', mode == 'bp', mode == 'hp'
    for i in range(n):
        gi = g[i]
        a1 = 1.0 / (1.0 + gi * (gi + k))
        a2 = gi * a1
        a3 = gi * a2
        v3 = x[i] - ic2
        v1 = a1 * ic1 + a2 * v3
        v2 = ic2 + a2 * ic1 + a3 * v3
        ic1 = 2.0 * v1 - ic1
        ic2 = 2.0 * v2 - ic2
        out[i] = v2 if lpm else (v1 * k if bpm else x[i] - k * v1 - v2)
    return out

def curve(d, pts, power=1.0):
    """Envelope through (time, value) points."""
    t = tt(d)
    xs = [p[0] for p in pts]
    ys = [p[1] for p in pts]
    e = np.interp(t, xs, ys)
    return e ** power if power != 1.0 else e

def decay(d, tau, attack=0.002):
    t = tt(d)
    return np.minimum(1.0, t / max(attack, 1e-5)) * np.exp(-np.maximum(0.0, t - attack) / tau)

def glide(d, f0, f1, shape=1.0):
    """Pitch from f0 to f1, exponential; shape < 1 moves early, > 1 late."""
    k = np.linspace(0.0, 1.0, n_(d)) ** shape
    return f0 * (f1 / f0) ** k

def osc(f, kind='sin', phase=0.0, duty=0.5):
    ph = phase + np.cumsum(np.asarray(f, dtype=float)) / SR
    if kind == 'sin':
        return np.sin(2 * np.pi * ph)
    fr = ph % 1.0
    if kind == 'saw':
        return 2.0 * fr - 1.0
    if kind == 'tri':
        return 4.0 * np.abs(fr - 0.5) - 1.0
    if kind == 'pulse':
        return np.where(fr < duty, 1.0, -1.0)
    raise ValueError(kind)

def joined(d, *parts):
    """Pitch curves one after another, exactly as long as the sound."""
    f = np.concatenate(parts)
    n = n_(d)
    return f[:n] if len(f) >= n else np.concatenate([f, np.full(n - len(f), f[-1])])

def tone(d, f, kind='sin'):
    return osc(np.full(n_(d), float(f)), kind)

def place(*layers, length=None):
    """Mix of (signal, start in seconds, gain)."""
    end = max(int(round(s * SR)) + len(x) for x, s, g in layers)
    n = max(end, n_(length) if length else 0)
    out = np.zeros(n)
    for x, s, g in layers:
        i = int(round(s * SR))
        out[i:i + len(x)] += x * g
    return out

def add(*xs):
    """Sum of sounds of different lengths (all start together)."""
    out = np.zeros(max(len(x) for x in xs))
    for x in xs:
        out[:len(x)] += x
    return out

def fade(x, a=0.002, r=0.012):
    x = x.copy()
    na, nr = min(len(x) // 2, n_(a)), min(len(x) // 2, n_(r))
    x[:na] *= np.linspace(0, 1, na)
    x[-nr:] *= np.linspace(1, 0, nr) ** 2
    return x

def soft(x, drive=1.5):
    return np.tanh(x * drive) / np.tanh(drive)

def room(x, wet=0.14, size=0.28, bright=5200, pre=0.012, tail=None):
    """A little air around a sound: the game is out of doors, so only a short soft tail (magic only)."""
    wet = wet * 0.45
    size = size * 0.6
    tail = tail if tail is not None else size * 6.0      # down to -52 dB, so it never ends in a step
    ir = noise(tail) * np.exp(-tt(tail) / size)
    ir = lp(hp(ir, 180), bright)
    ir[:n_(0.004)] *= np.linspace(0, 1, n_(0.004))
    ir /= np.sqrt(np.sum(ir ** 2)) + 1e-9
    w = sg.fftconvolve(x, ir)
    out = np.zeros(len(w) + n_(pre))
    out[:len(x)] += x
    out[n_(pre):n_(pre) + len(w)] += w * wet
    return out

def dry(x, wet=0.0, size=0.0, bright=0.0):
    """Things that touch the ground or the hand: no echo at all."""
    return x

def rustle(d, f1=350, f2=2600, attack=0.012, tau=0.04):
    """Grass and cloth giving way: soft noise that swells and goes, nothing sharp in it."""
    return bp(noise(d), f1, f2) * decay(d, tau, attack)

def bubbles(d, rate, f, tau_scale=1.0, rise=0.5, spread=0.22):
    """A stream of bubbles. rate and f are numbers or (start, end): how many a second and how high."""
    n = n_(d)
    out = np.zeros(n + n_(0.2))
    r0, r1 = (rate, rate) if np.isscalar(rate) else rate
    f0, f1 = (f, f) if np.isscalar(f) else f
    t = rng.uniform(0, 1.0 / max(r0, 1e-3))
    while t < d:
        k = t / d
        fq = f0 * (f1 / f0) ** k * (1.0 + rng.uniform(-spread, spread))
        tau = float(np.clip(6.0 / fq, 0.004, 0.035)) * tau_scale      # a big bubble rings longer
        b = bubble(tau * 5, fq, rise=rise, tau=tau) * rng.uniform(0.5, 1.0)
        i = int(t * SR)
        out[i:i + len(b)] += b
        t += rng.exponential(1.0 / (r0 + (r1 - r0) * k))
    return out[:n + n_(0.1)]

def splash(d, bright=5000, tau=0.06, dark=600):
    """Water thrown about: noise whose top closes quickly."""
    f = dark + (bright - dark) * np.exp(-tt(d) / (tau * 0.8))
    return svf(noise(d), f, 0.8, 'lp') * decay(d, tau, 0.002)

def bell(d, f, partials=((1, 1), (2.76, 0.45), (5.4, 0.22), (8.9, 0.1)), tau=0.3, bend=0.0):
    """Struck-metal / chime tone: inharmonic partials, the high ones die first."""
    t = tt(d)
    out = np.zeros(len(t))
    for ratio, amp in partials:
        fr = f * ratio * (1.0 + bend * np.exp(-t / 0.03))
        if np.max(fr) > SR * 0.45:
            continue
        out += amp * osc(fr) * np.exp(-t / (tau / (ratio ** 0.6)))
    return out * np.minimum(1.0, t / 0.0015)

def chime(d, f, tau=0.35):
    """Softer, more musical: harmonic partials."""
    return bell(d, f, partials=((1, 1), (2, 0.38), (3, 0.14), (4.02, 0.07)), tau=tau)

def pluck(d, f, damp=0.5, decay_=0.996, bright=1.0):
    """Karplus-Strong string."""
    n = n_(d)
    period = max(2, int(round(SR / f)))
    buf = rng.uniform(-1, 1, period)
    if bright < 1.0:
        buf = lp(buf, 1500 + 9000 * bright, 1)
    out = np.empty(n)
    prev = 0.0
    for i in range(n):
        j = i % period
        v = buf[j]
        out[i] = v
        buf[j] = decay_ * (damp * v + (1.0 - damp) * prev)
        prev = v
    return out

def thump(d, f0, f1, tau, drop=0.03, drive=1.0):
    """Low body of an impact: a sine that falls in pitch."""
    t = tt(d)
    f = f1 + (f0 - f1) * np.exp(-t / drop)
    x = osc(f) * np.exp(-t / tau) * np.minimum(1.0, t / 0.0015)
    return soft(x, drive) if drive != 1.0 else x

def burst(d, f1, f2, tau, attack=0.002, order=2):
    """Filtered noise hit."""
    return bp(noise(d), f1, f2, order) * decay(d, tau, attack)

def whoosh(d, f0, f1, f2=None, q=1.1, attack=0.3, shape=1.0, flutter=0.0, rate=22.0):
    """Air / cloth: noise through a band that sweeps; flutter adds the flap of cloth."""
    n = n_(d)
    k = np.linspace(0, 1, n)
    if f2 is None:
        f = f0 * (f1 / f0) ** (k ** shape)
    else:
        f = np.where(k < attack, f0 * (f1 / f0) ** (k / attack), f1 * (f2 / f1) ** ((k - attack) / (1 - attack)))
    x = svf(noise(d), f, q, 'bp')
    env = np.where(k < attack, (k / attack) ** 1.5, ((1 - k) / (1 - attack)) ** 1.8)
    if flutter > 0:
        lfo = lp(noise(d), rate, 2)
        lfo = lfo / (np.max(np.abs(lfo)) + 1e-9)
        env = env * (1.0 - flutter + flutter * (0.5 + 0.5 * lfo) * 2.0).clip(0.0, 2.0)
    return x * env

def bubble(d, f0, rise=0.6, tau=0.02):
    """A drop / bubble: a sine that climbs as it dies."""
    t = tt(d)
    return osc(f0 * (1.0 + rise * t / d)) * np.exp(-t / tau) * np.minimum(1.0, t / 0.001)

def crackle(d, rate, f1, f2, tau=0.004):
    """Sparse grains: debris, sparks, paper."""
    n = n_(d)
    x = np.zeros(n)
    hits = rng.random(n) < rate / SR
    x[hits] = rng.uniform(0.3, 1.0, int(hits.sum())) * rng.choice([-1, 1], int(hits.sum()))
    grain = bp(noise(tau * 6), f1, f2) * np.exp(-tt(tau * 6) / tau)
    return sg.fftconvolve(x, grain)[:n]

def voice(d, f, formant, q=5.0, kind='pulse', duty=0.3, formant2=None, q2=6.0):
    """Cartoon throat: a buzzy tone through one or two moving formants."""
    src = osc(f, kind, duty=duty)
    out = svf(src, formant, q, 'bp')
    if formant2 is not None:
        out = out + 0.6 * svf(src, formant2, q2, 'bp')
    return out

levels = []

def save(name, x, peak=0.8, tail_fade=0.02, loop=False):
    x = np.asarray(x, dtype=float)
    if not loop:
        # the silent end of the room's tail is not kept
        loud = np.nonzero(np.abs(x) > np.max(np.abs(x)) * 0.002)[0]
        x = x[:min(len(x), loud[-1] + n_(0.03))]
    x = hp(x, 28, 2)                      # no rumble below hearing, no DC
    x = fade(x, 0.0015, tail_fade)
    m = np.max(np.abs(x)) + 1e-12
    x = x / m * peak
    rms = float(np.sqrt(np.mean(x ** 2)))
    levels.append((name, len(x) / SR, peak, rms))
    pcm = np.clip(x * 32767.0, -32767, 32767).astype('<i2')
    with wave.open(os.path.join(OUT, name + ".wav"), 'wb') as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())


# ------------------------------------------------------------------ the archer
def footstep(v):
    """A light foot on grass: the blades give way under the heel, then under the toe; a dull pat below."""
    lo = [330, 380, 300, 420][v]
    heel = rustle(0.12, lo, 2400, 0.008, [0.026, 0.022, 0.03, 0.024][v])
    toe = rustle(0.12, lo * 1.3, 3000, 0.012, [0.032, 0.036, 0.028, 0.034][v])
    pat = thump(0.1, [88, 80, 95, 84][v], 48, 0.022)
    blades = crackle(0.12, 260, 1200, 4200, 0.0025) * decay(0.12, 0.04, 0.012)
    x = place((heel, 0, 0.8), (toe, [0.028, 0.024, 0.032, 0.026][v], 0.6), (pat, 0.002, 0.5), (blades, 0.01, 0.1))
    return lp(x, 3600)

def stomp(strength=1.0):
    """Weight coming down on turf."""
    low = thump(0.24, 105, 44, 0.045 + 0.02 * strength, drive=1.3)
    body = lp(noise(0.14), 240) * decay(0.14, 0.035)
    grass = rustle(0.2, 300, 2200, 0.008, 0.045)
    return lp(place((low, 0, 1.0), (body, 0, 0.6), (grass, 0.004, 0.45 * strength)), 3200)

def jump():
    push = footstep(1)
    cloth = whoosh(0.22, 320, 1100, 520, q=0.8, attack=0.35, flutter=0.3)
    return lp(place((push, 0, 1.0), (cloth, 0.015, 0.7)), 3800)

def land():
    x = place((stomp(1.0), 0, 1.0), (whoosh(0.18, 1100, 420, q=0.8, attack=0.1, flutter=0.35), 0.02, 0.4))
    return lp(x, 3600)

def roll():
    # off the ground at 0.10 s, in the air, back on the shoulder at 0.47 s, up by 0.75 s
    cloth = whoosh(0.5, 280, 1100, 440, q=0.8, attack=0.4, flutter=0.55, rate=26)
    over = rustle(0.3, 300, 2000, 0.03, 0.08)                     # the body going over the grass
    x = place((footstep(2), 0.07, 0.9), (cloth, 0.06, 0.8), (stomp(0.6), 0.47, 0.8), (over, 0.46, 0.6),
              (footstep(0), 0.62, 0.5), (footstep(3), 0.7, 0.35))
    return lp(x, 3800)

def dash():
    air = whoosh(0.28, 500, 2600, 900, q=1.3, attack=0.2)
    cloth = whoosh(0.24, 300, 900, q=0.8, attack=0.25, flutter=0.5, rate=35)
    return lp(place((air, 0, 0.9), (cloth, 0.02, 0.6), (footstep(1), 0, 0.5)), 4500)

def hurt():
    hit = thump(0.2, 190, 62, 0.045, drive=1.8)
    slap = burst(0.12, 500, 2800, 0.028, 0.001)
    t = tt(0.32)
    sting = (osc(np.full(len(t), 311.0), 'tri') + osc(np.full(len(t), 330.0), 'tri')) * np.exp(-t / 0.09)
    sting = lp(sting, 1800)
    cloth = whoosh(0.22, 500, 1500, 600, q=0.9, attack=0.2, flutter=0.5)
    return dry(place((hit, 0, 1.0), (slap, 0, 0.8), (sting, 0.004, 0.22), (cloth, 0.03, 0.4)), wet=0.12, size=0.2)

def death():
    # knees at 0.27 s, the body on the floor at 0.62 s, settles at 0.87 s
    d = 0.75
    t = tt(d)
    f = glide(d, 233, 82, 1.2) * (1.0 + 0.012 * np.sin(2 * np.pi * 5.5 * t))
    sad = lp(osc(f, 'tri'), 900) * curve(d, [(0, 0), (0.06, 1), (0.45, 0.6), (d, 0)])
    cloth = whoosh(0.6, 300, 1100, 380, q=0.8, attack=0.5, flutter=0.5, rate=18)
    x = place((sad, 0.0, 0.3), (cloth, 0.08, 0.6), (stomp(0.4), 0.27, 0.45), (stomp(1.2), 0.62, 1.0),
              (rustle(0.3, 300, 1800, 0.01, 0.08), 0.62, 0.5), (stomp(0.5), 0.87, 0.35))
    return lp(x, 3800)

def revive():
    notes = [523.25, 659.25, 783.99, 1046.5]
    layers = [(chime(0.6, f, 0.28), 0.05 + i * 0.07, 0.8 - i * 0.08) for i, f in enumerate(notes)]
    air = whoosh(0.55, 500, 4200, q=1.0, attack=0.75, shape=0.8)
    shimmer = hp(noise(0.5), 6000) * curve(0.5, [(0, 0), (0.3, 1), (0.5, 0)], 2) * 0.5
    return room(place(*layers, (air, 0, 0.35), (shimmer, 0.05, 0.12)), wet=0.3, size=0.5)

def swap():
    cloth = whoosh(0.16, 400, 1600, 700, q=0.8, attack=0.4, flutter=0.5, rate=30)
    clack = add(burst(0.05, 800, 2400, 0.008, 0.0008), 0.6 * thump(0.05, 420, 300, 0.012))
    strap = burst(0.07, 1500, 5000, 0.014, 0.002)
    return dry(place((cloth, 0, 0.7), (clack, 0.09, 1.0), (strap, 0.13, 0.3)), wet=0.1, size=0.15)


# ------------------------------------------------------------------ weapons
def bow_draw():
    d = 0.2
    rate = glide(d, 38, 105, 0.8)
    pulses = np.maximum(0.0, osc(rate, 'saw')) ** 6
    x = pulses * (0.4 + 0.6 * noise(d))
    creak = svf(x, glide(d, 1300, 1900), 9, 'bp') + 0.5 * svf(x, 3300, 10, 'bp')
    return creak * curve(d, [(0, 0), (0.03, 1), (d - 0.03, 0.8), (d, 0)])

def bow_shot(v):
    f = [158, 146, 171][v]
    string = pluck(0.3, f, damp=0.42, decay_=0.972, bright=0.8) * decay(0.3, 0.07, 0.0008)
    string = bp(string, 110, 4200)
    snap = hp(noise(0.012), 2500) * decay(0.012, 0.002, 0.0003)
    limb = thump(0.1, 210, 120, 0.02)
    arrow = whoosh(0.26, [3400, 3000, 3800][v], 900, q=1.5, attack=0.1, shape=0.7)
    x = place((string, 0, 0.9), (snap, 0, 0.55), (limb, 0, 0.6), (arrow, 0.008, 0.6))
    return dry(x, wet=0.1, size=0.18)

def rune_shot():
    b = bell(0.5, 1568, tau=0.16, bend=0.25) + 0.6 * bell(0.5, 2349, tau=0.12)
    up = osc(glide(0.14, 900, 3200, 0.6)) * curve(0.14, [(0, 0), (0.02, 1), (0.14, 0)], 2)
    spark = crackle(0.3, 500, 5000, 12000, 0.001) * decay(0.3, 0.1, 0.005)
    return room(place((b, 0, 0.8), (up, 0, 0.25), (spark, 0.01, 0.3)), wet=0.28, size=0.4)

def crossbow_shot(v):
    latch = svf(noise(0.02), 2700, 7, 'bp') * decay(0.02, 0.003, 0.0003)
    prod = pluck(0.22, [96, 104][v], damp=0.35, decay_=0.955, bright=0.6) * decay(0.22, 0.045, 0.0008)
    knock = thump(0.14, 170, 70, 0.03, drive=1.6)
    stock = burst(0.08, 280, 900, 0.018, 0.001)
    bolt = whoosh(0.2, 4600, 1300, q=1.8, attack=0.08, shape=0.6)
    x = place((latch, 0, 0.7), (prod, 0.003, 0.9), (knock, 0.003, 0.9), (stock, 0.003, 0.7), (bolt, 0.01, 0.55))
    return dry(x, wet=0.1, size=0.18)

def crossbow_reload():
    # the string is pulled back over 0.28 s, the latch takes it at 0.29 s
    def click(f, g):
        return (svf(noise(0.016), f, 6, 'bp') * decay(0.016, 0.0028, 0.0003) + 0.3 * bell(0.016, f * 1.4, tau=0.006)) * g
    times = np.cumsum([0.0, 0.062, 0.056, 0.05, 0.044, 0.038, 0.03])
    layers = [(click(2100 + 130 * i, 0.45 + 0.05 * i), 0.01 + t, 1.0) for i, t in enumerate(times)]
    d = 0.28
    rate = glide(d, 45, 120)
    stretch = svf(np.maximum(0, osc(rate, 'saw')) ** 5 * (0.5 + 0.5 * noise(d)), glide(d, 900, 1500), 8, 'bp')
    stretch *= curve(d, [(0, 0), (0.05, 0.6), (d - 0.02, 1), (d, 0)])
    latch = add(burst(0.05, 700, 2600, 0.008, 0.0005), 0.8 * thump(0.06, 330, 200, 0.014), 0.4 * bell(0.06, 2900, tau=0.012))
    return dry(place(*layers, (stretch, 0.01, 0.35), (latch, 0.29, 1.0)), wet=0.1, size=0.15)

def staff_charge():
    d = 0.3
    f = glide(d, 240, 520, 0.8)
    hum = osc(f) + 0.6 * osc(f * 1.503) + 0.3 * osc(f * 2.01)
    hum *= curve(d, [(0, 0), (0.08, 0.5), (d - 0.01, 1), (d, 0)], 1.5)
    air = hp(noise(d), 5000) * curve(d, [(0, 0), (d - 0.02, 1), (d, 0)], 2.5)
    return place((hum, 0, 0.8), (air, 0, 0.3))

def staff_shot(v):
    d = 0.24
    f = glide(d, [1050, 1180][v], [330, 380][v], 0.55)
    mod = osc(f * 3.0) * np.exp(-tt(d) / 0.05) * 2.2
    pew = np.sin(2 * np.pi * np.cumsum(f) / SR + mod) * decay(d, 0.07, 0.003)
    puff = whoosh(0.2, 1200, 4500, 1500, q=1.1, attack=0.15)
    ring = bell(0.4, [1760, 1976][v], tau=0.11)
    return room(place((pew, 0, 0.9), (puff, 0, 0.45), (ring, 0.004, 0.3)), wet=0.24, size=0.35)

def orb_hit():
    pop = burst(0.1, 400, 5000, 0.02, 0.0008)
    low = thump(0.12, 240, 90, 0.03)
    blips = [(bell(0.2, f, tau=0.05, bend=-0.1), 0.01 + i * 0.028, 0.5 - i * 0.08) for i, f in enumerate([3136, 2637, 2093, 1568])]
    spark = crackle(0.25, 700, 5000, 13000, 0.001) * decay(0.25, 0.07, 0.003)
    return room(place((pop, 0, 0.9), (low, 0, 0.7), *blips, (spark, 0.005, 0.35)), wet=0.24, size=0.3)

def orb_fizz():
    air = whoosh(0.24, 5200, 1500, q=1.0, attack=0.12)
    f = glide(0.2, 1500, 700)
    whistle = osc(f) * decay(0.2, 0.06, 0.01)
    spark = crackle(0.2, 500, 5000, 12000, 0.001) * decay(0.2, 0.07, 0.003)
    return place((air, 0, 0.8), (whistle, 0, 0.18), (spark, 0, 0.3))

def arrow_wall(v):
    f = [250, 225, 275][v]
    thunk = thump(0.12, f, f * 0.6, 0.022, drive=1.5)
    knock = burst(0.05, [800, 700, 900][v], [2400, 2000, 2800][v], 0.009, 0.0005)
    chip = crackle(0.1, 500, 3000, 9000, 0.0012) * decay(0.1, 0.03, 0.002)
    t = tt(0.24)
    shaft = (np.sin(2 * np.pi * (f * 1.9) * t) * (0.5 + 0.5 * np.sin(2 * np.pi * 47 * t))) * np.exp(-t / 0.055)
    return dry(place((thunk, 0, 1.0), (knock, 0, 0.8), (chip, 0.004, 0.25), (shaft, 0.006, 0.22)), wet=0.15, size=0.22)

def arrow_hit(v):
    thud = thump(0.12, [180, 165, 200][v], 85, 0.03, drive=1.6)
    meat = lp(noise(0.1), [1100, 950, 1300][v]) * decay(0.1, 0.022, 0.001)
    d = 0.09
    squelch = svf(noise(d), glide(d, 1500, 420), 2.5, 'bp') * decay(d, 0.03, 0.006)
    return place((thud, 0, 0.9), (meat, 0, 0.9), (squelch, 0.012, 0.5))


# ------------------------------------------------------------------ staff skills
def skill_aim():
    return room(place((chime(0.25, 1318.5, 0.07), 0, 0.8), (chime(0.25, 1975.5, 0.05), 0.012, 0.45)), wet=0.2, size=0.25)

def deny():
    def tick():
        return lp(tone(0.06, 196, 'pulse'), 900) * decay(0.06, 0.016, 0.002)
    return place((tick(), 0, 1.0), (tick(), 0.085, 0.8))

def cast_start():
    d = 0.3
    air = whoosh(d, 350, 2800, q=1.2, attack=0.9, shape=1.2)
    f = glide(d, 160, 460, 1.3)
    hum = (osc(f) + 0.5 * osc(f * 2.0)) * curve(d, [(0, 0), (d - 0.015, 1), (d, 0)], 2)
    return place((air, 0, 0.8), (hum, 0, 0.45))

def shockwave():
    # the wave runs 6 m in 0.4 s
    low = lp(noise(0.8), 210, 3) * curve(0.8, [(0, 0), (0.015, 1), (0.4, 0.75), (0.8, 0)], 1.4)
    sub = thump(0.6, 105, 40, 0.2, drop=0.12, drive=2.0)
    roar = whoosh(0.75, 2600, 300, q=0.9, attack=0.06, shape=0.6)
    tear = svf(noise(0.45), glide(0.45, 700, 3800, 1.4), 1.6, 'bp') * curve(0.45, [(0, 0.2), (0.38, 1), (0.45, 0)], 1.5)
    spark = crackle(0.7, 600, 3500, 11000, 0.001) * curve(0.7, [(0, 1), (0.4, 0.8), (0.7, 0)])
    x = place((low, 0, 1.0), (sub, 0, 1.0), (roar, 0, 0.8), (tear, 0, 0.3), (spark, 0.02, 0.3))
    return room(soft(x / np.max(np.abs(x)), 1.6), wet=0.22, size=0.4)

def rune_draw():
    # the circle draws itself over 0.8 s
    d = 0.8
    f = glide(d, 520, 1040, 0.9)
    line = (osc(f) + 0.4 * osc(f * 1.5)) * curve(d, [(0, 0), (0.1, 0.6), (d - 0.05, 1), (d, 0)])
    lfo = 0.5 + 0.5 * np.sin(2 * np.pi * np.cumsum(glide(d, 14, 34)) / SR)
    scratch = bp(noise(d), 3500, 9000) * lfo * curve(d, [(0, 0), (0.05, 1), (d - 0.04, 0.9), (d, 0)])
    notes = [(chime(0.3, fq, 0.09), 0.02 + i * 0.125, 0.4) for i, fq in enumerate([784, 932, 1047, 1175, 1397, 1568])]
    return room(place((line, 0, 0.3), (scratch, 0, 0.3), *notes), wet=0.26, size=0.4)

def blast_fuse():
    # 0.35 s to the blast, the glow flickers faster and faster
    d = 0.35
    k = np.linspace(0, 1, n_(d))
    f = glide(d, 380, 1500, 1.5)
    trem = 0.6 + 0.4 * np.sin(k * k * 40.0 * 1.6)
    whine = (osc(f) + 0.5 * osc(f * 1.5) + 0.3 * osc(f * 2.02)) * trem * k ** 1.2
    air = svf(noise(d), glide(d, 800, 6000, 1.3), 1.2, 'bp') * k ** 2
    return place((whine, 0, 0.7), (air, 0, 0.5))

def rune_blast():
    crack = hp(noise(0.02), 1500) * decay(0.02, 0.004, 0.0003)
    boom = thump(1.0, 95, 34, 0.3, drop=0.09, drive=2.6)
    body = svf(noise(0.7), glide(0.7, 1600, 160, 0.5), 0.8, 'lp') * decay(0.7, 0.2, 0.002)
    mid = burst(0.3, 250, 1800, 0.07, 0.001)
    debris = crackle(0.9, 380, 900, 6000, 0.002) * curve(0.9, [(0, 0.2), (0.1, 1), (0.9, 0)], 1.6)
    notes = [(bell(0.7, f, tau=0.2, bend=0.1), 0.02 + i * 0.045, 0.3 - i * 0.04) for i, f in enumerate([1568, 1175, 932, 784, 587])]
    x = place((crack, 0, 0.8), (boom, 0, 1.0), (body, 0, 0.9), (mid, 0, 0.6), (debris, 0.03, 0.3), *notes)
    return room(soft(x / np.max(np.abs(x)), 1.8), wet=0.3, size=0.55, bright=4200)


# ------------------------------------------------------------------ progress and the dungeon
def xp():
    return place((chime(0.2, 987.77, 0.06), 0, 1.0), (chime(0.2, 1975.5, 0.04), 0.0, 0.3),
                 (hp(noise(0.004), 4000) * decay(0.004, 0.001, 0.0002), 0, 0.2))

def level_up():
    # light gathers for 0.32 s, then the flash
    g = 0.32
    rise = whoosh(g, 300, 5000, q=1.0, attack=0.97, shape=1.1)
    f = glide(g, 196, 784, 1.2)
    tone_ = (osc(f) + 0.5 * osc(f * 2) + 0.3 * osc(f * 3)) * np.linspace(0, 1, n_(g)) ** 2
    hit = thump(0.3, 130, 55, 0.07, drive=1.5)
    chord = [(chime(1.5, fq, 0.55), g, a) for fq, a in [(261.63, 0.5), (392.0, 0.45), (523.25, 0.6), (659.25, 0.5)]]
    arp = [(chime(1.3, fq, 0.42), g + 0.09 * (i + 1), 0.55) for i, fq in enumerate([783.99, 1046.5, 1318.5, 1568.0])]
    spark = hp(noise(1.0), 6500) * decay(1.0, 0.25, 0.004)
    twinkle = crackle(1.1, 60, 5000, 13000, 0.002) * curve(1.1, [(0, 1), (1.1, 0)])
    x = place((rise, 0, 0.5), (tone_, 0, 0.3), (hit, g, 0.8), *chord, *arp, (spark, g, 0.18), (twinkle, g + 0.05, 0.25))
    return room(x, wet=0.32, size=0.6, bright=7000)

def room_clear():
    return room(place((chime(0.9, 783.99, 0.4), 0, 0.8), (chime(0.9, 1174.7, 0.45), 0.13, 0.9),
                      (chime(0.6, 1568.0, 0.3), 0.26, 0.4)), wet=0.3, size=0.55, bright=7000)

def gate_open():
    d = 0.7
    grind = lp(noise(d), 160, 2) * (0.6 + 0.4 * np.abs(lp(noise(d), 30))) * curve(d, [(0, 0), (0.05, 1), (0.45, 0.7), (d, 0)])
    veil = whoosh(0.8, 5000, 900, q=1.0, attack=0.1, shape=0.7)
    notes = [(bell(0.6, f, tau=0.16), 0.03 + i * 0.07, 0.35) for i, f in enumerate([2093, 1568, 1319, 1047, 784])]
    spark = crackle(0.7, 250, 5000, 12000, 0.0015) * curve(0.7, [(0, 1), (0.7, 0)], 1.5)
    return room(place((grind, 0, 0.9), (veil, 0, 0.55), *notes, (spark, 0, 0.25)), wet=0.28, size=0.5)

def gate_seal():
    zap = osc(glide(0.13, 380, 1700, 0.7)) * curve(0.13, [(0, 0), (0.1, 1), (0.13, 0)], 2)
    air = whoosh(0.16, 800, 4500, q=1.2, attack=0.85)
    boom = thump(0.5, 100, 42, 0.14, drive=2.0)
    slam = burst(0.2, 200, 1400, 0.045, 0.001)
    ring = bell(0.7, 392, tau=0.3) + 0.5 * bell(0.7, 587, tau=0.22)
    return room(place((zap, 0, 0.3), (air, 0, 0.45), (boom, 0.13, 1.0), (slam, 0.13, 0.7), (ring, 0.135, 0.35)),
                wet=0.26, size=0.5)

def fog_reveal():
    d = 1.7
    air = whoosh(d, 280, 2600, 520, q=0.8, attack=0.22)
    high = whoosh(d * 0.8, 2500, 7000, 3000, q=0.9, attack=0.3) * 0.35
    t = tt(1.6)
    pad = sum(osc(np.full(len(t), f)) * a for f, a in [(196.0, 1.0), (293.66, 0.7), (392.0, 0.6), (587.33, 0.3)])
    pad = pad * curve(1.6, [(0, 0), (0.5, 1), (1.6, 0)], 1.5)
    return room(place((air, 0, 0.9), (high, 0.05, 0.6), (pad, 0.05, 0.11)), wet=0.3, size=0.6)

def spawn(v):
    f0 = [260, 310][v]
    bloop = osc(glide(0.09, f0, f0 * 2.7, 0.8)) * curve(0.09, [(0, 0), (0.008, 1), (0.09, 0)], 1.4)
    poof = lp(noise(0.14), 1700) * decay(0.14, 0.035, 0.008)
    return room(place((bloop, 0, 0.9), (poof, 0.03, 0.5), (bell(0.2, f0 * 6, tau=0.04), 0.06, 0.12)), wet=0.2, size=0.3)


# ------------------------------------------------------------------ the gel
def gel_hop(v):
    """A blob of water moving: one soft "blup"."""
    f = [250, 215, 290][v]
    big = bubble(0.12, f, rise=0.55, tau=0.03)
    small = bubble(0.05, f * [2.1, 2.4, 1.9][v], rise=0.5, tau=0.01)
    slosh = lp(noise(0.09), 900) * decay(0.09, 0.03, 0.01)
    return place((big, 0, 0.9), (small, 0.035, 0.35), (slosh, 0, 0.3))

def gel_windup():
    # it gathers itself for 0.67 s, then jumps: the water in it starts to boil up
    d = 0.67
    k = np.linspace(0, 1, n_(d))
    boil = bubbles(d, (18, 80), (320, 1150))[:n_(d)] * (0.25 + 0.75 * k ** 1.4)
    f = glide(d, 110, 230, 1.2)
    glug = osc(f) * (0.55 + 0.45 * np.sin(2 * np.pi * np.cumsum(glide(d, 8, 19)) / SR)) * k ** 1.2
    swell = svf(noise(d), glide(d, 350, 1300, 1.3), 3.0, 'bp') * k ** 2
    x = place((boil, 0, 0.9), (glug, 0, 0.45), (swell, 0, 0.3))
    return x * curve(len(x) / SR, [(0, 0), (0.03, 1), (d - 0.012, 1), (d, 0)])[:len(x)]

def gel_lunge():
    # a slap of water through the air, and the wet landing 0.15 s later
    d = 0.2
    k = np.linspace(0, 1, n_(d))
    fly = svf(noise(d), 500 + 2200 * np.sin(np.pi * k) ** 1.5, 1.0, 'lp') * np.sin(np.pi * k) ** 1.2
    trail = bubbles(0.16, (50, 20), (900, 500))
    land_ = add(splash(0.18, 4200, 0.045), 0.9 * bubble(0.12, 150, rise=0.4, tau=0.035))
    drops = bubbles(0.2, (40, 8), (800, 1800))
    return place((fly, 0, 0.7), (trail, 0.02, 0.4), (land_, 0.15, 1.0), (drops, 0.17, 0.4))

def gel_hit(v):
    """Something goes into the water: "plop", a short splash and a few bubbles up."""
    f = [185, 165, 205][v]
    plop = bubble(0.14, f, rise=0.6, tau=0.035)
    sp = splash(0.14, [3600, 4200, 3200][v], 0.03)
    up = bubbles(0.12, (45, 15), (700 * [1.0, 1.15, 0.9][v], 1500))
    return place((plop, 0.004, 0.9), (sp, 0, 0.7), (up, 0.03, 0.45))

def gel_die():
    # the clip squashes it into a puddle over 0.6 s: the water runs out of it like out of a sink
    d = 0.6
    k = np.linspace(0, 1, n_(d))
    t = tt(d)
    drain = bubbles(d, (48, 13), (1000, 260), tau_scale=1.2)[:n_(d)] * (0.5 + 0.5 * k)
    wob = osc(glide(d, 300, 120, 0.8)) * (0.5 + 0.5 * np.sin(2 * np.pi * (9 - 4 * k) * t)) * curve(d, [(0, 0), (0.03, 1), (d, 0.3)])
    slurp = svf(noise(d), glide(d, 420, 1900, 1.6), 6.0, 'bp') * curve(d, [(0, 0), (0.1, 0.2), (0.5, 1), (d, 0)], 1.5)
    glugs = [(bubble(0.16, f, rise=0.7, tau=0.04), tm, g) for f, tm, g in [(240, 0.3, 0.7), (195, 0.41, 0.85), (160, 0.5, 1.0)]]
    return place((drain, 0, 0.8), (wob, 0, 0.35), (slurp, 0, 0.3), *glugs)

def gel_burst():
    """A water balloon goes: the skin snaps, the water comes down, drops everywhere."""
    snap = add(burst(0.03, 1200, 5000, 0.004, 0.0003), 0.7 * bubble(0.05, 320, rise=-0.5, tau=0.012))
    low = bubble(0.2, 125, rise=0.5, tau=0.05)
    water = splash(0.45, 6500, 0.09)
    spray = bubbles(0.5, (70, 6), (900, 2400))
    late = bubbles(0.35, (14, 4), (500, 1100))
    return place((snap, 0, 0.8), (low, 0.004, 0.9), (water, 0.004, 1.0), (spray, 0.03, 0.45), (late, 0.3, 0.3))

def gel_plip(v):
    f = [560, 760, 940, 660][v]
    drop = bubble(0.07, f, rise=0.5, tau=0.016)
    tick = lp(noise(0.03), 1800) * decay(0.03, 0.006, 0.001)
    return place((drop, 0.003, 0.9), (tick, 0, 0.25))

# ------------------------------------------------------------------ the wisp
def wisp_charge():
    # it strains for 0.9 s before the bolt
    d = 0.9
    k = np.linspace(0, 1, n_(d))
    f = glide(d, 480, 1500, 1.4)
    trem = 0.65 + 0.35 * np.sin(2 * np.pi * np.cumsum(glide(d, 16, 44)) / SR)
    whine = (osc(f) + 0.5 * osc(f * 1.498) + 0.25 * osc(f * 2.99)) * trem
    whine *= curve(d, [(0, 0), (0.1, 0.25), (d - 0.012, 1), (d, 0)], 1.4)
    breath = svf(noise(d), f * 2.0, 2.5, 'bp') * k ** 1.6
    return place((whine, 0, 0.6), (breath, 0, 0.7))

def wisp_shot():
    d = 0.12
    f = glide(d, 1900, 480, 0.6)
    zap = np.sin(2 * np.pi * np.cumsum(f) / SR + 1.5 * osc(f * 2.5)) * decay(d, 0.04, 0.002)
    puff = whoosh(0.2, 2200, 5200, 1600, q=1.1, attack=0.12)
    hollow = thump(0.14, 520, 400, 0.04)
    return room(place((zap, 0, 0.8), (puff, 0, 0.6), (hollow, 0.004, 0.45)), wet=0.24, size=0.35)

def wisp_hit(v):
    f = [1560, 1760][v]
    glass = bell(0.22, f, partials=((1, 1), (1.5, 0.5), (2.07, 0.35), (2.9, 0.2)), tau=0.07, bend=0.18)
    d = 0.12
    breath = svf(noise(d), glide(d, 3200, 1500), 2.0, 'bp') * decay(d, 0.035, 0.003)
    return room(place((glass, 0, 0.9), (breath, 0, 0.5), (burst(0.03, 1500, 6000, 0.006, 0.0005), 0, 0.4)), wet=0.22, size=0.3)

def wisp_die():
    d = 0.75
    k = np.linspace(0, 1, n_(d))
    t = tt(d)
    f = glide(d, 1480, 290, 0.8) * (1.0 + (0.01 + 0.03 * k) * np.sin(2 * np.pi * 6.0 * t))
    sigh = (osc(f) + 0.4 * osc(f * 2.0)) * curve(d, [(0, 0), (0.03, 1), (0.4, 0.6), (d, 0)])
    breath = svf(noise(d), f * 1.7, 2.2, 'bp') * curve(d, [(0, 0), (0.05, 1), (d, 0)], 1.3)
    sparks = [(bell(0.25, rng.uniform(1800, 4200), tau=0.05), rng.uniform(0.05, 0.7), rng.uniform(0.12, 0.28)) for _ in range(10)]
    burst_ = burst(0.05, 900, 5000, 0.012, 0.0005)
    return room(place((sigh, 0, 0.55), (breath, 0, 0.8), (burst_, 0, 0.5), *sparks), wet=0.34, size=0.6)


# ------------------------------------------------------------------ the bat
def chirp(d, f0, f1, harm=0.35):
    """One bat squeak: a quick slide down, a little rough."""
    f = glide(d, f0, f1, 0.7)
    x = osc(f) + harm * osc(f * 2.0) + 0.15 * osc(f * 3.0)
    x = x * (1.0 + 0.25 * osc(np.full(len(f), 95.0)))
    return x * curve(d, [(0, 0), (0.004, 1), (d * 0.6, 0.7), (d, 0)])

def bat_flap(v):
    """A wing of skin pushing air: a soft "fwp"."""
    d = 0.13
    f = [420, 380, 470][v]
    air = svf(noise(d), glide(d, f * 2.4, f, 0.6), 0.9, 'bp') * decay(d, [0.03, 0.035, 0.027][v], 0.012)
    skin = lp(noise(0.05), 600) * decay(0.05, 0.012, 0.004)
    return lp(place((air, 0, 0.9), (skin, 0.004, 0.5)), 3000)

def bat_squeak(v):
    a = [(3300, 2100), (3700, 2400)][v]
    return lp(place((chirp(0.045, *a), 0, 0.9), (chirp(0.04, a[0] * 0.92, a[1] * 0.9), 0.07, 0.7),
                    (chirp(0.035, a[0] * 1.05, a[1]), 0.135, 0.5)), 6000)

def bat_charge():
    # 0.4 s: it rears back and shakes, purple light gathers on it
    d = 0.4
    k = np.linspace(0, 1, n_(d))
    f = glide(d, 300, 760, 1.3)
    hum = (osc(f) + 0.5 * osc(f * 1.5) + 0.25 * osc(f * 2.02)) * (0.7 + 0.3 * np.sin(2 * np.pi * np.cumsum(glide(d, 18, 46)) / SR))
    hum *= curve(d, [(0, 0), (0.05, 0.3), (d - 0.012, 1), (d, 0)], 1.4)
    air = svf(noise(d), glide(d, 900, 4200, 1.3), 1.4, 'bp') * k ** 2
    hiss = [(chirp(0.03, 3000 + 300 * i, 2200), 0.2 + 0.045 * i, 0.25 + 0.05 * i) for i in range(4)]
    return room(place((hum, 0, 0.6), (air, 0, 0.45), *hiss), wet=0.2, size=0.3)

def bat_bite():
    # the dart forward (0.13 s) and the teeth
    dart = whoosh(0.16, 700, 3200, 1200, q=1.3, attack=0.25)
    snap = add(burst(0.02, 1500, 5000, 0.003, 0.0003), 0.8 * thump(0.05, 300, 180, 0.01))
    return lp(place((dart, 0, 0.7), (chirp(0.07, 3900, 2000), 0.02, 0.6), (snap, 0.125, 1.0), (snap * 0.5, 0.16, 1.0)), 6500)

def bat_hit():
    squeal = chirp(0.13, 3600, 1700, harm=0.5)
    slap = lp(noise(0.06), 1500) * decay(0.06, 0.014, 0.001)
    return lp(place((squeal, 0.005, 0.8), (slap, 0, 0.7), (bat_flap(1), 0.06, 0.5)), 6000)

def bat_die():
    # it jolts and flails for 0.4 s, falls, and is on the ground at 0.67 s (the thud is its own sound)
    d = 0.5
    k = np.linspace(0, 1, n_(d))
    f = glide(d, 3500, 1100, 0.8) * (1.0 + (0.03 + 0.07 * k) * np.sin(2 * np.pi * 13 * tt(d)))
    wail = (osc(f) + 0.45 * osc(f * 2.0)) * (1.0 + 0.3 * osc(np.full(len(f), 80.0)))
    wail *= curve(d, [(0, 0), (0.008, 1), (0.25, 0.7), (d, 0)])
    flaps = [(bat_flap(i % 3), 0.04 + 0.085 * i, 0.7 - 0.07 * i) for i in range(6)]
    return lp(place((wail, 0, 0.75), *flaps), 6000)

def bat_thud():
    return lp(place((stomp(0.5), 0, 0.8), (bat_flap(2), 0.03, 0.5)), 3200)

def bat_burst():
    """A purple flash, and a cloud of small bats goes up out of it."""
    pop = add(burst(0.08, 300, 3500, 0.016, 0.0008), 0.9 * thump(0.2, 170, 60, 0.05, drive=1.5))
    poof = whoosh(0.4, 2600, 500, q=0.8, attack=0.06, shape=0.6)
    shine = [(bell(0.5, fq, tau=0.14, bend=0.08), 0.01 + 0.03 * i, 0.3 - 0.04 * i) for i, fq in enumerate([1245, 932, 740, 622])]
    wings = [(bat_flap(int(rng.integers(0, 3))), rng.uniform(0.05, 0.95) ** 1.3, rng.uniform(0.25, 0.6)) for _ in range(22)]
    cries = [(chirp(rng.uniform(0.025, 0.045), rng.uniform(3400, 4600), rng.uniform(2200, 2900)), rng.uniform(0.1, 1.0),
              rng.uniform(0.12, 0.3)) for _ in range(11)]
    x = place((pop, 0, 0.9), (poof, 0, 0.6), *shine, *wings, *cries)
    x = x * curve(len(x) / SR, [(0, 1), (0.6, 1), (1.25, 0.25), (len(x) / SR, 0)])[:len(x)]
    return room(lp(x, 7000), wet=0.2, size=0.3)


# ------------------------------------------------------------------ the scroll, the wheel, the emotes
def paper(d, grain=1.0):
    x = bp(noise(d), 1400, 8500)
    lfo = np.abs(lp(noise(d), 60))
    lfo = lfo / (np.max(lfo) + 1e-9)
    return x * (0.25 + 0.75 * lfo) + grain * crackle(d, 500, 2500, 9000, 0.0012)

def roller_knock(f=330):
    return add(thump(0.08, f, f * 0.75, 0.016), 0.6 * burst(0.04, 700, 2400, 0.006, 0.0005))

def scroll_open():
    d = 0.36
    rustle = paper(d) * curve(d, [(0, 0), (0.05, 1), (0.25, 0.8), (d, 0)])
    return dry(place((rustle, 0, 0.8), (roller_knock(310), 0.3, 0.7), (roller_knock(350), 0.335, 0.45)), wet=0.12, size=0.2)

def scroll_close():
    d = 0.26
    rustle = paper(d) * curve(d, [(0, 0), (0.12, 0.8), (0.2, 1), (d, 0)])
    return dry(place((rustle, 0, 0.8), (roller_knock(290), 0.22, 0.9)), wet=0.12, size=0.2)

def ui_open():
    return place((bubble(0.08, 520, rise=0.5, tau=0.03), 0, 1.0), (chime(0.15, 1046.5, 0.04), 0.01, 0.3))

def ui_pick():
    return place((chime(0.16, 1318.5, 0.045), 0, 0.9), (chime(0.16, 1760.0, 0.05), 0.045, 0.8))

def emote_facepalm():
    # the hand reaches the face at 0.35 s and stays to 1.4 s
    move = whoosh(0.3, 400, 1500, 600, q=0.9, attack=0.6, flutter=0.4)
    slap = add(burst(0.09, 600, 3400, 0.016, 0.0006), 0.8 * thump(0.1, 210, 110, 0.022))
    d = 0.8
    f = glide(d, 800, 420, 0.8)
    sigh = svf(noise(d), f, 3.0, 'bp') + 0.5 * svf(noise(d), f * 2.6, 4.0, 'bp')
    sigh *= curve(d, [(0, 0), (0.12, 1), (0.45, 0.55), (d, 0)])
    return dry(place((move, 0.08, 0.5), (slap, 0.35, 1.0), (sigh, 0.5, 0.35)), wet=0.12, size=0.2)

def emote_angry():
    # four stamps: 0.37, 0.53, 0.70 and the big one at 0.87 s
    d = 0.85
    t = tt(d)
    f = 82 * (1.0 + 0.04 * np.sin(2 * np.pi * 7 * t)) * glide(d, 1.0, 1.25)
    growl = osc(f, 'saw') * (0.55 + 0.45 * osc(np.full(len(t), 31.0), 'saw'))
    growl = svf(growl, 520, 2.5, 'bp') + 0.5 * svf(growl, 1150, 4, 'bp')
    growl *= curve(d, [(0, 0), (0.08, 0.7), (0.6, 1), (d, 0)])
    stamps = [(stomp(s), tm, g) for tm, s, g in
              [(0.37, 0.7, 0.6), (0.53, 0.7, 0.65), (0.70, 0.8, 0.7), (0.87, 1.3, 1.0)]]
    return place((growl, 0.03, 0.22), *stamps)

def emote_dance():
    # 5.6 s, loops with the dance: 8 beats, a hand drum, a tambourine and a small lute tune in D minor
    L = 5.6
    beat = L / 8.0
    half = beat / 2.0
    n = n_(L)
    buf = np.zeros(n)

    def put(x, start, gain):
        i = int(round(start * SR)) % n
        for j0 in range(0, len(x), n):                      # what runs past the end comes back at the start
            seg = x[j0:j0 + n]
            a = min(len(seg), n - i)
            buf[i:i + a] += seg[:a] * gain
            if a < len(seg):
                buf[:len(seg) - a] += seg[a:] * gain

    def drum(low=True):
        if low:
            return add(thump(0.25, 150, 78, 0.07), 0.3 * burst(0.05, 300, 1500, 0.01, 0.0005))
        return add(thump(0.12, 300, 210, 0.03), 0.4 * burst(0.04, 800, 3000, 0.007, 0.0005))

    def tamb(accent):
        j = hp(noise(0.12), 5500) * decay(0.12, 0.018 + 0.02 * accent, 0.001)
        return j + 0.5 * sum(bell(0.12, f, tau=0.03) for f in (4100, 5300, 6700)) * accent

    def lute(f, d=0.6):
        return lp(pluck(d, f, damp=0.5, decay_=0.9955, bright=0.7), 5200) * decay(d, 0.3, 0.001)

    D3, A3, C3, G3 = 146.83, 220.0, 130.81, 196.0
    N = {'D4': 293.66, 'E4': 329.63, 'F4': 349.23, 'G4': 392.0, 'A4': 440.0, 'Bb4': 466.16, 'C5': 523.25, 'D5': 587.33,
         'E5': 659.25, 'F5': 698.46}
    tune = ['D4', 'F4', 'A4', 'D5', 'C5', 'A4', 'F4', 'A4', 'G4', 'Bb4', 'D5', 'F5', 'E5', 'C5', 'A4', 'E4']
    bass = [D3, None, A3, None, D3, None, C3, None, G3, None, D3, None, A3, None, A3, None]
    for i in range(16):
        tm = i * half
        swing = 0.012 if i % 2 else 0.0
        put(lute(N[tune[i]]), tm + swing, 0.5 if i % 2 else 0.62)
        if bass[i]:
            put(lute(bass[i], 0.9), tm, 0.55)
        put(tamb(1.0 if i % 2 else 0.35), tm + swing, 0.22 if i % 2 else 0.12)
        if i % 4 == 0:
            put(drum(True), tm, 0.7)
        elif i % 4 == 2:
            put(drum(False), tm, 0.5)
        elif i % 8 == 7:
            put(drum(False), tm, 0.3)
    # a little room, wrapped too
    ir = noise(0.5) * np.exp(-tt(0.5) / 0.14)
    ir = lp(hp(ir, 250), 5000)
    ir /= np.sqrt(np.sum(ir ** 2))
    wetsig = sg.fftconvolve(buf, ir)
    wet = wetsig[:n].copy()
    wet[:len(wetsig) - n] += wetsig[n:]
    return buf + 0.14 * wet


# ------------------------------------------------------------------ write everything
def variants(name, fn, count, peak):
    for v in range(count):
        save("%s_%d" % (name, v + 1), fn(v), peak)

variants("step", footstep, 4, 0.3)
save("jump", jump(), 0.36)
save("land", land(), 0.55)
save("roll", roll(), 0.5)
save("dash", dash(), 0.45)
save("hurt", hurt(), 0.85)
save("death", death(), 0.85)
save("revive", revive(), 0.6)
save("swap", swap(), 0.5)

save("bow_draw", bow_draw(), 0.2)
variants("bow_shot", bow_shot, 3, 0.7)
save("rune_shot", rune_shot(), 0.45)
variants("crossbow_shot", crossbow_shot, 2, 0.82)
save("crossbow_reload", crossbow_reload(), 0.5)
save("staff_charge", staff_charge(), 0.22)
variants("staff_shot", staff_shot, 2, 0.6)
save("orb_hit", orb_hit(), 0.6)
save("orb_fizz", orb_fizz(), 0.3)
variants("arrow_wall", arrow_wall, 3, 0.6)
variants("arrow_hit", arrow_hit, 3, 0.7)

save("skill_aim", skill_aim(), 0.3)
save("deny", deny(), 0.3)
save("cast_start", cast_start(), 0.4)
save("shockwave", shockwave(), 0.92)
save("rune_draw", rune_draw(), 0.4)
save("blast_fuse", blast_fuse(), 0.42)
save("rune_blast", rune_blast(), 0.95)

save("xp", xp(), 0.4)
save("level_up", level_up(), 0.85)
save("room_clear", room_clear(), 0.55)
save("gate_open", gate_open(), 0.7)
save("gate_seal", gate_seal(), 0.75)
save("fog_reveal", fog_reveal(), 0.5)
variants("spawn", spawn, 2, 0.45)

variants("gel_hop", gel_hop, 3, 0.32)
save("gel_windup", gel_windup(), 0.45)
save("gel_lunge", gel_lunge(), 0.65)
variants("gel_hit", gel_hit, 3, 0.62)
save("gel_die", gel_die(), 0.7)
save("gel_burst", gel_burst(), 0.8)
variants("gel_plip", gel_plip, 4, 0.35)

save("wisp_charge", wisp_charge(), 0.4)
save("wisp_shot", wisp_shot(), 0.55)
variants("wisp_hit", wisp_hit, 2, 0.55)
save("wisp_die", wisp_die(), 0.65)

variants("bat_flap", bat_flap, 3, 0.26)
variants("bat_squeak", bat_squeak, 2, 0.3)
save("bat_charge", bat_charge(), 0.42)
save("bat_bite", bat_bite(), 0.55)
save("bat_hit", bat_hit(), 0.5)
save("bat_die", bat_die(), 0.55)
save("bat_thud", bat_thud(), 0.4)
save("bat_burst", bat_burst(), 0.7)

save("scroll_open", scroll_open(), 0.5)
save("scroll_close", scroll_close(), 0.5)
save("ui_open", ui_open(), 0.3)
save("ui_pick", ui_pick(), 0.35)
save("emote_facepalm", emote_facepalm(), 0.7)
save("emote_angry", emote_angry(), 0.7)
save("emote_dance", emote_dance(), 0.5, tail_fade=0.0005, loop=True)

# ------------------------------------------------------------------ what the staff skills leave on an enemy
# (made last, so that every sound above comes out the same as before)
def freeze():
    # frost running over the enemy: a glassy crackle, a cold breath and two thin chinks
    d = 0.45
    ice = crackle(d, 260, 3800, 11000, 0.0012) * curve(d, [(0, 0), (0.02, 1), (0.2, 0.5), (d, 0)])
    breath = hp(noise(d), 6000) * decay(d, 0.09, 0.004)
    c1 = bell(0.3, 3300, tau=0.07)
    c2 = bell(0.3, 4700, tau=0.05)
    return place((ice, 0, 0.6), (breath, 0, 0.3), (c1, 0.01, 0.35), (c2, 0.07, 0.25))

def ignite():
    # it catches fire: a soft low fwoosh and the first sparks
    d = 0.5
    fw = whoosh(d, 300, 1600, q=0.8, attack=0.15, flutter=0.5, rate=28)
    low = lp(noise(d), 260) * decay(d, 0.16, 0.02)
    sp = crackle(d, 90, 1500, 6000, 0.002) * decay(d, 0.25, 0.01)
    return place((fw, 0, 0.8), (low, 0, 0.6), (sp, 0.03, 0.35))

def burn_tick(v):
    # one bite of the fire: a short sizzle
    d = 0.22
    siz = bp(noise(d), 2300 + 300 * v, 7500) * decay(d, 0.05, 0.003)
    sp = crackle(d, 140, 1800, 7000, 0.0015) * decay(d, 0.07, 0.002)
    puff = lp(noise(d), 500) * decay(d, 0.04, 0.004)
    return place((siz, 0, 0.5), (sp, 0, 0.45), (puff, 0, 0.5))

save("freeze", dry(freeze()), 0.45)
save("ignite", dry(ignite()), 0.5)
variants("burn_tick", lambda v: dry(burn_tick(v)), 2, 0.4)

# ------------------------------------------------------------------ the main menu
def campfire():
    # a fire at night, looping: a low breathing roar, a steady fine crackle and a few louder pops of resin
    d = 8.0
    t = tt(d)
    breath = 0.75 + 0.25 * np.sin(2 * np.pi * t / 4.0) + 0.12 * np.sin(2 * np.pi * t / 1.6 + 1.0)
    roar = lp(hp(noise(d), 60), 420) * breath
    hiss = bp(noise(d), 900, 3200) * (0.5 + 0.5 * breath) * 0.25
    fine = crackle(d, 55, 1800, 7500, 0.0016)
    pops = crackle(d, 5, 500, 3000, 0.006)
    x = place((roar, 0, 0.9), (hiss, 0, 0.5), (fine, 0, 0.5), (pops, 0, 0.8))
    # the end runs into the start, so the loop has no seam
    k = int(0.6 * SR)
    ramp = np.linspace(0.0, 1.0, k)
    head = x[:k] * ramp + x[-k:] * (1.0 - ramp)
    return np.concatenate([head, x[k:-k]])

save("campfire", dry(campfire()), 0.4, tail_fade=0.0005, loop=True)

# ------------------------------------------------------------------ the plant turret
# (made after everything else, so that every sound above comes out the same as before)
# PlantTurret clips at 30 fps: Attack spits at f24 (0.8 s), Death hits the floor at f12-13 (0.42 s),
# Burrow is 31 frames, Emerge 43 (the stump breaks out first, then the head screws itself out of it).
def creak(d, f0, f1, rate=(35, 60), q=6.0):
    """Wood / a thick stem twisting: a string of tiny clicks through a ringing band - a creak."""
    clicks = crackle(d, rate[0], 300, 4000, 0.0008) + 0.6 * crackle(d, rate[1], 300, 4000, 0.0006)
    return svf(clicks, glide(d, f0, f1, 1.0), q, 'bp')

def soil(d, tau=0.08, bright=1800):
    """Earth breaking: dull grit and a few small clods."""
    grit = lp(bp(noise(d), 180, 2600), bright) * decay(d, tau, 0.006)
    clods = crackle(d, 40, 250, 1500, 0.006) * decay(d, tau * 1.5, 0.004)
    return add(grit, 0.8 * clods)

def plant_charge():
    # 0.8 s: it rears back and sucks the poison up its throat: a gurgle that rises and thickens, the leaves rustle
    d = 0.8
    k = np.linspace(0, 1, n_(d))
    gurgle = bubbles(d, (14, 70), (260, 720), tau_scale=1.3)[:n_(d)] * (0.3 + 0.7 * k ** 1.3)
    suck = svf(noise(d), glide(d, 500, 1700, 1.4), 4.0, 'bp') * curve(d, [(0, 0), (0.2, 0.25), (d - 0.04, 1), (d, 0)], 1.5)
    throat = osc(glide(d, 95, 150, 1.3)) * (0.6 + 0.4 * np.sin(2 * np.pi * np.cumsum(glide(d, 9, 22)) / SR)) * k ** 1.5
    leaves = rustle(0.35, 500, 3200, 0.06, 0.12)
    return place((gurgle, 0, 0.75), (suck, 0, 0.4), (throat, 0, 0.35), (leaves, 0.02, 0.35), (creak(0.3, 700, 500), 0.05, 0.25))

def plant_spit():
    # "ptoo": lips letting go, a wet blob through the air
    pop = add(bubble(0.07, 210, rise=-0.4, tau=0.02), 0.7 * burst(0.03, 900, 4200, 0.006, 0.0005))
    wet = splash(0.12, 3000, 0.025)
    fly = whoosh(0.22, 600, 2200, 900, q=1.2, attack=0.15)
    gob = bubbles(0.12, (60, 20), (700, 1300))
    return place((pop, 0, 1.0), (wet, 0.004, 0.55), (fly, 0.01, 0.4), (gob, 0.02, 0.35))

def plant_splat():
    # a big glob of poison comes down on the floor: a heavy wet slap, drops raining back, then it hisses and bubbles
    # in its puddle for a while (the puddle lies ~2 s)
    slap = add(thump(0.25, 140, 55, 0.05, drive=1.4), splash(0.3, 4200, 0.06), 0.9 * bubble(0.16, 120, rise=0.5, tau=0.045))
    rain = bubbles(0.5, (70, 10), (900, 2200))
    hiss = hp(noise(1.4), 2600) * curve(1.4, [(0, 0), (0.04, 1), (0.5, 0.45), (1.4, 0)], 1.4)
    fizz = bubbles(1.6, (40, 8), (500, 1300), tau_scale=1.3)
    return place((slap, 0, 1.0), (rain, 0.08, 0.5), (hiss, 0.03, 0.2), (fizz, 0.1, 0.45))

def plant_hit():
    # an arrow into a fleshy stem: a hollow thock, a squelch, the petals shiver
    thock = add(thump(0.09, 260, 170, 0.018), 0.6 * burst(0.03, 700, 2600, 0.005, 0.0004))
    squish = bubble(0.08, 240, rise=0.4, tau=0.02)
    leaves = rustle(0.22, 600, 3400, 0.004, 0.06)
    return place((thock, 0, 1.0), (squish, 0.006, 0.45), (leaves, 0.01, 0.5))

def plant_die():
    # the stem cracks, it keels over and slaps the floor at 0.42 s, the leaves settle
    crack = add(creak(0.25, 900, 420, (80, 140), 5.0), 0.5 * burst(0.04, 600, 3000, 0.008, 0.0005))
    fall = whoosh(0.3, 300, 1200, 500, q=0.9, attack=0.6)
    slap = add(stomp(0.7), 0.6 * splash(0.15, 2200, 0.03))
    settle = rustle(0.5, 500, 3000, 0.03, 0.15)
    groan = osc(glide(0.45, 150, 85, 0.8)) * curve(0.45, [(0, 0), (0.05, 1), (0.45, 0)]) * (1 + 0.3 * osc(np.full(n_(0.45), 31.0)))
    return place((crack, 0, 0.8), (groan, 0.02, 0.3), (fall, 0.12, 0.4), (slap, 0.42, 1.0), (settle, 0.46, 0.45))

def plant_dig():
    # it screws itself down into the floor: soil churning, the stem creaking round, a last gulp of earth
    d = 1.0
    churn = soil(d, 0.5) * curve(d, [(0, 0), (0.1, 1), (0.75, 0.8), (d, 0)])
    twist = creak(0.7, 600, 380)
    gulp = add(thump(0.15, 120, 60, 0.04), 0.6 * soil(0.15, 0.04))
    return place((churn, 0, 0.8), (twist, 0.1, 0.45), (gulp, 0.85, 0.9))

def plant_emerge():
    # the floor breaks (the stump comes up), then the head screws itself out of the stump with a creak, and pops free
    breakup = add(stomp(0.8), soil(0.35, 0.09, 2400))
    clods = crackle(0.5, 30, 300, 1800, 0.008) * decay(0.5, 0.2, 0.01)
    twist = creak(0.7, 380, 720)
    pop = add(bubble(0.1, 300, rise=0.7, tau=0.025), 0.5 * rustle(0.3, 600, 3500, 0.005, 0.09))
    return place((breakup, 0, 1.0), (clods, 0.03, 0.4), (twist, 0.3, 0.45), (pop, 0.95, 0.7))

save("plant_charge", plant_charge(), 0.42)
save("plant_spit", plant_spit(), 0.6)
save("plant_splat", plant_splat(), 0.5)
save("plant_hit", plant_hit(), 0.55)
save("plant_die", plant_die(), 0.6)
save("plant_dig", plant_dig(), 0.5)
save("plant_emerge", plant_emerge(), 0.6)

# ------------------------------------------------------------------ the beetle tank (heavy chitin; outdoors on grass)
def chitin(d, f1=1600, f2=5000, tau=0.012, body=620.0):
    """A hard shell knocked: a short bright clack with a hollow ring under it."""
    click = burst(d, f1, f2, tau, 0.0004)
    hollow = add(osc(np.full(n_(d), body)) * decay(d, 0.022, 0.0005), 0.5 * osc(np.full(n_(d), body * 1.83)) * decay(d, 0.012, 0.0005))
    return add(click, 0.45 * hollow)

def beetle_step():
    # one of six heavy feet: a dull press into the turf and the tick of a chitin tip
    return lp(place((stomp(0.45), 0, 0.7), (chitin(0.06, 1300, 3800, 0.007, 540), 0.0, 0.3)), 3400)

def beetle_windup():
    # it rears up: the plates grind against each other, the claws go up through the air
    grind = creak(0.55, 260, 520, (60, 110), 5.0)
    lift = whoosh(0.5, 180, 650, 320, q=0.9, attack=0.75)
    return place((grind, 0, 0.7), (lift, 0.05, 0.5), (chitin(0.07), 0.06, 0.35), (chitin(0.07, body=700), 0.3, 0.3))

def beetle_slam():
    # both claws come down: a heavy blow into the ground, the turf bursts, the shell rattles
    blow = thump(0.45, 95, 36, 0.1, drop=0.025, drive=1.7)
    earth = soil(0.35, 0.07, 2200)
    crack = burst(0.06, 500, 3200, 0.012, 0.0004)
    rattle = crackle(0.3, 90, 1200, 4800, 0.003) * decay(0.3, 0.08, 0.005)
    return place((blow, 0, 1.0), (earth, 0.004, 0.7), (crack, 0, 0.5), (chitin(0.08, body=480), 0.0, 0.4), (rattle, 0.03, 0.35))

def beetle_curl():
    # it curls into a ball: plate after plate clacks shut, a creak through them
    plates = place(*[(chitin(0.07, 1400 + 200 * i, 4800, 0.01, 560 + 60 * i), 0.07 * i, 0.8 - 0.1 * i) for i in range(4)])
    fold = creak(0.4, 520, 300, (50, 90), 5.0)
    air = whoosh(0.35, 250, 900, 400, q=0.9, attack=0.5)
    return place((fold, 0, 0.45), (air, 0.02, 0.35), (plates, 0.12, 1.0))

def beetle_roll():
    # the ball rolling fast over grass (a loop, 1 s): a low rumble that bumps four times a second, grass and pebbles
    d = 1.0
    t = tt(d)
    bump = 0.65 + 0.35 * np.sin(2 * np.pi * 4.0 * t) ** 2
    rumble = lp(noise(d), 220) * bump * 2.5
    grass = bp(noise(d), 400, 2600) * (0.55 + 0.45 * np.sin(2 * np.pi * 8.0 * t + 1.0) ** 2)
    stones = crackle(d, 30, 900, 3800, 0.003)
    x = rumble + 0.35 * grass + 0.3 * stones
    k = n_(0.05)   # the ends blended into each other: no click at the seam
    x[:k] = x[:k] * np.linspace(0, 1, k) + x[-k:] * np.linspace(1, 0, k)
    return x[:-k]

def beetle_bonk():
    # the ball runs into something: a hollow heavy knock, the shell rings, dust
    knock = thump(0.35, 150, 55, 0.07, drop=0.02, drive=1.5)
    ring = chitin(0.2, 1000, 4200, 0.02, 430)
    return place((knock, 0, 1.0), (ring, 0, 0.6), (soil(0.25, 0.05, 2000), 0.005, 0.45))

def beetle_uncurl():
    # the plates open again, one after another, and it lands on its feet
    plates = place(*[(chitin(0.06, 1800 - 150 * i, 4600, 0.009, 760 - 50 * i), 0.06 * i, 0.55) for i in range(4)])
    return place((creak(0.35, 300, 560, (50, 90), 5.0), 0, 0.4), (plates, 0.05, 0.9), (stomp(0.5), 0.3, 0.5))

def beetle_hit():
    # an arrow on the shell: a hard hollow tock, a little rattle
    return place((chitin(0.14, 1200, 5200, 0.016, 520), 0, 1.0), (thump(0.1, 180, 110, 0.02), 0, 0.4),
                 (crackle(0.12, 60, 1500, 5000, 0.002) * decay(0.12, 0.04, 0.003), 0.01, 0.25))

def beetle_die():
    # Beetle_Death: it rears, flips onto its back (down at 0.6 s), the legs twitch (0.87-1.27 s) and give in
    groan = creak(0.5, 420, 200, (40, 80), 4.0)
    over = whoosh(0.4, 250, 900, 380, q=0.9, attack=0.5)
    down = add(thump(0.35, 120, 45, 0.07, drive=1.5), 0.7 * chitin(0.18, 900, 3800, 0.02, 400))
    twitch = [(chitin(0.05, 2000, 5200, 0.006, 900 + 80 * i), t0, 0.35 - 0.05 * i) for i, t0 in enumerate((0.87, 0.93, 1.03, 1.13, 1.27))]
    return place((groan, 0, 0.5), (over, 0.25, 0.4), (down, 0.6, 1.0), (rustle(0.3, 300, 2000, 0.01, 0.08), 0.6, 0.4), *twitch)

save("beetle_step", beetle_step(), 0.45)
save("beetle_windup", beetle_windup(), 0.5)
save("beetle_slam", beetle_slam(), 0.85)
save("beetle_curl", beetle_curl(), 0.55)
save("beetle_roll", beetle_roll(), 0.5, tail_fade=0.0005, loop=True)
save("beetle_bonk", beetle_bonk(), 0.75)
save("beetle_uncurl", beetle_uncurl(), 0.5)
save("beetle_hit", beetle_hit(), 0.55)
save("beetle_die", beetle_die(), 0.65)

with open(os.path.join(OUT, "_levels.txt"), "w") as f:
    for name, d, peak, rms in levels:
        f.write("%-18s %5.2f s  peak %.2f  rms %.3f\n" % (name, d, peak, rms))
print("clips", len(levels), "seconds", round(sum(l[1] for l in levels), 1))
