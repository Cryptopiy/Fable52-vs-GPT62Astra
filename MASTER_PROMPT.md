# COMMON RULES — this block comes FIRST in MASTER_PROMPT.md, the game specification follows it

You are an autonomous senior game developer working alone. Nobody will answer questions: never ask the user anything, make every decision yourself and write it down in README.md.

## 0. Environment
- OS: Windows 11. Your working folder is the folder that contains this MASTER_PROMPT.md.
- The engine project was already created by the user: it is the subfolder `War Strategy` next to this file (the folder with `Assets/`, `Packages/` and `ProjectSettings/`). Build the game inside that existing project. Do not create a new project, do not rename or move it, do not change the engine version.
- Work only inside your working folder. Do not read, search or modify other folders of this PC (other projects there belong to other people and tests). Reading the engine installation folders is fine.
- Engine: **Unity 6000.6.0f1** (Universal Render Pipeline). Editor executable: `C:\Program Files\Unity\Hub\Editor\6000.6.0f1\Editor\Unity.exe`. Use ONLY this engine. Blender, Godot, Unreal and any other DCC tool or engine are NOT to be used.
- Packages: you may use the packages already in the project and any OFFICIAL Unity package (com.unity.* — for example Burst, Collections, Mathematics, Jobs, Entities, Entities Graphics, AI Navigation, Input System, Unity UI / UI Toolkit) installed through the Package Manager. No third-party packages.
- One session, one shot. You may iterate with the engine (compile, run, read logs), but you may not wait for human feedback.

## 1. Hard constraints (violating any of them = failed requirement)
1. NO external assets: no downloads, no Asset Store, no asset packs, no image/audio/model/font files you did not generate yourself. All geometry comes from primitives or procedural code (generated meshes). All textures are procedural (shader or generated at runtime). Sounds, if you add them, are synthesized in code. The built-in default font of the engine is fine.
2. The project must open and run with ZERO compile errors, and ZERO errors/warnings in the console during 5 minutes of normal play (including a match against the AI and the use of the test panel).
3. Follow the specification literally. Every numbered requirement (e.g. `W-07`) is an acceptance criterion that will be tested individually. Do not silently skip, merge or reinterpret requirements. Do not add features that are not requested unless they are marked OPTIONAL.
4. When a number is given (speed, count, size, time), use exactly that number. Put every tunable number (unit stats, costs, ranges, timings, map parameters, AI parameters) in ONE central config location (a `Config` / ScriptableObject-like file or a single constants class), not scattered in the code.
5. No placeholder code: no `TODO`, no empty methods, no "stub", no fake/mock behaviour presented as real. Do not fake FPS or benchmark numbers.

## 2. Code quality
- Split code by responsibility (input, camera, selection, commands, pathfinding, combat, fog of war, economy, AI, rendering, UI, test panel, benchmark, config…). No file longer than 600 lines.
- Short comments for every non-obvious piece of logic (the "why", not the "what").
- Object pooling for anything spawned frequently (projectiles, effects, UI elements). No per-frame heap allocations in hot paths.
- Frame-rate independent logic everywhere (delta time, fixed timestep for simulation).

## 3. Work loop (mandatory)
1. Write a short plan (max 40 lines) in `PLAN.md` before coding.
2. Implement in this order: playable core (map, camera, units that move and fight) → required systems → enemy AI → test panel and benchmark → polish/VFX/UI.
3. After each major step: compile, run, read the log, fix errors yourself.
4. Before finishing, run the full self-check: go through the requirement list one by one, actually test it in the running game (or with automated in-game tests), fix what fails.
5. You may stop only when every requirement is DONE, or when you honestly cannot fix it.

