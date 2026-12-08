# Wanderer: synthesises the footstep sounds for each kind of ground (pure Python, no extra packages).
#   python Tools/step_sounds.py      -> Assets/Wanderer/Audio/step_<kind>_<0..5>.wav
# Each step is built from layers: the heel thud, the material's own sound (grains, ring, crunch, swish) and a scuff.
import math, os, random, struct, wave

SR = 44100
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "Assets", "Wanderer", "Audio"))


def zeros(sec): return [0.0] * int(SR * sec)


def lowpass(x, fc):
    a = 1.0 - math.exp(-2 * math.pi * fc / SR); y = 0.0; o = []
    for v in x: y += a * (v - y); o.append(y)
    return o


def highpass(x, fc):
    lp = lowpass(x, fc); return [a - b for a, b in zip(x, lp)]


def bandpass(x, fc, q):
    """RBJ biquad band-pass (constant peak gain)."""
    w = 2 * math.pi * fc / SR; al = math.sin(w) / (2 * q); c = math.cos(w)
    b0, b2, a0, a1, a2 = al, -al, 1 + al, -2 * c, 1 - al
    x1 = x2 = y1 = y2 = 0.0; o = []
    for v in x:
        y = (b0 * v + b2 * x2 - a1 * y1 - a2 * y2) / a0
        x2, x1, y2, y1 = x1, v, y1, y; o.append(y)
    return o


def env(n, attack, decay):
    """Fast attack, exponential decay (seconds)."""
    na = max(1, int(attack * SR)); o = []
    for i in range(n):
        t = i / SR
        o.append((i / na) if i < na else math.exp(-(t - attack) / decay))
    return o


def noise(n, r): return [r.uniform(-1, 1) for _ in range(n)]


def add(dst, src, at=0.0, gain=1.0):
    k = int(at * SR)
    for i, v in enumerate(src):
        if k + i < len(dst): dst[k + i] += v * gain


def mul(a, b): return [x * y for x, y in zip(a, b)]


def thud(r, f=70, dec=0.045, gain=1.0):
    """The heel landing: a low thump with a little body."""
    n = int(0.25 * SR); e = env(n, 0.002, dec)
    f0 = f * r.uniform(0.9, 1.1)
    s = [math.sin(2 * math.pi * f0 * (i / SR) * (1 - 0.3 * i / n)) for i in range(n)]
    nz = lowpass(noise(n, r), 300)
    return [gain * ee * (0.7 * a + 2.5 * b) for ee, a, b in zip(e, s, nz)]


def grains(r, dur, count, fc, q, size=0.004, gain=1.0, shape=1.5):
    """Many tiny clicks (gravel, snow, dry leaves): density highest at the start, fading out."""
    n = int(dur * SR); o = [0.0] * n
    for _ in range(count):
        t = dur * (r.random() ** shape)
        g = r.uniform(0.3, 1.0) * gain
        m = int(size * r.uniform(0.5, 1.6) * SR)
        burst = mul(noise(m, r), env(m, 0.0003, size * 0.3))
        add(o, [v * g for v in burst], t)
    return bandpass(o, fc, q)


def ring(r, freqs, dec, gain=1.0, dur=0.5):
    """Metal: a few inharmonic partials that ring out."""
    n = int(dur * SR); o = [0.0] * n
    for k, f in enumerate(freqs):
        f *= r.uniform(0.97, 1.03); d = dec / (1 + 0.35 * k); ph = r.random() * 6.28
        for i in range(n):
            t = i / SR; o[i] += gain * math.exp(-t / d) * math.sin(2 * math.pi * f * t + ph) / (1 + 0.4 * k)
    return o


def scuff(r, dur, fc, q, gain):
    n = int(dur * SR); e = env(n, 0.01, dur * 0.35)
    return [v * gain for v in mul(bandpass(noise(n, r), fc, q), e)]


