# car-game PLAN

Status: **APPROVED with changes, 2026-11-27.** Phase 1: **signed off 2026-11-27.** Phase 2: first slice (peaceful drive) built and released as 0.2.0; row traffic and menus in 0.3.0. All planned game modes released by 0.7.0 and playtested; sound in 0.8.0. Resume at "Next session" below. Visual reference: [VISUAL_TARGET.md](VISUAL_TARGET.md).

## 0. Machine report

| Item | Found | Verdict |
|---|---|---|
| OS | Fedora 45 Workstation, kernel 7.3.4, X11 + i3 | OK |
| CPU / RAM | Ryzen 7 7700X (16 threads) / 30 GiB + 31 GiB swap | OK |
| GPU | RX 9070 XT 16 GB, `amdgpu`, Mesa 26.2.7 | OK |
| Vulkan | RADV, device API 1.4.354. Loader warns RADV is "not a conformant implementation" for this setup | OK, watch for driver bugs |
| Display | 3840x2160 @ 180 Hz (primary) | Sets the PC target |
| Unity Hub | 4.0.2 | OK |
| Unity Editor | 6000.0.85f1 (Android, SDK/NDK r27c, JDK 17, Linux IL2CPP) | **Chosen.** Past standard support since 2026-10-16 |
| Blender | 5.3.0 (Fedora RPM), Python 3.15.2, numpy 2.5.5, FBX + glTF export | Works with workaround below |
| Android | Unity bundles platforms 34–37.0 and build-tools 36; earlier Unity APKs exist on disk. System adb 37.0.0 | OK, use Unity's bundled SDK |
| Phone | Samsung Galaxy S23 Ultra (SM-S918W), Android 17. Visible to adb | OK. Install with `adb install --user 0` |
| Disk | `/` 549 GB free (NVMe); `/mnt/nvmewd` 1.1 TB free | OK |
| Tools present | git 2.56.1, git-lfs 3.7.1, ffmpeg, sox, MangoHud | OK |
| Tools missing | Optional: Audacity, RenderDoc, nvtop, scrcpy | Ask before installing |

### Headless Blender (tested with the default cube at 256 px)

| Command | Result |
|---|---|
| `blender -b` + EEVEE, default backend | **Segfault** in `libSPIRV-Tools-opt` during shader compile |
| `--gpu-backend vulkan` + EEVEE | **Segfault**, same place |
| `--gpu-backend opengl` + EEVEE | Renders, with and without a display |
| Cycles, CPU | Renders |
| Cycles GPU device query | **Segfault** in `hipGetDeviceCount` (HIP works from plain Python) |

Standard invocation: `blender -b --factory-startup --gpu-backend opengl --python-exit-code 1 -P script.py -- args`.
Fallback if a real car scene still crashes: official blender.org build (ask first).

## 1. Goal, non-goals, rendering decisions

**Goal:** a personal traffic-dodging arcade racer. Night, wet-looking road, hot lamp glow, high speed. Chase camera (Traffic Racer style) and cockpit camera, both from the start. One Unity URP project, builds for Linux PC and a Galaxy S23 Ultra. Score runs first.

**Non-goals**
- No store publishing. **Changed 2026-11-27:** releases go to our own F-Droid repo (fdroid.tonycad.com) when asked, replacing the earlier "never publish" rule. Raise `ProjectSetup.Version` and `VersionCode`, build, copy `Builds/CarZoom.apk` to `~/APKs/`, run `~/fdroid/release.sh`. Never ship third-party audio or models.
- No HDRP, no sim physics, no rain particles, no multiplayer, no open world.
- No real car models in the test car; no downloaded car models.
- No traffic interiors: traffic is exterior only and low detail.
- No sunset until it is designed together, after night works.
- No real-time ray tracing, on either platform.
- No showroom-quality close-ups.

**Visual reference:** [VISUAL_TARGET.md](VISUAL_TARGET.md). Anything it tags **[unsure]** is unconfirmed and is not built.

**Look**
- Night is the baseline.
- Grades are selectable presets (colour lookup LUT + vignette + interior accent colour). **Chosen 2026-11-27: A**, the default; B and C stay selectable:
  - A: warm yellow + magenta
  - B: dark wet brown
  - C: teal-green with only red saturated

