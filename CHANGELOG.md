# Changelog

## 2026-11-28 (fix)
- Fullscreen OFF now really gives a normal window (80% of the screen, centred). Before, after starting in fullscreen,
  turning it off left a window that still covered the whole screen. Moving a settings slider no longer re-applies fullscreen.

## 2026-11-28 (later)
### Universe
- The sun is now at the centre of the system and the planets orbit it (orbit lines in space).
  The sun has gravity, and its heat damages the hull up close.
- Black holes, very far out (Warp Coil needed): they pull the ship in, fighting them damages the hull,
  and falling in swallows the ship and spits it out in a new, procedurally generated star system
  (new planets, colours, sun). Four systems are chained; the 4th jump returns home.
- Descent from orbit is a short cinematic dive (heat glow, shake) before you take over in the atmosphere.

### Menus, settings, music
- New main menu: rotating 3D Earth with buttons (Continue, New Journey, Settings, Exit).
- Settings screen (also in the pause menu): volumes, mouse sensitivity, field of view, graphics quality,
  fullscreen, FPS counter, helmet visor. Saved to settings.json.
- Generated ambient music (space/menu track and a planet-surface track) that cross-fades with the situation.

### Look
- Helmet-visor frame in first person, a bigger and more detailed pulse rifle with glowing coils,
  an armoured gauntlet and a wrist device.
- Jagged rock formations and tall stone outcrops, alien broad-leaf plants, glowing mushrooms,
  supply crates near the landing pad and landmarks, ship-wreck debris next to the salvage.
- Nebula bands in planet skies; neighbouring planets look bigger in the sky.

### Fixes
- Planets in space no longer turn invisible after you have seen them in a planet's sky (shared-mesh bug).
- You no longer spawn under the parked ship's wing.

## 2026-11-28
### New creature designs
- Lumina Grazer (peaceful grazer, replaces Strider): blue-violet body, glowing back plumes and head feelers.
- Xenoclaw Alpha (predator, replaces Stalker): armoured, red eye cluster, mandibles, purple glow, scorpion stinger tail.
- Zylosian Vanguard (armoured alien soldier, replaces Brute): backpack, antennae, cyan suit lights, pouches.

### Cockpit and flying
- New cockpit: octagonal canopy frame, floating holo screens, console, flight stick + throttle, full cabin (walls, ceiling, seats, rear hatch).
- The cockpit is part of the ship: the ship turns smoothly and banks, the view sways with acceleration.
- Hold right mouse to look around inside the cockpit; V switches to a 3rd-person chase camera.
- Engines spool up before lift-off (shake, dust), flames from the rear engines and lift-jets, dust clouds near the ground,
  heavier touchdowns, engine sound.

### World
- Worlds are 800 x 800 m (was 480 x 480), ringed by a mountain wall with terrain beyond; flight and walking are stopped at the edge.
- More detailed ground: detail texture, stronger lighting, rock on slopes, small bumps, thinner fog, screen vignette.

### On foot
- Walking has real steps (head bob, sway, roll), footstep and landing sounds. Jumping works (it was disabled).
- First-person hands holding a pulse rifle, with recoil, muzzle flash and sounds; shots come from the barrel.
- Creatures are about 3x tougher, hits knock them back and show a red crosshair.

### Other
- Desktop icon + fast launcher (no command window after the first setup). Errors are logged to wanderer_log.txt.
- Sounds and textures are generated on first start into `generated/`.
