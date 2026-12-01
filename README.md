# The Wanderer: The Abyss

A space survival game made in Unity 6 (URP). It is a remake of the original Python/Ursina "Wanderer".

You crash on Kepler-Ash. To survive, you collect scrap and repair your ship. Then you fly between six worlds, land by flying straight into their atmospheres, and explore caves and forests. Out in space you can dock at derelict stations, weave through an asteroid belt and fall into black holes that lead to unknown star systems.

## Worlds
Kepler-Ash, Verdis, Cinder, Glacia, Umbra, and Earth.

## Controls
| Key | Action |
|---|---|
| WASD / mouse | Move / look |
| Shift | Sprint; ship/rover boost |
| Space | Jump, or jetpack if owned; ship: climb |
| Ctrl / C | Ship: descend |
| E | Use: board ship, dock, pick up, enter or leave rover |
| F / left click | Flashlight |
| N (hold) | Fast-forward the day |
| 1–4 | Take items from the locker |
| R | Respawn after death |
| M | Map of the world (you in yellow, your ship in cyan) |
| U | Upgrades |
| T / B | Ship: main thrusters / power thrusters on-off |
| V | Ship: cockpit or chase view; rover: driver view |
| Esc | Pause menu: save, upgrades, settings |
| F1 | Admin panel |

## Opening the project
1. Open the folder in **Unity 6000.6** (URP; new Input System).
2. Import the free Asset Store package **"Space shuttle of the future"** by Devekros (Window > Package Management > My Assets). It is the player's ship; Asset Store content can't be shared in this repository, so it is not included.
3. Run **Wanderer > Build Everything** from the menu bar. It generates the terrains, which are not stored in git, and takes about 5 minutes.
4. Open `Assets/Wanderer/Scenes/Menu.unity` and press Play. **Wanderer > Build Game (.exe)** makes the Windows build.

## Project layout
- `Assets/Wanderer/Scripts`: runtime code (player, ship, rover, survival, space, saves, menus)
- `Assets/Wanderer/Editor`: scene builders for the worlds, space and the menu
- `Assets/Wanderer/Shaders`, `Textures`, `Audio`, `Resources`: art and sound
