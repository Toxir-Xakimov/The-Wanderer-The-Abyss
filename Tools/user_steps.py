# Cuts the owner's recordings (round 9) into single footsteps for the game:
#   ship floor (steel grating)  <- 20261208_145328.wav + 20261208_145351.wav  -> Audio/step_metal_0..5.wav
#   ladder rungs (chrome)       <- 20261208_144814.wav                      -> Audio/step_rung_0..5.wav
# Each hit is cut from its onset, cleaned (DC, fade), levelled, and given what a 120 kg suited astronaut adds:
# a low body thump under the boot and the short ring of a small metal room. Run with Blender's Python (numpy):
#   "<blender>/5.3/python/bin/python.exe" -I Tools/user_steps.py <rec dir> <Audio dir>
import sys, wave, numpy as np

SR = 44100

def load(path):
    w = wave.open(path); n = w.getnframes(); sr = w.getframerate(); ch = w.getnchannels(); sw = w.getsampwidth()
    raw = w.readframes(n)
    if sw == 3:
        b = np.frombuffer(raw, dtype=np.uint8).reshape(-1, 3)
        v = b[:, 0].astype(np.int32) | (b[:, 1].astype(np.int32) << 8) | (b[:, 2].astype(np.int32) << 16)
        v = np.where(v >= 1 << 23, v - (1 << 24), v) / float(1 << 23)
    else:
        v = np.frombuffer(raw, dtype=np.int16) / 32768.0
    x = v.reshape(-1, ch).mean(1)
    # resample to 44.1 kHz (linear is fine for short hits)
    t = np.arange(0, len(x) / sr, 1.0 / SR)
    return np.interp(t, np.arange(len(x)) / sr, x)

def onsets(x):
    hop = 441
    env = np.array([np.sqrt(np.mean(x[i:i + hop] ** 2)) for i in range(0, len(x) - hop, hop)])
    db = 20 * np.log10(env + 1e-9)
    noise = np.percentile(db, 10); thr = noise + 0.6 * (db.max() - noise)
    out, last = [], -99
    for i in range(1, len(db)):
        if db[i] > thr and db[i - 1] <= thr and i - last > 15:
            # step back to where the hit really starts
            j = i
            while j > 0 and db[j - 1] > noise + 0.25 * (db.max() - noise) and i - j < 6: j -= 1
            out.append(j * hop); last = i
    return out

def lowpass(x, fc):
    a = np.exp(-2 * np.pi * fc / SR); y = np.zeros_like(x); s = 0.0
    for i, v in enumerate(x): s = (1 - a) * v + a * s; y[i] = s
    return y

def room(x, size=1.0, mix=0.18):
    # a few short combs: a small steel room
    y = x.copy()
    for d_ms, g in ((7.3, 0.55), (11.9, 0.5), (17.1, 0.45), (23.7, 0.4)):
        d = int(SR * d_ms * size / 1000); c = np.zeros(len(x) + d * 12)
        c[:len(x)] += x
        for i in range(d, len(c)): c[i] += g * c[i - d]
        y = y + mix * 0.25 * c[:len(x)]
    return y

def thump(n, f0, level):
    t = np.arange(n) / SR
    f = f0 * (1 + 0.6 * np.exp(-t / 0.015))
    ph = 2 * np.pi * np.cumsum(f) / SR
    return level * np.sin(ph) * np.exp(-t / 0.055) * np.minimum(1, t / 0.002)

def cut(x, at, length):
    s = x[max(0, at - int(0.004 * SR)): at + int(length * SR)].copy()
    if len(s) < int(length * SR): s = np.pad(s, (0, int(length * SR) - len(s)))
    s -= np.mean(s[:64])
    fade = int(0.08 * SR); s[-fade:] *= np.linspace(1, 0, fade) ** 2
    s[:40] *= np.linspace(0, 1, 40)
    return s

def save(path, s, peak):
    s = s / (np.abs(s).max() + 1e-9) * peak
    w = wave.open(path, "wb"); w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
    w.writeframes((np.clip(s, -1, 1) * 32767).astype(np.int16).tobytes()); w.close()

rec, out = sys.argv[1], sys.argv[2]
rng = np.random.default_rng(9)

# ship floor: boots on steel grating
hits = []
for f in ("20261208_145328.wav", "20261208_145351.wav"):
    x = load(rec + "/" + f)
    hits += [(x, a) for a in onsets(x)[1:-1]]                 # skip the first and last (often cut short)
pick = [hits[int(i)] for i in np.linspace(0, len(hits) - 1, 6)]
for k, (x, a) in enumerate(pick):
    s = cut(x, a, 0.42)
    s = s / (np.abs(s).max() + 1e-9)
    s = s + thump(len(s), rng.uniform(78, 96), 0.55) + 0.25 * lowpass(rng.normal(0, 1, len(s)) * np.exp(-np.arange(len(s)) / SR / 0.03), 400)
    s = room(s, size=1.0, mix=0.22)
    save(out + "/step_metal_%d.wav" % k, s, 0.72)
    print("metal", k, "from", round(a / SR, 2), "s")

# ladder: gloves and boots on chrome rungs
x = load(rec + "/20261208_144814.wav")
on = onsets(x)[1:-1]
for k, a in enumerate([on[int(i)] for i in np.linspace(0, len(on) - 1, 6)]):
    s = cut(x, a, 0.38)
    s = s / (np.abs(s).max() + 1e-9)
    s = s + thump(len(s), rng.uniform(120, 150), 0.3)
    s = room(s, size=0.6, mix=0.12)
    save(out + "/step_rung_%d.wav" % k, s, 0.6)
    print("rung", k, "from", round(a / SR, 2), "s")
