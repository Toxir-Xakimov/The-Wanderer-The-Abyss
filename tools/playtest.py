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
        g['land']('verdis')
        G.yaw, G.pitch = 20, -12

    def walk():
        held['w'] = 1

    def stopwalk():
        held['w'] = 0
        G.pitch = -3

    def shoot():
        g['fire']()

    def board():
        G.fuel = 100
        g['board_ship']()
        g['toggle_view']()                # 3rd person, to see flames and dust

    def spool():
        held['space'] = 1

    def to_edge():
        held['space'] = 0
        S = G.S
        S.pp = Vec3(300, S.gy(300, 0) + 80, 0)
        G.yaw = G.syaw = 90
        held['w'] = 1

    def descend():
        held['w'] = 0
        held['left control'] = 1
        S = G.S
        S.pp = Vec3(40, S.gy(40, 30) + 30, 30)
        S.pv = Vec3(0, -3, 0)

    def stopdesc():
        held['left control'] = 0

    def cockpit_view():
        g['toggle_view']()

    def fin():
        print('DONE', G.mode, G.view, 'fuel', round(G.fuel, 1), 'hp', round(G.hp))
        ursina.application.quit()

    plan = [(1, setup), (2.5, shot('a_stand_hands')), (2.7, walk), (3.6, shot('b_walking')), (3.62, info('walk')),
            (4.2, stopwalk), (4.5, shoot), (4.51, shot('c_fire')), (5.5, board), (6.5, spool), (7.4, info('spooling')),
            (7.45, shot('d_spool')), (9.0, info('lifted')), (9.6, shot('e_liftoff_flames')), (11, info('climb')),
            (11.5, to_edge), (14, info('edge')), (14.1, shot('f_edge')), (14.5, descend), (15.2, shot('g_descend_dust')),
            (18, stopdesc), (21, info('after_landing')), (21.2, shot('h_landed')), (21.5, cockpit_view),
            (22.5, shot('i_cockpit_landed')), (23, fin)]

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
