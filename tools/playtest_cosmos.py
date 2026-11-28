"""Scripted play-test: drives the real game and saves screenshots to tools/shots/.

Run from the game folder:   .venv\\Scripts\\python.exe tools\\playtest.py
It lands on Verdis, walks, shoots, boards the ship, spools the engines, lifts off, flies to the map edge,
descends and lands. Look at the screenshots afterwards. Your save file is backed up and restored.
Keep the game window visible while it runs (screenshots of a hidden window come out black).
"""
import sys, os, inspect, shutil, atexit

GAME = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(GAME, 'tools', 'shots')
os.makedirs(OUT, exist_ok=True)
sys.path.insert(0, GAME)
os.chdir(GAME)

SAVE = os.path.join(GAME, 'wanderer_save.json')
BACKUP = SAVE + '.playtest-backup'
if os.path.exists(SAVE):
    shutil.copy(SAVE, BACKUP)


@atexit.register
def _restore_save():
    if os.path.exists(BACKUP):
        shutil.move(BACKUP, SAVE)
    elif os.path.exists(SAVE):
        os.remove(SAVE)          # there was no save before the test


import ursina
from panda3d.core import Filename as PF
from direct.showbase.ShowBase import ShowBase

_orig_run = ShowBase.run


def run(self, *a, **k):
    fr = inspect.currentframe()
    while 'G' not in fr.f_globals or 'board_ship' not in fr.f_globals:
        fr = fr.f_back
    g = fr.f_globals                      # main.py's globals
    G, held, Vec3 = g['G'], ursina.held_keys, ursina.Vec3

    def shot(name):
        def f():
            ursina.application.base.win.saveScreenshot(PF.fromOsSpecific(os.path.join(OUT, name + '.png')))
            print('SHOT', name, G.mode, G.view)
        return f

    def info(tag):
        def f():
            S = G.S
            if G.mode == 'surface':
                print('INFO', tag, 'walking: speed', round((S.vx ** 2 + S.vz ** 2) ** .5, 1), 'step-phase', round(S.bob, 2))
            else:
                print('INFO', tag, G.mode, 'landed', S.landed, 'spool', round(S.spool, 2),
                      'alt', round(S.pp.y - S.gy(S.pp.x, S.pp.z), 1), 'dust', len(S.dust),
                      'flames', sum(1 for x in g['flames'] if x.enabled), 'pos', round(S.pp.x), round(S.pp.z))
        return f

    def setup():
        ursina.window.always_on_top = True
    def settings_open():
        g['open_settings']()
    def settings_close():
        g['close_settings']()
    def to_surface():
        g['land']('ash')
        G.yaw, G.pitch = 140, -4
    def to_space():
        G.fuel = 100
        G.coil_inst = True
        g['board_ship']()
        g['leave_atmo']()
        G.yaw = 200
        G.pitch = 10
    def descend():
        G.near = list(g['PLANETS'])[0]
        g['start_descent'](G.near)
    def near_bh():
        g['leave_atmo']()
        bh = G.sysinfo['bh']
        G.spos = bh + Vec3(0, 600, -3200)
        G.vel = Vec3(0, 0, 0)
        d = (bh - G.spos).normalized()
        g['flight_reset'](__import__('math').degrees(__import__('math').atan2(d.x, d.z)), 8)
    def escape_try():
        held['s'] = 1
    def stop_escape():
        held['s'] = 0
    def info(tag):
        def f():
            dbh = (G.sysinfo['bh'] - G.spos).length() if G.mode == 'space' else -1
            print('INFO', tag, 'mode', G.mode, 'system', G.system, G.sysinfo['name'], 'planets', list(g['PLANETS'])[:5],
                  'hp', round(G.hp, 1), 'dbh', round(dbh), 'swallow', round(G.swallow, 2), 'descent', round(G.descent, 2))
        return f
    def land_new():
        g['land'](list(g['PLANETS'])[1])
        G.yaw, G.pitch = 60, -4
    def fin():
        print('DONE', G.mode, 'system', G.system)
        ursina.application.quit()

    plan = [(1, setup), (3, shot('01_menu')), (3.2, settings_open), (4, shot('02_settings')), (4.2, settings_close),
            (4.5, to_surface), (7, shot('03_surface')), (7.2, info('surface')), (7.5, to_space), (10, shot('04_space_orbits')),
            (10.2, info('space')), (10.5, descend), (12, shot('05_descent')), (15, info('after_descent')), (15.5, shot('06_atmo')),
            (16, near_bh), (18, shot('07_black_hole')), (18.2, info('near_bh')), (18.3, escape_try), (20, info('escaping')),
            (20.1, stop_escape), (23, info('falling_in')), (23.1, shot('08a_swallow')), (31, info('after_swallow')), (31.2, shot('08_new_system_space')), (32, land_new),
            (36, shot('09_new_planet')), (36.2, info('new_planet')), (37, fin)]
    # Loading a planet blocks for a few seconds; the first frame after it has a huge dt that would fire every
    # timer at once. So: load first, then schedule the rest from a callback one frame later.
    first, rest = plan[0], plan[1:]

    def start():
        first[1]()

        def stage2():
            for t, f in rest:
                ursina.invoke(f, delay=t - first[0])
        ursina.invoke(stage2, delay=.05)
    ursina.invoke(start, delay=first[0])
    return _orig_run(self, *a, **k)


ShowBase.run = run
_mp = os.path.join(GAME, 'main.py')
_g = sys.modules['__main__'].__dict__     # Ursina looks for update()/input() in __main__
_g['__file__'] = _mp
exec(compile(open(_mp, encoding='utf-8').read(), _mp, 'exec'), _g)
