# Honours VR Experiments — Non-ML Approach

Part of the honours project **Intent-aware game control using gaze estimation and EEG motor imagery**:
gaze estimation identifies *which object* the player is attending to, EEG motor imagery identifies *which action* they intend.

This repository is the **non-ML** gaze side: a software-only, hand-weighted attention estimator that runs on a headset **without eye tracking**. For each object it combines head alignment, object saliency, motion/novelty and behavioural cues:

```
A_i = w_h·H_i + w_s·S_i + w_m·M_i + w_b·B_i
```

It estimates the likely attended object; it does not measure eye gaze.

- **Plan, milestones, experiments and the shared logging schema:** [`PLAN.md`](PLAN.md)
- **Current state and change log:** [`CURRENT_STATE.md`](CURRENT_STATE.md)
- **ML approach** (learned gaze predictor, same inputs and log format): [Honours-VR-Experiments-ML_Approach](https://github.com/LalithMadhav-CODING/Honours-VR-Experiments-ML_Approach)
- **In Unity:** when the project opens, the Inspector shows the **project guide** (`Assets/Readme.asset`: how the scenes run, tasks for each milestone, where data goes) and the Hierarchy lists the three test scenes (`HeadPoseTest` loaded, `HS_AngularGrid` / `HS_Spacing` unloaded — load one at a time).

| Device | Role |
| --- | --- |
| Meta Quest 2 (Quest Link, USB) | Development and deployment — no eye tracking |
| Meta Quest Pro | Reference eye gaze for **validation only**, never an estimator input |

### Status

| # | Milestone | Status |
| --- | --- | --- |
| 1 | Head-pose acquisition, head-locked HUD, test room | Code done — on-headset checklist below to be ticked |
| 1b | Per-frame CSV logger (shared schema) | Code done — optional, off by default; see `CURRENT_STATE.md` |
| 2 | Head signal `H` — attention cone, angular velocity, dwell | Done — verified on the Quest 2 (2026-11-28; results in `CURRENT_STATE.md`); eye-height / HeadPoseTest fixes from that run not re-run on the headset |
| 3 | Saliency `S` and motion `M` | — |
| 4 | Behaviour `B`, fusion, smoothing, hysteresis | — |
| 5 | Validation against Quest Pro gaze | — |
| 6 | EEG motor-imagery integration | — |

Toolchain: Unity 6000.6.2f1 · URP · OpenXR · XR Interaction Toolkit 3.7 · Meta OpenXR 2.7.

---

## Module 1 — HeadPoseTracking / Milestone 1

Target: Meta Quest 2 + Quest Link (USB) + Unity 6 (6000.6.2f1) + XR Interaction Toolkit + OpenXR.

Goal: read live headset position, rotation and forward direction and see them **inside the headset**, against stationary reference objects.

### What is in this repo

This is a complete Unity 6 project — clone/open the repo folder in Unity Hub, no manual package or XR setup needed.

- `Assets/Scenes/HeadPoseTest.unity` — the test scene, with **XR Origin → Camera Offset → Main Camera** already present and tracked by a Tracked Pose Driver.
- `Assets/XR/` — OpenXR enabled for Windows standalone, with the Oculus Touch Controller Profile.
- `Assets/Scripts/HeadPoseTracker.cs` — logs `HEAD POSE | ...` once per second and draws a green forward ray in the Scene view.
- `Assets/Scripts/HeadPoseHud.cs` — a **head-locked** info panel: a large dark rectangle with light text, fixed ~2 m ahead and slightly below your line of sight so it does not hide what you look at. Shows POS (x,y,z in metres), PITCH / YAW / ROLL (degrees, -180 to 180), FWD (x,y,z) and QUAT (x,y,z,w) at 10 Hz. It is built when you press Play, so it is not visible in edit mode.
- `Assets/Scripts/HeadPoseText.cs` + `Assets/Resources/HeadPoseUnlit.shader` — stereo-capable URP text rendering for the panel, labels and board.
- `Assets/Scripts/HeadPoseBootstrap.cs` — on Play, finds the XR camera and points the HUD at it. No script attachment needed.
- `Assets/Materials/*.mat` — pastel materials (URP shaders).
- `Assets/Editor/HeadPoseTestSceneBuilder.cs` — regenerates the scene and XR Origin if needed.
- `Assets/Editor/HeadPoseProjectSetup.cs` — re-applies the OpenXR configuration if needed.
- `Packages/manifest.json` + `packages-lock.json` — XR Plug-in Management, OpenXR, XR Interaction Toolkit, Meta OpenXR.

### Run it

1. Open this repo folder as a project in Unity 6 Hub (first import may take a few minutes).
2. `HeadPoseTest` opens automatically, with the two `HS_` scenes listed unloaded beneath it in the Hierarchy (`Editor/ProjectStartup.cs`; **Tools ▸ Head Pose ▸ Show All Test Scenes** to list them again). Each scene has its own XR rig, so keep only one loaded: right-click a scene ▸ *Load Scene* / *Unload Scene* / *Set Active Scene*.
3. In the Meta Quest Link desktop app: Settings → General → OpenXR Runtime → **Set Meta Quest Link as active**. This is the one thing that must be set on the PC and cannot be stored in the project.
4. Connect the Quest 2 by USB 3, accept the data-access prompt, and start Quest Link from inside the headset. Wait until you see the Link home environment, **then** press **Play** in Unity.
   - Set your floor height in the headset's boundary setup; the scene uses a floor-level tracking origin.
   - Face the direction you want to be "forward" and recenter in the headset (hold the Meta button) so FIXED BOX is in front of you.
5. The scene contains a soft sage floor, a stationary **FIXED BOX** straight ahead, targets **LEFT** and **RIGHT** (90°), **BACK** (180°), **UP** and **DOWN** (about 45°), a Test Tasks Board to the front-left and the head-locked info panel. Positions are laid out for an eye height of 1.6 m; once the headset is tracking, the eyes are moved to that height (seated or standing — `EyeHeightCalibration`), so POS y reads about 1.6.

### Controller controls

- **Right primary (A on Quest)** — start / stop a recording (same as **L**); stopping closes `frames.csv` and `session.json`.
- **Right trigger** — end gameplay (stops Play in the editor, quits a build). An open recording is closed first.
- **Right secondary (B on Quest)** — start / abort the instructed-look task (same as **T**).
- **Left secondary (Y on Quest)** — show / hide the head-signal view (same as **G**).
- **Left trigger** — show / hide the head-pose HUD (same as **U**).
- Recordings start only when you press A / L or start the task (which records itself). If you tick *Record On Play* on the Session Logger, a recording starts with Play instead — press A to stop it before starting the task so the task gets its own recording.

### Things to do to test

1. Stand at the centre and look straight at **FIXED BOX**. POS y should be about 1.6 (eye height is calibrated), YAW near 0, FWD near (0, 0, 1).
2. Turn left until **LEFT** is centred. YAW should be about -90 and FWD x about -1.
3. Turn right until **RIGHT** is centred. YAW should be about +90 and FWD x about +1.
4. Look at **UP**, then **DOWN**. PITCH is **negative looking up** and positive looking down (Unity convention); FWD y has the opposite sign.
5. Tilt your head without turning. ROLL is positive tilting left, negative tilting right; YAW should stay near its previous value.
6. Step closer to, then farther from, FIXED BOX. POS z should rise and fall; the box itself never moves.
7. Leave your head still for 5 seconds. The numbers should be steady, not drifting.

Keep the XR Origin stationary during tests 2–7: if the origin moves, POS changes reflect origin motion, not head movement. The panel shows angles from -180 to 180 (the Console log shows 0 to 360); both jump at the wrap point and Euler angles become unstable looking straight up or down, so prefer QUAT and FWD for continuity checks. Head pose is not eye gaze.

### Acceptance checklist

- [ ] Quest Link connects and the PC VR environment appears in the headset
- [ ] Unity enters Play with no XR errors
- [ ] The head-locked info panel is readable in the headset
- [ ] FIXED BOX and the five targets are visible and stationary
- [ ] POS changes when you move your head
- [ ] Yaw changes when turning left/right
- [ ] Pitch changes when looking up/down
- [ ] Roll changes when tilting
- [ ] Console still prints `HEAD POSE | ...` lines

### Troubleshooting

| Symptom | Check |
| --- | --- |
| No info panel in headset | Correct scene open; XR camera tagged `MainCamera`; `Head Pose Bootstrap` present |
| Panel too small or in the way | Select `Head Pose HUD`: raise `panelWidth` and `panelHeight` (text scales to fit), lower `distance`, or change `verticalOffset` |
| Camera does not move / stays fixed in the headset | XR Origin (VR) present with Tracked Pose Driver; **XR Interaction Simulator must be off** (Project Settings ▸ XR Plug-in Management ▸ XR Interaction Toolkit ▸ *Automatically Instantiate Simulator Prefab* unchecked) when using a headset — it replaces the real HMD with a static simulated one |
| Camera does not move (no headset) | Simulator opt-in: tick *Automatically Instantiate Simulator Prefab* above, then hold right mouse to look and WASD/QE to move |
| Black screen | Meta Link set as active OpenXR runtime; Link started before pressing Play; OpenXR enabled for Windows standalone |
| Numbers frozen at zero | Headset awake and being worn; stop Play, restart Link, press Play again |
| Floor too high or low | Redo floor height in the headset's boundary setup |
| Headset not detected | USB 3 cable and Quest Link launched |
| Green ray not visible | Scene view with Gizmos enabled (it is a debug ray, not drawn in the headset) |

If a check still fails, capture the XR Plug-in Management settings and the Console output before debugging further.

---

## Module 2 — Head signal `H` / Milestone 2

For every object marked as an **AttentionTarget**, each frame:

```
θ      angle between head forward and the direction to the object
ρ      the object's angular radius, asin(r / d)
align  1 − max(0, θ − ρ) / θ_cone   inside the cone (default θ_cone = 15°), else 0
stab   1 when the head is slow (≤ 10 °/s), falling to 0.5 when fast (≥ 120 °/s)
H      align × stab                  0 if the object is hidden behind others or > 10 m away
```

The object with the highest `H` is the **head target**; how long it has stayed the head target is its **dwell**.
With *Report As Estimate* on (default), the head target is written as `est_target`, so this is the head-only
estimator for experiment E1.

### Scenes

| Scene | What it tests |
| --- | --- |
| `HS_AngularGrid` | 17 spheres 3 m away at known head angles: centre, ±10/20/30/45° left–right, ±15/25° up–down, four 20° diagonals. Point at one and it becomes the head target. |
| `HS_Spacing` | Six stations 60° apart. Five hold a pair of spheres 30/20/15/10/5° apart: with a 15° cone, pairs ≤ 15° apart compete. The sixth tests occlusion and range: `NEAR` hides `BEHIND`, `PEEK` is half hidden, `FAR` is beyond 10 m. |
| `HeadPoseTest` | The Milestone 1 room; its six objects are now attention targets. |

All three contain the full rig: XR Origin, HUD, Session Logger, **Head Signal** (HeadSignal, debug view, task).
Rebuild the two `HS_` scenes with **Tools ▸ Head Pose ▸ Build Milestone 2 Test Scenes**.

### Keys (Play mode)

| Key | Action |
| --- | --- |
| **T** (or **B**) | Start / abort the instructed-look task |
| **G** (or **Y**) | Show / hide the head-signal view (cone ring, tint, H readouts) |
| **U** (or left trigger) | Show / hide the HUD (it can cover low targets) |
| **L** (or **A**) | Start / stop a recording |
| Right mouse + move, WASD/QE | Look and move with the XR Interaction Simulator (no headset) |

**Head-signal view:** a faint ring marks the edge of the cone. The head target turns green, other objects in
the cone amber. Objects near the cone show `H`, angle and dwell. Switch it off (G, or untick *Show On Start*
on *Head Signal Debug View*) for real participant sessions.

**Instructed-look task (T):** an orange ring cues one target at a time (3 s each, 2 rounds, random order).
Between cues a blue ring marks the centre target. When the cue is more than 20° from where you are looking, a
head-locked **orange arrow** near the centre of view points towards it. `HS_Spacing` holds each cue for 6 s and scores
after 2.5 s (its stations surround you); the other scenes use 3 s / 1 s. The status board then shows the score: how often the head
target matched the cued target after a 1 s settle, per target, and the median time to reach it. With logging
not *Off*, the task records itself. `trial_id`, `instructed_target` and the events `task_start`, `rest_on`,
`cue_on:<id>`, `cue_off:<id>` and `task_end:accuracy=…` go into the log.

### Logged columns

`est_head_speed`, `est_head_target`, `est_head_target_dwell`, then for each target `est_H_<id>`,
`est_theta_<id>` (degrees) and `est_dwell_<id>` (seconds). The target set is fixed when a recording starts.

### Settings (select *Head Signal*)

Cone half-angle, max distance, use angular size, occlusion check and mask, slow/fast head speed, moving floor,
speed smoothing, minimum H, report as estimate.

### Tests

**Window ▸ General ▸ Test Runner** in Unity, or headless with Unity closed:

```
Tools/run_unity_tests.sh            # 34 edit-mode + 6 play-mode tests
```

Edit-mode tests cover the maths, HeadSignal behaviour (cone, size, occlusion, range, head speed, dwell,
switching, log columns) and every scene: wiring, target angles, and that pointing at each target selects it.
Play-mode tests run the scenes: the head target follows the camera, a full task with an automatic looker
scores 100 % and writes a complete log, occlusion holds in play, and the cue ring surrounds the target.

### Where data is stored (by milestone)

Recordings are **never stored in the repo** (participant data). In the editor they go to `D:\Unity\SessionLogs`
(*Editor Log Root* on the Session Logger); in a build, `persistentDataPath/SessionLogs`. `/SessionLogs/` is also
git-ignored in case the root is pointed inside the project. Each recording is one folder:

```
SessionLogs/<participant>/<participant>_<session>_<yyyyMMdd-HHmmss>/
    frames.csv     one row per frame (or per tick at a fixed rate); schema in PLAN.md §4
    session.json   device, refresh rate, units, schema version, column list
```

| Stage | What is recorded | Where it lives in the repo |
| --- | --- | --- |
| Milestone 1 — head pose | Nothing written. `HeadPoseTracker` prints `HEAD POSE \| ...` to the Console once per second (debug only). | `Assets/Scripts/HeadPose*.cs`, `Assets/Scenes/HeadPoseTest.unity` |
| Milestone 1b — logger | `frames.csv` with 48 base columns: IDs, head position / quaternion / forward / angular velocity, both controllers, `est_target`, `est_conf`, `gaze_*` (Quest Pro only, blank on Quest 2), `instructed_target`, `event`; plus `session.json`. | `Assets/Scripts/SessionLogger.cs`, `SessionLogColumns.cs`, `Assets/Editor/SessionLog*.cs`, `Tools/check_session_log.py` |
| Milestone 2 — head signal `H` | Same files, plus `est_head_speed`, `est_head_target`, `est_head_target_dwell` and `est_H_/est_theta_/est_dwell_<target>`; `est_target` = head target. The task fills `trial_id`, `instructed_target` and its events. | `Assets/Scripts/Attention/`, `Assets/Scenes/HS_*.unity`, `Assets/Tests/`, `Tools/run_unity_tests.sh` |

Check a recording with `python3 Tools/check_session_log.py "D:\Unity\SessionLogs"` (newest recording), or browse
them in **Tools ▸ Head Pose ▸ Session Logs**.

### Things to check in the headset

1. In `HS_AngularGrid`, look at each sphere: it turns green and the HUD's `HEAD TARGET` line names it.
2. Turn your head quickly: `H` drops (readouts and HUD), then recovers when you stop.
3. Press **T** and follow the rings; the board should report a high score.
4. In `HS_Spacing`, look at the 5° pair: both are amber/green (they compete). At the occlusion station, `BEHIND`
   is never selected and `FAR` never turns green.

