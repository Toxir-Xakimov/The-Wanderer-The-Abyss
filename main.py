"""
WANDERER: THE ABYSS  -  3D survival / space-exploration game for Windows PC (Python + Ursina).
Everything is generated in code. Run with run_windows.bat (Python 3.10 - 3.12).
"""
import math, random, json, os, types, sys, copy
if sys.stderr is None or sys.stdout is None:      # started without a console (desktop icon): keep errors in a log file
    _log = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'wanderer_log.txt'), 'w', buffering=1)
    sys.stdout = sys.stderr = _log
from ursina import *
import copy as _copy            # (ursina's * import shadows the name 'copy')
try:
    from panda3d.core import loadPrcFileData, AntialiasAttrib
    loadPrcFileData('', 'framebuffer-multisample 1\nmultisamples 4\n')
except Exception:
    AntialiasAttrib = None
from meshkit import MB, hsvc
import models as MD
import assets_gen
from pathlib import Path as _Path
GEN = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'generated')
try:
    assets_gen.make_all(GEN)
except Exception as _e:
    print('asset generation failed:', _e)

BASE = os.path.dirname(os.path.abspath(__file__))
SAVE_PATH = os.path.join(BASE, 'wanderer_save.json')

app = Ursina(title='Wanderer: The Abyss', borderless=False, vsync=True)
try:
    if os.path.exists(os.path.join(BASE, 'wanderer.ico')):
        window.icon = os.path.join(BASE, 'wanderer.ico')
except Exception:
    pass
try:
    scene.setAntialias(AntialiasAttrib.MAuto)
except Exception:
    pass
def _snd(name, **kw):
    try:
        return Audio(_Path(os.path.join(GEN, name)), autoplay=False, **kw)
    except Exception as _e:
        print('sound failed', name, _e)
        return None

SND = types.SimpleNamespace(engine=_snd('engine.wav', loop=True), shot=_snd('shot.wav'), hit=_snd('hit.wav'),
                            thud=_snd('thud.wav'), lift=_snd('liftoff.wav'), steps=[_snd('step%d.wav' % i) for i in range(4)])

SETTINGS_PATH = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'settings.json')
SET = dict(master=.8, music=.5, sfx=.9, sens=1.0, fov=88, quality='medium', fullscreen=False, fps=False, visor=True)
try:
    with open(SETTINGS_PATH) as _f:
        SET.update(json.load(_f))
except Exception:
    pass

def save_settings():
    try:
        with open(SETTINGS_PATH, 'w') as f:
            json.dump(SET, f, indent=1)
    except Exception:
        pass

QUALITY = {'low': dict(cell=5, decor=.5, fog=.85), 'medium': dict(cell=4, decor=1.0, fog=1.0), 'high': dict(cell=4, decor=1.45, fog=1.25)}

def Q():
    return QUALITY.get(SET['quality'], QUALITY['medium'])

def sfx_vol():
    return SET['master'] * SET['sfx']

MUS = dict(space=_snd('music_space.wav', loop=True), ground=_snd('music_ground.wav', loop=True))
MUSV = dict(space=0.0, ground=0.0)

def music_update(dt):
    want = 'ground' if G.mode in ('surface', 'atmo') else 'space'
    for k, a in MUS.items():
        if a is None:
            continue
        tgt = SET['master'] * SET['music'] * (.7 if k == want else 0.0)
        MUSV[k] += (tgt - MUSV[k]) * min(1, dt * .7)
        try:
            if MUSV[k] > .004 and not a.playing:
                a.play()
            a.volume = MUSV[k]
        except Exception:
            pass

def play(snd, vol=1.0, pitch=1.0):
    if snd is None:
        return
    try:
        snd.volume = vol * sfx_vol()
        snd.pitch = pitch
        snd.play()
    except Exception:
        pass

def engine_sound(level, space=False):
    e = SND.engine
    if e is None:
        return
    try:
        if not e.playing:
            e.play()
        e.volume = 0 if level <= 0 else (.06 + .42 * min(1.5, level)) * (.55 if space else 1) * sfx_vol()
        e.pitch = .75 + .35 * min(1.6, level)
    except Exception:
        pass

try:
    from PIL import Image as _PILImage
    GROUND_TEX = Texture(_PILImage.open(os.path.join(GEN, 'ground.png')))
    GROUND_TEX.filtering = 'mipmap'
    VIGN_TEX = Texture(_PILImage.open(os.path.join(GEN, 'vignette.png')))
    VISOR_TEX = Texture(_PILImage.open(os.path.join(GEN, 'visor.png')))
except Exception as _e:
    print('texture failed', _e)
    GROUND_TEX = VIGN_TEX = VISOR_TEX = None

for _n in ('exit_button', 'fps_counter', 'cog_button', 'collider_counter', 'entity_counter'):
    try:
        getattr(window, _n).enabled = False
    except Exception:
        pass
window.color = color.black

# ----------------------------------------------------------------------------- helpers
def cl(v, a, b):
    return max(a, min(b, v))

def hsv(h, s, v, a=1):
    return color.hsv(h % 360, cl(s, 0, 1), cl(v, 0, 1), a)

def dot(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]

def set_fog(col, near, far):
    scene.fog_color = col
    try:
        scene.fog_density = (near, far)
    except Exception:
        scene.fog_density = 1.0 / max(far, 1)

def hash_str(s):
    return sum(ord(c) * (i + 7) for i, c in enumerate(s))

def fov_tans():
    try:
        f = camera.lens.getFov()
        return math.tan(math.radians(f[0]) / 2), math.tan(math.radians(f[1]) / 2)
    except Exception:
        th = math.tan(math.radians(camera.fov) / 2)
        return th, th / window.aspect_ratio

# ----------------------------------------------------------------------------- data
HALF, CELL = 400, 4          # play area is a 800 x 800 m square, ringed by a mountain wall
KS = HALF / 240.0             # how much bigger the map is than the original one (content is scaled with it)
SUN_POS = Vec3(0, 0, 0)        # every star system has its sun at the centre; planets orbit it
SUN_R = 650
BH_R = 260                     # black hole event horizon
ABYSS_R = 11000                # beyond this the normal drive is throttled (Warp Coil needed)
SHIP_H = MD.SHIP_H
PULL = 60.0            # gravity pull (u/s^2) at a planet's surface; falls off with distance^2
ORBIT_SPEED = 55.0

PLANETS = {
    'ash':    dict(name='Kepler-Ash', pos=(0, 0, 0),            r=380, style='ash',    base=(28, .45, .55),  alt=(14, .55, .30),  seed=1, moons=0, rings=None),
    'verdis': dict(name='Verdis',     pos=(3200, 300, -3800),   r=520, style='verdis', base=(118, .55, .50), alt=(170, .55, .42), seed=2, moons=2, rings=None),
    'cinder': dict(name='Cinder',     pos=(-4600, -500, -2600), r=450, style='cinder', base=(6, .80, .60),   alt=(25, .90, .18),  seed=3, moons=0, rings=None),
    'glacia': dict(name='Glacia',     pos=(5200, 900, 3600),    r=560, style='glacia', base=(195, .18, .95), alt=(215, .45, .72), seed=4, moons=1,
                   rings=[(1.35, 1.5, (40, .12, .95)), (1.55, 1.85, (200, .18, .9)), (1.9, 2.05, (215, .3, .7))], tilt=(22, 8)),
    'umbra':  dict(name='Umbra',      pos=(-3600, 1400, 5600),  r=420, style='umbra',  base=(275, .45, .35), alt=(250, .60, .15), seed=5, moons=0,
                   rings=[(1.5, 1.62, (280, .3, .35)), (1.7, 1.76, (300, .4, .5))], tilt=(65, 20)),
}
for _k, (_R, _ph, _inc) in {'ash': (2600, .3, 2), 'verdis': (4000, 2.2, -3), 'cinder': (5300, 4.0, 4),
                            'glacia': (6700, 1.1, -2), 'umbra': (8300, 5.2, 5)}.items():
    PLANETS[_k]['orbit'] = (_R, _ph, math.radians(_inc))

def orbit_pos(P, t):
    R_, ph, inc = P['orbit']
    a = ph + .0019 * (2600.0 / R_) ** 1.5 * t          # inner planets move faster (roughly Kepler)
    return Vec3(R_ * math.cos(a), R_ * math.sin(a) * math.sin(inc), R_ * math.sin(a) * math.cos(inc))

PL_V = {k: orbit_pos(v, 0.0) for k, v in PLANETS.items()}
EARTH_POS = Vec3(31000, -2500, -26000)
EARTH_R = 700

# which other worlds you can see in the sky of each planet (and how big they look)
SKY = {
    'ash':    [('verdis', 1.2), ('cinder', 1.0)],
    'verdis': [('ash', 1.0), ('glacia', 1.3)],
    'cinder': [('umbra', 1.2), ('ash', 0.9)],
    'glacia': [('verdis', 1.1), ('umbra', 1.0)],
    'umbra':  [('cinder', 1.2), ('glacia', 1.1)],
}

SURF = {
    'ash': dict(
        sky=(24, .40, .58), zen=(18, .5, .24), grd=(22, .3, .3), ground=(28, .40, .50), alt=(16, .50, .30), patch=(36, .22, .64), cap=(20, .08, .58), caph=14,
        fog=(140, 520), amp=2.2, g=22, grip=14, jump=0, breath=False, flora='spire', style='craters', decor='dry',
        fruit=22, food=3, o2=3, fuel=1, scrap=8, lava=0, sun=(20, .5, 1), stars=False, o2mult=1.0,
        peaks=(2, 5, 14, 24), hue=30, landmark='ribs', forests=['bone', 'charred'],
        atmos='ash', clouds=(6, (25, .25, .5), .35), wind=(3, 1.5),
        fauna=[('crawler', 6), ('swarmer', 4)]),
    'verdis': dict(
        sky=(170, .30, .85), zen=(205, .7, .55), grd=(130, .3, .4), ground=(112, .55, .42), alt=(150, .50, .30), patch=(85, .60, .52), cap=(0, 0, .95), caph=24,
        fog=(200, 720), amp=3.0, g=20, grip=14, jump=0, breath=True, flora='mushroom', style='rolling', decor='grass',
        fruit=330, food=8, o2=0, fuel=2, scrap=2, lava=0, sun=(50, .3, 1), stars=False, o2mult=1.0,
        peaks=(3, 8, 22, 38), hue=300, landmark='ring', forests=['jungle', 'glow'],
        atmos='pollen', clouds=(14, (0, 0, 1), .55), wind=(2, 1),
        fauna=[('floater', 8), ('hopper', 7), ('brute', 2)]),
    'cinder': dict(
        sky=(14, .60, .52), zen=(5, .8, .18), grd=(8, .6, .2), ground=(10, .55, .28), alt=(24, .80, .16), patch=(0, .35, .12), cap=(5, .4, .10), caph=24,
        fog=(110, 430), amp=3.0, g=20, grip=14, jump=0, breath=False, flora='basalt', style='ridged', decor='embers',
        fruit=40, food=1, o2=2, fuel=3, scrap=1, lava=7, sun=(12, .8, 1), stars=False, o2mult=1.0,
        peaks=(2, 6, 20, 34), hue=15, landmark='obsidian', forests=['charred', 'bone'],
        atmos='ember', clouds=(10, (0, 0, .12), .55), wind=(4, 2),
        fauna=[('crawler', 4), ('spitter', 3), ('stalker', 2)]),
    'glacia': dict(
        sky=(200, .20, .95), zen=(215, .55, .70), grd=(200, .2, .8), ground=(195, .10, .92), alt=(212, .35, .78), patch=(200, .22, 1.0), cap=(200, .05, 1), caph=20,
        fog=(180, 650), amp=2.0, g=12, grip=2.2, jump=0, breath=False, flora='ice', style='plains', decor='ice',
        fruit=180, food=2, o2=4, fuel=3, scrap=1, lava=0, sun=(50, .1, 1), stars=False, o2mult=1.5,
        peaks=(3, 7, 22, 40), hue=190, landmark='arch', forests=['icepine', 'bone'],
        atmos='snow', clouds=(8, (200, .1, 1), .4), wind=(5, 3),
        fauna=[('hopper', 8), ('floater', 5), ('brute', 3)]),
    'umbra': dict(
        sky=(265, .50, .26), zen=(255, .7, .05), grd=(265, .5, .08), ground=(270, .40, .22), alt=(250, .55, .12), patch=(290, .50, .30), cap=(280, .4, .45), caph=24,
        fog=(45, 240), amp=2.5, g=18, grip=14, jump=0, breath=False, flora='glow', style='canyons', decor='spores',
        fruit=290, food=1, o2=2, fuel=2, scrap=3, lava=0, sun=None, stars=True, o2mult=1.0,
        peaks=(2, 5, 20, 36), hue=170, landmark='obelisk', forests=['glow', 'charred'],
        atmos='spore', clouds=(0, (0, 0, 0), 0), wind=(.5, .3),
        fauna=[('floater', 4), ('stalker', 3), ('spitter', 2), ('swarmer', 4)]),
}
for _k, _c in SURF.items():
    _c['jump'] = math.sqrt(2 * _c['g'] * 1.6 * (22.0 / _c['g']))

HOME = dict(planets=_copy.deepcopy(PLANETS), surf=_copy.deepcopy(SURF), sky=_copy.deepcopy(SKY), sun=(48, .3),
            name='Home System', bh=Vec3(-26000, 3000, 30000))
STYLES = ['ash', 'verdis', 'cinder', 'glacia', 'umbra']
N_SYSTEMS = 4                  # black holes chain the systems: 0 -> 1 -> 2 -> 3 -> back home

def _hs(c, dh):
    return ((c[0] + dh) % 360,) + tuple(c[1:])

def make_system(idx):
    """star system #idx. 0 is home; the others are generated from the index (always the same for the same index)"""
    if idx == 0:
        return _copy.deepcopy(HOME)
    rng = random.Random(1000 + idx * 77)
    sname = rng.choice(['Kharon', 'Vesper', 'Nyx', 'Altair', 'Theta', 'Oriel', 'Cygna', 'Erebus']) + '-%d' % rng.randint(10, 99)
    sun = rng.choice([(8, .75), (205, .45), (32, .6), (280, .35)])
    styles = rng.sample(STYLES, rng.randint(4, 5))
    syll = ['ka', 'ro', 'vi', 'tha', 'nex', 'or', 'lu', 'zen', 'mor', 'ae', 'quil', 'dra']
    planets, surf, sky = {}, {}, {}
    R_ = 2200
    for i, st in enumerate(styles):
        pid = 's%d%s' % (idx, 'abcde'[i])
        R_ += rng.uniform(1100, 1700)
        dh = rng.uniform(-70, 70)
        T = HOME['planets'][st]
        P = dict(name=(rng.choice(syll) + rng.choice(syll)).capitalize() + ' ' + 'I II III IV V'.split()[i],
                 pos=(0, 0, 0), r=rng.uniform(380, 560), style=st, base=_hs(T['base'], dh), alt=_hs(T['alt'], dh),
                 seed=rng.randint(10, 999), moons=rng.choice([0, 0, 1, 2]), rings=None,
                 orbit=(R_, rng.uniform(0, 6.28), math.radians(rng.uniform(-6, 6))))
        if rng.random() < .35:
            rh = rng.uniform(0, 360)
            P['rings'] = [(1.4, 1.6, (rh, .25, .9)), (1.7, 1.95, (rh + 20, .3, .75))]
            P['tilt'] = (rng.uniform(10, 60), rng.uniform(0, 30))
        planets[pid] = P
        S_ = _copy.deepcopy(HOME['surf'][st])
        for key in ('sky', 'zen', 'grd', 'ground', 'alt', 'patch', 'cap'):
            S_[key] = _hs(S_[key], dh)
        S_['fruit'] = (S_['fruit'] + dh) % 360
        S_['scrap'] = 1
        surf[pid] = S_
    keys = list(planets)
    for k in keys:
        sky[k] = [(o, rng.uniform(1.0, 1.4)) for o in rng.sample([o for o in keys if o != k], 2)]
    a = rng.uniform(0, 6.28)
    bh = Vec3(math.cos(a) * 34000, rng.uniform(-4000, 4000), math.sin(a) * 34000)
    return dict(planets=planets, surf=surf, sky=sky, sun=sun, name=sname, bh=bh)

FOREST_FAUNA = {
    'bone':    [('crawler', 5), ('swarmer', 3)],
    'jungle':  [('floater', 5), ('hopper', 5), ('brute', 1)],
    'charred': [('crawler', 2), ('spitter', 2), ('stalker', 1)],
    'icepine': [('hopper', 5), ('brute', 2)],
    'glow':    [('floater', 4), ('stalker', 2), ('swarmer', 3)],
}

