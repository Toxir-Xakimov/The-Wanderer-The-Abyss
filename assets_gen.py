"""Procedural sounds (WAV) and detail textures for Wanderer. Generated once into ./generated, then reused."""
import math, os, random, struct, wave

RATE = 22050


def _write_wav(path, samples):
    with wave.open(path, 'wb') as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(b''.join(struct.pack('<h', int(max(-1.0, min(1.0, s)) * 32000)) for s in samples))


def _lowpass(xs, a):
    out, y = [], 0.0
    for x in xs:
        y += a * (x - y)
        out.append(y)
    return out


def _norm(xs, peak=.9):
    m = max(abs(x) for x in xs) or 1.0
    return [x / m * peak for x in xs]


def _engine(rng):
    n = int(RATE * 2.0)
    noise = _lowpass([rng.uniform(-1, 1) for _ in range(n)], .035)
    noise = _lowpass(noise, .08)
    out = []
    for i in range(n):
        t = i / RATE
        hum = math.sin(2 * math.pi * 46 * t) * .35 + math.sin(2 * math.pi * 92 * t) * .15 + math.sin(2 * math.pi * 23 * t) * .2
        out.append(noise[i] * 3.5 + hum * .6)
    fade = int(RATE * .05)                       # cross-fade the ends so the loop has no click
    for i in range(fade):
        k = i / fade
        out[i] = out[i] * k + out[n - fade + i] * (1 - k)
    return _norm(out[:n - fade], .8)


def _step(rng, tone):
    n = int(RATE * .14)
    xs = _lowpass([rng.uniform(-1, 1) for _ in range(n)], tone)
    out = []
    for i, x in enumerate(xs):
        t = i / n
        env = (t / .06) if t < .06 else math.exp(-(t - .06) * 9)
        out.append(x * env + math.sin(2 * math.pi * 70 * i / RATE) * env * .25)
    return _norm(out, .75)


def _shot(rng):
    n = int(RATE * .32)
    out, ph = [], 0.0
    for i in range(n):
        t = i / n
        f = 1400 * math.exp(-t * 5) + 180
        ph += 2 * math.pi * f / RATE
        env = math.exp(-t * 6)
        out.append((math.sin(ph) * .6 + math.sin(ph * .5) * .3 + rng.uniform(-1, 1) * .25 * math.exp(-t * 20)) * env)
    return _norm(out, .7)


def _thud(rng, length=.5, low=.02):
    n = int(RATE * length)
    xs = _lowpass([rng.uniform(-1, 1) for _ in range(n)], low)
    out = []
    for i, x in enumerate(xs):
        t = i / n
        env = math.exp(-t * 7)
        out.append(x * 5 * env + math.sin(2 * math.pi * (55 - 25 * t) * i / RATE) * env)
    return _norm(out, .9)


def _hit(rng):
    n = int(RATE * .18)
    out = []
    for i in range(n):
        t = i / n
        env = math.exp(-t * 10)
        out.append((math.sin(2 * math.pi * (300 - 200 * t) * i / RATE) * .7 + rng.uniform(-1, 1) * .4) * env)
    return _norm(out, .7)


def make_sounds(folder):
    os.makedirs(folder, exist_ok=True)
    rng = random.Random(7)
    jobs = {'engine.wav': lambda: _engine(rng), 'shot.wav': lambda: _shot(rng), 'thud.wav': lambda: _thud(rng),
            'hit.wav': lambda: _hit(rng), 'liftoff.wav': lambda: _thud(rng, 1.2, .01)}
    for i, tone in enumerate((.10, .14, .08, .12)):
        jobs['step%d.wav' % i] = (lambda tone=tone: _step(rng, tone))
    for name, fn in jobs.items():
        p = os.path.join(folder, name)
        if not os.path.exists(p):
            _write_wav(p, fn())


# ----------------------------------------------------------------------------- textures (need Pillow, which Ursina installs)
def _value_noise(size, cells, rng):
    g = [[rng.random() for _ in range(cells)] for _ in range(cells)]
    out = [[0.0] * size for _ in range(size)]
    for y in range(size):
        fy = y * cells / size
        y0 = int(fy)
        ty = fy - y0
        ty = ty * ty * (3 - 2 * ty)
        y1 = (y0 + 1) % cells
        for x in range(size):
            fx = x * cells / size
            x0 = int(fx)
            tx = fx - x0
            tx = tx * tx * (3 - 2 * tx)
            x1 = (x0 + 1) % cells
            a = g[y0][x0] + (g[y0][x1] - g[y0][x0]) * tx
            b = g[y1][x0] + (g[y1][x1] - g[y1][x0]) * tx
            out[y][x] = a + (b - a) * ty
    return out


def ground_texture(path, size=256):
    """tileable greyscale grain: soil noise, pebbles and hairline cracks (multiplied with the terrain colours)"""
    from PIL import Image, ImageDraw
    rng = random.Random(11)
    layers = [(_value_noise(size, c, rng), w) for c, w in ((4, .35), (16, .3), (64, .25), (128, .1))]
    img = Image.new('L', (size, size))
    px = img.load()
    for y in range(size):
        for x in range(size):
            v = sum(l[y][x] * w for l, w in layers)
            px[x, y] = int(max(0, min(255, (0.70 + v * .36) * 255)))
    d = ImageDraw.Draw(img)
    for _ in range(260):                                   # pebbles (drawn wrapped so the tile stays seamless)
        x, y, r = rng.uniform(0, size), rng.uniform(0, size), rng.uniform(1, 3.2)
        c = int(rng.uniform(140, 215))
        for ox in (-size, 0, size):
            for oy in (-size, 0, size):
                d.ellipse((x + ox - r, y + oy - r, x + ox + r, y + oy + r), fill=c)
    for _ in range(18):                                    # cracks
        x, y = rng.uniform(0, size), rng.uniform(0, size)
        a = rng.uniform(0, math.tau)
        for _k in range(rng.randint(6, 14)):
            a += rng.uniform(-.7, .7)
            nx, ny = x + math.cos(a) * 5, y + math.sin(a) * 5
            for ox in (-size, 0, size):
                for oy in (-size, 0, size):
                    d.line((x + ox, y + oy, nx + ox, ny + oy), fill=150, width=1)
            x, y = nx, ny
    img.convert('RGB').save(path)


def vignette_texture(path, size=256):
    from PIL import Image
    img = Image.new('RGBA', (size, size))
    px = img.load()
    for y in range(size):
        for x in range(size):
            dx, dy = (x / size - .5) * 2, (y / size - .5) * 2
            d = math.sqrt(dx * dx + dy * dy)
            a = max(0.0, min(1.0, (d - .55) / .75)) ** 1.6
            px[x, y] = (0, 0, 0, int(a * 150))
    img.save(path)


def make_all(folder):
    make_sounds(folder)
    for name, fn in (('ground.png', ground_texture), ('vignette.png', vignette_texture)):
        p = os.path.join(folder, name)
        if not os.path.exists(p):
            fn(p)
