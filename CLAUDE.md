# Wanderer: The Abyss — guide for Claude (and humans)

A 3D survival / space-exploration game for Windows, written in Python with the **Ursina** engine.
Everything (models, terrain, sounds, textures) is generated in code; there are no art or audio files.

## Run it
- Needs **Python 3.10 – 3.12** (Ursina does not work on 3.15). `py install 3.12` if missing.
- Double-click `run_windows.bat`: the first run creates `.venv`, installs `ursina`, makes a desktop icon, then starts the game.
  Later runs start the game directly with `pythonw` (no console). Errors then go to `wanderer_log.txt`.
- Manual: `.venv\Scripts\python.exe main.py`

## Files
| file | what it holds |
|---|---|
| `main.py` | the whole game: data tables, global state `G`, scenes, flight + walking, creatures, HUD, input |
| `models.py` | procedural meshes: planets, sky dome, ship, cockpit, aliens, trees, first-person hands + rifle, engine flames |
| `meshkit.py` | tiny mesh builder `MB` (tube, ell(ipsoid), box, extrude, skin) with baked lighting. Colours are `(h, s, v)` = shaded, `(h, s, v, 1)` = emissive |
| `assets_gen.py` | generates WAV sounds + PNG textures into `generated/` on first start (pure Python + Pillow) |
| `tools/playtest.py` | scripted play-test that drives the real game and saves screenshots (see Testing) |
| `run_windows.bat`, `make_shortcut.ps1`, `wanderer.ico` | launcher, desktop shortcut, icon |

## How the game is put together (main.py)
- **Modes** (`G.mode`): `title`, `story`, `surface` (on foot), `atmo` (flying inside a planet's atmosphere), `space`, `dead`, `ending`.
  `update()` dispatches to `surface_update` / `atmo_update` / `space_update`.
- **Camera rig**: `rig` (player body on foot, *the ship* when flying) → `head` (pilot head: free-look + inertia sway) → `camera`.
  `cockpit` and `ship_vis` (3rd-person ship) are children of `rig`; `viewmodel` (hands + rifle) is a child of `camera`.
  `flight_look()` + `flight_camera()` handle steering, banking, free-look (hold RMB) and the cockpit / 3rd-person view (V).
- **World size**: `HALF = 400` (play area is 800 × 800 m), `KS = HALF / 240` scales content counts and spawn radii.
  `edge_rise()` in `build_surface` builds the mountain wall; a coarse outer terrain ring continues beyond it.
  Flight is clamped to `HALF - 45`, walking to `HALF - 10`, creatures to `HALF - 45`.
- **Creatures**: `SPECIES` dict (behaviour, hp, damage...). Species ids are historical:
  `crawler` = Lumina Grazer, `stalker` = Xenoclaw Alpha, `brute` = Zylosian Vanguard; meshes come from `models.creature_spec`.
  Creatures face +z; `legs` are swung around `rotation_x` for walking.
- **Star systems**: `set_system(idx)` swaps `PLANETS`, `SURF`, `SKY`, `PL_V` *in place* and rebuilds the space scene
  (`build_space`) and markers. System 0 is `HOME` (hand-made); others come from `make_system(idx)` (seeded, so the same
  index always gives the same system). `G.system` is saved. `N_SYSTEMS` systems are chained by black holes.
- **Orbits**: the sun is at the origin (`SUN_POS`); `orbit_pos(P, t)` gives a planet's position from its `orbit` tuple and
  game time `G.t`. `update_orbits()` runs every frame; planet meshes are baked lit along +z and turned to face the sun each
  frame (`update_space_bodies`). `ABYSS_R` is where the normal drive gets throttled.
- **Black hole / descent**: `start_swallow` → `swallow_update` → `arrive_new_system`; `start_descent` → `descent_update` → `enter_atmo`.
- **Settings**: `SET` dict (saved to `settings.json`), `Q()` = graphics-quality preset, `apply_settings()`; `sfx_vol()` scales all
  sounds; `music_update()` cross-fades the two music loops.
- **Ship**: `S.spool` (engine spool-up before lift-off), `flames_update(rear, down)`, `dust_spawn` / `dust_update`, `engine_sound(level)`.
- **Save**: `wanderer_save.json` (autosaved). Never commit it; tests back it up and restore it.

## Gotchas (learned the hard way)
- **A Mesh can only belong to ONE Entity.** Assigning the same `Mesh` object to a second Entity silently steals it from the first
  (it becomes invisible). Build a fresh mesh per entity (see `ship_vis` and the flame loop).
- `from ursina import *` shadows the name `copy` - use `_copy.deepcopy` (imported as an alias).
- Ursina `look_at()` keeps the previous "up" direction, so calling it every frame slowly ROLLS the entity.
  For cameras, compute heading/pitch with atan2/asin and set `rotation` directly (see the title camera in `update()`).
- Ursina `rotation_z` positive = bank right (right wing down); `rotation_x` negative = nose up.
- `camera.fov` is horizontal. The cockpit mesh is in camera space: visible area is roughly |x/z| < 1 and |y/z| < .55.
- Loading a planet blocks ~3 s; `invoke()` timers scheduled before that all fire at once in the next frame.
  In tests, schedule follow-up steps from a callback that runs after loading (see `tools/playtest.py`).
- Keep everything generated in code. If you add assets, add their generator to `assets_gen.py`.

## Testing
There are no unit tests; we test by driving the real game:
```
.venv\Scripts\python.exe tools\playtest.py          # walk, shoot, lift off, map edge, landing
.venv\Scripts\python.exe tools\playtest_cosmos.py   # menu, settings, orbits, descent, black hole jump, new system
```
It lands on Verdis, walks, shoots, boards the ship, lifts off, flies to the map edge and lands, printing state lines
(`INFO ...`) and saving screenshots to `tools/shots/`. Look at the screenshots — a number being right does not mean it looks right.
The game window must stay visible (the script sets it always-on-top) or screenshots come out black/white.
Quick syntax check after edits: `python -m py_compile main.py models.py meshkit.py assets_gen.py`.

## Working style for this project
- The owner and teammate are not programmers; explain results in plain language and show screenshots of visual changes.
- Back up before big edits is no longer needed — use git branches/commits instead.
- Keep the low-poly, vertex-coloured style; "less hard but good" detail level.
- Update `README.txt` (player-facing controls) and `CHANGELOG.md` when behaviour changes.