# peaceful: crawler(Lumina Grazer), floater, hopper.  hostile: swarmer, stalker(Xenoclaw Alpha), brute(Zylosian Vanguard), spitter
SPECIES = {
    'crawler': dict(beh='flee', hp=5, alarm=10, fast=6.5, walk=2.2, hostile=False),
    'floater': dict(beh='drift', hp=5, fast=1.2, walk=1.2, hostile=False),
    'hopper':  dict(beh='hop', hp=5, alarm=14, fast=9, walk=2.6, hostile=False),
    'swarmer': dict(beh='melee', hp=3, aggro=24, lose=45, fast=9.5, walk=1.8, dmg=3, cd=.9, reach=1.8, hostile=True, warn='Swarmers!'),
    'stalker': dict(beh='melee', hp=12, aggro=30, lose=52, fast=8.5, walk=1.4, dmg=12, cd=.9, reach=2.3, hostile=True, warn='A Xenoclaw is hunting you!'),
    'brute':   dict(beh='melee', hp=22, aggro=18, lose=40, fast=5.5, walk=1.2, dmg=22, cd=1.4, reach=3.4, hostile=True, drops=2, warn='Zylosian Vanguard spotted you - back away!'),
    'spitter': dict(beh='ranged', hp=8, aggro=40, lose=60, fast=6, walk=1.2, dmg=9, cd=2.2, reach=0, hostile=True, warn='Spitter! Keep moving!'),
}

PK = {
    'food': dict(model='sphere',  col=(25, .85, 1),   scale=(.75, .75, .75), beam=False),
    'meat': dict(model='sphere',  col=(0, .6, .85),   scale=(.8, .8, .8),    beam=False),
    'o2':   dict(model='diamond', col=(185, .7, 1),   scale=(.6, 1.2, .6),   beam=True),
    'fuel': dict(model='diamond', col=(38, .9, 1),    scale=(.8, 1.6, .8),   beam=True),
    'scrap': dict(model='cube',   col=(210, .1, .75), scale=(.8, .45, .6),   beam=False),
    'coil': dict(model='diamond', col=(300, .7, 1),   scale=(1.2, 2.4, 1.2), beam=True),
}

# ----------------------------------------------------------------------------- global state
G = types.SimpleNamespace(
    mode='title', paused=False, t=0.0, hp=100.0, o2=100.0, food=100.0, fuel=0.0,
    scrap=0, fuelc=0, coil=False, coil_inst=False, repaired=False, taken=set(), planet='ash',
    yaw=0.0, pitch=0.0, vel=Vec3(0, 0, 0), spos=Vec3(0, 0, 0), shake=0.0, page=0,
    toast_t=0.0, fire_cd=0.0, abyss=False, S=None, near=None, orbit=0.0, edge_t=0.0, lowo2=False, warn_cd=0.0,
    orbit_pid=None, orbit_n=Vec3(0, 1, 0), orbit_w=0.0, orbit_R=0.0, idle_t=0.0, spawn_t=0.0, big_map=False,
    nofuel_warned=False, pmesh={}, rmesh={}, ship_mesh={}, moons=[], dome=None)

G.view, G.freelook = 'cockpit', False                 # flight view: 'cockpit' or 'third'
G.system, G.sysinfo, G.pl_e, G.earth_e, G.bh_e = 0, None, {}, None, None
G.descent, G.descent_pid, G.swallow, G.spin, G.wfx, G.bh_warn, G.sun_warn = 0.0, None, 0.0, 0.0, 0.0, 0.0, 0.0
G.syaw = G.spitch = G.roll = G.hyaw = G.hpitch = 0.0  # smoothed ship heading, bank, pilot head look
G.hl, G.pvel = Vec3(0, 0, 0), Vec3(0, 0, 0)

rig = Entity()                 # on foot: the player's body.  flying: the ship itself
head = Entity(parent=rig)      # pilot's head inside the ship (free-look + inertia sway)
camera.parent = head
camera.position = (0, 0, 0)
camera.rotation = (0, 0, 0)

def star_dome(parent, radius, n, size, seed):
    rr = random.Random(seed)
    dome = Entity(parent=parent)
    for _ in range(n):
        z = rr.uniform(-1, 1)
        a = rr.uniform(0, math.tau)
        r = math.sqrt(1 - z * z)
        p = Vec3(r * math.cos(a), z, r * math.sin(a)) * radius
        Entity(parent=dome, model='cube', position=p, scale=size * rr.uniform(.6, 1.6),
               color=hsv(rr.choice([210, 45, 0, 200]), rr.uniform(0, .4), rr.uniform(.55, 1)))
    return dome

# ----------------------------------------------------------------------------- HUD
class Bar:
    def __init__(s, y, col, label, parent, w=.26):
        s.w = w
        s.bg = Entity(parent=parent, model='quad', color=hsv(0, 0, .08, .75), scale=(w + .008, .026),
                      origin=(-.5, 0), position=(-.84, y, .01))
        s.fill = Entity(parent=parent, model='quad', color=col, scale=(w, .018), origin=(-.5, 0), position=(-.836, y))
        s.txt = Text(label, parent=parent, position=(-.84, y + .024), scale=.75, origin=(-.5, 0), color=hsv(0, 0, .9))
    def set(s, v):
        s.fill.scale_x = max(.0001, s.w * cl(v / 100.0, 0, 1))
    def show(s, b):
        s.bg.enabled = s.fill.enabled = s.txt.enabled = b

hud = Entity(parent=camera.ui, enabled=False)
bar_hp = Bar(-.34, hsv(2, .75, .95), 'HEALTH', hud)
bar_o2 = Bar(-.395, hsv(190, .7, 1), 'OXYGEN', hud)
bar_food = Bar(-.45, hsv(32, .85, 1), 'FOOD', hud)
bar_fuel = Bar(-.285, hsv(48, .9, 1), 'SHIP FUEL', hud)
obj_text = Text('', parent=hud, position=(-.86, .47), origin=(-.5, .5), scale=.85, color=hsv(48, .3, 1))
inv_text = Text('', parent=hud, position=(.86, .47), origin=(.5, .5), scale=.85, color=hsv(0, 0, .95))
help_text = Text('', parent=hud, position=(.86, -.47), origin=(.5, -.5), scale=.6, color=hsv(0, 0, .65))
prompt_text = Text('', parent=hud, position=(0, -.2), origin=(0, 0), scale=1.1, color=hsv(48, .6, 1))
toast_text = Text('', parent=hud, position=(0, .32), origin=(0, 0), scale=1.3, color=hsv(0, 0, 1))
speed_text = Text('', parent=hud, position=(0, -.4), origin=(0, 0), scale=1.0, color=hsv(190, .5, 1))
cross = Text('+', parent=hud, position=(0, 0), origin=(0, 0), scale=1.4, color=hsv(0, 0, 1, .7))
markers = {}
for _k in list(PLANETS.keys()) + ['earth']:
    markers[_k] = Text('', parent=hud, origin=(0, 0), scale=.8, color=hsv(190, .4, 1), enabled=False)

vig = Entity(parent=camera.ui, model='quad', scale=(4, 2.5), color=hsv(0, .8, .8, 0), z=2)
lowhp = Entity(parent=camera.ui, model='quad', scale=(4, 2.5), color=hsv(0, .9, .6, 0), z=1.9)
fade = Entity(parent=camera.ui, model='quad', scale=(4, 2.5), color=hsv(0, 0, 0, 0), z=-5)

def rebuild_markers():
    for t in list(markers.values()):
        destroy(t)
    markers.clear()
    for k in list(PLANETS.keys()) + ['earth', 'sun', 'bh']:
        markers[k] = Text('', parent=hud, origin=(0, 0), scale=.8, color=hsv(190, .4, 1), enabled=False)

def make_panel(alpha=.0):
    p = Entity(parent=camera.ui, enabled=False)
    if alpha > 0:
        Entity(parent=p, model='quad', scale=(4, 2.5), color=hsv(0, 0, 0, alpha), z=.5)
    return p

def mk_button(parent, text, x, y, fn, w=.4):
    b = Button(text=text, parent=parent, position=(x, y), scale=(w, .062), color=hsv(205, .45, .14, .82),
               highlight_color=hsv(195, .55, .32, .95), pressed_color=hsv(190, .6, .5, 1))
    b.text_color = hsv(190, .2, 1)
    b.on_click = fn
    return b

title_ui = make_panel()
Text('WANDERER', parent=title_ui, position=(.45, .3), origin=(0, 0), scale=5, color=hsv(195, .35, 1))
Text('T H E   A B Y S S', parent=title_ui, position=(.45, .19), origin=(0, 0), scale=2.2, color=hsv(48, .5, 1))
title_cont = mk_button(title_ui, 'CONTINUE', .45, .04, lambda: load_game())
mk_button(title_ui, 'NEW JOURNEY', .45, -.04, lambda: (setattr(G, 'page', 0), show_story()))
mk_button(title_ui, 'SETTINGS', .45, -.12, lambda: open_settings())
mk_button(title_ui, 'EXIT', .45, -.2, lambda: application.quit())
Text('ENTER new   C continue   ESC quit', parent=title_ui, position=(.45, -.3), origin=(0, 0), scale=.8, color=hsv(0, 0, .55))
story_ui = make_panel(.85)
story_text = Text('', parent=story_ui, position=(0, .05), origin=(0, 0), scale=1.3, color=hsv(0, 0, .95))
Text('press ENTER', parent=story_ui, position=(0, -.3), origin=(0, 0), scale=.9, color=hsv(0, 0, .55))
pause_ui = make_panel(.6)
Text('PAUSED', parent=pause_ui, position=(0, .2), origin=(0, 0), scale=3, color=hsv(0, 0, 1))
mk_button(pause_ui, 'RESUME', 0, .06, lambda: toggle_pause())
mk_button(pause_ui, 'SETTINGS', 0, -.02, lambda: open_settings())
mk_button(pause_ui, 'SAVE AND QUIT', 0, -.1, lambda: (autosave(), application.quit()))
Text('ESC / P resume     Q save and quit', parent=pause_ui, position=(0, -.2), origin=(0, 0), scale=.8, color=hsv(0, 0, .6))

settings_ui = make_panel(.82)
Text('SETTINGS', parent=settings_ui, position=(0, .4), origin=(0, 0), scale=2.6, color=hsv(195, .35, 1))
_sliders = []

def _mk_slider(key, label, lo, hi, y, step=0):
    sl = Slider(lo, hi, default=SET[key], step=step, text=label, dynamic=True, parent=settings_ui, x=-.12, y=y)
    sl.label.scale = 1.1
    sl.bg.color = hsv(200, .25, .45)
    sl.knob.color = hsv(190, .5, 1)

    def changed():
        SET[key] = sl.value
        apply_settings()
    sl.on_value_changed = changed
    _sliders.append(sl)

Text('AUDIO', parent=settings_ui, position=(-.6, .3), origin=(-.5, 0), scale=1.1, color=hsv(48, .5, 1))
_mk_slider('master', 'Master volume', 0, 1, .25)
_mk_slider('music', 'Music', 0, 1, .19)
_mk_slider('sfx', 'Sound effects', 0, 1, .13)
Text('CONTROLS', parent=settings_ui, position=(-.6, .06), origin=(-.5, 0), scale=1.1, color=hsv(48, .5, 1))
_mk_slider('sens', 'Mouse sensitivity', .3, 2.5, .01)
_mk_slider('fov', 'Field of view', 70, 110, -.05, 1)
Text('GRAPHICS', parent=settings_ui, position=(-.6, -.12), origin=(-.5, 0), scale=1.1, color=hsv(48, .5, 1))

def _toggle(key):
    if key == 'quality':
        order = ['low', 'medium', 'high']
        SET['quality'] = order[(order.index(SET['quality']) + 1) % 3] if SET['quality'] in order else 'medium'
    else:
        SET[key] = not SET[key]
    apply_settings()

