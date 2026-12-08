# The Wanderer: The Abyss

A space survival game made in Unity 6 (URP). It is a remake of the original Python/Ursina "Wanderer".

You crash on Kepler-Ash. To survive, you collect scrap and repair your ship. Then you fly between six worlds, land by flying straight into their atmospheres, and explore caves and forests. Out in space you can dock at derelict stations, weave through an asteroid belt and fall into black holes that lead to unknown star systems.

## Opening film
**New Journey** plays a short film before Kepler-Ash; hold SPACE to skip it. The film shows:
- Earth in 2303
- the crew walking out to the pad at dusk
- a helmet close-up
- the launch
- a fly-by past Earth
- the crash entry at Kepler-Ash

The scene `Scenes/Intro.unity` is built by **Wanderer > Worlds > Intro** (`Editor/CutsceneBuilder.cs`) and directed by `Scripts/IntroCutscene.cs`. **Wanderer > Tests > Intro cutscene** saves frames to `Assets/Screenshots/intro_*.png`.

The models are made in Blender with scripts in `Blender/`. Run them headless as `blender -b -P <script> -- [render]`:
- `astronaut.py` makes the rigged EVA suits for the player and the four crew (`Models/Crew`).
- `ship.py` makes the steel ship *Wanderer* (`Models/Ship`).
- `planets.py` paints the six planets seen from space (`Textures/Planets/<id>_albedo|normal|night|clouds.png`, 4096×2048). It builds them from 3D noise, so there are no seams or pinched poles. Use `-- earth kepler size=1024 preview` for a quick test.

## Planets from space
`Editor/PlanetLook.cs` gives each globe three layers:
- **Surface** (`Shaders/Planet.shader`): colour, mountain relief, a soft day/night edge, sun glint on the oceans, city lights on Earth's night side, glowing lava on Cinder and fungus on Umbra, and cloud shadows.
- **Clouds** (`PlanetClouds.shader`): a drifting cloud layer, white by day and orange at sunset.
- **Air** (`PlanetAir.shader`): a glow brightest just above the ground at the edge, fading smoothly into space, with a bright ring when the sun is behind the planet.

**Wanderer > Tests > Planet photos** photographs each planet to `Assets/Screenshots/planet_*.png`.

## Story
The year is 2303 and Earth is starving. You and a crew of four (Ilya Voss, pilot; Mira Sato, medic; Dax Okafor,
engineer; Lena Brandt, botanist) must bring home 60 loads of crops, metal and water before 2353.
- **Resources are rare.** Only Verdis (crops), Cinder (metal) and Glacia (water) have any. Each mission done there sends a load to the hold.
  Worlds past a black hole give three times as much.
- **Time costs years.** At home a minute of play is a few days on Earth. Past a black hole, time runs 100x slower for the crew:
  every minute there is a year on Earth. Each black hole also costs 2 years and fuel. The Earth year is shown at the top left.
- **The crew** lives on the ship and eats from the same food. Emergencies happen in space and aboard: press H in time with the
  right supplies (oxygen canister, medkit, ration, scrap) or that crew member dies. Each one has a perk while alive.
- **Endings.** Fly to Earth and press H to call it. Too late (2353 or later): humanity is gone and you stay on a wild Earth.
  Enough resources in time: humanity is saved, and who came home decides the last words.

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
| H | Help a crew member in an emergency; near Earth: call Earth |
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