def make(kind, r):
    o = zeros(0.42)
    if kind == "metal":            # boots on the ship's steel grating: thud, clank, short rattle of the grate
        add(o, thud(r, 85, 0.03, 0.8))
        add(o, ring(r, [420, 1130, 2210, 3470, 5130], 0.06, 0.45), 0.001)
        add(o, grains(r, 0.06, 18, 3200, 1.2, 0.002, 0.7, 1.2), 0.004)
        add(o, scuff(r, 0.08, 2500, 0.8, 0.12), 0.05)
    elif kind == "rung":           # glove / boot on a chrome ladder tube: a bright short clang
        add(o, ring(r, [880, 2410, 4630, 7020], 0.05, 0.6), 0.0)
        add(o, thud(r, 140, 0.015, 0.35))
    elif kind == "rock":           # hard stone: sharp click of the sole, a short gritty scrape
        add(o, thud(r, 95, 0.025, 0.75))
        n = int(0.01 * SR); add(o, mul(highpass(noise(n, r), 1800), env(n, 0.0002, 0.002)), 0.0, 1.1)
        add(o, grains(r, 0.09, 26, 2600, 0.9, 0.0018, 0.6, 1.8), 0.006)
        add(o, scuff(r, 0.12, 1700, 0.9, 0.18), 0.03)
    elif kind == "concrete":       # the launch pad: dry, flat, a little grit
        add(o, thud(r, 80, 0.03, 0.85))
        n = int(0.012 * SR); add(o, mul(bandpass(noise(n, r), 2200, 0.7), env(n, 0.0003, 0.003)), 0.0, 1.4)
        add(o, scuff(r, 0.14, 1300, 0.8, 0.16), 0.025)
    elif kind == "gravel":         # loose stones shifting: a long crunchy burst of grains
        add(o, thud(r, 70, 0.04, 0.55))
        add(o, grains(r, 0.22, 140, 2100, 0.7, 0.003, 0.75, 1.6), 0.004)
        add(o, grains(r, 0.18, 40, 900, 0.8, 0.006, 0.6, 1.4), 0.01)
    elif kind == "grass":          # blades brushing the boot, soft earth under it
        add(o, thud(r, 60, 0.05, 0.6))
        n = int(0.22 * SR); add(o, mul(bandpass(noise(n, r), 4200, 0.6), env(n, 0.02, 0.06)), 0.0, 0.33)
        add(o, grains(r, 0.16, 50, 5200, 0.8, 0.002, 0.25, 1.2), 0.01)
    elif kind == "soil":           # packed dirt: a dull thump, a little crumble
        add(o, thud(r, 62, 0.055, 0.95))
        add(o, grains(r, 0.12, 45, 1300, 0.8, 0.004, 0.45, 1.8), 0.006)
    elif kind == "snow":           # dry snow: the squeaky crunch of packing crystals
        add(o, thud(r, 55, 0.05, 0.45))
        add(o, grains(r, 0.26, 220, 1700, 1.3, 0.0025, 0.6, 1.1), 0.01)
        add(o, grains(r, 0.22, 90, 3600, 1.5, 0.0015, 0.35, 1.1), 0.02)
    elif kind == "ice":            # hard ice: a glassy tick and a faint skitter
        add(o, thud(r, 110, 0.02, 0.6))
        add(o, ring(r, [2900, 5300, 7700], 0.012, 0.35), 0.0)
        add(o, scuff(r, 0.1, 5000, 1.2, 0.1), 0.02)
    elif kind == "ash":            # soft volcanic ash / fine dust: a muffled puff
        add(o, thud(r, 58, 0.05, 0.7))
        n = int(0.2 * SR); add(o, mul(lowpass(bandpass(noise(n, r), 900, 0.5), 2000), env(n, 0.015, 0.06)), 0.0, 0.7)
    # a soft fade at the end, then the same peak level as the sand steps
    n = len(o)
    for i in range(int(0.04 * SR)): o[n - 1 - i] *= i / (0.04 * SR)
    pk = max(abs(v) for v in o) or 1.0
    return [v * 0.75 / pk for v in o]


def save(path, x):
    w = wave.open(path, "wb"); w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
    w.writeframes(b"".join(struct.pack("<h", max(-32767, min(32767, int(v * 32767)))) for v in x)); w.close()


if __name__ == "__main__":
    for kind in ("metal", "rung", "rock", "concrete", "gravel", "grass", "soil", "snow", "ice", "ash"):
        for i in range(6):
            save(os.path.join(OUT, "step_%s_%d.wav" % (kind, i)), make(kind, random.Random(sum(map(ord, kind)) * 10 + i)))
        print("made", kind)