_tbtn = {}
for _i, (_key, _lbl) in enumerate((('quality', 'Graphics quality'), ('fullscreen', 'Fullscreen'), ('fps', 'FPS counter'), ('visor', 'Helmet visor'))):
    _tbtn[_key] = mk_button(settings_ui, '', -.2 + .4 * (_i % 2), -.19 - .08 * (_i // 2), (lambda k=_key: _toggle(k)), w=.38)
    _tbtn[_key].lbl = _lbl
Text('(graphics quality applies the next time you land on a planet)', parent=settings_ui, position=(0, -.37), origin=(0, 0), scale=.75, color=hsv(0, 0, .55))
mk_button(settings_ui, 'BACK', 0, -.44, lambda: close_settings(), w=.3)

def refresh_settings_ui():
    for k, b in _tbtn.items():
        v = SET[k]
        b.text = '%s:  %s' % (b.lbl, v.upper() if isinstance(v, str) else ('ON' if v else 'OFF'))
        b.text_color = hsv(190, .2, 1)

def _apply_fullscreen():
    # Ursina remembers the "windowed" size as whatever the window was when it went fullscreen, so after starting
    # in fullscreen, turning it off left a window that still covered the whole screen. Fix the size ourselves.
    # Only act when the wanted mode differs from the real window size (sliders call this many times a second).
    m = window.main_monitor
    is_full = window.size[0] >= m.width * .95 and window.size[1] >= m.height * .9
    if SET['fullscreen']:
        if not is_full:
            window.fullscreen = True
    elif is_full or window.fullscreen:
        window.fullscreen = False
        w, h = int(m.width / 1.25), int(m.height / 1.25)
        window.size = Vec2(w, h)
        window.windowed_size = window.size
        window.position = Vec2(m.x + (m.width - w) // 2, m.y + (m.height - h) // 2)

def apply_settings():
    try:
        _apply_fullscreen()
    except Exception as e:
        print('fullscreen change failed:', e)
    try:
        window.fps_counter.enabled = bool(SET['fps'])
    except Exception:
        pass
    if visor:
        visor.enabled = bool(SET['visor']) and G.mode == 'surface'
    refresh_settings_ui()
    save_settings()

def open_settings():
    G.settings_from = 'title' if title_ui.enabled else ('pause' if pause_ui.enabled else None)
    title_ui.enabled = pause_ui.enabled = False          # hide (and disable) the menu underneath
    settings_ui.enabled = True
    refresh_settings_ui()

def close_settings():
    settings_ui.enabled = False
    src = getattr(G, 'settings_from', None)
    if src == 'title' and G.mode == 'title':
        title_ui.enabled = True
    elif src == 'pause' and G.paused:
        pause_ui.enabled = True
dead_ui = make_panel(.7)
Text('SIGNAL LOST', parent=dead_ui, position=(0, .1), origin=(0, 0), scale=3.2, color=hsv(0, .8, 1))
Text('Your suit reboots from the last beacon...\nPress R to wake up at your ship', parent=dead_ui,
     position=(0, -.03), origin=(0, 0), scale=1.2, color=hsv(0, 0, .85))
end_ui = make_panel(.8)
end_text = Text('', parent=end_ui, position=(0, .05), origin=(0, 0), scale=1.4, color=hsv(0, 0, 1))

def toast(msg, dur=3.2, col=None):
    toast_text.text = msg
    toast_text.color = col or hsv(0, 0, 1)
    G.toast_t = dur

def screen_flash(h, s, v, a=.35, dur=.45):
    vig.color = hsv(h, s, v, a)
    vig.animate_color(hsv(h, s, v, 0), duration=dur)

def do_fade(dur=1.0):
    fade.color = hsv(0, 0, 0, 1)
    fade.animate_color(hsv(0, 0, 0, 0), duration=dur)

def objective():
    if G.system != 0:
        return ('Uncharted system %s - you came through a black hole.\n'
                'Explore and refuel. The BLACK HOLE marker leads onward; every %dth jump brings you home.' % (G.sysinfo['name'], N_SYSTEMS))
    if not G.repaired:
        return ('Scavenge scrap from the wreckage and repair the ship (%d/8).\n'
                'Stand next to the ship and press E.' % G.scrap)
    if not G.coil_inst:
        if not G.coil:
            return ('Explore the system. A derelict signal pings from UMBRA - a Warp Coil may be there.\n'
                    'Collect fuel crystals along the way.')
        return 'You have the Warp Coil! Return to your ship and press E to install it.'
    if G.fuel < 60:
        return ('Refuel the ship to 60+ (now %d). Fuel crystals sit on mountain summits.\n'
                'Then hold SHIFT in space to WARP toward Earth.' % int(G.fuel))
    return 'Set course for EARTH - follow the blue marker. Hold SHIFT to warp.'

# ----------------------------------------------------------------------------- cockpit + map
cockpit = Entity(parent=rig, model=MD.cockpit_mesh(), double_sided=True, enabled=False)
ship_vis = Entity(parent=rig, double_sided=True, enabled=False)        # your ship, seen in 3rd-person view
viewmodel = Entity(parent=camera, model=MD.viewmodel_mesh(), double_sided=True, enabled=False)   # your hands + pulse rifle
muzzle = Entity(parent=viewmodel, model='sphere', position=MD.VM_MUZZLE, scale=.07, color=hsv(185, .4, 1), enabled=False)
VM = types.SimpleNamespace(rec=0.0, flash=0.0, lx=0.0, ly=0.0, hit=0.0)
vignette = Entity(parent=camera.ui, model='quad', texture=VIGN_TEX, scale=(window.aspect_ratio * 1.02, 1.02), z=1.9) if VIGN_TEX else None
visor = Entity(parent=camera.ui, model='quad', texture=VISOR_TEX, scale=(window.aspect_ratio * 1.01, 1.01), z=1.85, enabled=False) if VISOR_TEX else None
warp_fx = Entity(parent=camera.ui, model='quad', scale=(4, 2.5), color=hsv(270, .5, 1, 0), z=-4)

flames = []
for _pos, _rot, _r, _kind in (((0, 0, -14.7), (0, 180, 0), 1.35, 'rear'), ((-6.4, -.2, -14.2), (0, 180, 0), 1.3, 'rear'),
                              ((6.4, -.2, -14.2), (0, 180, 0), 1.3, 'rear'), ((0, -3.3, 6), (90, 0, 0), 1.0, 'down'),
                              ((0, -3.3, -4), (90, 0, 0), 1.0, 'down'), ((-11, -1.1, -6.5), (90, 0, 0), .8, 'down'),
                              ((11, -1.1, -6.5), (90, 0, 0), .8, 'down')):
    _f = Entity(parent=ship_vis, position=_pos, rotation=_rot)
    _mo, _mi = MD.flame_meshes()                                  # own meshes: a mesh can only belong to one entity
    _f.o = Entity(parent=_f, model=_mo, color=color.rgba(1, 1, 1, .55), double_sided=True)
    _f.i = Entity(parent=_f, model=_mi, double_sided=True)
    _f.r, _f.kind = _r, _kind
    flames.append(_f)

def flames_update(rear, down):
    for f in flames:
        L = rear if f.kind == 'rear' else down
        if L < .03:
            f.enabled = False
            continue
        f.enabled = True
        w = f.r * (.75 + .25 * min(1.5, L))
        ln = f.r * ((2.2 + 5.5 * L) if f.kind == 'rear' else (1.4 + 3.8 * L)) * random.uniform(.85, 1.15)
        f.scale = (w, w, ln)

def fit_cockpit():
    tx, ty = fov_tans()
    cockpit.scale = (cl(tx / 1.0, .75, 1.7), cl(ty / .55, .75, 1.7), 1)

MAP = types.SimpleNamespace(c=(.70, -.16), s=.34)
map_root = Entity(parent=camera.ui, enabled=False)
map_bg = Entity(parent=map_root, model='quad', color=hsv(0, 0, 0, .7), z=.2)
map_ent = None
map_player = Entity(parent=map_root, model='quad', color=hsv(50, .9, 1), scale=.012, rotation_z=45, z=-.1)
map_dir = Entity(parent=map_root, model='quad', color=hsv(50, .9, 1), scale=(.004, .024), origin=(0, -.5), z=-.1)
map_ship = Entity(parent=map_root, model='quad', color=hsv(190, .8, 1), scale=.017, z=-.1)
map_ship_t = Text('SHIP', parent=map_root, scale=.55, origin=(0, -1.4), color=hsv(190, .6, 1))

def place_map():
    big = G.big_map
    MAP.c, MAP.s = ((0, 0), .8) if big else ((.70, -.16), .34)
    map_bg.position = MAP.c
    map_bg.scale = MAP.s + .016
    if map_ent is not None:
        map_ent.position = MAP.c
        map_ent.scale = MAP.s

def build_map(S):
    global map_ent
    if map_ent is not None:
        destroy(map_ent)
    M = 40
    cfg = S.cfg
    g0 = cfg['ground']
    verts, cols = [], []
    ys = [[S.gy(-HALF + (i + .5) * 2 * HALF / M, -HALF + (k + .5) * 2 * HALF / M) for k in range(M)] for i in range(M)]
    flat = [v for r in ys for v in r]
    lo, hi = min(flat), max(flat)
    span = max(hi - lo, 1.0)
    for i in range(M):
        for k in range(M):
            h = ys[i][k]
            dx = (ys[min(i + 1, M - 1)][k] - ys[max(i - 1, 0)][k]) * .5
            dz = (ys[i][min(k + 1, M - 1)] - ys[i][max(k - 1, 0)]) * .5
            shade = cl(.55 + (-dx * .5 - dz * .4) * .08, .25, 1)
            tone = .25 + .6 * (h - lo) / span
            col = hsv(g0[0], g0[1] * .8, tone * shade)
            x0, y0, x1, y1 = i / M - .5, k / M - .5, (i + 1) / M - .5, (k + 1) / M - .5
            verts.extend([(x0, y0, 0), (x0, y1, 0), (x1, y0, 0), (x1, y0, 0), (x0, y1, 0), (x1, y1, 0)])
            cols.extend([col] * 6)
    map_ent = Entity(parent=map_root, model=Mesh(vertices=verts, colors=cols), double_sided=True, z=0)
    place_map()

def update_map(x, z, yaw, ship_x, ship_z):
    c, s = MAP.c, MAP.s
    k = s / (2 * HALF)
    px, py = c[0] + cl(x, -HALF, HALF) * k, c[1] + cl(z, -HALF, HALF) * k
    map_player.position = (px, py, -.1)
    map_dir.position = (px, py, -.1)
    map_dir.rotation_z = yaw
    map_dir.scale = (.004, .024 if not G.big_map else .04)
    map_player.scale = .012 if not G.big_map else .02
    if ship_x is None:
        map_ship.enabled = map_ship_t.enabled = False
    else:
        map_ship.enabled = map_ship_t.enabled = True
        map_ship.position = (c[0] + ship_x * k, c[1] + ship_z * k, -.1)
        map_ship_t.position = (c[0] + ship_x * k, c[1] + ship_z * k, -.1)

# ----------------------------------------------------------------------------- space scene
space_root = Entity(enabled=False)

G.ship_mesh = {False: MD.ship_mesh(False), True: MD.ship_mesh(True)}
ship_vis.model = MD.ship_mesh(False)              # own copy: a mesh can only belong to one entity

def build_space():
    """(re)build the current star system: sun, orbiting planets + orbit lines, moons, black hole, Earth (home only)"""
    for c in list(space_root.children):
        destroy(c)
    G.pmesh, G.rmesh, G.moons, G.pl_e = {}, {}, [], {}
    info = G.sysinfo
    for pid, P in PLANETS.items():
        m = MD.planet_mesh(P['style'], P['base'], P['alt'], P['seed'], (0, 0, 1))   # lit side = +z, turned to face the sun
        e = Entity(parent=space_root, model=m, scale=P['r'] * 2, double_sided=True)
        glow = Entity(parent=space_root, model='sphere', scale=P['r'] * 2.12, color=hsv(P['base'][0], .5, 1, .13))
        ring = None
        if P.get('rings'):
            ring = Entity(parent=space_root, model=MD.ring_mesh(P['rings']), scale=P['r'], double_sided=True,
                          rotation=(P['tilt'][0], 0, P['tilt'][1]))
        G.pl_e[pid] = (e, glow, ring)
        R_, ph, inc = P['orbit']
        Entity(parent=space_root, model=MD.orbit_line(R_, inc), color=hsv(P['base'][0], .35, .9, .28))
        for m_i in range(P['moons']):
            me = Entity(parent=space_root, model=MD.planet_mesh('moon', (0, 0, .5), (0, 0, .5), 7 + m_i, (0, 0, 1), 20),
                        scale=P['r'] * (.36 + .12 * m_i), double_sided=True)
            G.moons.append(dict(e=me, pid=pid, rad=P['r'] * (1.9 + .7 * m_i), sp=.05 / (1 + m_i), ph=m_i * 2.1))
    sh, ss = info['sun']
    Entity(parent=space_root, model='sphere', position=SUN_POS, scale=SUN_R * 2, color=hsv(sh, ss * .6, 1))
    for sc, a in ((2.5, .35), (4.2, .14), (6.5, .06)):
        Entity(parent=space_root, model='sphere', position=SUN_POS, scale=SUN_R * sc, color=hsv(sh, ss, 1, a))
    G.earth_e = None
    if G.system == 0:
        G.earth_e = Entity(parent=space_root, model=MD.planet_mesh('earth', (212, .8, .75), (105, .55, .55), 9, (0, 0, 1), 44),
                           position=EARTH_POS, scale=EARTH_R * 2, double_sided=True)
        G.earth_e.look_at(SUN_POS)
        Entity(parent=space_root, model='sphere', position=EARTH_POS, scale=EARTH_R * 2.1, color=hsv(0, 0, 1, .22))
        Entity(parent=space_root, model='sphere', position=EARTH_POS, scale=EARTH_R * 9, color=hsv(205, .7, 1, .10))
    # black hole: dark core, glowing accretion disk, lensing halo, purple haze
    G.bh_e = Entity(parent=space_root, position=info['bh'])
    Entity(parent=G.bh_e, model='sphere', scale=BH_R * 2, color=color.black)
    G.bh_disk = Entity(parent=G.bh_e, model=MD.ring_disk(BH_R * 1.5, BH_R * 6, 35, 285), double_sided=True, rotation=(14, 0, 9))
    halo_p = Entity(parent=G.bh_e, billboard=True)
    Entity(parent=halo_p, model=MD.ring_disk(BH_R * 1.02, BH_R * 1.7, 210, 265, rings=4), rotation_x=90, double_sided=True)
    for sc, a in ((10, .08), (22, .04)):
        Entity(parent=G.bh_e, model='sphere', scale=BH_R * sc, color=hsv(275, .6, .8, a))
    G.dome = star_dome(space_root, 100000, 420, 260, 77 + G.system)
    update_space_bodies()

def update_orbits():
    for k, P in PLANETS.items():
        PL_V[k] = orbit_pos(P, G.t)

def update_space_bodies():
    for pid, (e, glow, ring) in G.pl_e.items():
        p = PL_V[pid]
        e.position = glow.position = p
        e.look_at(SUN_POS)
        if ring:
            ring.position = p
    for m in G.moons:
        a = G.t * m['sp'] + m['ph']
        m['e'].position = PL_V[m['pid']] + Vec3(math.cos(a), .15 * math.sin(a * .5), math.sin(a)) * m['rad']
        m['e'].look_at(SUN_POS)
    if G.bh_disk:
        G.bh_disk.rotation_y += time.dt * 12

def set_system(idx):
    """switch the whole universe to star system #idx (planets, surfaces, skies, space scene, markers)"""
    D = make_system(idx)
    G.system, G.sysinfo = idx, D
    PLANETS.clear(); PLANETS.update(D['planets'])
    SURF.clear(); SURF.update(D['surf'])
    SKY.clear(); SKY.update(D['sky'])
    PL_V.clear()
    G.bh_disk = None
    update_orbits()
    build_space()
    rebuild_markers()

def set_space_env():
    c = hsv(240, .6, .035)
    window.color = c
    set_fog(c, 9e6, 1e7)
    camera.clip_plane_near = .25
    camera.clip_plane_far = 150000
    camera.fov = SET['fov'] + 2
    fit_cockpit()
    G.abyss = False

# ----------------------------------------------------------------------------- surface scene
def make_ship(parent, S, x, z, wrecked, yaw=-35.0):
    e = Entity(parent=parent, model=G.ship_mesh[bool(wrecked)], position=(x, S.gy(x, z) + SHIP_H, z), rotation_y=yaw, double_sided=True)
    if wrecked:
        e.rotation_x = -9
        e.rotation_z = 14
        e.y -= 1.5
    return e

def build_surface(pid, ship_at=None):
    CELL = Q()['cell']          # terrain grid size depends on the graphics quality
    dq = Q()['decor']
    cfg = SURF[pid]
    S = types.SimpleNamespace(pid=pid, cfg=cfg, pickups=[], creatures=[], obst=[], lava=[], smoke=[], proj=[], poi=[],
                              clouds=[], parts=[], forests=[], ship=None, ship_x=None, ship_z=None, ship_yaw=0.0,
                              ship_wrecked=False, landed=True, pp=Vec3(0, 0, 0), pv=Vec3(0, 0, 0),
                              dust=[], spool=0.0, land_dip=0.0, step_sign=1, air=False)
    rng = random.Random(hash_str(pid) * 31)
    root = Entity()
    S.root = root
    nseed = hash_str(pid) % 10

    def rpos(r0, r1):
        a = rng.uniform(0, math.tau)
        r = rng.uniform(r0, r1)
        return math.cos(a) * r, math.sin(a) * r

    waves = [(rng.uniform(.012, .05), rng.uniform(0, 6.3), rng.uniform(0, 6.3), rng.uniform(.4, 1)) for _ in range(5)]
    ph = [rng.uniform(0, 6.3) for _ in range(4)]
    inner, ring, hmin, hmax = cfg['peaks']
    peaks = []
    for _ in range(int(inner * KS * 1.6)):
        x, z = rpos(60, HALF - 110)
        H = rng.uniform(hmin, hmax)
        peaks.append((x, z, H, H * rng.uniform(1.0, 1.4)))
    for i in range(ring):
        a = math.tau * i / ring + rng.uniform(-.2, .2)
        H = rng.uniform(hmin, hmax) * 1.15
        peaks.append((math.cos(a) * (HALF - 18), math.sin(a) * (HALF - 18), H, H * rng.uniform(1.0, 1.3)))
    S.peaks = peaks
    craters = []
    if cfg['style'] == 'craters':
        for _ in range(14):
            cx, cz = rpos(35, HALF - 60)
            craters.append((cx, cz, rng.uniform(10, 22), rng.uniform(3, 6)))

    def edge_rise(x, z):
        e = (abs(x) ** 6 + abs(z) ** 6) ** (1 / 6.0) - (HALF - 35)
        if e <= 0:
            return 0.0
        return min(260.0, 90 * (e / 60.0) ** 1.6) * (.75 + .25 * math.sin(x * .021 + z * .017 + ph[2]))

    def hfun(x, z):
        v = 0.0
        for f, px, pz, a in waves:
            v += a * math.sin(x * f + px) * math.cos(z * f * 1.3 + pz)
        v *= cfg['amp']
        st = cfg['style']
        if st == 'craters':
            for cx, cz, R, dp in craters:
                d = math.hypot(x - cx, z - cz)
                v += -dp * math.exp(-(d / R) ** 2) + dp * .45 * math.exp(-((d - R * 1.35) / (R * .3)) ** 2)
            v += 1.4 * math.sin(x * .08 + ph[0]) * math.cos(z * .06 + ph[1])
        elif st == 'rolling':
            v += 3.5 * math.sin(x * .022 + ph[0]) * math.sin(z * .027 + ph[1])
        elif st == 'ridged':
            v += 6 * (1 - abs(math.sin(x * .05 + z * .035 + ph[0]))) ** 2 + 4 * (1 - abs(math.sin(x * .032 - z * .06 + ph[1]))) ** 2
        elif st == 'plains':
            v *= .4
            v += 8 * max(0, 1 - abs(math.sin(x * .035 - z * .02 + ph[0])) * 2.2) ** 2
        elif st == 'canyons':
            c = abs(math.sin(x * .026 + math.sin(z * .03 + ph[1]) * 1.8 + ph[0]))
            v -= 6 * max(0, 1 - c * 5) ** 1.5
            v += 3 * math.sin(x * .05 + ph[2]) * math.cos(z * .04 + ph[3])
        for px, pz, H, R in peaks:
            dx, dz = x - px, z - pz
            d2 = (dx * dx + dz * dz) / (R * R)
            if d2 < 9:
                v += H * math.exp(-d2) * (.88 + .12 * math.sin(x * .3 + z * .23))
        v += .3 * math.sin(x * .9 + z * .7) * math.sin(z * .8 - x * .5)
        v += .55 * math.sin(x * 1.7 + z * .3) * math.sin(z * 1.9 - x * .4)        # small bumps: the ground is not a smooth sheet
        flat = cl((math.hypot(x, z) - 20) / 30, 0, 1)
        return v * flat + edge_rise(x, z)

    N = int(2 * HALF / CELL)
    grid = [[hfun(-HALF + i * CELL, -HALF + k * CELL) for k in range(N + 1)] for i in range(N + 1)]
    S.grid, S.N = grid, N

    def gy(x, z):
        fx = cl((x + HALF) / CELL, 0, N - 1e-6)
        fz = cl((z + HALF) / CELL, 0, N - 1e-6)
        i, k = int(fx), int(fz)
        fx -= i
        fz -= k
        h00, h10, h01, h11 = grid[i][k], grid[i + 1][k], grid[i][k + 1], grid[i + 1][k + 1]
        if fx + fz <= 1:
            return h00 + fx * (h10 - h00) + fz * (h01 - h00)
        return h11 + (1 - fx) * (h01 - h11) + (1 - fz) * (h10 - h11)
    S.gy = gy

    # ---- terrain
    verts, cols, uvs = [], [], []
    L = Vec3(.4, .8, .35).normalized()
    g0, a0, p0, c0 = cfg['ground'], cfg['alt'], cfg['patch'], cfg['cap']

    def tri(a, b, c):
        ux, uy, uz = b[0] - a[0], b[1] - a[1], b[2] - a[2]
        vx, vy, vz = c[0] - a[0], c[1] - a[1], c[2] - a[2]
        nx, ny, nz = uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx
        ln = math.sqrt(nx * nx + ny * ny + nz * nz) or 1
        nx, ny, nz = nx / ln, ny / ln, nz / ln
        if ny < 0:
            nx, ny, nz = -nx, -ny, -nz
        sh = .34 + .66 * max(0, nx * L[0] + ny * L[1] + nz * L[2])
        avg = (a[1] + b[1] + c[1]) / 3
        cx, cz = (a[0] + b[0] + c[0]) / 3, (a[2] + b[2] + c[2]) / 3
        t = cl(.5 + avg / (cfg['amp'] * 3 + 6) + (rng.random() - .5) * .3, 0, 1)
        h = g0[0] + (a0[0] - g0[0]) * t
        s = g0[1] + (a0[1] - g0[1]) * t
        v = g0[2] + (a0[2] - g0[2]) * t
        pm = cl(MD.fbm(cx * .05, 0, cz * .05, nseed) * .9 + .3, 0, .75)
        h += (p0[0] - h) * pm
        s += (p0[1] - s) * pm
        v += (p0[2] - v) * pm
        v *= 1 + .16 * MD.fbm(cx * .23, 1, cz * .23, nseed + 4) + (rng.random() - .5) * .08
        if ny < .82:
            v *= .62
            s *= .7
            h += 8 * (1 - ny)
        cp = cl((avg - cfg['caph']) / 6, 0, 1) * (.4 if ny < .82 else 1)
        if cp > 0:
            h += (c0[0] - h) * cp
            s += (c0[1] - s) * cp
            v += (c0[2] - v) * cp
        col = hsv(h, s, v * sh)
        verts.extend([a, b, c])
        cols.extend([col, col, col])
        uvs.extend([(a[0] / 5, a[2] / 5), (b[0] / 5, b[2] / 5), (c[0] / 5, c[2] / 5)])

    for i in range(N):
        for k in range(N):
            x0, z0 = -HALF + i * CELL, -HALF + k * CELL
            p00 = (x0, grid[i][k], z0)
            p10 = (x0 + CELL, grid[i + 1][k], z0)
            p01 = (x0, grid[i][k + 1], z0 + CELL)
            p11 = (x0 + CELL, grid[i + 1][k + 1], z0 + CELL)
            tri(p00, p01, p10)
            tri(p10, p01, p11)
    # outer ring: coarse terrain + the mountain wall beyond the play area, so the world never just ends
    C2, W2 = 20, 520
    lo = -HALF - W2
    n2 = int(2 * (HALF + W2) / C2)
    og = [[hfun(lo + i * C2, lo + k * C2) - 3.0 for k in range(n2 + 1)] for i in range(n2 + 1)]
    il = HALF - 20
    for i in range(n2):
        for k in range(n2):
            x0, z0 = lo + i * C2, lo + k * C2
            if x0 >= -il and x0 + C2 <= il and z0 >= -il and z0 + C2 <= il:
                continue
            p00, p10 = (x0, og[i][k], z0), (x0 + C2, og[i + 1][k], z0)
            p01, p11 = (x0, og[i][k + 1], z0 + C2), (x0 + C2, og[i + 1][k + 1], z0 + C2)
            tri(p00, p01, p10)
            tri(p10, p01, p11)
    Entity(parent=root, model=Mesh(vertices=verts, colors=cols, uvs=uvs), double_sided=True, texture=GROUND_TEX)

    # ---- ground detail baked in one mesh
    dmb = MB()

    def spike(x, y, z, h, w, col, lx=0.0, lz=0.0):
        a, b, c, t = (x - w, y, z - w * .6), (x + w, y, z - w * .6), (x, y, z + w), (x + lx, y + h, z + lz)
        for tr in ((a, b, t), (b, c, t), (c, a, t)):
            dmb.tri(tr[0], tr[1], tr[2], col, (x, y - 1, z))

    def dcol(h, s, v):
        return (h + rng.uniform(-8, 8), s, v * rng.uniform(.75, 1.15))

    kind = cfg['decor']
    for _ in range(int(900 * KS * KS * dq)):
        x, z = rpos(6, HALF - 30)
        y = gy(x, z)
        if kind == 'grass':
            for _k in range(3):
                spike(x + rng.uniform(-.5, .5), y - .05, z + rng.uniform(-.5, .5), rng.uniform(.7, 1.6), .09,
                      dcol(105, .65, .5), rng.uniform(-.3, .3), rng.uniform(-.3, .3))
            if rng.random() < .25:
                spike(x, y + 1.1, z, .25, .12, dcol(330, .6, 1))
        elif kind == 'dry':
            for _k in range(2):
                spike(x + rng.uniform(-.4, .4), y - .05, z + rng.uniform(-.4, .4), rng.uniform(.6, 1.4), .1,
                      dcol(25, .35, .24), rng.uniform(-.4, .4), rng.uniform(-.4, .4))
        elif kind == 'embers':
            spike(x, y - .05, z, rng.uniform(.6, 1.8), .22, dcol(8, .3, .12), rng.uniform(-.2, .2), rng.uniform(-.2, .2))
            if rng.random() < .35:
                spike(x + 1, y, z + 1, .25, .1, (20, .95, 1, 1))
        elif kind == 'ice':
            spike(x, y - .05, z, rng.uniform(.5, 1.7), .16, dcol(195, .3, 1), rng.uniform(-.2, .2), rng.uniform(-.2, .2))
            if rng.random() < .4:
                spike(x + 1.5, y - .1, z, .3, 1.0, dcol(200, .08, 1))
        elif kind == 'spores':
            h = rng.uniform(1, 2.2)
            lx, lz = rng.uniform(-.3, .3), rng.uniform(-.3, .3)
            spike(x, y - .05, z, h, .06, dcol(270, .5, .3), lx, lz)
            spike(x + lx, y + h, z + lz, .2, .1, (rng.choice([170, 300]), .7, 1, 1))
        if rng.random() < .5:
            spike(x + rng.uniform(-2, 2), y - .05, z + rng.uniform(-2, 2), rng.uniform(.15, .4), rng.uniform(.25, .6),
                  dcol(g0[0], g0[1] * .6, g0[2] * .55))
    Entity(parent=root, model=dmb.mesh(), double_sided=True)

    # ---- atmosphere: sky dome, sun, neighbouring worlds, clouds, drifting particles
    S.sky = Entity()
    try:
        S.sky.setFogOff()
    except Exception:
        pass
    neb = ((cfg['zen'][0] + 45) % 360, .55, .75 if cfg['stars'] else .35)
    Entity(parent=S.sky, model=MD.dome_mesh(cfg['sky'], cfg['zen'], cfg['grd'], nebula=neb), scale=2400, double_sided=True)
    if cfg['stars']:
        star_dome(S.sky, 800, 220, 4, 5)
    if cfg['sun']:
        sd = Vec3(.45, .4, .8).normalized() * 700
        for sc, a in ((70, 1), (130, .18), (220, .08)):
            Entity(parent=S.sky, model='sphere', position=sd, scale=sc, color=hsv(cfg['sun'][0], cfg['sun'][1], 1, a))
    for idx, (op, mult) in enumerate(SKY[pid]):
        v = PL_V[op] - PL_V[pid]
        d = v.length()
        hl = math.hypot(v.x, v.z) or 1
        el = math.radians(17 + 22 * idx)
        dirv = Vec3(v.x / hl * math.cos(el), math.sin(el), v.z / hl * math.cos(el))
        diam = min(300.0, 2 * 640 * math.tan(math.atan(PLANETS[op]['r'] / d)) * mult * 1.8)   # never so big that we end up inside it
        OP = PLANETS[op]
        e = Entity(parent=S.sky, model=MD.planet_mesh(OP['style'], OP['base'], OP['alt'], OP['seed'], (0, 0, 1), 26),
                   position=dirv * 640, scale=diam, double_sided=True)
        e.look_at(Vec3(.45, .4, .8) * 700 if cfg['sun'] else Vec3(0, 0, 0))
        if OP.get('rings'):
            Entity(parent=S.sky, model=MD.ring_mesh(OP['rings']), position=dirv * 640, scale=diam * .5, double_sided=True,
                   rotation=(OP['tilt'][0], 0, OP['tilt'][1]))
    for (mx, my, mz, ms) in {'verdis': [(-.5, .45, .6, 46), (.3, .3, -.9, 30)], 'glacia': [(-.6, .35, -.7, 40)]}.get(pid, []):
        Entity(parent=S.sky, model=MD.planet_mesh('moon', (0, 0, .5), (0, 0, .5), 11, (.5, .3, .8), 18),
               position=Vec3(mx, my, mz).normalized() * 600, scale=ms, double_sided=True)
    ncl, ccol, calpha = cfg['clouds']
    for _ in range(ncl):
        w = rng.uniform(60, 140)
        S.clouds.append(Entity(parent=root, model='sphere', scale=(w, rng.uniform(8, 16), w * rng.uniform(.5, .9)),
                               position=(rng.uniform(-HALF * 1.5, HALF * 1.5), rng.uniform(100, 170), rng.uniform(-HALF * 1.5, HALF * 1.5)),
                               color=hsv(ccol[0], ccol[1], ccol[2], calpha)))
    PSET = dict(ash=((25, .1, .55), .09, -.7, 70), pollen=((60, .7, 1), .08, .15, 60), ember=((20, .95, 1), .09, 2.6, 70),
                snow=((200, .05, 1), .09, -1.6, 90), spore=((175, .7, 1), .12, .25, 60))
    pc, psz, pvy, pn = PSET[cfg['atmos']]
    S.pvy = pvy
    for _ in range(pn):
        p = Entity(model='cube', parent=root, scale=psz * rng.uniform(.7, 1.4), color=hsv(*pc))
        p.ox, p.oy, p.oz, p.ph = rng.uniform(-30, 30), rng.uniform(-6, 16), rng.uniform(-30, 30), rng.uniform(0, 6.3)
        S.parts.append(p)

    # ---- flora / rocks
    flora = cfg['flora']
    for _ in range(int(60 * KS * KS * dq)):
        x, z = rpos(24, HALF - 40)
        y = gy(x, z)
        if flora == 'spire' or flora == 'basalt':
            h = rng.uniform(4, 13)
            w = rng.uniform(.8, 1.7)
            dark = .12 if flora == 'basalt' else .2
            Entity(parent=root, model='cube', position=(x, y + h / 2 - .3, z), scale=(w, h, w),
                   rotation=(rng.uniform(-6, 6), rng.uniform(0, 90), rng.uniform(-6, 6)),
                   color=hsv(cfg['ground'][0], .3, rng.uniform(dark, dark + .12)))
            S.obst.append((x, z, w * .7))
        elif flora == 'mushroom':
            h = rng.uniform(2.5, 7)
            cw = rng.uniform(2.5, 5)
            Entity(parent=root, model='cube', position=(x, y + h / 2, z), scale=(.7, h, .7), color=hsv(40, .15, .9))
            Entity(parent=root, model='sphere', position=(x, y + h, z), scale=(cw, cw * .45, cw), color=hsv(rng.choice([280, 330, 190]), .6, .85))
            S.obst.append((x, z, .6))
        elif flora == 'ice':
            h = rng.uniform(3, 11)
            w = rng.uniform(1.2, 3)
            Entity(parent=root, model='diamond', position=(x, y + h / 2 - .3, z), scale=(w, h, w),
                   rotation=(rng.uniform(-8, 8), rng.uniform(0, 90), rng.uniform(-8, 8)),
                   color=hsv(rng.choice([190, 200, 215]), .35, 1, .85))
            S.obst.append((x, z, w * .4))
        elif flora == 'glow':
            h = rng.uniform(2, 6)
            Entity(parent=root, model='cube', position=(x, y + h / 2, z), scale=(.18, h, .18), color=hsv(270, .5, .25))
            Entity(parent=root, model='sphere', position=(x, y + h, z), scale=rng.uniform(.6, 1.2), color=hsv(rng.choice([170, 300, 190]), .7, 1))
            S.obst.append((x, z, .4))
    # jagged rocks, big outcrops / mesas, alien plants and glowing mushrooms (baked into a few meshes)
    rmb = MB()
    g0_ = cfg['ground']
    rcol = (g0_[0] + 6, g0_[1] * .55, g0_[2] * .62)
    rcol2 = (g0_[0] + 12, g0_[1] * .6, g0_[2] * .5)
    for _ in range(int(55 * KS * KS * dq)):
        x, z = rpos(18, HALF - 40)
        sz = rng.uniform(1.0, 4.2)
        MD.rock(rmb, x, gy(x, z), z, sz, rcol, rng, rng.uniform(.5, 1.3))
        S.obst.append((x, z, sz * .75))
    for _ in range(int(16 * KS * dq)):
        x, z = rpos(45, HALF - 60)
        sz = rng.uniform(5, 12)
        MD.rock(rmb, x, gy(x, z), z, sz, rcol2, rng, rng.uniform(1.7, 3.4))
        S.obst.append((x, z, sz * .8))
        for _k in range(rng.randint(2, 4)):
            a = rng.uniform(0, math.tau)
            rx, rz = x + math.cos(a) * sz * 1.3, z + math.sin(a) * sz * 1.3
            s2 = rng.uniform(1.5, 4)
            MD.rock(rmb, rx, gy(rx, rz), rz, s2, rcol, rng, rng.uniform(.6, 1.6))
            S.obst.append((rx, rz, s2 * .7))
    Entity(parent=root, model=rmb.mesh(), double_sided=True)
    pmb = MB()
    lush = dict(grass=1.0, spores=1.0, dry=.3, embers=.25, ice=.15).get(cfg['decor'], .5)
    leaf = dict(grass=165, spores=215, dry=45, embers=18, ice=195).get(cfg['decor'], 170)
    for _ in range(int(170 * KS * KS * lush * dq)):
        x, z = rpos(10, HALF - 40)
        MD.alien_plant(pmb, x, gy(x, z), z, rng, leaf)
        if rng.random() < .45:
            for _k in range(rng.randint(2, 4)):
                mx, mz = x + rng.uniform(-1.6, 1.6), z + rng.uniform(-1.6, 1.6)
                MD.glow_shroom(pmb, mx, gy(mx, mz), mz, rng, 28 if cfg['decor'] != 'ice' else 190)
    Entity(parent=root, model=pmb.mesh(), double_sided=True)

    # ---- forests (each planet has two different kinds, with their own wildlife)
    for ftype in cfg['forests']:
        fx, fz = rpos(85, HALF - 110)
        S.forests.append((fx, fz, ftype))
        fmb = MB()
        for _ in range(40 if ftype == 'jungle' else 70):
            a, r = rng.uniform(0, math.tau), 52 * math.sqrt(rng.random())
            x, z = fx + math.cos(a) * r, fz + math.sin(a) * r
            if abs(x) > HALF - 14 or abs(z) > HALF - 14:
                continue
            rad = MD.TREES[ftype](fmb, x, gy(x, z), z, rng)
            S.obst.append((x, z, rad))
        Entity(parent=root, model=fmb.mesh(), double_sided=True)

    # ---- landmarks (they hide oxygen / food)
    def landmark(kind, x, z):
        y = gy(x, z)
        if kind == 'ribs':
            for i in range(6):
                for j in range(7):
                    a = math.pi * j / 6
                    Entity(parent=root, model='cube', color=hsv(40, .1, .8), scale=(.6, 1.6, .6),
                           position=(x + math.cos(a) * 4, y + math.sin(a) * 5, z + i * 2.6), rotation_z=math.degrees(a))
        elif kind == 'ring':
            for i in range(8):
                a = i * math.tau / 8
                px, pz = x + math.cos(a) * 8, z + math.sin(a) * 8
                h = rng.uniform(5, 8)
                Entity(parent=root, model='cube', color=hsv(210, .1, .5), scale=(1.4, h, 1.4), position=(px, gy(px, pz) + h / 2, pz))
                S.obst.append((px, pz, 1.1))
            Entity(parent=root, model='diamond', color=hsv(180, .7, 1), scale=(1.6, 3.2, 1.6), position=(x, y + 2.5, z))
        elif kind == 'obsidian':
            for i in range(5):
                px, pz = x + rng.uniform(-6, 6), z + rng.uniform(-6, 6)
                h = rng.uniform(8, 16)
                Entity(parent=root, model='diamond', color=hsv(0, .2, .08), scale=(2.2, h, 2.2), position=(px, gy(px, pz) + h / 2 - .5, pz))
                Entity(parent=root, model='sphere', color=hsv(15, 1, 1), scale=.7, position=(px, gy(px, pz) + .3, pz))
                S.obst.append((px, pz, 1.2))
        elif kind == 'arch':
            for sx in (-1, 1):
                Entity(parent=root, model='cube', color=hsv(195, .3, 1, .85), scale=(1.8, 10, 1.8), position=(x + sx * 5, y + 5, z))
                S.obst.append((x + sx * 5, z, 1.3))
            Entity(parent=root, model='cube', color=hsv(195, .3, 1, .85), scale=(13, 1.8, 1.8), position=(x, y + 10.5, z))
        elif kind == 'obelisk':
            for i in range(3):
                px, pz = x + rng.uniform(-5, 5), z + rng.uniform(-5, 5)
                Entity(parent=root, model='cube', color=hsv(270, .4, .15), scale=(1.2, 12, 1.2), position=(px, gy(px, pz) + 6, pz))
                Entity(parent=root, model='sphere', color=hsv(170, .8, 1), scale=1.1, position=(px, gy(px, pz) + 12.5, pz))
                S.obst.append((px, pz, 1.0))
        S.poi.append((x, z))
    for _ in range(3):
        x, z = rpos(55, 140 * KS)
        landmark(cfg['landmark'], x, z)

    # ---- lava
    for _ in range(cfg['lava']):
        x, z = rpos(30, HALF - 60)
        r = rng.uniform(5, 10)
        Entity(parent=root, model='sphere', position=(x, gy(x, z) - .1, z), scale=(r * 2, .5, r * 2), color=hsv(18, .95, 1))
        Entity(parent=root, model='sphere', position=(x, gy(x, z) - .2, z), scale=(r * 2.5, .3, r * 2.5), color=hsv(8, .9, .5))
        S.lava.append((x, z, r))

    # ---- landing pad beacon
    Entity(parent=root, model='circle', rotation_x=90, scale=24, position=(0, gy(0, 0) + .2, 0), color=hsv(190, .5, 1, .16))
    Entity(parent=root, model='cube', scale=(.4, 70, .4), position=(0, gy(0, 0) + 35, 0), color=hsv(190, .6, 1, .25))

    # ---- pickups
    def make_pickup(kind, x, z, pid_id=None, y_off=1.0):
        spec = PK[kind]
        y = gy(x, z) + y_off
        e = Entity(parent=root, position=(x, y, z))
        hue = cfg['fruit'] if kind == 'food' else spec['col'][0]
        e.core = Entity(parent=e, model=spec['model'], color=hsv(hue, spec['col'][1], spec['col'][2]), scale=spec['scale'])
        e.gs = spec['scale'][0] * 2.4
        e.glow = Entity(parent=e, model='sphere', color=hsv(hue, .5, 1, .22), scale=e.gs)
        if spec['beam']:
            Entity(parent=e, model='cube', y=7, scale=(.08, 14, .08), color=hsv(hue, .6, 1, .35))
        e.kind, e.pid, e.by, e.ph, e.hue = kind, pid_id, y, rng.uniform(0, 6), hue
        S.pickups.append(e)
        return e
    S.make_pickup = make_pickup

    def scatter(kind, count, r0, r1, fixed=None):
        for i in range(count):
            pid_id = '%s:%s:%d' % (pid, kind, i)
            if pid_id in G.taken:
                continue
            if fixed and i < len(fixed):
                x, z = fixed[i]
            else:
                x, z = rpos(r0, r1)
            make_pickup(kind, x, z, pid_id)

    poi = [(px + 3, pz + 2) for px, pz in S.poi]
    summits = [(p[0], p[1]) for p in peaks[:inner]]
    scatter('scrap', cfg['scrap'], 10, 60 if pid == 'ash' else 150 * KS)
    scatter('fuel', cfg['fuel'], 40, 170 * KS, summits)
    scatter('o2', cfg['o2'], 40, 170 * KS, poi[:2])
    scatter('food', cfg['food'], 40, 170 * KS, poi[2:])

    # ---- props: supply crates around the landing pad and landmarks, wreck debris next to the salvage
    prmb = MB()
    for i in range(9):
        a = rng.uniform(0, math.tau)
        r = rng.uniform(15, 28)
        x, z = math.cos(a) * r, math.sin(a) * r
        MD.crate(prmb, x, gy(x, z), z, rng.uniform(.7, 1.2), rng.uniform(0, 90), rng)
        S.obst.append((x, z, .9))
    for px, pz in S.poi:
        for _k in range(2):
            x, z = px + rng.uniform(-9, 9), pz + rng.uniform(-9, 9)
            MD.crate(prmb, x, gy(x, z), z, rng.uniform(.6, 1.0), rng.uniform(0, 90), rng)
    for p in S.pickups:
        if p.kind == 'scrap':
            x, z = p.x + rng.uniform(-3, 3), p.z + rng.uniform(-3, 3)
            MD.debris(prmb, x, gy(x, z), z, rng)
    Entity(parent=root, model=prmb.mesh(), double_sided=True)

    if pid == 'umbra':
        dx, dz = 70, 55
        d = Entity(parent=root, position=(dx, gy(dx, dz), dz), rotation=(0, 20, 10))
        Entity(parent=d, model='cube', color=hsv(270, .25, .22), scale=(5, 3, 14), y=1.5)
        Entity(parent=d, model='cube', color=hsv(270, .3, .3), scale=(11, .4, 4), y=1.2, z=-1)
        Entity(parent=d, model='cube', color=hsv(300, .6, .6), scale=(2, 2, 2), position=(0, 3.5, 4))
        S.obst.append((dx, dz, 6))
        if 'umbra:coil:0' not in G.taken:
            make_pickup('coil', dx + 6, dz - 1, 'umbra:coil:0', y_off=1.6)

    # ---- creatures (procedural aliens, meshes shared per species)
    spec_cache = {}

    def make_creature(sp, x, z):
        if sp not in spec_cache:
            spec_cache[sp] = MD.creature_spec(sp, cfg['hue'], pid)
        sc_ = spec_cache[sp]
        c = Entity(parent=root, position=(x, gy(x, z), z))
        c.body = Entity(parent=c, model=sc_['body'], double_sided=True)
        c.legs = [Entity(parent=c, model=lm, position=pos, double_sided=True) for lm, pos in sc_['legs']]
        c.hover, c.hop, c.aim, c.ribbon = sc_['hover'], sc_['hop'], sc_['aim'], sc_['ribbon']
        c.scale = rng.uniform(.9, 1.2)
        return c

    def spawn_at(sp, x, z):
        sd = SPECIES[sp]
        c = make_creature(sp, x, z)
        c.x, c.z = x, z
        c.sp, c.beh, c.hp, c.fast, c.walk_sp = sp, sd['beh'], sd['hp'], sd['fast'], sd['walk']
        c.alarm = sd.get('alarm', 0)
        c.aggro0 = c.aggro = sd.get('aggro', 0)
        c.lose, c.dmg, c.cd, c.reach = sd.get('lose', 50), sd.get('dmg', 0), sd.get('cd', 1), sd.get('reach', 2.3)
        c.hostile, c.drops, c.warn = sd['hostile'], sd.get('drops', 1), sd.get('warn', '')
        c.base = color.white
        c.phase, c.wt, c.ha, c.walk, c.hit_t, c.atk, c.alert = rng.uniform(0, 6), 0, 0, False, 0, 0, False
        S.creatures.append(c)
        return c
    S.spawn_at = spawn_at

    def spawn(sp, count, r0, r1, around=None, spread=(8, 24)):
        for _ in range(count):
            if around:
                a = rng.uniform(0, math.tau)
                r = rng.uniform(*spread)
                x, z = around[0] + math.cos(a) * r, around[1] + math.sin(a) * r
            else:
                x, z = rpos(r0, r1)
            spawn_at(sp, cl(x, -HALF + 50, HALF - 50), cl(z, -HALF + 50, HALF - 50))

    peaceful = set()
    for sp, count in cfg['fauna']:
        if not SPECIES[sp]['hostile']:
            peaceful.add(sp)
        if sp == 'swarmer':
            spawn(sp, int(count * 1.5 + .5), 0, 0, around=rpos(60, 150 * KS), spread=(2, 7))
        else:
            spawn(sp, int(count * 1.5 + .5), 45, 150 * KS)
    for fx, fz, ft in S.forests:
        for sp, count in FOREST_FAUNA[ft]:
            if not SPECIES[sp]['hostile']:
                peaceful.add(sp)
            spawn(sp, count, 0, 0, around=(fx, fz), spread=(2, 48))
    S.peace_sp = sorted(peaceful)
    if pid == 'umbra':
        spawn('stalker', 3, 0, 0, around=(70, 55))

    # ---- ship (only when requested; otherwise it is created when you land)
    if ship_at:
        S.ship_x, S.ship_z = ship_at
        S.ship_wrecked = (pid == 'ash' and not G.repaired)
        S.ship_yaw = -35.0
        S.ship = make_ship(root, S, S.ship_x, S.ship_z, S.ship_wrecked, S.ship_yaw)
        S.obst.append((S.ship_x, S.ship_z, 8))
        if S.ship_wrecked:
            for _ in range(6):
                sm = Entity(parent=root, model='sphere', color=hsv(0, 0, .15, .5))
                sm.age = rng.uniform(0, 3)
                S.smoke.append(sm)

    # ---- player (on foot) start
    S.px, S.pz = -6.0, -12.0            # clear of the parked ship's wings (span ~31 m)
    S.py = gy(S.px, S.pz)
    S.vx = S.vz = S.vy = 0.0
    S.bob = 0.0
    G.S = S
    build_map(S)

def cleanup_surface():
    if G.S:
        destroy(G.S.root)
        destroy(G.S.sky)
        G.S = None

# ----------------------------------------------------------------------------- game flow
heat = Entity(parent=camera.ui, model='quad', scale=(4, 2.5), color=hsv(20, .9, 1, 0), z=1.8)

def reset_rig():
    rig.rotation = (0, 0, 0)
    head.position = head.rotation = (0, 0, 0)
    camera.rotation = (0, 0, 0)
    camera.position = (0, 0, 0)

def flight_reset(yaw=None, pitch=None):
    if yaw is not None:
        G.yaw = yaw
    if pitch is not None:
        G.pitch = pitch
    G.syaw, G.spitch, G.roll = G.yaw, 0.0, 0.0
    G.hyaw = G.hpitch = 0.0
    G.freelook = False
    G.hl, G.pvel = Vec3(0, 0, 0), Vec3(0, 0, 0)
    reset_rig()

HELP = {
    'surface': 'WASD move   SHIFT sprint   SPACE jump   LMB pulse   E ship   M map   ESC pause',
    'atmo': 'MOUSE steer   W/S/A/D fly   SPACE up   CTRL down   SHIFT boost   hold RMB look around   V view   E exit (landed)   M map',
    'space': 'MOUSE steer   WASD thrust   SPACE up   CTRL down   SHIFT boost/warp   hold RMB look around   V view   E descend   (beware the sun and black holes)',
}

def apply_mode_ui():
    m = G.mode
    flying = m in ('space', 'atmo')
    cockpit.enabled = flying and G.view == 'cockpit'
    ship_vis.enabled = flying and G.view == 'third'
    viewmodel.enabled = (m == 'surface')
    if visor:
        visor.enabled = (m == 'surface') and bool(SET['visor'])
    map_root.enabled = m in ('surface', 'atmo')
    bar_fuel.show(m in ('space', 'atmo'))
    cross.enabled = (m == 'surface')
    if m != 'space':
        for mk in markers.values():
            mk.enabled = False
    help_text.text = HELP.get(m, '')
    speed_text.text = ''
    prompt_text.text = ''
    place_map()

def autosave():
    try:
        with open(SAVE_PATH, 'w') as f:
            json.dump(dict(system=G.system, planet=G.planet, hp=G.hp, o2=G.o2, food=G.food, fuel=G.fuel, scrap=G.scrap, fuelc=G.fuelc,
                           coil=G.coil, coil_inst=G.coil_inst, repaired=G.repaired, taken=sorted(G.taken), t=G.t), f)
    except Exception:
        pass

def set_env(pid, near=.1):
    cfg = SURF[pid]
    c = hsv(*cfg['sky'])
    window.color = c
    set_fog(c, cfg['fog'][0] * 1.3 * Q()['fog'], cfg['fog'][1] * 1.3 * Q()['fog'])
    camera.clip_plane_near = near
    camera.clip_plane_far = 1500
    camera.fov = SET['fov']

def ui_off():
    for p in (title_ui, story_ui, pause_ui, dead_ui, end_ui):
        p.enabled = False
    hud.enabled = True

def land(pid, first=False):
    """spawn on foot next to the ship pad (new game / continue / respawn)"""
    cleanup_surface()
    G.planet, G.orbit_pid = pid, None
    space_root.enabled = False
    build_surface(pid, ship_at=(10, 8))
    G.mode, G.paused = 'surface', False
    ui_off()
    mouse.locked = True
    reset_rig()
    set_env(pid)
    S = G.S
    G.yaw = math.degrees(math.atan2(S.ship_x - S.px, S.ship_z - S.pz))
    G.pitch = 0
    G.vel = Vec3(0, 0, 0)
    G.lowo2 = False
    apply_mode_ui()
    do_fade(1.0)
    if first:
        toast('You survived the crash. Oxygen and food are scarce - stay near the ship airlock to refill air.', 7)
    autosave()

def enter_atmo(pid):
    """manual descent: you fly the ship down yourself"""
    cleanup_surface()
    G.planet, G.orbit_pid = pid, None
    space_root.enabled = False
    build_surface(pid, ship_at=None)
    S = G.S
    S.landed = False
    S.pp = Vec3(-110, S.gy(-110, -90) + 330, -90)
    S.pv = Vec3(6, -14, 5)
    G.mode, G.paused = 'atmo', False
    ui_off()
    mouse.locked = True
    set_env(pid)
    camera.fov = 90
    fit_cockpit()
    flight_reset(math.degrees(math.atan2(110, 90)), 12)
    G.entry_t = 6.0
    apply_mode_ui()
    do_fade(1.2)
    toast('Atmospheric entry. Steer to the cyan beacon and set down gently (sink rate under 9).', 6)

def settle_ship(S):
    x, z = S.pp.x, S.pp.z
    if S.ship:
        destroy(S.ship)
    S.obst = [o for o in S.obst if not (S.ship_x is not None and o == (S.ship_x, S.ship_z, 8))]
    S.ship_x, S.ship_z, S.ship_yaw, S.ship_wrecked = x, z, G.syaw, False
    S.ship = make_ship(S.root, S, x, z, False, G.syaw)
    S.ship.enabled = False
    S.obst.append((x, z, 8))

def board_ship():
    S = G.S
    if G.coil and not G.coil_inst:
        G.coil_inst = True
        toast('Warp Coil installed! Hold SHIFT in space to WARP.', 5, hsv(300, .5, 1))
        screen_flash(300, .6, 1, .4, .8)
    while G.fuelc > 0 and G.fuel <= 75:
        G.fuel = min(100, G.fuel + 25)
        G.fuelc -= 1
    G.o2 = 100
    S.pp = Vec3(S.ship_x, S.gy(S.ship_x, S.ship_z) + SHIP_H, S.ship_z)
    S.pv = Vec3(0, 0, 0)
    S.landed = True
    if S.ship:
        S.ship.enabled = False
    G.mode = 'atmo'
    camera.fov = 90
    camera.clip_plane_near = .1
    fit_cockpit()
    flight_reset(S.ship_yaw, 0)
    G.entry_t = 0
    apply_mode_ui()
    toast('In the cockpit. Hold SPACE to lift off (needs fuel).  E - exit ship.', 4)
    autosave()

def exit_ship():
    S = G.S
    yr = math.radians(S.ship_yaw)
    S.px, S.pz = S.ship_x + math.cos(yr) * 19, S.ship_z - math.sin(yr) * 19     # step out past the wing tip
    S.py = S.gy(S.px, S.pz)
    S.vx = S.vz = S.vy = 0.0
    if S.ship:
        S.ship.enabled = True
    G.mode = 'surface'
    camera.fov = SET['fov']
    camera.clip_plane_near = .1
    G.pitch = 0
    reset_rig()
    apply_mode_ui()
    autosave()

def leave_atmo():
    P = PLANETS[G.planet]
    cleanup_surface()
    space_root.enabled = True
    G.mode = 'space'
    d = Vec3(.35, .45, .82).normalized()
    G.spos = PL_V[G.planet] + d * (P['r'] + 420)
    G.vel = Vec3(0, 0, 0)
    G.idle_t = 0
    flight_reset(math.degrees(math.atan2(d[0], d[2])), -8)
    set_space_env()
    apply_mode_ui()
    do_fade(1.2)
    toast('You left the atmosphere. Gravity will pull you into orbit if you stop.', 4)
    autosave()

def new_game():
    G.hp, G.o2, G.food, G.fuel = 70.0, 55.0, 50.0, 0.0
    G.scrap, G.fuelc = 0, 0
    G.coil = G.coil_inst = G.repaired = False
    G.taken = set()
    G.t = 0.0
    if G.system != 0:
        set_system(0)
    land('ash', first=True)

def load_game():
    try:
        with open(SAVE_PATH) as f:
            d = json.load(f)
        G.hp, G.o2, G.food, G.fuel = d['hp'], d['o2'], d['food'], d['fuel']
        G.scrap, G.fuelc = d['scrap'], d['fuelc']
        G.coil, G.coil_inst, G.repaired = d['coil'], d['coil_inst'], d['repaired']
        G.taken, G.t = set(d['taken']), d['t']
        if d.get('system', 0) != G.system:
            set_system(d.get('system', 0))
        land(d['planet'] if d['planet'] in PLANETS else list(PLANETS)[0])
    except Exception:
        new_game()

def show_title():
    G.mode = 'title'
    cleanup_surface()
    if G.system != 0:
        set_system(0)
    settings_ui.enabled = False
    hud.enabled = False
    for p in (story_ui, pause_ui, dead_ui, end_ui):
        p.enabled = False
    title_ui.enabled = True
    title_cont.enabled = os.path.exists(SAVE_PATH)
    mouse.locked = False
    G.descent = G.swallow = 0.0
    cockpit.enabled = ship_vis.enabled = viewmodel.enabled = False
    if visor:
        visor.enabled = False
    reset_rig()
    space_root.enabled = True
    set_space_env()
    camera.fov = 60
    G.orbit = 0.0
    apply_mode_ui()

STORY = [
    'The freighter PILGRIM had been adrift for eleven years\nwhen the cryo-systems failed, one by one.\n\nYour crew never woke up.\nOnly you did.',
    'The Abyss tore the navigation core apart.\nThe ship fell.\n\nImpact. Fire. Silence.\nYou are the only one left alive.',
    'No rescue is coming.\n\nFind food. Find air.\nSalvage the wreck and fly it off this rock - by hand.\nThen cross the dark between the stars\nand find your way home to Earth.',
]

def show_story():
    G.mode = 'story'
    title_ui.enabled = False
    story_ui.enabled = True
    story_text.text = STORY[G.page]

def toggle_view():
    G.view = 'third' if G.view == 'cockpit' else 'cockpit'
    apply_mode_ui()
    toast('3rd-person view  (V to switch)' if G.view == 'third' else 'Cockpit view  (V to switch)', 1.5)

def toggle_pause():
    G.paused = not G.paused
    pause_ui.enabled = G.paused
    settings_ui.enabled = False
    mouse.locked = not G.paused
    if G.paused:
        autosave()

def damage(a, flash=False):
    G.hp -= a
    if flash:
        screen_flash(0, .9, .8, .4)
        G.shake = max(G.shake, .5)
    if G.hp <= 0 and G.mode in ('surface', 'atmo', 'space'):
        die()

def die():
    G.hp = 0
    G.mode = 'dead'
    mouse.locked = False
    hud.enabled = False
    cockpit.enabled = ship_vis.enabled = viewmodel.enabled = False
    if visor:
        visor.enabled = False
    map_root.enabled = False
    dead_ui.enabled = True

def respawn():
    G.hp, G.o2, G.food = 60.0, max(G.o2, 60.0), max(G.food, 45.0)
    dead_ui.enabled = False
    land(G.planet)
    toast('Suit rebooted. Be careful out there.', 4)

def win():
    G.mode = 'ending'
    mouse.locked = False
    hud.enabled = False
    cockpit.enabled = ship_vis.enabled = viewmodel.enabled = False
    if visor:
        visor.enabled = False
    end_ui.enabled = True
    m = int(G.t // 60)
    end_text.text = ('EARTH.\n\nThe blue light fills the cockpit.\nYou carried the silence of eleven years across the Abyss -\nand you made it home.\n\n'
                     'Time survived: %d minutes\n\nENTER - return to title' % m)
    try:
        os.remove(SAVE_PATH)
    except Exception:
        pass

# ----------------------------------------------------------------------------- effects / actions
def burst(pos, hue, n=10, speed=3.0):
    for _ in range(n):
        p = Entity(model='cube', position=pos, scale=.18, color=hsv(hue, .6, 1))
        tgt = pos + Vec3(random.uniform(-1, 1), random.uniform(.2, 1.6), random.uniform(-1, 1)) * speed
        p.animate_position(tgt, duration=.55, curve=curve.out_expo)
        p.animate_scale(Vec3(.001, .001, .001), duration=.55)
        destroy(p, delay=.6)

def collect(p):
    S = G.S
    k = p.kind
    if k == 'food':
        G.food = min(100, G.food + 18)
        msg = '+18 Food'
    elif k == 'meat':
        G.food = min(100, G.food + 25)
        msg = '+25 Food (alien meat)'
    elif k == 'o2':
        G.o2 = min(100, G.o2 + 22)
        msg = '+22 Oxygen'
    elif k == 'scrap':
        G.scrap += 1
        msg = 'Scrap  %d' % G.scrap
    elif k == 'fuel':
        G.fuelc += 1
        msg = 'Fuel crystal collected  (%d)' % G.fuelc
    else:
        G.coil = True
        msg = 'WARP COIL recovered! Return to your ship.'
    if p.pid:
        G.taken.add(p.pid)
    burst(p.world_position, p.hue, 12, 3.5)
    screen_flash(p.hue, .5, 1, .18, .4)
    toast(msg, 2.4, hsv(48, .4, 1))
    S.pickups.remove(p)
    destroy(p)
    if k in ('fuel', 'scrap', 'coil'):
        autosave()

def kill(c):
    S = G.S
    burst(c.world_position + Vec3(0, c.aim, 0), 330, 16, 4)
    for i in range(c.drops):
        S.make_pickup('meat', c.x + i * 1.4, c.z)
    S.creatures.remove(c)
    destroy(c)

def fire():
    S = G.S
    if G.fire_cd > 0:
        return
    G.fire_cd = .38
    cp = camera.world_position
    fw = camera.forward
    best, bd = None, 1e9
    for c in S.creatures:
        v = c.world_position + Vec3(0, c.aim, 0) - cp
        d = v.length()
        if d < 35 and d > .1:
            cosang = dot(v / d, fw)
            thr = math.cos(min(1.2, math.atan(1.3 / d) + .03))
            if cosang > thr and d < bd:
                best, bd = c, d
    start = muzzle.world_position
    end = cp + fw * (bd if best else 40)
    b = Entity(model='cube', position=(start + end) / 2, color=hsv(175, .5, 1), scale=(.05, .05, (end - start).length()))
    b.look_at(end)
    destroy(b, delay=.06)
    VM.rec, VM.flash = 1.0, .05
    muzzle.scale = random.uniform(.06, .1)
    play(SND.shot, .55, random.uniform(.93, 1.07))
    if best:
        best.hp -= 1
        best.hit_t = .12
        VM.hit = .12
        play(SND.hit, .5, random.uniform(.9, 1.1))
        kb = .6 if best.sp != 'brute' else .2
        best.x = cl(best.x + fw.x * kb, -HALF + 8, HALF - 8)
        best.z = cl(best.z + fw.z * kb, -HALF + 8, HALF - 8)
        burst(best.world_position + Vec3(0, best.aim, 0), 330, 6, 2)
        if best.hostile:
            best.aggro = max(best.aggro, 60)
        if best.hp <= 0:
            kill(best)

def interact():
    S = G.S
    if S.ship_x is None or math.hypot(S.px - S.ship_x, S.pz - S.ship_z) > 14:
        return
    if not G.repaired:
        if S.pid != 'ash':
            return
        if G.scrap >= 8:
            G.scrap -= 8
            G.repaired = True
            G.fuel = max(G.fuel, 20)
            S.ship_wrecked = False
            S.ship.model = G.ship_mesh[False]
            S.ship.animate_rotation(Vec3(0, S.ship.rotation_y, 0), duration=1.4)
            S.ship.y = S.gy(S.ship_x, S.ship_z) + SHIP_H
            for sm in S.smoke:
                destroy(sm)
            S.smoke = []
            screen_flash(190, .5, 1, .4, .8)
            toast('Engines patched! Press E again to board - and fly her yourself.', 5)
            autosave()
        else:
            toast('Need 8 scrap to patch the engines (%d/8).' % G.scrap, 3)
        return
    board_ship()

# ----------------------------------------------------------------------------- per-frame logic
def look():
    if mouse.locked:
        G.yaw += mouse.velocity[0] * 40 * SET['sens']
        G.pitch = cl(G.pitch - mouse.velocity[1] * 40 * SET['sens'], -89, 89)

def dust_spawn(S, n, x, z, radius, speed, y=None):
    g = S.cfg['ground']
    for _ in range(n):
        if len(S.dust) >= 110:
            return
        a = random.uniform(0, math.tau)
        r = random.uniform(0, radius)
        px, pz = x + math.cos(a) * r, z + math.sin(a) * r
        gy_ = S.gy(px, pz) if y is None else y
        e = Entity(parent=S.root, model='sphere', position=(px, gy_ + .5, pz), scale=random.uniform(1.0, 2.4))
        e.c = (g[0] + random.uniform(-6, 6), g[1] * .45, min(1, g[2] * 1.25) * random.uniform(.85, 1.1))
        e.v = Vec3(math.cos(a), random.uniform(.06, .3), math.sin(a)) * speed * random.uniform(.6, 1.25)
        e.life = e.l0 = random.uniform(1.3, 2.4)
        e.color = hsv(e.c[0], e.c[1], e.c[2], .5)
        S.dust.append(e)

def dust_update(S, dt):
    for e in list(S.dust):
        e.life -= dt
        if e.life <= 0:
            S.dust.remove(e)
            destroy(e)
            continue
        k = e.life / e.l0
        e.position += e.v * dt
        e.v *= (1 - min(1, dt * 1.4))
        e.scale = e.scale_x + dt * 2.6
        e.color = hsv(e.c[0], e.c[1], e.c[2], .5 * k)

def vm_update(dt, bx, by):
    mv = mouse.velocity if mouse.locked else (0, 0, 0)
    VM.lx += (cl(-mv[0] * 2.5, -.05, .05) - VM.lx) * min(1, dt * 8)
    VM.ly += (cl(-mv[1] * 2.5, -.04, .04) - VM.ly) * min(1, dt * 8)
    VM.rec = max(0.0, VM.rec - dt * 7)
    viewmodel.position = (bx * .55 + VM.lx, by * .7 + VM.ly - VM.rec * .015, -VM.rec * .07)
    viewmodel.rotation = (-VM.rec * 8, VM.lx * 40, -bx * 25)
    VM.flash -= dt
    muzzle.enabled = VM.flash > 0
    VM.hit -= dt
    cross.color = hsv(0, .9, 1, .95) if VM.hit > 0 else hsv(0, 0, 1, .7)

def flight_look():
    """mouse steers the ship;  hold RIGHT MOUSE to turn your head / orbit the chase camera instead"""
    if not mouse.locked:
        return
    mx, my = mouse.velocity[0] * 40 * SET['sens'], mouse.velocity[1] * 40 * SET['sens']
    if held_keys['right mouse']:
        lim = 180 if G.view == 'third' else 150
        G.hyaw = cl(G.hyaw + mx * 1.4, -lim, lim)
        G.hpitch = cl(G.hpitch - my * 1.4, -70, 80)
        G.freelook = True
    else:
        G.yaw += mx
        G.pitch = cl(G.pitch - my, -89, 89)
        G.freelook = False

def flight_camera(dt, vel, ship_pitch, head_pitch, scale=1.0, shake_k=.1):
    """the ship turns smoothly and banks; the cockpit is part of the ship, the camera is your head inside it"""
    k = min(1, dt * 4)
    d = G.yaw - G.syaw
    G.syaw += d * k
    G.spitch += (ship_pitch - G.spitch) * k
    G.roll += (cl(d * 1.3, -32, 32) - G.roll) * min(1, dt * 3)
    rig.rotation = (G.spitch, G.syaw, G.roll)
    if not G.freelook:
        e = min(1, dt * 5)
        G.hyaw -= G.hyaw * e
        G.hpitch -= G.hpitch * e
    head.rotation = (cl(head_pitch + G.hpitch, -89, 89), G.hyaw, 0)
    acc = (vel - G.pvel) / max(dt, 1e-4)
    G.pvel = Vec3(vel)
    la = Vec3(cl(-dot(acc, rig.right) * .003, -.07, .07), cl(-dot(acc, rig.up) * .003, -.06, .06),
              cl(-dot(acc, rig.forward) * .003, -.09, .09))
    G.hl = G.hl + (la - G.hl) * min(1, dt * 4)
    sx = sy = 0
    if G.shake > 0:
        sx, sy = random.uniform(-1, 1) * G.shake * shake_k, random.uniform(-1, 1) * G.shake * shake_k
        G.shake = max(0, G.shake - dt * 1.5)
    if G.view == 'third':
        ship_vis.scale = scale
        ship_vis.position = (0, -1.9 * scale, 0)
        head.position = (0, 0, 0)
        camera.position = (sx * scale * 4, (7.5 + sy * 4) * scale, -34 * scale)
        camera.rotation = (8, 0, 0)
        if G.mode == 'atmo' and G.S:
            cw = camera.world_position
            g = G.S.gy(cw.x, cw.z) + 1.5
            if cw.y < g:
                camera.world_position = Vec3(cw.x, g, cw.z)
    else:
        head.position = G.hl
        camera.position = (sx, sy, 0)
        camera.rotation = (0, 0, 0)

def stats_update(dt, sprint, moving):
    S, cfg = G.S, G.S.cfg
    if cfg['breath']:
        G.o2 = min(100, G.o2 + 2 * dt)
    else:
        G.o2 -= (.65 + (.6 if sprint and moving else 0)) * cfg['o2mult'] * dt
    G.food -= (.16 + (.07 if sprint and moving else 0)) * dt
    G.o2, G.food = max(0, G.o2), max(0, G.food)
    if G.o2 <= 0:
        damage(7 * dt)
    if G.food <= 0:
        damage(1.6 * dt)
    if G.o2 > 25 and G.food > 20 and G.hp < 100:
        G.hp = min(100, G.hp + 1.2 * dt)
    if G.o2 < 25 and not G.lowo2:
        G.lowo2 = True
        toast('OXYGEN LOW - find blue crystals or return to the ship', 3.5, hsv(190, .7, 1))
    if G.o2 >= 40:
        G.lowo2 = False
    for lx, lz, lr in S.lava:
        if math.hypot(S.px - lx, S.pz - lz) < lr and S.py < S.gy(lx, lz) + 1.2:
            damage(16 * dt, False)
            if random.random() < .05:
                screen_flash(15, .9, 1, .3, .3)
            toast('LAVA! Get out!', .5, hsv(15, .9, 1))

def wander(c, dt):
    c.wt -= dt
    if c.wt <= 0:
        c.wt = random.uniform(2, 5)
        c.ha = random.uniform(0, math.tau)
        c.walk = random.random() < .6
    if c.walk:
        return math.sin(c.ha), math.cos(c.ha), c.walk_sp
    return 0.0, 0.0, 0.0

def spit(c):
    S = G.S
    src = Vec3(c.x, c.y + 1.7, c.z)
    tgt = Vec3(S.px, S.py + 1.2, S.pz)
    p = Entity(parent=S.root, model='sphere', position=src, scale=.55, color=hsv(110, .9, 1))
    p.v = (tgt - src).normalized() * 17
    p.life = 3.0
    S.proj.append(p)

def proj_update(dt):
    S = G.S
    for p in list(S.proj):
        p.position = p.position + p.v * dt
        p.life -= dt
        pp = p.position
        if math.sqrt((pp[0] - S.px) ** 2 + (pp[1] - (S.py + 1.2)) ** 2 + (pp[2] - S.pz) ** 2) < 1.3:
            damage(9, True)
            burst(pp, 110, 6, 2)
            S.proj.remove(p)
            destroy(p)
        elif p.life <= 0 or pp[1] < S.gy(pp[0], pp[2]):
            S.proj.remove(p)
            destroy(p)

def creatures_update(dt):
    S = G.S
    G.warn_cd = max(0, G.warn_cd - dt)
    for c in S.creatures:
        c.phase += dt * 6
        dx, dz = S.px - c.x, S.pz - c.z
        d = math.hypot(dx, dz) or .001
        dirx = dirz = 0.0
        sp = 0.0
        b = c.beh
        if b in ('flee', 'hop'):
            if d < c.alarm:
                dirx, dirz, sp = -dx / d, -dz / d, c.fast
            else:
                dirx, dirz, sp = wander(c, dt)
        elif b == 'drift':
            dirx, dirz, sp = wander(c, dt)
        else:
            if d < c.aggro:
                if not c.alert:
                    c.alert = True
                    if G.warn_cd <= 0:
                        toast(c.warn, 2.5, hsv(0, .8, 1))
                        G.warn_cd = 5
                        G.shake = max(G.shake, .4)
                if b == 'ranged':
                    if d < 14:
                        dirx, dirz, sp = -dx / d, -dz / d, c.fast * .8
                    elif d > 24:
                        dirx, dirz, sp = dx / d, dz / d, c.fast
                    else:
                        dirx, dirz, sp = -dz / d, dx / d, 3.0
                    c.atk -= dt
                    if c.atk <= 0:
                        c.atk = c.cd
                        spit(c)
                else:
                    if d > c.reach:
                        dirx, dirz, sp = dx / d, dz / d, c.fast
                    else:
                        c.atk -= dt
                        if c.atk <= 0:
                            c.atk = c.cd
                            damage(c.dmg, True)
                if d > c.lose:
                    c.alert = False
                    c.aggro = c.aggro0
            else:
                dirx, dirz, sp = wander(c, dt)
        if sp > 0:
            c.x = cl(c.x + dirx * sp * dt, -HALF + 45, HALF - 45)
            c.z = cl(c.z + dirz * sp * dt, -HALF + 45, HALF - 45)
            c.rotation_y = math.degrees(math.atan2(dirx, dirz))
        y = S.gy(c.x, c.z) + c.hover
        if c.hover:
            y += math.sin(c.phase * .4) * .35
        if c.hop and sp > 0:
            y += abs(math.sin(c.phase * .6)) * c.hop
        c.y = y
        if c.ribbon:
            for i, leg in enumerate(c.legs):
                leg.rotation_x = math.sin(c.phase * .7 + i * 1.3) * 18
                leg.rotation_z = math.cos(c.phase * .8 + i) * 18
        else:
            sw = 35 if sp > 0 else 0
            for i, leg in enumerate(c.legs):
                leg.rotation_x = math.sin(c.phase * (1.6 if sp > 4 else 1) + (i % 3) * 2 + (i // 2) * 1.5) * sw
        if c.hit_t > 0:
            c.hit_t -= dt
            c.body.color = hsv(0, .75, 1)
        else:
            c.body.color = c.base

def respawn_peaceful(dt, cx, cz):
    S = G.S
    G.spawn_t -= dt
    if G.spawn_t > 0:
        return
    G.spawn_t = 2.5
    if sum(1 for c in S.creatures if not c.hostile) < 28 and S.peace_sp:
        a, r = random.uniform(0, math.tau), random.uniform(55, 110)
        x = cl(cx + math.cos(a) * r, -HALF + 50, HALF - 50)
        z = cl(cz + math.sin(a) * r, -HALF + 50, HALF - 50)
        S.spawn_at(random.choice(S.peace_sp), x, z)

def pickups_update(dt):
    S, t = G.S, G.t
    for p in list(S.pickups):
        p.y = p.by + math.sin(t * 2.2 + p.ph) * .25
        p.core.rotation_y += 70 * dt
        p.glow.scale = p.gs * (1 + .15 * math.sin(t * 4 + p.ph))
        if math.hypot(p.x - S.px, p.z - S.pz) < 2.4 and abs(p.by - (S.py + 1)) < 3.5:
            collect(p)

def atmos_update(dt, cp):
    S = G.S
    wx, wz = S.cfg['wind']
    S.sky.position = cp
    for c in S.clouds:
        c.x += wx * 3 * dt
        c.z += wz * 3 * dt
        if c.x > HALF * 1.6:
            c.x -= HALF * 3.2
        if c.z > HALF * 1.6:
            c.z -= HALF * 3.2
    t = G.t
    ember = S.cfg['atmos'] == 'ember'
    for p in S.parts:
        p.ox += (wx * .6 + math.sin(t * .7 + p.ph) * .5) * dt
        p.oz += (wz * .6 + math.cos(t * .6 + p.ph) * .5) * dt
        p.oy += (S.pvy + math.sin(t + p.ph) * .25) * dt
        if p.ox > 30:
            p.ox -= 60
        elif p.ox < -30:
            p.ox += 60
        if p.oz > 30:
            p.oz -= 60
        elif p.oz < -30:
            p.oz += 60
        if p.oy > 16:
            p.oy -= 22
        elif p.oy < -6:
            p.oy += 22
        p.position = (cp[0] + p.ox, cp[1] + p.oy, cp[2] + p.oz)

def surface_update(dt):
    S, cfg = G.S, G.S.cfg
    look()
    sprint = bool(held_keys['shift'] or held_keys['left shift']) and G.o2 > 0
    mf = held_keys['w'] - held_keys['s']
    mr = held_keys['d'] - held_keys['a']
    yr = math.radians(G.yaw)
    wx = math.sin(yr) * mf + math.cos(yr) * mr
    wz = math.cos(yr) * mf - math.sin(yr) * mr
    wl = math.hypot(wx, wz)
    if wl > 0:
        wx, wz = wx / wl, wz / wl
    spd = 12.5 if sprint else 7.0
    k = cl(cfg['grip'] * dt, 0, 1)
    S.vx += (wx * spd - S.vx) * k
    S.vz += (wz * spd - S.vz) * k
    nx, nz = S.px + S.vx * dt, S.pz + S.vz * dt
    for ox, oz, r in S.obst:
        ddx, ddz = nx - ox, nz - oz
        rr = r + .55
        if ddx * ddx + ddz * ddz < rr * rr:
            dd = math.sqrt(ddx * ddx + ddz * ddz) or .001
            nx, nz = ox + ddx / dd * rr, oz + ddz / dd * rr
    lim = HALF - 10
    rr = math.hypot(nx, nz)
    if rr > lim:
        nx, nz = nx * lim / rr, nz * lim / rr
        G.edge_t -= dt
        if G.edge_t <= 0:
            toast('The mountain wall is too steep to climb. Turn back.', 2)
            G.edge_t = 3
    g_old = S.gy(S.px, S.pz)
    run = math.hypot(nx - S.px, nz - S.pz)
    if run > 1e-6 and S.py <= g_old + .3:
        sl = (S.gy(nx, nz) - g_old) / run
        if sl > 1.6:
            nx, nz = S.px, S.pz
            S.vx = S.vz = 0.0
        elif sl > .7:
            f = 1 - cl((sl - .7) / .9, 0, 1) * .65
            nx, nz = S.px + (nx - S.px) * f, S.pz + (nz - S.pz) * f
    S.px, S.pz = nx, nz
    ground = S.gy(nx, nz)
    if held_keys['space'] and S.py <= ground + .05:
        S.vy = cfg['jump'] or 7.5
        S.air = True
    S.vy -= cfg['g'] * dt
    S.py += S.vy * dt
    if S.py <= ground:
        if S.air or S.vy < -4:                                  # landing: knees bend, boots hit the ground
            S.land_dip = min(.32, .06 + max(0, -S.vy) * .018)
            play(random.choice(SND.steps), .9, random.uniform(.8, .9))
            S.air = False
        if S.vy < -14:
            G.shake = max(G.shake, .3)
        S.py, S.vy = ground, 0.0
    speed = math.hypot(S.vx, S.vz)
    moving = speed > .5
    on_ground = S.py <= ground + .05
    # walking: real steps - head dips on each footfall, sways side to side, tiny roll; footstep sounds
    stride = 2.9 if sprint else 2.25
    if on_ground and speed > .4:
        S.bob += dt * math.pi * speed / stride
    amp = (.1 if sprint else .075) * cl(speed / 7, 0, 1.3) if on_ground else 0
    sn = math.sin(S.bob)
    sgn = 1 if sn >= 0 else -1
    if on_ground and speed > 1.0 and sgn != S.step_sign:
        play(random.choice(SND.steps), .35 + .25 * cl(speed / 12, 0, 1), random.uniform(.9, 1.12))
    S.step_sign = sgn
    S.land_dip = max(0.0, S.land_dip - dt * 1.3)
    bob = amp * (abs(sn) - .6) - S.land_dip
    sway = amp * .55 * sn
    rig.position = (S.px, S.py + 1.75, S.pz)
    rig.rotation_y = G.yaw
    camera.rotation_x = G.pitch
    camera.rotation_z = sn * amp * 9
    sx = sy = 0
    if G.shake > 0:
        sx, sy = random.uniform(-1, 1) * G.shake * .15, random.uniform(-1, 1) * G.shake * .15
        G.shake = max(0, G.shake - dt * 1.5)
    camera.x, camera.y = sx + sway, bob + sy
    vm_update(dt, sway, bob + S.land_dip * .5)
    dust_update(S, dt)
    engine_sound(0)
    camera.fov = lerp(camera.fov, SET['fov'] + (12 if sprint and speed > 8 else 0), min(1, dt * 6))
    G.fire_cd = max(0, G.fire_cd - dt)
    stats_update(dt, sprint, moving)
    creatures_update(dt)
    proj_update(dt)
    pickups_update(dt)
    respawn_peaceful(dt, S.px, S.pz)
    atmos_update(dt, rig.position)
    for sm in S.smoke:
        sm.age += dt
        if sm.age > 3:
            sm.age = 0
        a = sm.age / 3
        sm.position = (S.ship_x - 5 + math.sin(sm.age) * .8, S.gy(S.ship_x, S.ship_z) + 4 + a * 14, S.ship_z - 8)
        sm.scale = 1.5 + a * 5
        sm.color = hsv(0, 0, .15, .55 * (1 - a))
    ds_ship = math.hypot(S.px - S.ship_x, S.pz - S.ship_z) if S.ship_x is not None else 999
    if ds_ship < 13:
        G.o2 = min(100, G.o2 + 14 * dt)
    if ds_ship < 16:
        if not G.repaired:
            prompt_text.text = ('[E] Repair ship  (scrap %d/8)' % G.scrap) if S.pid == 'ash' else ''
        else:
            prompt_text.text = '[E] Board ship'
        if ds_ship < 13 and G.o2 < 100:
            prompt_text.text += '\n(airlock refilling oxygen)'
    else:
        prompt_text.text = ''
    update_map(S.px, S.pz, G.yaw, S.ship_x, S.ship_z)

def atmo_update(dt):
    S, cfg = G.S, G.S.cfg
    flight_look()
    f = held_keys['w'] - held_keys['s']
    r = held_keys['d'] - held_keys['a']
    u = held_keys['space'] - (held_keys['left control'] or held_keys['control'])
    shift = bool(held_keys['shift'] or held_keys['left shift'])
    fuel_ok = G.fuel > 0
    yr = math.radians(G.syaw)
    ground = S.gy(S.pp.x, S.pp.z)
    G.o2 = min(100, G.o2 + 6 * dt)
    G.food = max(0, G.food - .03 * dt)
    G.entry_t = max(0, getattr(G, 'entry_t', 0) - dt)
    if S.landed:
        S.pv = Vec3(0, 0, 0)
        if u > 0 and fuel_ok:
            S.spool = min(1.0, S.spool + dt / 1.8)              # engines need a moment to spool up
            G.shake = max(G.shake, .1 + .35 * S.spool)
            G.fuel = max(0, G.fuel - .15 * dt)
            if S.spool > .35 and random.random() < dt * 30:
                dust_spawn(S, 2, S.pp.x, S.pp.z, 6, 9 + 10 * S.spool)
            if S.spool >= 1:
                S.landed = False
                S.pv = Vec3(0, 2.5, 0)
                toast('Lift-off!', 2)
                play(SND.lift, .9)
                dust_spawn(S, 26, S.pp.x, S.pp.z, 8, 16)
            prompt_text.text = 'ENGINES SPOOLING UP  %d%%   (keep holding SPACE)' % int(S.spool * 100)
        else:
            if u > 0:
                toast('No fuel - collect fuel crystals first.', 2, hsv(0, .8, 1))
            S.spool = max(0.0, S.spool - dt / 1.4)
            prompt_text.text = '[E] Exit ship      [hold SPACE] Lift off'
        speed_text.text = 'LANDED'
        rear_th, down_th = 0.0, S.spool * .8
    else:
        fw = Vec3(math.sin(yr), 0, math.cos(yr))
        rt = Vec3(math.cos(yr), 0, -math.sin(yr))
        boost = shift and fuel_ok
        spd = 70 * (1.9 if boost else 1)
        if fuel_ok:
            tx, tz = (fw.x * f + rt.x * r) * spd, (fw.z * f + rt.z * r) * spd
            vyt = u * 20 if u else -5
            G.fuel = max(0, G.fuel - ((.25 if (f or r) else .05) + (.5 if u > 0 else 0) + (.6 if boost else 0)) * dt)
        else:
            tx, tz, vyt = fw.x * 25, fw.z * 25, -6
            if not G.nofuel_warned:
                toast('NO FUEL - gliding down. Steer and land softly.', 4, hsv(0, .8, 1))
                G.nofuel_warned = True
        pv = S.pv
        S.pv = Vec3(pv.x + (tx - pv.x) * cl(1.8 * dt, 0, 1), pv.y + (vyt - pv.y) * cl(2.5 * dt, 0, 1), pv.z + (tz - pv.z) * cl(1.8 * dt, 0, 1))
        S.pp = S.pp + S.pv * dt
        blim = HALF - 45                                        # region boundary: the mountain wall
        brr = math.hypot(S.pp.x, S.pp.z)
        if brr > blim:
            bnx, bnz = S.pp.x / brr, S.pp.z / brr
            S.pp = Vec3(bnx * blim, S.pp.y, bnz * blim)
            vr = S.pv.x * bnx + S.pv.z * bnz
            if vr > 0:
                S.pv = Vec3(S.pv.x - bnx * vr, S.pv.y, S.pv.z - bnz * vr)
            G.edge_t -= dt
            if G.edge_t <= 0:
                toast('Region boundary - the mountain wall is too high. Turn back.', 2.5, hsv(30, .8, 1))
                G.edge_t = 3
        S.spool = 1.0 if fuel_ok else max(0.0, S.spool - dt)
        rear_th = (.3 + max(0, f) * (1.7 if boost else 1.0)) * S.spool if fuel_ok else 0.0
        down_th = (.45 + .55 * max(0, u) - .25 * max(0, -u)) * S.spool
        ground = S.gy(S.pp.x, S.pp.z)
        alt_d = S.pp.y - SHIP_H - ground
        if alt_d < 38 and down_th > .1 and random.random() < dt * 40 * (1 - alt_d / 38):
            dust_spawn(S, 2, S.pp.x, S.pp.z, 7 + alt_d * .3, 10 + 12 * down_th, ground)
        alt = S.pp.y - SHIP_H - ground
        if alt <= 0:
            vs, hs = -S.pv.y, math.hypot(S.pv.x, S.pv.z)
            gx = (S.gy(S.pp.x + 4, S.pp.z) - S.gy(S.pp.x - 4, S.pp.z)) / 8
            gz = (S.gy(S.pp.x, S.pp.z + 4) - S.gy(S.pp.x, S.pp.z - 4)) / 8
            slope = math.hypot(gx, gz)
            if vs > 9 or hs > 20 or slope > .5:
                dmg = 12 + max(0, vs - 9) * 3 + (15 if slope > .5 else 0)
                damage(min(dmg, 60), True)
                S.pp = Vec3(S.pp.x, ground + SHIP_H + .3, S.pp.z)
                S.pv = Vec3(S.pv.x * .3, 7, S.pv.z * .3)
                G.shake = 1.0
                play(SND.thud, 1.0, .8)
                dust_spawn(S, 30, S.pp.x, S.pp.z, 6, 14)
                toast('HARD LANDING! Reduce sink rate (under 9) and pick flat ground.', 3.5, hsv(0, .8, 1))
            else:
                S.pp = Vec3(S.pp.x, ground + SHIP_H, S.pp.z)
                S.pv = Vec3(0, 0, 0)
                S.landed = True
                S.spool = .8                                    # engines wind down after touchdown
                G.shake = max(G.shake, .45 + vs * .03)
                play(SND.thud, .8, 1.0)
                dust_spawn(S, 34, S.pp.x, S.pp.z, 7, 15)
                settle_ship(S)
                toast('Touchdown. Press E to leave the ship.', 4, hsv(120, .5, 1))
                autosave()
        alt = S.pp.y - SHIP_H - ground
        sp = S.pv.length()
        warn = '   <- SLOW DOWN' if (alt < 60 and -S.pv.y > 9) else ''
        speed_text.text = 'ALT %d m   V/S %+d   SPD %d%s%s' % (max(alt, 0), S.pv.y, sp, warn, '' if fuel_ok else '   NO FUEL')
        prompt_text.text = ''
        if alt > 520:
            leave_atmo()
            return
    rig.position = S.pp + Vec3(0, 1.9, 0)
    vis_pitch = 0.0 if S.landed else cl(-S.pv.y * .7 + f * 6, -20, 20)     # nose up when climbing, dips when pushing forward
    flight_camera(dt, S.pv, vis_pitch, G.pitch - G.spitch, 1.0, .1)
    camera.fov = lerp(camera.fov, SET['fov'] + 2, min(1, dt * 3))
    flames_update(rear_th, down_th)
    engine_sound(max(rear_th * .7, down_th, S.spool * .5))
    dust_update(S, dt)
    heat.color = hsv(20, .9, 1, (.14 * (G.entry_t / 6.0) * (.7 + .3 * math.sin(G.t * 18))) if G.entry_t > 0 else 0)
    if G.entry_t > 0:
        G.shake = max(G.shake, .25)
    atmos_update(dt, rig.position)
    update_map(S.pp.x, S.pp.z, G.yaw, S.ship_x, S.ship_z)

def nearest_planet(pos):
    best, bd = None, 1e12
    for pid, P in PLANETS.items():
        d = (pos - PL_V[pid]).length() - P['r']
        if d < bd:
            best, bd = pid, d
    return best, bd

def start_descent(pid):
    G.descent, G.descent_pid, G.orbit_pid = 3.4, pid, None
    toast('Beginning descent to %s...' % PLANETS[pid]['name'], 3)
    play(SND.lift, .7, .8)

def descent_update(dt):
    """short cinematic: the ship dives at the planet, heats up and shakes, then you take over in the atmosphere"""
    G.descent -= dt
    pid = G.descent_pid
    c, P = PL_V[pid], PLANETS[pid]
    d = c - G.spos
    dist = d.length()
    dn = d / max(dist, .001)
    spd = max(60.0, (dist - P['r']) * 1.3)
    G.spos = G.spos + dn * min(spd * dt, max(0.0, dist - P['r'] - 25))
    G.vel = dn * spd
    G.yaw = math.degrees(math.atan2(dn.x, dn.z))
    G.pitch = cl(-math.degrees(math.asin(cl(dn.y, -1, 1))) + 12, -89, 89)
    k = 1 - G.descent / 3.4
    G.shake = max(G.shake, .15 + .5 * k)
    heat.color = hsv(20, .9, 1, .25 * k * (.7 + .3 * math.sin(G.t * 20)))
    rig.position = G.spos
    flight_camera(dt, G.vel, G.pitch, 0.0, .25, .1)
    flames_update(1.5, 0)
    engine_sound(1.3, True)
    camera.fov = lerp(camera.fov, SET['fov'] + 22, min(1, dt * 2))
    G.dome.position = G.spos
    update_space_bodies()
    if G.descent < .5:
        fade.color = hsv(30, .3, 1, (.5 - G.descent) * 2)
    if G.descent <= 0:
        G.descent = 0.0
        heat.color = hsv(20, .9, 1, 0)
        fade.color = hsv(0, 0, 0, 0)
        enter_atmo(pid)

def start_swallow():
    G.swallow, G.spin = 4.5, 0.0
    toast('EVENT HORIZON - the black hole is swallowing the ship!', 4.5, hsv(285, .6, 1))
    play(SND.thud, 1.0, .5)

def swallow_update(dt):
    G.swallow -= dt
    k = 1 - G.swallow / 4.5
    bh = G.sysinfo['bh']
    G.spos = G.spos + (bh - G.spos) * min(1, dt * 1.5)
    G.vel = Vec3(0, 0, 0)
    G.spin += dt * (80 + 900 * k * k)
    rig.position = G.spos
    flight_camera(dt, G.vel, G.pitch, 0.0, .25, .1)
    rig.rotation_z = G.roll + G.spin
    G.shake = .6 + k
    camera.fov = lerp(camera.fov, 150, min(1, dt * 1.2))
    warp_fx.color = hsv(275 - 60 * k, .7 * (1 - k), .3 + .7 * k, min(1, k * 1.15))
    engine_sound(1.5 + k, True)
    G.dome.position = G.spos
    update_space_bodies()
    if G.swallow <= 0:
        arrive_new_system()

def arrive_new_system():
    nxt = (G.system + 1) % N_SYSTEMS
    set_system(nxt)
    a = random.uniform(0, math.tau)
    G.spos = Vec3(math.cos(a) * 10200, random.uniform(-500, 500), math.sin(a) * 10200)
    G.vel = (SUN_POS - G.spos).normalized() * 260
    d = (SUN_POS - G.spos).normalized()
    flight_reset(math.degrees(math.atan2(d.x, d.z)), 0)
    G.swallow, G.spin, G.wfx = 0.0, 0.0, 1.0
    G.planet = list(PLANETS)[0]
    G.orbit_pid = None
    G.abyss = False
    window.color = hsv(240, .6, .035)
    camera.fov = SET['fov'] + 2
    G.hp = max(5.0, G.hp)
    if nxt == 0:
        toast('You were spat out... into the HOME SYSTEM. Earth is out there.', 6, hsv(200, .5, 1))
    else:
        toast('Spat out into an unknown star system: %s' % G.sysinfo['name'], 6, hsv(285, .4, 1))
    autosave()

def space_update(dt):
    if G.swallow > 0:
        swallow_update(dt)
        return
    if G.descent > 0:
        descent_update(dt)
        return
    flight_look()
    f = held_keys['w'] - held_keys['s']
    r = held_keys['d'] - held_keys['a']
    u = held_keys['space'] - (held_keys['left control'] or held_keys['control'])
    shift = bool(held_keys['shift'] or held_keys['left shift'])
    fuel_ok = G.fuel > 0
    want = (f != 0 or r != 0 or u != 0 or shift)
    thrust = want and fuel_ok
    if want and not fuel_ok and not G.nofuel_warned:
        toast('NO FUEL - engines are dead. Gravity will draw you in.', 4, hsv(0, .8, 1))
        G.nofuel_warned = True
    if fuel_ok:
        G.nofuel_warned = False
    boost = shift and fuel_ok
    inp = rig.forward * f + rig.right * r + rig.up * u
    if inp.length() == 0 and boost:
        inp = rig.forward
    pid_n, ds = nearest_planet(G.spos)
    P, c = PLANETS[pid_n], PL_V[pid_n]
    warp = boost and G.coil_inst
    orbiting = False
    if G.orbit_pid:
        if thrust:
            G.orbit_pid = None
            toast('Orbit released.', 1.5)
        else:
            orbiting = True
            co = PL_V[G.orbit_pid]
            rv = G.spos - co
            n = G.orbit_n
            th = G.orbit_w * dt
            c_, s_ = math.cos(th), math.sin(th)
            cr = Vec3(n.y * rv.z - n.z * rv.y, n.z * rv.x - n.x * rv.z, n.x * rv.y - n.y * rv.x)
            rv2 = rv * c_ + cr * s_ + n * (dot(n, rv) * (1 - c_))
            G.orbit_R += (G.orbit_Rt - G.orbit_R) * cl(dt * .8, 0, 1)
            rv2 = rv2.normalized() * G.orbit_R
            G.vel = cr.normalized() * ORBIT_SPEED
            G.spos = co + rv2
    if not orbiting:
        cap = 160
        if boost:
            cap = 2600 if warp else 420
        d0 = G.spos.length()
        if d0 > ABYSS_R and not G.coil_inst:
            cap = min(cap, 45)
        cap = min(cap, max(60, ds * .6))
        if thrust:
            inp = inp.normalized()
            G.vel = G.vel + (inp * cap - G.vel) * cl(3 * dt, 0, 1)
            G.fuel = max(0, G.fuel - dt * (.12 + (3.4 if warp else 1.4 if boost else 0)))
            G.idle_t = 0
        else:
            G.idle_t += dt
            if fuel_ok and (G.sysinfo['bh'] - G.spos).length() > 7500:     # no braking inside a black hole's grip
                G.vel = G.vel * (1 - cl(1.6 * dt, 0, 1))
        to = c - G.spos
        d = to.length()
        if d < P['r'] * 4.5:
            G.vel = G.vel + to.normalized() * (PULL * (P['r'] / max(d, P['r'])) ** 2) * dt
        if not fuel_ok and ds > 150:
            G.vel = G.vel + to.normalized() * 18 * dt
            if G.vel.length() > 350:
                G.vel = G.vel.normalized() * 350
        # --- the sun: gravity, and heat that cooks the hull up close
        tsun = SUN_POS - G.spos
        dsun = tsun.length()
        if dsun < SUN_R * 7:
            G.vel = G.vel + tsun.normalized() * 70 * (SUN_R * 2 / max(dsun, SUN_R)) ** 2 * dt
        if dsun < SUN_R * 2.8:
            hk = 1 - (dsun - SUN_R) / (SUN_R * 1.8)
            G.hp -= dt * 14 * hk
            G.shake = max(G.shake, .3 * hk)
            G.sun_warn -= dt
            if G.sun_warn <= 0:
                toast('HULL TEMPERATURE CRITICAL - get away from the sun!', 2.5, hsv(20, .9, 1))
                G.sun_warn = 3
        # --- black hole: very far out; pulls harder the closer you get; fighting it tears the hull
        tbh = G.sysinfo['bh'] - G.spos
        dbh = tbh.length()
        if dbh < 7500:
            pull = min(4200.0, 2600 * (900 / max(dbh, BH_R)) ** 2)
            G.vel = G.vel + tbh.normalized() * pull * dt
            if dbh < 3800:
                G.shake = max(G.shake, .12 + .5 * (1 - dbh / 3800))
                if thrust and dot(inp, tbh) < 0:
                    G.hp -= dt * 6 * (3800 / max(dbh, 300)) ** .6
                    G.bh_warn -= dt
                    if G.bh_warn <= 0:
                        toast('HULL STRESS - tidal forces are tearing the ship apart!', 2.5, hsv(285, .7, 1))
                        G.bh_warn = 3
            if dbh < BH_R * 1.15:
                start_swallow()
        if G.vel.length() > 3200:
            G.vel = G.vel.normalized() * 3200
        G.spos = G.spos + G.vel * dt
        if dsun < SUN_R + 60:
            G.spos = SUN_POS - tsun.normalized() * (SUN_R + 60)
            G.hp -= dt * 30
        for pid, PP in PLANETS.items():
            v = G.spos - PL_V[pid]
            dd = v.length()
            mind = PP['r'] + 40
            if dd < mind:
                nrm = v / max(dd, .001)
                G.spos = PL_V[pid] + nrm * mind
                vn = dot(G.vel, nrm)
                if vn < 0:
                    G.vel = G.vel - nrm * vn
        if not thrust and G.idle_t > .8 and d < P['r'] * 3:
            rh = (G.spos - c).normalized()
            t = G.vel if G.vel.length() > 5 else Vec3(0, 1, 0)
            nn = Vec3(rh.y * t.z - rh.z * t.y, rh.z * t.x - rh.x * t.z, rh.x * t.y - rh.y * t.x)
            if nn.length() < .1:
                nn = Vec3(rh.y * 0 - rh.z * 0, rh.z * 1 - rh.x * 0, rh.x * 0 - rh.y * 1)
            G.orbit_n = nn.normalized()
            G.orbit_pid = pid_n
            G.orbit_R = (G.spos - c).length()
            G.orbit_Rt = max(G.orbit_R, P['r'] + 160)
            G.orbit_w = ORBIT_SPEED / G.orbit_Rt
            toast('Orbit established around %s. E - descend, or thrust to leave.' % P['name'], 4, hsv(190, .5, 1))
    rig.position = G.spos
    flight_camera(dt, G.vel, G.pitch, 0.0, .25, .1)
    lvl = (2.2 if warp else 1.6 if boost else 1.0) if thrust else 0.0
    flames_update(lvl, 0.0)
    engine_sound(max(.25, lvl * .8), True)
    sp = G.vel.length()
    camera.fov = lerp(camera.fov, 130 if warp and sp > 800 else (SET['fov'] + (14 if boost else 2)), min(1, dt * 3))
    G.dome.position = G.spos
    update_space_bodies()
    hk = cl(1 - ((SUN_POS - G.spos).length() - SUN_R) / (SUN_R * 1.8), 0, 1)
    heat.color = hsv(20, .9, 1, .3 * hk * (.75 + .25 * math.sin(G.t * 14)))
    G.o2 = min(100, G.o2 + 6 * dt)
    G.food = max(0, G.food - .03 * dt)
    G.near = G.orbit_pid if orbiting else (pid_n if ds < 900 else None)
    txt = ''
    if G.near:
        txt = '[E] Begin descent to %s' % PLANETS[G.near]['name']
        if orbiting:
            txt = 'Orbiting %s\n' % PLANETS[G.near]['name'] + txt + '   (thrust to leave orbit)'
    prompt_text.text = txt
    speed_text.text = '%d u/s%s%s' % (sp, '   WARP' if warp and sp > 800 else '', '' if fuel_ok else '   NO FUEL - DRIFTING')
    d0 = G.spos.length()
    if d0 > ABYSS_R and not G.abyss:
        G.abyss = True
        window.color = hsv(0, 0, 0)
        toast('THE ABYSS. Nothing out here but the dark.' + ('' if G.coil_inst else ' Your drive cannot go further without a Warp Coil.'), 5)
    elif d0 <= ABYSS_R and G.abyss:
        G.abyss = False
        window.color = hsv(240, .6, .035)
    if G.system == 0 and (G.spos - EARTH_POS).length() < EARTH_R * 3.2:
        win()

def update_markers():
    cp = camera.world_position
    fw, rt, up = camera.forward, camera.right, camera.up
    tx, ty = fov_tans()
    asp = window.aspect_ratio
    items = [(k, PL_V[k], PLANETS[k]['name'], hsv(190, .4, 1)) for k in PLANETS]
    items += [('sun', SUN_POS, 'SUN', hsv(40, .7, 1)), ('bh', G.sysinfo['bh'], 'BLACK HOLE', hsv(285, .6, 1))]
    if G.system == 0:
        items.append(('earth', EARTH_POS, 'HOME - EARTH', hsv(210, .7, 1)))
    else:
        markers['earth'].enabled = False
    for k, pos, name, col in items:
        m = markers[k]
        v = pos - cp
        z = dot(v, fw)
        x, y = dot(v, rt), dot(v, up)
        if z > 1:
            ux, uy = x / (z * tx) * .5 * asp, y / (z * ty) * .5
        else:
            ux, uy = (1 if x >= 0 else -1) * 9, (1 if y >= 0 else -1) * .3
        ux = cl(ux, -.5 * asp + .12, .5 * asp - .12)
        uy = cl(uy, -.4, .42)
        goal = (k == 'umbra' and G.repaired and not G.coil) or (k == 'earth' and G.coil_inst and G.fuel >= 60)
        m.color = hsv(48, .8, 1) if goal else col
        m.text = '%s\n%d' % (name, v.length())
        m.position = (ux, uy)
        m.enabled = True

def hud_update(dt):
    bar_hp.set(G.hp)
    bar_o2.set(G.o2)
    bar_food.set(G.food)
    bar_fuel.set(G.fuel)
    obj_text.text = objective()
    inv_text.text = 'Scrap %d    Fuel crystals %d\nWarp Coil: %s' % (G.scrap, G.fuelc, 'INSTALLED' if G.coil_inst else ('carried' if G.coil else '-'))
    if G.toast_t > 0:
        G.toast_t -= dt
        if G.toast_t <= 0:
            toast_text.text = ''
    lowhp.color = hsv(0, .9, .6, (.12 + .1 * math.sin(G.t * 6)) if G.hp < 30 else 0)
    if G.mode == 'space':
        update_markers()
    bar_o2.fill.color = hsv(0, .8, 1) if G.o2 < 25 and int(G.t * 4) % 2 == 0 else hsv(190, .7, 1)

def update():
    dt = min(time.dt, .05)
    music_update(dt)
    if G.wfx > 0:
        G.wfx = max(0.0, G.wfx - dt * .6)
        warp_fx.color = hsv(200, .3, 1, G.wfx)
    elif G.swallow <= 0:
        warp_fx.color = hsv(270, .5, 1, 0)
    if G.mode in ('title', 'story'):
        G.orbit += dt * .03
        c = EARTH_POS
        dirv = Vec3(math.sin(G.orbit), .15, math.cos(G.orbit)).normalized()
        rig.position = c + dirv * (EARTH_R * 5.2)
        side = Vec3(-math.cos(G.orbit), 0, math.sin(G.orbit))
        aim = (c + side * (EARTH_R * 1.5) - rig.position).normalized()    # aim beside Earth: Earth left, menu right
        rig.rotation = (-math.degrees(math.asin(cl(aim.y, -1, 1))), math.degrees(math.atan2(aim.x, aim.z)), 0)   # no roll
        G.dome.position = rig.position
        update_orbits()
        update_space_bodies()
        engine_sound(0)
        return
    if G.mode in ('ending', 'dead') or G.paused:
        engine_sound(0)
        return
    G.t += dt
    update_orbits()
    if G.mode == 'surface':
        surface_update(dt)
    elif G.mode == 'atmo':
        atmo_update(dt)
    elif G.mode == 'space':
        space_update(dt)
    if G.mode in ('surface', 'atmo', 'space'):
        hud_update(dt)

def input(key):
    if settings_ui.enabled:
        if key == 'escape':
            close_settings()
        return
    if G.mode == 'title':
        if key == 'enter':
            G.page = 0
            show_story()
        elif key == 'c' and os.path.exists(SAVE_PATH):
            load_game()
        elif key == 'escape':
            application.quit()
        return
    if G.mode == 'story':
        if key == 'enter':
            G.page += 1
            if G.page >= len(STORY):
                new_game()
            else:
                story_text.text = STORY[G.page]
        return
    if G.mode == 'ending':
        if key == 'enter':
            show_title()
        return
    if G.mode == 'dead':
        if key == 'r':
            respawn()
        return
    if key in ('escape', 'p'):
        toggle_pause()
        return
    if G.paused:
        if key == 'q':
            autosave()
            application.quit()
        return
    if key == 'm' and G.mode in ('surface', 'atmo'):
        G.big_map = not G.big_map
        place_map()
        return
    if G.mode == 'surface':
        if key == 'left mouse down':
            fire()
        elif key == 'e':
            interact()
    elif G.mode == 'atmo':
        if key == 'v':
            toggle_view()
        elif key == 'e' and G.S.landed:
            exit_ship()
    elif G.mode == 'space':
        if key == 'v':
            toggle_view()
        elif key == 'e' and G.near and G.descent <= 0 and G.swallow <= 0:
            start_descent(G.near)

# ----------------------------------------------------------------------------- start
set_system(0)
apply_settings()
show_title()
app.run()
