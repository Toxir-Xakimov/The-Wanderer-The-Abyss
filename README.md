# The Wanderer: The Abyss

A space survival game made in Unity 6 (URP). It is a remake of the original Python/Ursina "Wanderer".

You crash on Kepler-Ash. To survive, you collect scrap and repair your ship: a tall hexagonal lander that takes off on its tail. Its hangar carries the sub ship, a small delta-wing craft you can launch to fly around a planet. Then you fly between six worlds, land by flying straight into their atmospheres (the landing legs fold away in flight and come back down for landing), and explore caves, forests, natural arches, crystal fields, geysers and crash sites. Scratched stones with odd messages are hidden in caves, on summits and at the far corners of each map. Out in space you can dock at derelict stations, weave through an asteroid belt and fall into black holes that lead to unknown star systems.

## Worlds
Kepler-Ash, Verdis, Cinder, Glacia, Umbra, and Earth (an alpine valley: grass, pine forests, snowy peaks).

Wildlife: deer, wolves, brown and polar bears on Earth; grazers, hoppers, floaters, swarmers, Xenoclaws and brutes on the other worlds. Some flee, some hunt you - run, or get into a ship.

Each world has 5 missions, shown at the top left with the distance and direction to the goal. They pay salvage for upgrades.

## Controls
| Key | Action |
|---|---|
| WASD / mouse | Move / look |
| Shift | Sprint; ship boost |
| W (hold) + mouse | Ship / sub ship: fly where the camera looks (no A / S / D in flight) |
| Space | Jump, or jetpack if owned; ship: climb |
| Ctrl / C | Ship: descend |
| E | Use: board ship, pick up, launch / fly / dock the sub ship |
| F / left click | Helmet lamp |
| N (hold) | Fast-forward the day |
| 1–4 | Take items from the locker |
| R | Respawn after death |
| M | Map of the world (you in yellow, your ship in cyan) |
| U | Upgrades |
| T / B | Ship: main thrusters / power thrusters on-off |
| V | Ship or sub ship: cockpit or chase view |
| Esc | Pause menu: save, upgrades, settings |
| F1 | Admin panel |

## Opening the project
1. Open the folder in **Unity 6000.6** (URP; new Input System).
2. Run **Wanderer > Build Everything** from the menu bar. It generates the terrains, which are not stored in git, and takes about 5 minutes.
3. Open `Assets/Wanderer/Scenes/Menu.unity` and press Play. **Wanderer > Build Game (.exe)** makes the Windows build.

## Project layout
- `Assets/Wanderer/Scripts`: runtime code (player, ship, survival, space, saves, menus)
- `Assets/Wanderer/Editor`: scene builders for the worlds, space and the menu (the shuttle, its cockpit, props and landmarks are all built from code)
- `Assets/Wanderer/Shaders`, `Textures`, `Audio`, `Resources`: art and sound