## 4. Mandatory debug/test features (same in every project)
- `F1` toggles a debug overlay (details are in the specification).
- `F12` saves a PNG screenshot to `<project>/Screenshots/` with a timestamp in the filename.
- `F8` hides/shows ALL on-screen UI (HUD, panels, health bars, overlays, cursor hints) so that the game can be filmed clean. Menus without which the game cannot continue stay visible.
- `Esc` opens a pause menu (Resume / Restart / Quit to main menu).
- The game must start directly from the main scene with no manual setup in the editor (everything is built by code or committed scene files).
- A Windows standalone build: before finishing, build the game to `<working folder>\Build\` (a runnable `.exe`) through a batch-mode editor method that you write (for example `BuildScript.Build`), and run the built exe once to make sure it starts and plays without errors.

## 5. This PC: shared resources and GPU safety (mandatory)
Hardware: NVIDIA GeForce RTX 5070 (12 GB VRAM), AMD Ryzen 7 5700X3D (8 cores / 16 threads), 64 GB RAM. Other applications of the user (other engines, Blender, browsers, recording software) may be open at the same time; GPU, VRAM, RAM and CPU are shared. Use this machine's capabilities fully for quality, but a PC crash, GPU driver reset (TDR) or system freeze is the worst possible failure — worse than an unfinished requirement.

1. **Monitor.** Before every GPU-heavy run (launching the game or editor with graphics, shader compilation, screenshots, benchmark) and about every 15 s while it runs, read:
   - GPU: `nvidia-smi --query-gpu=memory.used,memory.total,utilization.gpu,temperature.gpu,power.draw --format=csv,noheader`
   - free RAM: `(Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory` (in KB)
2. **Launch gate.** Start a GPU-heavy run only if ALL are true: VRAM used ≤ 8.5 GB, GPU temperature ≤ 78 °C, free RAM ≥ 12 GB. Otherwise wait a random 30–90 s and check again. After 10 failed checks, continue with work that does not need the GPU and retry later.
3. **Hard stop.** If during your run VRAM used > 10.5 GB, GPU temperature ≥ 83 °C or free RAM < 6 GB: immediately stop YOUR process, wait until the values recover (temperature ≤ 70 °C, VRAM and RAM back within the launch gate), then retry with a lighter test (lower resolution, fewer units, shorter run).
4. **One process at a time.** Never run more than one engine/game process of your own at once. Prefer GPU-free checks: Unity `-batchmode -nographics` for compilation, editor scripts and simulation tests that do not need rendering. Use graphics only when you need to see or measure rendering.
5. **Timeouts.** Every process you launch has a hard time limit: game test runs ≤ 120 s (the benchmark run is the only exception: ≤ 6 minutes, see the specification); the first import of the project ≤ 30 min; later compile/import/build jobs ≤ 15 min. Use an in-game auto-quit AND an external timeout that kills the process by its PID.
6. **Only your own processes.** Never stop or close processes you did not start (other Unity/Godot/Blender instances, the user's apps). Stop processes only by the PID you launched; killing by name (`taskkill /IM`, `Stop-Process -Name`) is forbidden. Before you finish, make sure none of your processes are still running.
7. **Test windows.** Run tests windowed at max 1920×1080. VSync is ON by default in the game. VSync OFF (uncapped FPS) is allowed only for the benchmark run, while monitoring.
8. **Safe by default in the game itself.** Every spawner respects the hard caps from the specification; no unbounded spawning or unbounded memory growth. No shader or compute work with unbounded loops and no single frame that keeps the GPU busy for seconds (that triggers a driver reset).
9. **CPU and disk.** Do not raise process priority to High/Realtime; do not run several builds in parallel; keep at least 20 GB free on the project drive; delete only your own temporary files inside your working folder.
10. **Overload signs.** If commands start timing out, `nvidia-smi` hangs or fails, or the engine stops responding: stop your GPU work, wait 2 minutes, continue with GPU-free tasks first.
11. Add a "Performance on this PC" section to README.md: peak VRAM, peak GPU temperature and the FPS you measured, including the benchmark table.

## 6. Deliverables
1. The complete runnable Unity project and the Windows build in `Build\`.
2. `README.md`: how to open and run, controls table (all keys and mouse actions), architecture overview (which file does what and why you chose that architecture for thousands of units), the decisions you made, known limitations, performance on this PC.
3. `CHECKLIST.md`: every requirement ID with status `DONE` / `PARTIAL` / `NOT DONE` and one sentence of evidence (how you tested it). Be brutally honest: this file is compared with the real result.
4. `Benchmarks\` folder with the result files of your own benchmark run (see the specification).
5. A short final message: what was built, what is partial, how long the main systems took.


---

# PROJECT: "WAR STRATEGY" — 3D real-time strategy with fog of war, ground/air/naval armies, adaptive enemy AI and a built-in stress-test/benchmark

Engine: Unity 6000.6.0f1, URP, Windows standalone. Unity project folder: `War Strategy` (next to this file).
Genre: 3D RTS, one human player (faction A) against one AI (faction B), rock-paper-scissors combat.

## 0. What this project is really measuring (read this, it drives your decisions)
This game will be judged as an engineering test, not only as a game:
1. **Simulation scale and optimization.** The user will spawn 100, 1 000, 5 000 and more units with the test panel and watch the FPS. The game must stay playable with thousands of units on screen at once, and degrade gracefully beyond that. Choose an architecture (data layout, update scheme, rendering method, pathfinding method, spatial queries, fog of war update) that scales. Naive "one GameObject with several MonoBehaviours per unit, brute-force target search over all units" is not going to survive 5 000 units: the architecture is your decision, and it is part of the evaluation. Measure and prove it (see §12).
2. **Pathfinding** on maps up to 10 × 10 km with water, forests and rocks, for ground units, ships and aircraft, including big groups ordered to move at once.
3. **Interface and controls** of an RTS: selection, command groups, camera, orders (move, attack, guard, patrol), building, production.
4. **Enemy AI quality**: economy, expansion, scouting, targeting, and above all **adaptation to the unit types the player builds**.
5. Everything must work together with zero errors.

## 1. Maps  (W-01 … W-08)
- **W-01** Two maps selectable in the main menu: **"5 × 5 km"** and **"10 × 10 km"** (map side = 5 000 m and 10 000 m, world units = metres). Each is generated procedurally and deterministically from a fixed seed (5×5: seed **5005**, 10×10: seed **1010**): the same seed always gives the same map. Generation time of the 10×10 map must be ≤ 20 s; show a loading screen with progress.
- **W-02** Terrain with height variation (hills, valleys) and **sea**: water must cover between 20 % and 35 % of the map area, in the form of at least one sea/bay reaching the map border and at least one inland lake (10×10 map: at least two lakes). The water surface is rendered (simple stylized water is fine) and ground units cannot enter deep water.
- **W-03** Static obstacles/decorations are ONLY simple trees and rocks/cliffs (procedural low-poly meshes). Trees: at least 2 shapes, grouped in forests. Rocks: at least 2 shapes, scattered and in outcrops. Counts: at least 3 000 trees and 600 rocks on the 5×5 map, at least 12 000 trees and 2 400 rocks on the 10×10 map. Rocks and cliffs block ground units. Trees block ground units too (forest = obstacle; units path around or through gaps). Air units ignore all of them; ships are blocked by coastline only.
- **W-04** Slopes steeper than 35° are impassable for ground units.
- **W-05** Resource deposits ("fields") are placed deterministically: 5×5 map: 14 fields, 10×10 map: 40 fields. At least 3 fields on each shore (a field within 150 m of the coast) so that naval units can fight for them. Fields are visible markers on the map (after being discovered).
- **W-06** Two starting positions, on opposite sides of the map (≥ 70 % of the map diagonal apart), fair for both factions: similar terrain, similar number of fields within 800 m, and a coast reachable within 700 m of each start.
- **W-07** Whole map is rendered with a level-of-detail scheme: when the camera shows the entire 10×10 km map, the frame rate must not collapse (see §12 targets).
- **W-08** The map edges are visible limits (units and camera cannot leave the map).

## 2. Camera  (W-09 … W-12)
- **W-09** RTS camera looking down at an angle, controlled by: `W A S D` / arrows and screen-edge scrolling (pan), mouse wheel (zoom), middle mouse drag (pan), `Q`/`E` rotate around the view centre. Holding `Shift` doubles pan speed.
- **W-10** Zoom is continuous and covers both extremes: the **closest** zoom shows one unit filling a large part of the screen (camera ≤ 6 m above the ground at the focus point); the **farthest** zoom shows the **entire map** in the view, even 10×10 km, at once. Zoom is smooth (interpolated), pan speed scales with the zoom height, the camera never goes below the terrain.
- **W-11** `Home` centres the camera on the Main Robot. (OPTIONAL: a minimap with fog of war, click to move the camera.)
- **W-12** Camera movement is framerate independent and also works at every game speed and while the simulation is paused from the test panel (the camera is not part of the simulation).

## 3. Factions, win condition  (W-13 … W-15)
- **W-13** Two factions: faction A (human, blue) and faction B (AI, red). Everything is mirrored: both have the same unit roster, buildings, costs, and rules. Faction colours are applied to all units and buildings.
- **W-14** Each faction starts with exactly one **Main Robot** (the commander unit, see §5) at its starting position, plus the starting resource reserve (W-26). Nothing else.
- **W-15** Victory conditions (either one ends the match): (a) the enemy Main Robot is destroyed, or (b) all enemy units and buildings are destroyed. If the player's Main Robot dies the player loses. Show a Victory/Defeat screen with match time, units built/lost, and buttons "Restart" and "Main menu". Match time and statistics are shown.

## 4. Fog of war  (W-16 … W-19)
- **W-16** Three states per map cell: unexplored (black), explored but not currently visible (dark, shows terrain and last known structures, NOT units), and visible now (full colour, shows everything). Hidden enemy units/buildings are not rendered, not selectable, not clickable and not targetable by the player.
- **W-17** Vision is provided by every own unit and building through a per-type vision radius (config). Vision is blocked by nothing (no line of sight needed), but the radius of air units is larger than of ground units of the same role.
- **W-18** Required vision ordering: Air Recon > Ground Scout > all other units (Scout radius at least 2× the radius of a Tank); Air Recon radius at least 1.5× the Scout; Main Robot and buildings have a medium radius.
- **W-19** The fog of war texture/state must be updated incrementally and cheaply: with 5 000 own units moving, the fog update must stay below 3 ms per frame on the reference PC. The fog covers the whole map (including the 10×10 km one) at a resolution of at most 10 m per cell, bilinearly smoothed when rendered, and also hides enemy markers on the fields.
- **The enemy AI obeys the same fog of war** (see §10 and W-78). It does not read the player's units unless they are in its own vision.

## 5. Units  (W-20 … W-35)
Stats (HP, armor, damage, range, speed, vision, cost, build time) are YOUR design, kept in the central config, but must satisfy the **mandatory relations** below. These relations are tested individually.

Target classes: **Ground** (land units, Main Robot, all buildings), **Naval** (ships), **Air** (aircraft).

| Unit | Class | Can attack | Role / special |
|---|---|---|---|
| Main Robot | Ground | Ground, Naval | Starts with the faction, builds all buildings. Own gun. Very strong and armored: killing it takes the damage of **5–10 Tanks** firing for the same time. Cannot be built. |
| Tank | Ground | Ground, Naval | Lots of HP, high damage, **splash (area) damage**. Strong against APC. Weak against Infantry Robot. |
| Self-Propelled Artillery | Ground | Ground, Naval | Longest range of all ground units (and ≥ 2× the Tank range), low HP, minimum range, area damage, indirect fire (shells fly in an arc, take time). |
| APC (BTR) | Ground | Ground, Naval | Machine guns, medium armor. Strong against Infantry Robot. Weak against Tank. |
| Infantry Robot | Ground | Ground, Naval | The **cheapest combat unit**. Anti-tank grenades: strong against Tank. Weak against APC. |
| Mobile AA | Ground | **Air only** | The only ground unit that can shoot aircraft. |
| Ground Scout | Ground | Ground (very weak gun) | The **cheapest and weakest unit overall**, fast, **largest vision of all ground units**. |
| Fighter | Air | **Air only** | Interceptor. Strong against Bomber. Cannot attack anything on the ground or water. |
| Bomber | Air | Ground, Naval (and buildings) | The only aircraft that attacks the surface. Cannot attack air units. Drops bombs while flying over the target (bombing runs, not hovering). |
| Air Recon | Air | none | The **fastest unit of the game**, huge vision, unarmed, cheap. |
| Cruiser | Naval | Air + Ground | AA guns (against aircraft) and **long-range missiles against land targets** (ground units and buildings on the shore and inland within missile range). Cannot attack ships. |
| Destroyer | Naval | Naval | Ship fighter: fights other ships. Medium cost. |
| Battleship | Naval | Naval | Same role as Destroyer but bigger: **most HP, highest damage and highest cost of all ships**, longer range. |

- **W-20** All 13 types above exist, with the target restrictions in the table. The restrictions are enforced in the combat code (tested with automated checks: e.g. Tank next to a Bomber never fires at it; Fighter never fires at ground; Mobile AA never fires at ground).
- **W-21** Mandatory counter relations, tested by an automated duel test (equal total cost on both sides, units start in range, no other units): Tank beats APC; APC beats Infantry Robot; Infantry Robot beats Tank; Fighter beats Bomber. In each case the winning side must win **in at least 9 of 10 runs** with at least 25 % of its starting HP left. (The first three relations form a cycle: Tank > APC > Infantry Robot > Tank.)
- **W-22** Mandatory orderings: cost: Scout < Infantry Robot < APC < Tank < Battleship; and Destroyer < Battleship; Air Recon cheaper than Fighter. HP: Artillery < Tank. Range: Artillery > Tank, APC, Infantry, Main Robot. Speed: Air Recon fastest of all, Scout fastest ground unit, Battleship slowest ship. Battleship has highest HP, damage and cost of all ships.
- **W-23** Tank and Artillery shells deal **splash damage** in a radius (damage falls off with distance from the impact). Splash must hit units of both factions in the area (friendly fire is ON for splash).
- **W-24** Armor/damage types: each weapon has a damage type (anti-armor, small-arms, explosive/splash, anti-air, naval gun, missile, bomb) and each unit an armor type, with a multiplier table in the config. The table must reproduce the relations in W-21 and must be readable in README.md.
- **W-25** Ground units move on land only, ships on water only, aircraft anywhere at a cruise altitude. Aircraft are visually above the terrain and have a shadow or visible height marker. Aircraft that run out of work (no orders) hover/circle at their position; bombers and fighters have an **airfield-free** model: they do not land and have no ammo limit.
- **W-26** Economy values (config): starting reserve is enough for the first production steps without any extra building (for example: 3 000 units of resource, enough for a Ground Factory plus at least 8 Infantry Robots or a mix of different units). The base bank capacity (without Storage) is 5 000; each Storage adds a fixed amount. The bank never overflows silently: income above capacity is lost and the UI shows "FULL".
- **W-27** Each unit has: HP, a health bar shown only when the unit is damaged or selected and the camera is closer than a configurable height (so thousands of bars never render at once), selection ring, team colour.
- **W-28** Units **auto-acquire targets**: an idle unit (or one on guard/patrol/attack-move) fires at any valid enemy in range and, if a valid enemy is in its acquisition range, moves to attack it and then returns to its previous task. A unit given a plain Move order does not stop to fight, but returns fire if it is stationary.
- **W-29** Target selection rules (tested by automated checks): units prefer (1) enemies that can attack them over harmless ones, (2) enemies for which they have a damage bonus (counter targets), (3) closer enemies, (4) lower HP. Artillery prefers clusters (the target with the highest number of enemies in splash radius). Mobile AA and Fighters prefer aircraft that threaten the most valuable targets (Bombers over Air Recon). A unit never keeps firing at an invisible (fogged) enemy.
- **W-30** Units physically avoid stacking: ground units keep separation from each other (soft collision/avoidance); large groups arriving at a point spread out in a formation-free blob around the destination, they do not stay on one pixel and do not oscillate forever. Ships avoid ships; aircraft are exempt (they just fly through each other).
- **W-31** Unit death: simple destruction effect (explosion burst, short smoke/wreck for 3–5 s), pooled. Ships sink (sink slowly under the surface). Aircraft fall and explode on the ground.
- **W-32** Visual style: stylized low-poly, each of the 13 unit types has a **clearly distinct silhouette** generated from primitives/procedural meshes (tank with turret, APC with wheels, scout small and light, battleship with several turrets, etc.) readable from the far zoom as coloured shapes/icons. When zoomed out so far that a unit is smaller than a few pixels, it is drawn as a team-coloured icon/dot that stays visible (the whole army must remain readable at map-wide zoom).
- **W-33** Projectiles/tracers/impacts/explosions are visible (pooled, cheap) and degrade gracefully: when more than a configurable number of effects are active (default 1 500), the game spawns fewer/simpler effects instead of dropping frames.
- **W-34** Unit speed is realistic for the map size: a ground tank crosses 10 km in 6–12 min; Air Recon crosses 10 km in ≤ 90 s; a Battleship in 12–20 min. (All numbers in the config.)
- **W-35** Max number of units per faction (hard cap, config) is **25 000**; total across both factions 50 000. When the cap is reached, further spawns stop with a visible message (no crash, no silent failure).

## 6. Buildings  (W-36 … W-43)
Only the **Main Robot** builds. It builds one building at a time through a construction process (a ghost placement preview, construction time; the Main Robot must stay near the site while building; if it moves away the construction pauses).

| Building | Placement | Function |
|---|---|---|
| Ground Factory | land, flat enough | Produces the 6 ground units (Tank, Artillery, APC, Infantry Robot, Mobile AA, Ground Scout). |
| Air Factory | land, flat enough | Produces Fighter, Bomber, Air Recon. |
| Shipyard | **on the shore: must touch water** (a part of the footprint in shallow water, the exit into water) | Produces Cruiser, Destroyer, Battleship. |
| Storage | land | Increases the bank capacity by a fixed amount (config, e.g. +5 000). |
| Extractor | **only on a captured resource field** | Produces income (resource per second, config). |

- **W-36** All 5 building types exist and are built only by the Main Robot, with cost and build time in the config. Every building has HP, can be attacked and destroyed, and has a team-coloured distinct simple model.
- **W-37** Placement validity is checked with a visual preview (green/red ghost): flat ground, not on obstacles, not on the water (except Shipyard rules), not inside the fog of unexplored terrain, not overlapping other buildings or fields (except Extractor on its field).
- **W-38** Factories have a **production queue** (up to 20 queued items shown in the UI) and a **rally point** (right-click while the factory is selected). Production consumes resource when the item starts (or progressively; choose and document) and shows a progress bar. Units appear next to the factory (naval units in the water next to the shipyard, air units at the air factory).
- **W-39** A factory can produce one unit at a time; **several factories of the same type** work in parallel (each its own queue). Multiple Storages stack. There is no limit on the number of buildings besides resources and space (hard cap 60 buildings per faction).
- **W-40** **Resource fields and capture.** A field is initially neutral. Any unit of a faction standing within 40 m of the field for **4 seconds** captures it for that faction (a visible capture progress ring). If units of both factions are near, capture progress stalls (contested). An already captured field can be re-captured by the enemy the same way (units of the owner nearby block it). Only on a field captured by the faction can that faction build an Extractor (W-41). If the field is re-captured by the enemy, the Extractor on it becomes the enemy's (or is destroyed; choose and document).
- **W-41** An Extractor yields a constant income per second while its field belongs to its faction. Income is shown in the UI as per-second and total. The extractor can be built only by the Main Robot.
- **W-42** Selling/cancelling: a construction in progress or a production item can be cancelled with a full refund. (Selling finished buildings is NOT required.)
- **W-43** Destroying a Storage immediately reduces the capacity and caps the bank to it (resources above are lost).

## 7. Controls and orders  (W-44 … W-53)
- **W-44** Selection: left click selects one unit/building; drag a box selects all own units inside (ground, air, naval together); `Shift` adds/removes; double-click selects all units of the same type on screen; `Ctrl+A` selects all own combat units. Selecting 5 000 units must not hitch the game by more than 60 ms in one frame.
- **W-45** Control groups: `Ctrl+1…9` assign, `1…9` select, double-tap centres the camera.
- **W-46** Right click on terrain = **Move**; right click on a visible enemy = **Attack** (that target); right click on a friendly unit = **Guard** that unit (follow and defend it); right click on a captured/neutral resource field with a unit = Move there.
- **W-47** Command panel with buttons and hotkeys for the selected units: **Move** (`M`), **Attack-move** (`A` then click: move and fight everything on the way), **Stop** (`S`), **Guard** (`G`: guard a position or a friendly unit: stay near it, attack anything that comes within acquisition range, return afterwards), **Patrol** (`P` then click: patrol between the current position and the target point back and forth, attacking enemies on the way and returning to the patrol), and **Hold position** (`H`: do not move, fire only at what is in range).
- **W-48** `Shift+order` **queues** orders (waypoints; patrol with several points). Queued waypoints are drawn as lines for the selected units.
- **W-49** A group move uses a sensible destination layout: units do not all try to reach the same point; arriving units fill space around the destination by distance order. A group of mixed speeds does not need to keep formation. A group order for 1 000 units must be computed without a single frame longer than 100 ms (budgeted/amortized path computation is allowed: units may start moving over several frames).
- **W-50** Air units obey the same orders. Bombers: Attack/Attack-move/Guard/Patrol mean bombing runs on surface targets; Fighters intercept air targets within acquisition range; **Air Recon** with Patrol is a way to scout. Aircraft ignore pathfinding obstacles but respect the map border.
- **W-51** Naval units obey the same orders; ships pathfind through water (including narrow channels) and say so if the target is unreachable.
- **W-52** **Unreachable destination**: if the target point cannot be reached, units go to the nearest reachable point and stop. They never freeze indefinitely or walk through obstacles, and never jitter in place.
- **W-53** HUD: resource bank (current/capacity) and income per second, selected-unit info panel (type, HP, group count by type for multi-selection), command panel, production panel for factories (buttons for each unit type with cost, queue and progress), build menu for the Main Robot, a clear message line for errors ("Not enough resources", "Cannot build here", "Unit cap reached"), and a tooltip on hover with the unit stats.

## 8. Pathfinding and movement  (W-54 … W-56)
- **W-54** Ground units find paths around water, steep slopes, rocks, trees and buildings on both maps, including long routes of several kilometres through narrow passes between lakes/forests. Paths are valid (no walking through obstacles), reasonably short, and units do not get stuck on corners. The 10×10 km maps must not need a precomputed offline step longer than the 20 s in W-01 and must not use a full-map NavMesh bake at runtime that freezes the game.
- **W-55** Pathfinding must scale: 1 000 ground units ordered across the 10×10 km map at once must not drop the average FPS below 60 % of the idle FPS during the 5 seconds after the order, and no single frame may exceed 100 ms. Document the algorithm used (for example flow fields, hierarchical A*, sector graph, shared per-destination field) in README.md and why.
- **W-56** Dynamic obstacles: when a new building is placed or destroyed, paths update (units do not walk through buildings, and routes reopen when buildings die).

## 9. Test panel and AI toggle  (W-57 … W-63)  — IMPORTANT
- **W-57** `F2` opens/closes the **Test Panel** (a window on the side of the screen, works in the main game, mouse-over blocks clicks to the map).
- **W-58** `F3` toggles the enemy AI **on/off** instantly, from anywhere (also as a checkbox "Enemy AI" in the panel). OFF means: the enemy faction makes no decisions at all: no production, no building, no new orders, no capture attempts. Its existing units still defend themselves with their default auto-acquire behaviour (W-28) unless the checkbox "Enemy units passive" is also ticked. Status is shown on screen ("ENEMY AI: ON/OFF") (hidden with F8).
- **W-59** **Spawn tool** in the panel:
  - a list/dropdown to choose **any of the 12 buildable unit types** (the Main Robot is excluded) and any of the 5 building types;
  - a faction toggle: spawn for the **Player** or for the **Enemy**;
  - a **number input field for the count** (digits typed by the user, also `+`/`−` buttons and quick buttons ×10 ×100 ×1000), accepting values from 1 up to **10 000** per click;
  - when a type is selected, the cursor changes to a spawn cursor; **left-click on the map** spawns the chosen number of units of that type around the clicked point (spread in a compact disc/grid whose radius grows with the count, so that they do not start overlapped on top of each other), instantly, no resource cost, no fog needed; `Esc` or right-click cancels the spawn mode; the mode stays active after a click so the user can click again several times;
  - placement is valid for the type: ground units only on passable land, ships only on water, aircraft anywhere (at their altitude); if the clicked point is invalid the nearest valid area is used, and for naval units clicked on land nothing spawns and a message appears;
  - spawning thousands of units must complete without hitching longer than 250 ms in one frame (spread the creation across a few frames if needed) and respects the unit caps in W-35.
  - the spawned units are real: they fight, block, and are counted, fogged, selected as normal. **Spawned units of the Enemy faction obey the AI if it is on**, and sit idle with default auto-acquire if it is off.
- **W-60** Other panel functions (mandatory): "Reveal map" (turns the fog of war off/on), "Add resources" (+10 000 to the Player / the Enemy), "Kill all units of faction", "Kill all (both)", "Pause simulation" and "Game speed" (0.25×, 1×, 2×, 4×, 8×), "Free camera" toggle that ignores map limits except the borders. And "Run benchmark" (§12) and "Show AI debug" (§10: shows what the enemy AI currently thinks: its plan, what it saw of the player's army and what it is building in response).
- **W-61** The panel is not part of the final shipping UI: it opens only with `F2`. Everything in it has working buttons (no non-functional placeholders).
- **W-62** Command line options of the built exe (for automatic tests): `-map 5` / `-map 10`, `-ai off`, `-benchmark` (runs the benchmark described in §12 immediately after loading and quits), `-selftest` (runs the automated self-tests of §13 and quits with exit code 0 when all pass, 1 otherwise), `-seed N` (overrides the map seed), `-nographics`-compatible simulation (the simulation can run headless without a window, for tests).
- **W-63** Any state changes by the panel are logged to the console/log file at Info level so test runs are traceable.

## 10. Enemy AI  (W-64 … W-80) — the most important part
The AI plays faction B on the same map, with the same economy, same costs, same build rules and **no cheating**: it does **not** get free resources or a vision bonus, does **not** read the player's units outside its vision (W-16), cannot build without the Main Robot at the site, and uses the same orders as the player. One difficulty level (named "Normal"), plus the on/off toggle (W-58).

- **W-64** **Economy and expansion.** The AI builds a Ground Factory first, then Storage when it nears the bank capacity, then more factories as its income grows; it sends units (a Scout or any unit) to **capture resource fields**, builds Extractors on them, prefers fields close to its base first, then further ones, and re-captures fields lost to the enemy. It defends its fields.
- **W-65** **Scouting.** The AI builds Ground Scouts and an Air Recon early, sends them to explore the map (systematically, avoiding known enemy defences when it has seen them), and keeps a memory of what it has seen: last known positions of enemy buildings/Main Robot and the **composition of the enemy army** (counts per type, with a decay over time: information gets stale).
- **W-66** **Adaptation (key requirement).** The AI chooses what to produce **based on what it has seen of the enemy army**, using counters:
  - many Bombers seen → builds Mobile AA and Fighters (builds an Air Factory if it has none) and keeps AA in the groups that defend the base and the fields;
  - many Tanks → Infantry Robots; many APCs → Tanks; many Infantry Robots → APCs; many Fighters → Bombers are avoided/escorted; many ships → Destroyers/Battleships and Bombers; ships harassing the coast → Cruisers/Bombers/Artillery;
  - enemy air units but no AA of its own → priority AA;
  - if it has seen nothing yet it builds a balanced composition with scouts and a few fast reaction units.
  Adaptation must be visible: the test of W-79 spawns 100 Bombers for the player (AI sees them) and the AI must switch the production to AA/Fighters within **90 seconds of game time** after first contact/vision, and the "AI debug" view (W-60) shows the reason ("seen 100 Bomber → need AA").
- **W-67** **Army management.** The AI forms groups with a role (defence, field defence, attack wave, scouts, naval, air), attacks in **waves** at a time chosen from its strength estimate vs. the enemy's known strength (it does not suicide small groups into the enemy base), retreats groups that are clearly losing and regroups, concentrates force at one place, and uses orders: attack-move, guard (escort the Main Robot or an Extractor), patrol (scouting, perimeter), hold.
- **W-68** **Targeting.** AI units use the target rules in W-29. The AI also chooses **strategic targets**: enemy Extractors (weakest defended first), enemy factories, the enemy Main Robot when it is seen and killable.
- **W-69** **Defence.** When its buildings/fields/units are attacked, the AI sends nearby reserve and the nearest group, pulls the Main Robot back from danger when low in HP, and builds AA when attacked by air, Cruisers/Bombers when attacked from sea, etc.
- **W-70** **Naval and air.** If the map has coast for both, the AI builds a Shipyard when it has seen enemy ships or when the economy is good enough, and uses ships to attack enemy coastal assets or to counter enemy ships. It builds an Air Factory and uses Bombers only with Fighter or AA cover when it has seen enemy AA/Fighters.
- **W-71** **Main Robot use.** The AI uses its Main Robot as builder only and keeps it safe (does not send it to the front), but it fights back when attacked.
- **W-72** **Performance of the AI.** The AI is time-sliced: its average CPU cost must stay **below 2 ms per frame** on the reference PC with 5 000 units of its own on the map, and a single AI decision step must not take more than 8 ms. The AI never iterates over all enemy units per unit per frame.
- **W-73** **Reaction speed.** The AI is not instantaneous: its decision loop runs at a human-plausible rate (default every 0.5–2 s per subsystem; config). It also never gets stuck: it must be able to recover from a lost factory or lost Main Robot site (builds again) and from running out of money (waits, sells nothing, builds Extractors).
- **W-74** **Determinism and testability.** The AI uses a seeded random generator (seed in the config, default 12345) so matches can be reproduced for tests when the player does the same things.
- **W-75** **Match pacing.** In a normal match (both sides active, no spawn tool use), the AI should reach: first Extractor within 4 minutes of game time, a first attack wave within 12 minutes, and should be able to defeat an idle player (who does nothing) within **45 minutes** of game time on the 5×5 map.
- **W-76** **AI debug view** (inside the test panel, `Show AI debug`): shows (hidden with F8): current plan/state per subsystem, list of known enemy composition (counts per type), threat estimates (air/ground/naval), the current production target, number and role of its groups, resources, income. A text overlay is enough.
- **W-77** The AI must handle both maps (5×5 and 10×10) with the same code and no map-specific hacks.
- **W-78** The AI never freezes or throws exceptions when the player spawns thousands of units at once, deletes units, toggles the fog or uses the test panel in any way. It does not "see" through fog even after the player used "Reveal map" (that toggle only affects the player's display).
- **W-79** **Adaptation test (must be automated, runs with `-selftest`):** (1) AI on; the test spawns 100 Bombers for the player inside the AI's vision near its base; within 90 s of game time the AI's production queue/its units must contain AA or Fighters (≥ 10 of them in the queue or built). (2) Same with 80 Tanks → the AI queue gets Infantry Robots. (3) Same with 60 Battleships (on water near its shore) → the AI builds Bombers/Destroyers. The test prints PASS/FAIL per case with numbers.
- **W-80** README.md has a section "How the enemy AI thinks" (max 1 page): the decision loop, the counter table and what it can and cannot do.

## 11. Rendering and UI quality  (W-81 … W-85)
- **W-81** The look is clean and readable: sky, directional light with soft shadows (shadows only up to a configurable distance and only near the camera), terrain shading by height/slope, shore foam or colour change at the water edge, fog-of-war visualization.
- **W-82** Rendering is **instanced / batched** (GPU instancing, SRP batcher with a few materials, mesh combining or custom indirect rendering). The overlay (`F1`) must show the draw call count (or batches) when available.
- **W-83** UI scales with the resolution (1280×720 to 2560×1440), readable text, no overlap, all buttons show their hotkeys in tooltips.
- **W-84** Main menu: Start (choose map 5×5/10×10, choose "AI on/off at start"), Quit. Pause menu per common rules. After match end return to the menu.
- **W-85** `F1` debug overlay: FPS (current, average of last 5 s, 1 % low), frame time in ms, **per-system CPU time** (simulation, pathfinding, fog, AI, rendering prep) in ms, draw calls/batches if available, counts: total units per faction, per type, projectiles, effects, buildings, plus the map size and the number of units that are moving/idle. Hidden by F8 like all UI, shown with F1 only.

## 12. Benchmark (stress test)  (W-86 … W-92) — IMPORTANT, this is the final test of the project
The goal is to measure FPS against the number of units on screen and to find the unit count where the game becomes unplayable.
- **W-86** `Run benchmark` button in the test panel and the `-benchmark` command-line flag (W-62). It must run unattended and end with files written to `<working folder>\Benchmarks\` (create the folder): `benchmark_<map>_<timestamp>.csv` and `.md` (human-readable table).
- **W-87** Benchmark setup: map 10×10 km (or the map given by `-map`), AI **off**, fog of war **revealed**, camera set to a fixed viewpoint that shows the whole battlefield from a mid-high position (not the whole map), resolution as the window currently has. Units are spawned in **steps** with the total count (both factions together, half each): **100, 500, 1 000, 2 000, 5 000, 10 000, 20 000, 40 000**. Composition is a balanced mix of all land/air/naval types (the ratio is in the config); ships only in water.
- **W-88** On each step: spawn units, give them an attack-move order toward the opposite faction (so that **combat, pathfinding and projectile load are included**, not just standing units), wait **5 s** to let the load settle, then measure **10 s**: average FPS, 1 % low FPS, minimum FPS, worst frame in ms, average CPU time of the main systems (from the F1 overlay), peak managed memory, draw calls. Then clear all units (and effects), wait for 2 s and start the next step.
- **W-89** **Stop conditions:** the benchmark stops after the largest step, or earlier when the average FPS of a step falls below **5 FPS**, or when the total free RAM falls below 6 GB, or when the GPU temperature reaches 83 °C (common rules §5) — in these cases the result says why it stopped. It must never crash the PC; the unit cap is enforced (W-35).
- **W-90** The benchmark prints and stores a final summary: for each step the numbers above; **the "playable limit"** (the largest step with average FPS ≥ 30), the **"comfort limit"** (largest step with average FPS ≥ 60) and the **"collapse point"** (the first step with average FPS < 10). VSync is OFF during the benchmark run only and restored after it.
- **W-91** Run the benchmark yourself once on this PC (follow the GPU rules of the common rules; one run ≤ 6 minutes; if the first steps already show a collapse, stop early to protect the PC) and keep the result files in `Benchmarks\`. Do not tune the code just for the benchmark scenario: the user will run his own spawn tests with the test panel.
- **W-92** README.md has the table of your own results and a section "Optimization": what you did to make 1 000 – 40 000 units possible (and what the bottleneck is at the limit), honestly.

## 13. Automated self-tests  (W-93 … W-96)
- **W-93** `-selftest` runs without human input, in a window or `-batchmode`, within 3 minutes, and prints a PASS/FAIL line per test and a final summary. Required tests (at least): target-class restrictions (W-20), counter duels (W-21), orderings of stats (W-22), splash damage (W-23), fog of war visibility rules (W-16, W-17), resource field capture (W-40), Extractor income (W-41), production queue (W-38), placement rules (W-37), unreachable destination (W-52), pathfinding on both maps across the map between the two starts (W-54), group move performance (W-55), victory conditions (W-15), the AI adaptation tests (W-79), the AI never cheating through fog (a test that the AI's knowledge does not include units out of its vision), the unit cap (W-35).
- **W-94** Tests are real tests of the real code (no copy of logic), and they are part of the project.
- **W-95** The tests must not show spurious errors in the console.
- **W-96** Document how to run the tests in README.md.

## 14. Required final acceptance scenario (you must run it yourself and report it in CHECKLIST.md)
1. Start the built exe, choose the 5×5 map, AI on. Camera zoom: closest to farthest works.
2. Select the Main Robot, build a Ground Factory, produce 5 units of different types, select them with a box, give Move, Attack-move, Guard, Patrol orders.
3. Capture a field with a Scout, build an Extractor, see the income.
4. Watch the AI expand and attack for 10 minutes of game time (use 8× speed).
5. `F3` turns the AI off; `F2` panel: spawn 100 Bombers for the Enemy, then 50 Mobile AA for the Player; verify targeting restrictions; spawn 1 000 Tanks for each side and observe FPS in `F1`.
6. Switch to the 10×10 map, zoom out to the whole map, send 200 ground units from one end to the other around the lakes.
7. Run the benchmark.
8. `F8` hides all UI, `F12` takes a screenshot.