**Rendering decisions**
- Lamps and tail lamps: emissive materials + bloom; additive glow quads for halos, headlight pools and tail spill.
- Baked lighting. **No real-time lights per car.**
- Wet gloss: smoothness + fresnel on both devices. PC adds the planar road reflection (earlier decision); phone adds streak quads.
- Screen-space reflections: **verified absent.** The installed URP 17.0.4 (Unity 6000.0.85f1) has no SSR code or renderer feature. An optional PC tier would need a custom or open-source effect. Unity [aims to ship SSR in 6.7](https://discussions.unity.com/t/preview-of-screen-space-reflections-for-urp/1721494).
- Mirrors: live render textures. Phone 128–256 px at 15–30 fps; full quality on PC.
- Motion smear: real motion blur on PC only; edge-only or velocity-stretched effects on the phone.
- HDRP is in maintenance mode ([maintained, no new features planned](https://discussions.unity.com/t/render-pipelines-strategy-for-2026/1710004)) and Unity is moving toward URP as the single pipeline.
- Revisit real-time ray tracing only if URP gets official support.

**Unity version:** 6000.0.85f1. Do not install 6.3. [6.0 LTS standard support ended in October 2026](https://unity.com/releases/unity-6/support); accepted for a personal project.

## 2. Plausibility meter

Percentage = chance of meeting the stated bar with this plan. Revised for two cameras and a hero interior.

| Area | Bar | Was | Now | Reason for change |
|---|---|---|---|---|
| Gameplay core | Fun, stable lane-dodging with score, in both cameras | 95 | 90 | A second camera needs its own speed cues, steering feel and blind-spot tuning |
| Night look, PC | Reads close to the visual target. Not parity with modded Assetto Corsa | 70 | 75 | Night only, and the target rests on emissive, bloom and grading, which URP does well |
| Same look, Android | Side by side, hard to tell apart | 40 | 45 | One emissive, glow and LUT path serves both devices; mirrors and reflections still trail |
| Procedural car exterior | Believable, attractive original car in motion (traffic alone about 80) | 55 | 55 | Unchanged: scope does not touch it, and night renders are not yet signed off |
| Hero cockpit | Convincing from the driver's eye at night | — | 40 | New: always on screen at arm's length; scripts give clean shapes, not material detail |
| Showroom close-ups | Holds up filling a 4K screen | 10 | 10 | Unchanged: the cockpit has its own row |
| Engine sound | Convincing loops from a clean source | 60 | 60 | Unchanged: not affected |
| Android performance | 60 fps held for 10 minutes, both cameras | 85 | 75 | Interior near the camera, three mirror renders, wider view and glow overdraw (120 fps stretch: 45 → 30) |

## 3. Phases

Each phase ends with your sign-off. A failed criterion blocks the next phase.

### Phase 1: test car, interior and both cameras

Target: an original compact sport sedan, not any real model. The parameter file is the source of truth for dimensions and profiles.

**Setup (first step, not a gate)**
- [x] git-lfs installed (no commits made yet)
- [x] `git init` in `car-game/`, Unity `.gitignore`, LFS patterns for `.fbx .blend .png .wav .exr`
- [x] Create URP project on 6000.0.85f1 with `PC` and `Mobile` quality levels
- [x] Editor opens a URP scene on Vulkan (25 s, 2466 updates, no crash). No soak test
- [x] Axis test, run on the car itself on every render: scale 1, +Z forward, zero rotations, wheel pivots, readable plate text
- [x] Script that renders a Unity scene to PNG from the command line (`tools/run.py`)
- [x] When the phone is plugged in: adb sees it, record details, build and install a test APK (`PhoneBuild`, output in `Builds/`)

**Car and scene**
- [x] Generator: parameter file → body shell, wheel arches, 4 wheels with tires, windows, tail and head lamp shapes, flat underside
- [x] `surfcheck.py` with a self-test (clean shape passes, deliberately dented shape fails)
- [x] FBX + metadata export; Unity import builds the prefab (command-line path tested; in-editor auto-build untested)
- [x] Hero interior module: dash, steering wheel, digital cluster, inner roof, pillars and doors, three mirrors
- [x] Camera rig: chase and cockpit
- [x] Mirror rig with per-device resolution and update rate
- [x] Night scene matching the visual target: emissive + bloom, glow quads, baked lamp light, no real-time lights
- [x] Grade presets A, B, C
- [x] Iterate: generate → surfcheck → render → review → fix. Log each round in `renders/iterNN/`

**Progress 2026-11-27:** 10 logged review rounds of 25 (about 18 passes changed geometry). Automated checks pass; Play mode runs both cameras, all grades and both mirror sizes without errors. Still to do: your sign-off.

**Added 2026-11-27 (iter12):**
- 10 s passing-lights clip, both cameras (`Clip`, `renders/iter12/clip/`). It re-bakes the reflection probe at the car every frame. The game itself still uses one fixed probe; moving paint reflections in game are the Phase 2 passing-light shader.
- Phone tier: streak quads, Mobile quality level (it was missing), touch controls (left half: camera, right half: look), frame rate readout.
- Phone check on the S23 Ultra, about 1 minute per camera: chase and cockpit both 60.0 fps, 1% low 59.3 or better after startup. APK 37 MB, memory about 480 MB. Not a 10 minute thermal test.
- Fixed: stray road lines at the lane-dash repeat.
- Play mode check passes (run on iter12).

**Review 2026-11-27:** car scored 5/5 (one overall score). Defect found in the iter12 clip: lights flickering on the road. Fixed in iter13, **awaiting your check**:
- Cause: fine road ripple fixed to the road changed completely between frames at 128 km/h; small bright reflections also blinked.
- Fix: `_RoadTravel` (metres per frame) draws road detail out along the road and lengthens and softens the planar streak. 0 leaves stills as they were apart from a few more reflection samples. **Phase 2 must set it from the car's speed.**
- Measured on the clips, share of road pixels jumping between frames: chase 3.8% to 2.7%, cockpit 0.60% to 0.39%. Part of the rest is real motion.

**iter13 rejected 2026-11-27** (still flickered: street lamps blinking on the road while driving). **iter14 accepted as satisfactory:**
- Cause: each lamp's reflection crossed the near road as a separate blob, and the baked lamp pools pulsed road and barriers, both about 2.5 times a second.
- Fix, only while `_RoadTravel` is above 0: lamp heads and halos leave the planar reflection (layer `Lamps`), the road shader draws one steady ribbon per lamp row, and the baked pools are evened out by 85% (`RoadLightAverage`).
- Brightness swing per passing lamp, chase clip: left barrier 127% to 17%, near road 91% to 46%. Cockpit left barrier 111% to 15%.
- Trade-off: little sense of passing lamps on the road; the ribbons are a stylised effect.

**After iter14, 2026-11-27** (committed before it had been run in Unity; playtested afterwards, see below):
- Reported: brake lights of the cars further ahead and to the left strobe on the road.
- Likely cause: a thin tail lamp in the single-sample, half-resolution planar reflection flashes as it crosses pixel rows, and it can slip between the vertical blur samples.
- Fix: the planar reflection is drawn with 4 samples per pixel, then resolved; at speed it is read at a mip level at least as coarse as the sample spacing.
- Driving preview (`DriveLoop`): in Play mode cars drive on a 420 m looping road, **Space** pauses, **C** camera, **G** look. Added when the night scene starts; the saved scene is unchanged. No steering, collision or score: not Phase 2.
- Preview limits: paint reflections stay fixed (the per-frame probe exists only in `Clip`); traffic reappears 270 m ahead after dropping 150 m behind, which may show as a pop; extra reflection and scenery cost not measured.
- Phone APK is still the iter12 build: no driving preview or these fixes until rebuilt.

**Signed off 2026-11-27:** "I checked it and it's good. Approved." This covers the render set and the remaining slight light flashing.

### Peaceful drive, 2026-11-27 (version 0.2.0)

Asked for: a drivable car and traffic AI in a peaceful mode first: no death, score or crash; bump and keep going.

- Scene `Drive_Night` (the night scene plus the game; the render pipeline rebuilds it). The driving preview (`DriveLoop`) is gone.
- Logic is plain code in road space (`Scripts/Core`, `Vehicle`, `Traffic`), 120 Hz steps, drawn interpolated.
- Player: 0-100 km/h in 4.3 s, top 252 km/h. Traffic: 20 cars on both devices (fewer than the 30 PC planned), lanes at 108 / 90 / 74 km/h, keep distance, indicate, change lanes, move aside after a bump.
- Controls: WASD or arrows, C camera, G look, Space pause; gamepad; touch buttons on the phone.
- The road shaders stay at their moving look at every speed, so nothing switches or jumps where the scenery repeats.
- Checks: `SimCheck` (headless logic, all pass), `DriveCheck -phone` and without (batch mode play, all pass), render pipeline (all pass, iter15).
- **All testing runs headless. Do not open editor or game windows on the desktop without asking.**
- **Not measured on the phone** (none connected): frame rate, thermals, real touch feel. A Linux build of the phone tier held 60 fps on the PC's graphics card, which says little about the phone.
- Missing from Phase 2: sound, score, crash, traffic variants (traffic is repainted copies of the hero car, same plate), motion blur, 10 minute sessions.

### Phone playtest, 2026-11-27 (0.2.0)

- Verdict: "really good".
- Problem: three cars side by side with little room around them. **It must always be possible to weave through.**
- Why it can happen now: `TrafficAI.OpenWalls` only reacts after three cars are already level, `Closes` only blocks lane changes (not drifting level through lane speed differences), and `SimCheck` still passes with the road closed for up to 8 s weaving or 12 s cruising.
- Asked for: 3 car models in total, and traffic control that is dense but always leaves a gap (below).

### Traffic control: dense, always a way through

Checker and baseline built 2026-11-28, then the controller (row traffic, below). The controller passed a PC playtest (2026-11-29) and does not fully meet the pass mark.

**Rule:** at any moment there is a route through the traffic ahead that the player can actually drive. A momentary gap that cannot be reached does not count.

**Build order**
1. Checker (headless, in `SimCheck`): from the player's position, speed and steering limits, search forward in time for a route through the predicted traffic. It must catch three abreast and staggered (diagonal) walls. Self-test: planted walls fail, planted gaps pass.
2. Measure today's traffic with it: share of time with no route, longest such spell, cars within 200 m ahead. This is the baseline.
3. Controller: prevent walls before they form, instead of breaking them up afterwards. Candidate: keep a route reserved ahead of the player; cars adjust speed or hold a lane change so they never fill it. The route may move between lanes, so it still takes weaving.
4. Raise density while the checker stays clean. Placement and recycling (`DriveWorld`) follow the same rule.
5. Playtest on the phone; tune gap size and density.

**Limits**
- Traffic corrections must look like normal driving: no teleporting, sudden braking or jumps in view.
- A bump may disturb the guarantee; a route must be back within 2 s (proposed).
- Denser traffic may need more than 20 cars: measure the phone frame rate before raising the count.

**Pass (proposed numbers)**
- 1000 seeded drives, outside the 2 s after a bump: road check never closed for cruising, weaving, random and checker-following drivers; the checker-following driver always has a route from its position (revised 2026-11-28).
- At least 1.5 times today's cars within 200 m ahead.
- Playtest: always weavable, and it still feels dense.

**Decided 2026-11-28:** no braking needed up to 150 km/h, braking (down to 150) allowed above that.

### Route checker and baseline, 2026-11-28

Build order steps 1 and 2. The traffic AI is unchanged.

- Code: `Editor/RouteCheck.cs` (checker), `Editor/TrafficMeasure.cs` (self-test, drivers, measurement). `PlayerCar` now exposes its handling formulas so the checker uses the same ones.
- Run: `tools/routes.py` (self-test and 40 drives per driver), `--selftest`, `--seeds N`. It uses the editor's compiler and .NET runtime without starting the editor. `SimCheck` runs the self-test too; all its checks passed in headless Unity.
- Method: predict traffic 7 s ahead, then search steering and pedals every 0.2 s with 0.25 m side and 0.5 m end margins.
- Choices made while building, open to change:
  - The gap between an outer-lane car and the barrier (about 0.8 m to spare) does not count as a way through. Without this, three abreast passed.
  - A route must reach 130 km/h in good time, so queueing behind a wall counts as no route.
  - Lifting off the throttle is not a choice below 150 km/h: the search holds speed or accelerates.
- Two measures: **from player** (the player's actual position and speed, 0.2 s reaction) and **road** (a driver at 130–150 km/h starting 25 m behind the player, any lane: judges the traffic, not the driving).
- A finer search (about 7 times the states) agreed with an earlier, slightly coarser setting on 239 of 240 checks.

Baseline: 40 drives of 120 s per driver, judged every 0.5 s, leaving out 2 s after a bump.

| Driver | Judged | No route from player | Longest | Road closed | Longest | Drives with road closed | Cars within 200 m | Bumps/min | km/h |
|---|---|---|---|---|---|---|---|---|---|
| Cruising | 87% | 13.7% | 40.5 s | 5.8% | 7.5 s | 38/40 | 7.08 | 3.1 | 100 |
| Weaving | 83% | 14.8% | 6.0 s | 8.0% | 5.0 s | 39/40 | 7.74 | 5.0 | 143 |
| Random | 56% | 23.5% | 6.0 s | 4.5% | 3.0 s | 38/40 | 6.05 | 17.3 | 62 |
| Following the checker | 97% | 9.9% | 5.5 s | 4.9% | 7.0 s | 37/40 | 7.50 | 0.6 | 128 |

- The search hit its size limit 191 times (roughly 0.3% of checks); those count as no route.
- The 40.5 s stretch (seed 37) is the cruising driver pushing against the bumper of the car ahead while the road check says open. "From player" includes such self-made traps.
- Not yet separated for the checker-following driver: traffic closing in, the 7 s horizon, and lane changes the prediction does not foresee.

**Decided 2026-11-28:** the pass mark is the road check clean for all drivers, and from-player clean for the checker-following driver. A driver who never steers traps themselves, so from-player is not required of the others.

### Row traffic (controller), 2026-11-28

Build order steps 3 and 4. `ef21517` is the version before it.

**PC playtest 2026-11-29:** "more drivable, and I like it". The two items under "To decide" are still open.

**How it works**
- Traffic travels in rows of one or two cars, so every row leaves a lane free (`TrafficRow`).
- Rows keep 23 m plus 4 m per lane to be crossed between their free lanes, plus up to 4 m.
- All rows move at about 90 km/h. **The separate lane speeds (108 / 90 / 74 km/h) are gone.** Movement within the traffic comes from lone cars changing lane and rows closing and opening.
- A car pushed or bumped out of its row gets out of the way, returns, or joins a nearer row. A row waits only 1 s for a stuck car.
- Drivers hold a voluntary lane change while the player is closing on them.
- Still 20 cars. Density comes from a shorter stretch: rows recycle 50 m behind (was 140) and appear from about 260 m ahead (was 320).
- `OpenWalls` and the old three-abreast rule are removed. Light touches no longer cancel a lane change.

**Result:** 1000 drives of 120 s per driver (`tools/routes.py --seeds 1000`)

| Driver | Judged | No route from player | Longest | Road closed | Longest | Drives with road closed | Cars within 200 m | Bumps/min | km/h |
|---|---|---|---|---|---|---|---|---|---|
| Cruising | 92% | 3.7% | 2.0 s | 0.0% | 0.5 s | 21/1000 | 11.89 | 1.9 | 101 |
| Weaving | 97% | 2.1% | 2.5 s | 0.0% | 1.5 s | 46/1000 | 11.94 | 0.9 | 103 |
| Random | 56% | 23.2% | 12.5 s | 1.5% | 20.5 s | 326/1000 | 7.43 | 17.6 | 63 |
| Following the checker | 100% | 0.3% | 1.5 s | 0.0% | 0.5 s | 1/1000 | 11.82 | 0.0 | 131 |

- **Pass mark not fully met:** a few road closures remain for every driver, and the checker-following driver is without a route 0.3% of the time.
- Random driver closures (40 drives): 83 of 110 while under 60 km/h, 26 more within 10 s after, 1 otherwise. It spends little time above that. A stopped car across two lanes jams the traffic behind it.
- Checker-following misses (40 drives): 28 of 32 have a route if the 0.2 s reaction time is removed.
- The search hit its size limit 481 times; those count as no route.
- Density: 1.5 times the weaving baseline (7.74) at speed. The slower random driver sees 7.4 (was 6.05).
- Undisturbed cars braking harder than 4.5 m/s² (40 drives): rarer for cruising, weaving and checker-following drivers (under 0.3% of the time), more frequent for random (2.2%, was 0.7%).
- `DriveCheck` (PC and phone tier) passes. `SimCheck` fails one check: **a weaving driver gets through** averages 105 km/h against a required 130 (was 144). The simple weaving driver struggles with rows. The checker-following driver, set to aim for 150 km/h, averaged 154 over 20 drives with road closed 0.1%.
- The follower now plans with extra clearance when it can.

**To decide**
1. Excuse the road check while the player is under 60 km/h (and 10 s after)?
2. Replace the 130 km/h weaving check's driver with the checker-following one, or keep it and improve the simple driver?

### Start screen and pause menu, 2026-11-29 (version 0.3.0)

Asked for: a start menu with play and quit, in the style of My City's. **Released to F-Droid 2026-11-29** (versionCode 3).

- Start screen (`UI/GameMenu`): CARZOOM, **PLAY**, **QUIT** on a panel to the left. Behind it the car drives itself (`Core/TitleDriver`) while the camera circles it, then swings into the chase view on PLAY.
- Pause menu: **RESUME**, **MAIN MENU**, **QUIT GAME** (PC only). Esc, Space, gamepad Start, Android back, or the new `II` touch button. Replaces the old "Paused" text.
- No settings page. No sunset scene: the backdrop is the night road.
- Phone tier: tail-lamp road streaks now show only from behind a car (they showed in front of cars on the start screen).
- Checks: `DriveCheck` (PC and phone tier) now covers the start screen and both menus, and passes. Menus and QUIT were also tried in the Linux build on a private headless display (weston + Xwayland). Touch on a real phone is untried.
- `TitleDriver`: no bumps in 500 simulated 5-minute drives. After a rough drive, going back to the main menu can bump a car in the first 10 s, and 9 of 500 settled at 54 km/h.
- `SimCheck` still fails **a weaving driver gets through** (see "Row traffic").

### Crash counter (planned 2026-11-29, not built)

Asked for: count every time the player hits a car.

- Counts: contact between the player's car and a traffic car. One contact counts once, however long the cars stay touching.
- Does not count: barriers, traffic hitting traffic, and the self-driving car on the start screen.
- `DriveWorld.hits` cannot be used as it is: it includes hard barrier hits and skips touches under 1.5 m/s or soon after the last one (`Collisions`). The counter needs its own count.
- To decide when building: where the number shows, and when it resets.

### Game modes (mode screen released in 0.4.0, 2026-11-29, versionCode 4)

Asked for: the current mode is a finished game in its own right; make the main menu offer modes, and add new ones as they come up.

- **PLAY** on the start screen opens **CHOOSE A MODE**; picking a mode starts it. BACK, Esc, gamepad B or Android back returns. The car keeps driving itself behind both screens.
- The current peaceful drive is **ARCADE**. Only built modes are listed.
- Code: `Core/GameMode` holds the list (name and one line of description); `DrivingGame.Mode` is the one being played.
- Checks: `DriveCheck` (PC and phone tier) passes with the new screen. Mode screen looked at in the Linux build at 1080p; clicks and touch on a real device are untried.

**Planned modes** (rules are proposals, to settle before each is built)

| Mode | Goal | Ends | Score | To decide |
|---|---|---|---|---|
| Time attack (built) | Cover 3 km as fast as possible | At the finish | Time | Nothing; see "Time attack" |
| No collisions (built) | Get as far as possible without touching anything | First touch | Distance | Rules chosen while building; see "No collisions and Survival" |
| Survival (built) | Get as far as possible while it gets harder | Third hit | Distance | Rules chosen while building; see "No collisions and Survival" |
| Close calls (built; suggested by Claude) | Pass cars closely at speed; a chain raises a multiplier, a touch breaks it | 2 minute clock | Points | Rules chosen while building; see "Close calls" |

**Shared work, built with the first mode that needs it**
- Built with Time attack: a fresh run when the mode is picked (Arcade carries on from the start screen's drive), clock and distance on screen, a results screen with RETRY and MAIN MENU, a saved best time.
- Built with these two modes: whether the player is touching anything (`DriveWorld.touched`), and Survival's count of hits. The "Crash counter" for Arcade is still not built.
- The route through traffic is only guaranteed as measured in "Row traffic"; check it again for any mode that ends on a hit or raises speed or density.

### No collisions and Survival (released in 0.6.0, 2026-11-29, versionCode 6)

Asked for: the next two modes.

Rules chosen by Claude while building, all open to change:
- **Both:** a fresh road, a 3 s countdown, cars and barriers both count, and the car is held to a least speed: braking stops there, and below it the car speeds up by itself. Without that a player could sit behind the 90 km/h traffic for ever.
- **No collisions:** least speed 130 km/h. The first touch ends the run.
- **Survival:** the third hit ends the run. Least speed 110 km/h, rising evenly to 180 km/h over 3 minutes. Nothing counts for 2 s after a hit, and one long touch counts once. Traffic itself does not change.
- Score is the distance after the countdown; the best of each is saved and shown on the mode screen.

Bot drives (60 seeds, up to 240 s, not kept in the repository):

| Driver | No collisions | Survival |
|---|---|---|
| Route planner | never crashed | median 209 s, 11 of 60 still going at 240 s |
| Simple weaving driver | median 13 s | median 34 s |

- Code: `Core/Run` (countdown and what every scored run shares), `Core/NoCollisions`, `Core/Survival`, `Core/Record` (saved bests), `PlayerCar.least`.
- Checks: `DriveCheck` (PC and phone tier) covers the least speed, both kinds of touch, Survival's three hits and both endings. Screens looked at in a Linux build. Neither mode has been played by hand.
- The shared collision size (see "Three car models") now matters more: a touch can end a run with about 14 cm of air at the end of a hatchback.

### Time attack (released in 0.5.0, 2026-11-29)

Asked for: build it, at the proposed 3 km.

- Picking TIME ATTACK starts on a fresh road. The car drives itself through a 3 s countdown (a rolling start), then the clock runs for 3 km. A bump costs only the speed it takes.
- On screen: time, distance left, countdown and GO. Pause stops the clock and adds RETRY.
- Finish: the road stands still behind FINISHED, the time and the best time, with RETRY and MAIN MENU. These ignore input for 0.6 s.
- The best time is saved on the device and shown on the mode screen.
- Traffic is different every run, so times depend partly on luck.
- Flat out on an empty road the 3 km takes about 48 s (calculated).
- Code: `Core/TimeAttack` (rules and best time), driven by `DrivingGame`.
- Checks: `DriveCheck` (PC and phone tier) covers countdown, clock, pause, retry, both results and the way out, jumping the car to just short of the line. Screens looked at in the Linux build.

### Brake lights (released in 0.5.0, 2026-11-29)

- The player's tail lamps, halos and their light on the road are low while driving and bright while braking (`Rendering/BrakeLights`). Driving brightness is lower than before.
- Dark when the car drives itself (start screen, countdown): it dabs the pedal several times a second.
- Traffic lamps do not change.

### Sideways stick for touch steering (released in 0.5.0, 2026-11-29, versionCode 5)

Asked for: a sensitive steering control like a joystick, sideways only, taken hold of anywhere in the bottom left corner and measured from where the thumb comes down.

- Replaces the two steering buttons. Keyboard and gamepad are unchanged.
- The corner is the left 40% of the width and the bottom 60% of the height. A thumb that comes down there steers, wherever it slides afterwards; one that comes in from outside does not.
- Where the thumb comes down is straight ahead. Full lock is a slide of 14% of the screen height (about 1 cm on the S23 Ultra); the first 6% of that does nothing. Both are constants in `UI/DriveHud`.
- A faint track and knob show the resting place, and move under the thumb.
- Checks: `DriveCheck -phone` covers taps, part and full slides, release, a finger from outside, and sliding with gas and brake.

### Three car models (released in 0.4.0, 2026-11-29)

Asked for: two more models, a low-height van and a hatchback.

| Model | Length x width x height | Tail lamps | Triangles LOD0 / 1 / 2 |
|---|---|---|---|
| Sedan (player and traffic) | 4.55 x 1.82 x 1.42 m | Full-width bar | 98k / 48k / 19k |
| Hatchback | 4.30 x 1.80 x 1.50 m | L-shaped corner lamps | 71k / 32k / 18k |
| Low-roof van | 4.58 x 1.86 x 1.84 m | Tall vertical lamps, window in the tailgate | 85k / 36k / 20k |

- Traffic takes the three in turn: 7 vans, 7 hatchbacks and 6 sedans among the 20 cars. Traffic cars have no interior.
- One parameter file per car in `tools/blender/params/`. Positions that were fixed in the code for the sedan (lamps, end regions, shut lines, mirrors, plate, exhausts, indicators) now come from that file. The sedan's vertex hash is unchanged by the move.
- New in the generator: `refine` adds section rows to a tall segment (the van's windows), and a side window may have several pillars.
- `tools/run.py` generates and checks every car, then renders them all (`renders/iter16`). All checks pass, including surfcheck for each car. `DriveCheck` (PC and phone tier) passes.
- **All three share one collision box** (4.58 x 1.86 m, `RoadModel`). Bumping the hatchback end to end leaves about 14 cm of air at each end.
- **Over the traffic triangle budgets** in section 5, as the sedan already was. Phone frame rate not measured.
- Playtested on the phone 2026-11-29: "Everything's good."

### Close calls (released in 0.7.0, 2026-11-29, versionCode 7)

Asked for: build it. The numbers below were chosen while building and passed a playtest.

- A countdown, then 2 minutes. A pass counts when the player gets clear of a car it came up behind, at 120 km/h or more.
- Gap between the two cars' sides at its narrowest: under 1 m is CLOSE (100 points), under 0.45 m VERY CLOSE (250). Cars each in the middle of neighbouring lanes are 1.74 m apart, so a call takes steering toward the car.
- Each call in a chain multiplies by one more, up to 5. The chain ends after 5 s without a call, or at any touch of a car or barrier. A car just touched does not count until it has got ahead again.
- No forced speed. Best score saved; a run without points never counts as a best.
- Long score messages are drawn small under the run's figures, clear of the road.
- Bot drivers, 60 drives each: the route planner passes a median 80 cars in 2 minutes, 2.1 s apart (90% within 2.8 s), 3% of them within 1 m. It does not aim for close passes, so its scores say little (median 200).
- Code: `Core/CloseCalls`.
- Checks: `DriveCheck` (PC and phone tier) covers far, close, very close and slow passes, the chain lapsing and breaking, a touched car, both results. Screens looked at in a phone-shaped Linux build.
- Playtested 2026-11-29: "it passes".

### Playtest of 0.6.0 (2026-11-29)

All 15 checks on the CarZoom Playtest checklist ticked: stick steering (including the left edge), brake lights, Time attack, No collisions, Survival, road lights and frame rate. Two had notes:
- Road lights above 128 km/h: "its alright for a home game".
- Phone frame rate: "i think this is good" (no figures recorded).

### Next session
1. Settle the two traffic decisions above.
2. Engine audio (section 10).
3. Optional: darken look A toward the reference.
4. Crash counter (above).

Known limits:
- Command-line renders before iter07 (including the iter05 set) had no post processing: a bug, now fixed and checked.
- Surfcheck cuts across the car only, so lengthwise reflection wobble passes; wheel-arch zones, shoulder line and roof edge are exempt as declared features. It does not check the interior.
- Exposure: reference frames are 60–70% under 5% brightness. Measured (chase / cockpit): neutral 28 / 26, A 43 / 53, B 62 / 71, C 54 / 68.
- Cockpit field of view (72° vertical) is our own setting, chosen to fit both side mirrors.
- Not built from the reference: [unsure] items; also glass droplets, wipers, double yellow line, letterbox, trees, flyovers, pylons, tunnel, motion smear (Phase 2).
- Traffic repeats three models in four colours; copies of a model share its number plate.

**Sign-off checkpoint:** stop after the first test car renders at night in both camera views and wait for you.

**Automated pass (all):**
- One command runs generate to Unity renders, exit 0, under 10 minutes.
- Two runs from the same parameters give identical vertex hashes.
- Dimensions within 1% of the parameter targets; wheel pivots within 1 mm of hub centers.
- 0 non-manifold edges outside declared openings, 0 zero-area faces, 0 flipped normals, 0 n-gons on paint.
- Left/right mirror error ≤ 0.1 mm.
- Paint surfaces: adjacent-face angle ≤ 12° except on declared creases.
- Section curves every 100 mm: no curvature sign change or spike outside declared features. Thresholds are calibrated in the self-test, then frozen.
- Side, rear and top silhouettes: key points within 2% of car length against the declared profile curves.
- Triangles within section 5 budget. Unity import: 0 errors.
- Cockpit framing: rear-view mirror, both side mirrors and the cluster are inside the 16:9 frame.
- No real-time lights in the car prefab or scene. An identity LUT leaves the image unchanged, and each grade changes it.
- Each mirror and the cluster is drawn and at least 80% unobstructed from the driver's eye.
- Play mode check (`PlayModeCheck`) runs without errors.

**Render set (night, in Unity):** chase and cockpit views, each neutral and with grades A, B, C; 8 exterior angles; zebra-stripe renders; a 10 s clip with lights passing over the paint. Blender renders are for quick geometry checks only and do not count.

**Your pass (all):**
- From rear 3/4 and side it reads as a believable modern sedan, not a placeholder.
- Scores out of 5: silhouette ≥ 4, reflections ≥ 4, tail lamps ≥ 3, wheels/stance ≥ 3, paint ≥ 3, cockpit ≥ 3.
- Mirrors show the scene behind, left on the left.
- Zebra stripes flow without kinks or ripples except at designed creases.
- No visible defect in the 10 s clip, in either camera.

**Phone check (recorded, not judged on looks):** turntable APK holds 60 fps in both cameras.

**Stop rule:** after 25 logged iterations without passing, stop and choose: (a) hand-shape the control cage in Blender and keep scripts for everything else, (b) accept a lower bar, or (c) revisit "no downloaded models".

### Phase 2: vertical slice

- [x] Straight 3–4 lane road, looping, one environment, night
- [x] Player car: accelerate, brake, steer; chase and cockpit cameras with speed FOV; live cluster and steering wheel
- [ ] Motion smear on passing traffic and near roadside (motion blur PC; edge or stretched effect phone)
- [x] 3 car models in total: the current sedan plus 2 new ones, made **from parameter files only**, with LODs, used as traffic (see "Three car models"; your sign-off pending)
- [ ] Traffic control: dense, always a drivable route (see "Traffic control" above)
- [ ] Pooled traffic, crash detection, near-miss detection
- [ ] Score (distance × speed multiplier + near miss), local best, restart
- [ ] Road reflections on both tiers, bloom, tonemapping
- [ ] Engine audio: first RPM-blended loops (section 10)
- [x] Controls: keyboard/gamepad on PC; touch (tilt optional) on phone (gamepad and real touch not yet tried by hand)

**Pass (all):**
- 10 minute session on each device: 0 crashes, 0 exceptions. Frame rate targets apply in both cameras.
- PC: 4K output, average ≥ 120 fps, 1% low ≥ 100 fps.
- Phone: ≥ 60 fps average, 1% low ≥ 50 fps, no sustained drop in minute 10.
- Automated test over 1000 seeded runs: a drivable route always exists (details in "Traffic control" above).
- No tunneling through traffic at 300 km/h at 30, 60 and 180 fps.
- No visible road or traffic pop-in at top speed.
- Retry after a crash takes under 2 s.
- You want to do another run.

### Phase 3: arcade polish and variety

- [ ] Optional PC tier: screen-space reflections (custom or open-source renderer feature; check licence)
- [ ] Traffic color variation (stays at 3 car models; replaces the earlier 8+ vehicles with van and truck)
- [ ] Traffic lane changes with indicators
- [ ] Near-miss combo, optional boost, camera shake, speed lines, crash sequence
- [x] Wind, tire, pass-by, crash and UI sounds; shift sounds (made up in code, as in Short Drive, so no third-party audio; by ear on the phone still to do)
- [ ] 2+ road environments
- [ ] Sunset variant, designed together before building

**Pass:** Phase 2 performance still holds; every vehicle passes surfcheck and budgets; SSR stays only if it holds the PC target and you prefer it in a side-by-side.

### Phase 4: upgrades and garage

- [ ] Currency from score; upgrades (power, handling, brakes)
- [ ] Garage scene: car select, paint, wheels (mid-distance camera, not close-up)
- [ ] Versioned save file with backup

**Pass:** purchases survive restart and app update; corrupted save falls back to backup; upgrades measurably change 0–100 time, lane-change time and braking distance.

### Phase 5: content and optimization

- [ ] More player cars and environments
- [ ] Profiling pass, shader variant stripping, memory trim, load time

**Pass:** all section 5 budgets met on both devices; 30 minute phone soak without crash or memory growth; load to driving ≤ 8 s.

## 4. Architecture

### Layout

```
car-game/
  PLAN.md
  CarGame/                  Unity project
    Assets/_Game/
      Scripts/{Core,Vehicle,Traffic,Road,Score,Audio,UI,Rendering,Save}
      Editor/               importers, batch renders, build scripts
      Art/{Cars/Generated,Road,Env,Materials,Shaders}
      Audio/  Prefabs/  Data/ (ScriptableObjects)
      Settings/{URP_PC,URP_Mobile}
      Scenes/{Boot,Run,Turntable,Garage}
      Tests/{EditMode,PlayMode}
  tools/blender/            cargen/ (modules), params/*.json, surfcheck.py
  tools/audio/              slice, RPM detect, loop builder
  reference/                mood shots and audio sources, gitignored
  renders/                  gitignored
  Builds/                   gitignored
```

Assembly definitions: `Game.Runtime`, `Game.Editor`, `Game.Tests`. Builds: IL2CPP; Vulkan on both; ARM64 on Android.

### Vehicle physics (arcade)

- Custom code, no WheelColliders. State is road space: distance `s`, lateral `x`, speed `v`.
- Torque curve + fake gearbox gives acceleration and RPM (RPM drives audio).
- Steering sets target lateral velocity, limited by a speed curve and smoothed.
- Body roll, pitch, yaw and wheel spin are visual only.
- Fixed 120 Hz logic with render interpolation.
- Collision: swept boxes in `(s, x)`, so no tunneling. Rigidbody only for the crash tumble.

### Traffic

- Player stays near world origin; objects render at `s - playerS`. No floating-point drift.
- Fixed pools per variant, no runtime `Instantiate`. Max active: 30 PC, 20 phone.
- Spawn 300–400 m ahead (hidden by fog), recycle 40 m behind.
- Seeded spawner and traffic control keep a drivable route open at all times (section 3, "Traffic control").
- AI: constant speed and keep-distance; lane changes in Phase 3.

### Road streaming

- 50 m chunks in a ring buffer, 10 ahead, 2 behind.
- Straight and flat in Phase 2, so one reflection plane stays valid. Curves are a later experiment.
- Barriers, poles and signs are instanced.

### Cameras and mirrors

- One camera rig, two modes. Chase: high and behind. Cockpit: driver's eye, left-hand drive. FOV is our own setting; the spec's estimate is [unsure].
- Interior meshes render only in cockpit mode. From inside, the exterior shell is back-face culled, so windows need no transparency.
- Three mirror cameras into render textures. Phone: one mirror per frame, so each updates at 20 fps.

### Lighting and reflections

| | PC | Android |
|---|---|---|
| Road lighting | Baked tiling light texture | Same |
| Real-time lights | None | None |
| Road gloss | Smoothness + fresnel + planar, half resolution | Smoothness + fresnel + probe + streak quads |
| Lamp and tail glow | Emissive + HDR bloom + glow quads | Emissive + glow quads + light bloom |
| Headlight pool, tail spill | Additive ground quads | Same |
| Car reflections | Baked probe; passing-light shader in Phase 2 | Same, smaller probe |
| Interior | Baked vertex lighting + accent colour | Same |
| Mirrors | Every frame, high resolution | 128–256 px, 15–30 fps |
| Motion | Motion blur | Edge-only or velocity-stretched |
| Grade | LUT preset + vignette | Same |

Baked lightmaps do not follow streamed chunks well, hence the tiling texture. Paint uses clear coat (URP Complex Lit or custom shader); traffic uses a cheaper variant.

### Car generator and export

- Body: cross-section loft from side, plan and section curves. Arches built into the topology, not booleaned.
- Shared modules: wheel, tire, lamps, glass. Hero only: interior and mirrors.
- Detail goes where a camera looks. Front and underside stay simple.
- Variants = new parameter file, no code change.
- Output per car: `.fbx` (LOD0–2, named material slots, custom normals) + `.json` (dimensions, anchors, triangle counts, Blender version).
- Unity `AssetPostprocessor` sets import options, maps materials by name, builds the prefab. Generated files are never hand-edited.
- Loop is sequential: one car, one change set, render, look, fix.

### Engine audio

- Engine type is a parameter: an `EngineProfile` asset holds cylinder count, idle RPM, redline, torque curve and loops. Nothing hard-codes an engine.
- Two layers (on throttle, off throttle), loops every 250–500 RPM.
- Equal-power crossfade between the two nearest loops; pitch = `rpm / loopRpm`, kept within 0.85–1.18.
- Throttle crossfades between layers.

## 5. Performance budgets

Phone: Galaxy S23 Ultra (Snapdragon 8 Gen 2, Adreno 740, 3088x1440, 120 Hz).

| Metric | PC | Phone |
|---|---|---|
| Output / target | 3840x2160, 120 fps (180 stretch) | 60 fps floor (120 stretch only) |
| Frame budget (GPU target) | 8.3 ms (≤ 7.5) | 16.7 ms (≤ 13) |
| Render scale | 0.67–1.0 with upscaler | 0.7–0.85 of native (about 1080p–1224p high) |
| Hero car tris, with interior (PC LOD0 / phone LOD1) | 150k | 60k |
| Traffic tris LOD0 / 1 / 2 | 25k / 8k / 2k | 10k / 3k / 800 |
| Visible tris | ≤ 2.0M | ≤ 350k |
| Draw calls | ≤ 1000 | ≤ 180 |
| Real-time additional lights | 0 on cars | 0 |
| Shadows | Baked + car contact blob | Same |
| Mirrors (rear / each side) | 768x192 / 512x320, every frame | 256x64 / 192x128, 15–30 fps |
| Hero textures | 2048 | 1024 |
| Traffic textures | 1024 atlas | 512 atlas |
| Road textures | 2048 | 1024 |
| Reflection probe | 512 | 128–256 |
| Compression | BC7 | ASTC 6x6 |
| Texture memory | ≤ 2 GB | ≤ 300 MB |
| App memory / package | — | ≤ 1 GB / ≤ 300 MB |
| Anti-aliasing | STP or TAA | MSAA 2x |
| Motion effects | Motion blur | Edge-only or stretched quads |

Measure with the Unity Profiler (over adb on phone) and MangoHud on PC, in development and release builds.

## 6. Risks

| Risk | Mitigation |
|---|---|
| Generated body looks lumpy or wrong | Surface checks, zebra renders, profile overlays, 25 iteration stop rule |
| Claude misjudges renders | Numeric gates first; you sign off; compare with target profiles and mood shots in every review |
| Surface check passes bad shapes or rejects good ones | Planted-defect self-test; freeze thresholds; zebra review as second check |
| Blender crashes headless | Pinned OpenGL flag; record Blender version; official build as fallback |
| `dnf upgrade` changes Blender and breaks scripts | Version in metadata, vertex-hash test; hold the package if needed |
| FBX axis, scale or normal errors | Axis test in setup and an import test |
| URP reflections disappoint | Prove road gloss and glow in the Phase 1 night scene, before any gameplay |
| Cockpit looks flat or toy-like | Judge it early at night; add normal and texture detail only where the eye lands |
| Mirrors cost too much on the phone | Round-robin updates, lower resolution, fallback: dark panel with tail-light dots |
| Unity 6000.0 past standard support: bugs stay unfixed | Pin the editor; work around; revisit the version only if blocked |
| No built-in SSR on 6000.0 (verified) | Nothing depends on it |
| Phone throttles | 10 minute thermal test from Phase 2; dynamic render scale; 60 fps cap |
| RADV / Unity Vulkan bugs | Keep a known-good driver and editor note; test builds after system updates |
| No clean engine source found | Cut loops from pulls with RPM tracking; backup: own recordings |
| Scope creep | No Phase N+1 work before Phase N passes |
| Accidental publication | APK builds to `car-game/Builds/`; copied to `~/APKs/` only when a release is asked for |
| Lost work | Git from Phase 1; copy to another drive. Remote only if you choose, and private |

## 7. Reference needs

- [x] Night look: VISUAL_TARGET.md
- [ ] Sunset references (later; none exist yet)
- [ ] One or more engine sound sources (section 10)
- [ ] Optional: road and wind noise at steady speed, horn, indicator click

## 8. Gate: no Claude Max parallel agents until

All proven, in writing, in this file:
- [ ] Phase 1 passed, including your sign-off.
- [ ] A second car made by editing parameters only passes all automated checks within 5 iterations.
- [ ] One command: generate → check → export → import → render → report, with correct exit codes.
- [ ] Surfcheck catches the planted defects.
- [ ] Shared-module interface unchanged while making the last 2 variants.
- [ ] Budgets enforced automatically.
- [ ] Isolation works: separate git worktrees and output folders; Unity renders queued (one Unity instance per project folder).
- [ ] Each agent has one car, an iteration cap (10) and a "stop and report" rule. Agents do not edit shared modules.

First parallel trial: 2 agents. Scale only if both results pass without rework.

## 9. Decisions and open items

| Decided 2026-11-27 | |
|---|---|
| Phone | Galaxy S23 Ultra; 60 fps floor, 120 stretch |
| Unity | 6000.0.85f1; no 6.3 |
| Ray tracing | Dropped; planar now, SSR optional on PC |
| Cameras | Chase and cockpit, both from the start |
| Look | Night baseline; grades A, B, C as presets, **A chosen**; sunset later |
| Lighting | Emissive, bloom, glow quads, LUT, baked; no real-time lights per car |
| Mirrors | Render textures; phone 128–256 px at 15–30 fps |
| Motion | Motion blur PC only |
| Test car | Generic original design |
| Engine sound | Clean YouTube source for personal use; own recordings as backup; engine type open |

Open: engine type, sunset design.

## 10. Engine sound guide

### Choosing a source
- One car, one engine, same microphone position throughout. Exhaust perspective preferred.
- No music, speech, crowd, wind buffeting, tire squeal or gear-change edits.
- Wanted: stationary steady-RPM holds (off-load) and slow, long dyno pulls (on-load) plus the coast-down. Dyno fan and roller noise must be low.
- Reject: audible compression or auto-gain pumping, added effects, reverb from a closed workshop, constant clipping.
- Know the cylinder count; it sets the RPM reading.
- Rights: YouTube's terms restrict downloading, and personal use does not change that. Prefer a Creative Commons upload, an uploader who offers the file, or permission. Never share the audio or push it to a public remote.

### Cutting RPM-step loops
1. Keep the original in `reference/audio/source/` with `source.txt`: link, uploader, licence, timestamps, cylinders.
2. Convert: `ffmpeg -i in.webm -vn -ac 1 -ar 48000 -c:a pcm_s24le full.wav`
3. Look for clean sections: `sox full.wav -n spectrogram -o spec.png`
4. Read RPM: for a four-stroke, `RPM = firing Hz × 120 / cylinders`.
5. Steady holds: cut 1–3 s with under 1% RPM drift. Make the length a whole number of engine cycles (one cycle = `120 / RPM` seconds).
6. Pulls: cut around each RPM step and resample by the tracked RPM to flatten the pitch.
7. Crossfade the ends 20–50 ms (equal power). Play 10 repeats: no click, no pulsing.
8. Match loudness across loops; the game sets volume by RPM and throttle.
9. Name: `off_2500.wav`, `on_2500.wav`. Aim for idle to redline every 250–500 RPM.

### Backup: record a car yourself
- Outdoors only. Parking brake on for stationary takes. Nobody stands behind a car in gear. The driver only drives. Empty, legal road.
- WAV 48 kHz; automatic gain and noise reduction off; wind cover; mic 30–50 cm behind and beside the exhaust tip; gain fixed for all takes (peaks near -12 dBFS).
- Off-load: idle, then steady 8–10 s holds in 250–500 RPM steps as high as the car allows in Park/Neutral. Do not force a limiter.
- On-load: one low gear, slow climb at firm throttle, uphill if possible, then coast down. Speed limits set the top RPM.

## Sources (checked 2026-11-27)

- [Unity 6 support dates](https://unity.com/releases/unity-6/support)
- [Unity render pipelines strategy for 2026](https://discussions.unity.com/t/render-pipelines-strategy-for-2026/1710004)
- [URP SSR preview post](https://discussions.unity.com/t/preview-of-screen-space-reflections-for-urp/1721494)
