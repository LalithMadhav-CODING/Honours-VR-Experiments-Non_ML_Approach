# Honours VR Experiments — Non-ML Approach

Part of the honours project **Intent-aware game control using gaze estimation and EEG motor imagery**:
gaze estimation identifies *which object* the player is attending to, EEG motor imagery identifies *which action* they intend.

This repository is the **non-ML** gaze side: a software-only, hand-weighted attention estimator that runs on a headset **without eye tracking**. For each object it combines head alignment, object saliency, motion/novelty and behavioural cues:

```
A_i = w_h·H_i + w_s·S_i + w_b·B_i        S_i = size + contrast + motion + game importance
```

It estimates the likely attended object; it does not measure eye gaze.

- **Plan, milestones, experiments and the shared logging schema:** [`PLAN.md`](PLAN.md)
- **Current state and change log:** [`CURRENT_STATE.md`](CURRENT_STATE.md)
- **Headset checks (Milestones 1–3):** completed 2026-12-31 manually; no session log was taken. M4
  `AttentionRoom` is not done. Record: [`HEADSET_SESSION.md`](HEADSET_SESSION.md)
- **ML approach** (learned gaze predictor, same inputs and log format): [Honours-VR-Experiments-ML_Approach](https://github.com/LalithMadhav-CODING/Honours-VR-Experiments-ML_Approach)
- **In Unity:** when the project opens, the Inspector shows the **project guide** (`Assets/Readme.asset`: how the scenes run, tasks for each milestone, where data goes) and the Hierarchy lists the test scenes (`HeadPoseTest` loaded, `HS_AngularGrid` / `HS_Spacing` / `HS_Saliency` / `AttentionRoom` unloaded — load one at a time).

| Device | Role |
| --- | --- |
| Meta Quest 2 (Quest Link, USB) | Development and deployment — no eye tracking |
| Meta Quest Pro | Reference eye gaze for **validation only**, never an estimator input |

### Status

| # | Milestone | Status |
| --- | --- | --- |
| 1 | Head-pose acquisition, head-locked HUD, test room | Code done; headset check completed 2026-12-31 (manual, no log); README acceptance checklist still unticked |
| 1b | Per-frame CSV logger (shared schema) | Code done — optional, off by default; see `CURRENT_STATE.md` |
| 2 | Head signal `H` — attention cone, angular velocity, dwell | Done — verified on the Quest 2 (2026-11-28; results in `CURRENT_STATE.md`); eye-height / HeadPoseTest fixes re-checked 2026-12-31 (manual, no log) |
| 3 | Saliency `S`: size, contrast (two methods), motion, game importance | Code done; all 73 automated tests pass (3 need a GPU) — **verified on the headset 2026-12-31** (manual, no log) |
| 4 | Behaviour `B`, fusion `A`, smoothing, hysteresis, cooldown; `AttentionRoom` and its three tasks | Code done; all automated tests pass — **not done on the headset** (2026-12-31); no log |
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
| Camera does not move / stays fixed in the headset | XR Origin (VR) present with Tracked Pose Driver; *Automatically Instantiate Simulator Prefab* (Project Settings ▸ XR Plug-in Management ▸ XR Interaction Toolkit) should be **unticked** — it spawns the simulator even with a headset, replacing the real HMD with a static simulated one. Not needed: the simulator is added automatically only when there is no headset. |
| Camera does not move (no headset) | About 1 s after Play the Console should say `[HeadPose] No headset (…): XR Interaction Simulator added`. Then hold right mouse to look, WASD/QE to move (click the Game view first). If it says *Headset active*, Unity found a running XR headset. Check **Tools ▸ Head Pose ▸ Simulator When No Headset** is ticked. |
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
Tools/run_unity_tests.sh            # all edit-mode + play-mode tests (GPU=1 also runs the rendered-contrast tests)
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
| Milestone 3 — saliency `S` | In scenes with a *Saliency Signal* (`HS_Saliency`): `est_S_top`, `est_S_contrast_method`, and per target `est_S_`, `est_S_visible_`, `est_S_size_`, `est_S_contrast_`, `est_S_motion_`, `est_S_importance_`; events `saliency_config:…`, `motion_onset:<id>`, `appear:<id>`, `importance:<id>=…`, `contrast_method:…`. | `Assets/Scripts/Attention/Saliency*.cs`, `RenderedContrastCamera.cs`, `Assets/Settings/TargetImportance.asset`, `Assets/Scenes/HS_Saliency.unity` |
| Milestone 4 — behaviour `B`, fusion `A` | In `AttentionRoom`: behaviour and fusion columns (Module 4 below); `est_target` = attended object. Events for selection changes, intents, interactions, room state and task selection. | `Assets/Scripts/Attention/Behaviour*.cs`, `Attention{Estimator,Selector}.cs`, `HandInteraction.cs`, `RoomGameState.cs`, `TaskSelector.cs`, `Assets/Scenes/AttentionRoom.unity` |

Check a recording with `python3 Tools/check_session_log.py "D:\Unity\SessionLogs"` (newest recording), or browse
them in **Tools ▸ Head Pose ▸ Session Logs**.

### Things to check in the headset

1. In `HS_AngularGrid`, look at each sphere: it turns green and the HUD's `HEAD TARGET` line names it.
2. Turn your head quickly: `H` drops (readouts and HUD), then recovers when you stop.
3. Press **T** and follow the rings; the board should report a high score.
4. In `HS_Spacing`, look at the 5° pair: both are amber/green (they compete). At the occlusion station, `BEHIND`
   is never selected and `FAR` never turns green.

---

## Module 3 — Saliency `S` / Milestone 3

How much each object is likely to draw the eye, from four factors, each 0–1. Every **visible** object is scored
(within ±50° × ±47° of head forward, in range, not hidden), not only those in the head cone; the others score 0.

```
size        S_size       = 1 − exp(−angular diameter / 10°)                          5° → 0.39, 10° → 0.63, 30° → 0.95
contrast    S_contrast   = max(Michelson luminance contrast, ΔE*ab / 100) against the background
motion      S_motion     = max(1 − exp(−(sideways + 2 × approach) / 15 °/s), onset)  object's own velocity, not head turns
                           onset = exp(−t / 0.7 s) after the object starts moving (after ≥ 0.5 s still), appears or jumps
importance  S_importance = importance table entry for the object's category (else its own Importance);
                           game code can change it: AttentionTarget.SetImportance(v)
S           = (0.2·size + 0.3·contrast + 0.3·motion + 0.2·importance) / Σw        weights normalised to sum to 1
```

### Contrast method — choose before a run

Select **Head Signal ▸ Saliency Signal ▸ Contrast Method**. The two methods measure the same thing differently,
so only one feeds `S` at a time; the choice is written to every row (`est_S_contrast_method`) and to the
`saliency_config` event at recording start.

| Method | How | Good | Limits |
| --- | --- | --- | --- |
| **Material** (default) | Object's material colour (base + emission) vs. the first surface behind it on the line from the head through its centre (or the camera background). | Exact, repeatable, cheap; unit-testable. | Ignores lighting, shading and textures — make "bright" objects bright with emission. |
| **Rendered** | A hidden 128 × 128 camera renders the view from the head every 3rd frame (110° FOV, HDR, read back asynchronously); the object's inner disc is compared with a ring around it. HUD, debug readouts, cue rings and arrows are hidden, and the debug tint is lifted, while the image is taken. | Includes lighting and shading — what is actually on screen. | Needs a GPU (falls back to Material under `-nographics`); objects are treated as discs; a few frames' latency. The first 4 images / 0.5 s are ignored (`rendered_pending` in the log) because the editor draws not-yet-compiled shaders in placeholder colours. |

### Scene `HS_Saliency`

Four stations 30° apart in front of you, each a pair of spheres (top / bottom) in front of a grey wall. The two
spheres of a pair differ in **one** factor only:

| Station | Top | Bottom |
| --- | --- | --- |
| SIZE (−45°) | `SZ_SMALL` 0.15 m | `SZ_LARGE` 0.45 m |
| CONTRAST (−15°) | `CT_LOW` wall grey | `CT_HIGH` emissive yellow |
| MOTION (+15°) | `MO_STILL` | `MO_MOVING` — sideways ±0.35 m, 3 s moving / 3 s still |
| IMPORTANCE (+45°) | `IM_LOW` category *decor* (0.1) | `IM_HIGH` category *key* (0.8) — look identical |

Rebuild it with **Tools ▸ Head Pose ▸ Build Milestone 3 Test Scene**. The importance table is
`Assets/Settings/TargetImportance.asset` (enemy 1.0, key 0.8, door 0.6, neutral 0.3, decor 0.1 — the doc's
illustrative values); a category not in it uses the target's own *Importance*.

With the debug view on (G / Y), readouts show a second line: `S 0.42  z0.30 c0.50 m0.00 i0.80`
(S, then size, contrast, motion, importance).

### Things to check in the headset

1. Face each station: the readouts' `z`, `c`, `m`, `i` differ between top and bottom only for that station's factor.
2. MOTION: `m` of `MO_MOVING` rises while it moves, jumps to 1 when it starts after a pause, and falls to 0 while
   it is still. Turning your head does not raise `m` for any object.
3. Switch *Contrast Method* to **Rendered**, press Play again: `c` of `CT_LOW` rises a little (its shading now
   counts), `CT_HIGH` stays high. Record with each method (A / L) and compare `est_S_contrast_*`.
4. The HUD and debug readouts never flicker (they are hidden only while the contrast image renders).

---

## Module 4 — Behaviour `B` and fusion / Milestone 4

What the player does with their body, fused with `H` and `S` into one score per object, and a stable choice of
the attended object. Attention and intent are kept separate.

```
ray       controller pointing ray: 1 − θ_eff / 10°                       (pointer pose on Quest Touch, else grip)
hand      max(proximity, closing × gate)                                  nearer-scoring hand
            proximity = 1 − d / 0.45 m    d = hand to the object's bounds
            closing   = 1 − exp(−v / 0.3 m/s)    v = rate d shrinks (smoothed 0.1 s)
            gate      = 1 − d / 1.2 m    reaching for something far counts less
walk      horizontal head velocity within 30° of the object × speed factor (0 below 0.25 m/s, 1 from 0.8 m/s)
history   1 − Π(1 − w·exp(−age / 4 s)) over recent interactions; w used 1.0, selected 0.8, attempted 0.6
B         = (0.15·ray + 0.45·hand + 0.10·walk + 0.30·history) / Σw

A         = (0.6·H + 0.2·S + 0.2·B) / Σw     over the terms in use (Terms: H / H+S / H+S+B = E1 / E2 / E3)
```

**Selection** (`AttentionSelector`): each `A` is smoothed (EMA, 0.15 s). With no target, the best object must stay
≥ 0.25 for 0.15 s. A challenger must beat the current target by 0.10 for 0.15 s, and not within 0.30 s of the
last change. The current target is released after 0.30 s below 0.25. Every value is on *Attention Estimator*.

**Outputs:** `EstimatedAttentionTarget` (also written as `est_target` / `est_conf`, replacing the head-only
estimate) and `EstimatedIntent`. Until EEG (Milestone 6) intent comes from interaction evidence only: **interact**
within 1 s of a use / attempt on the attended object, **reach** while the hand cue on it is ≥ 0.6. Looking alone
is never an intent.

**Interactions** (`HandInteraction`): grip with a hand within 0.12 m of an object = *used*; grip while pointing at an
out-of-reach object = *attempted*. Game code can report its own with `BehaviourSignal.ReportInteraction(target, kind)`.

### Scene `AttentionRoom`

Five objects on pedestals in an arc within arm's reach (0.6 m away, about 30° below eye level), azimuth −40° to +40°
in 20° steps: **DOOR** (a cabinet, category *door*), **KEY** (small, *key*), **NEUTRAL**, **BRIGHT** (emissive),
**MOVING** (±5 cm sideways, 3 s moving / 3 s still). **FIX**, a small blue ball 2.5 m ahead and 15° down, is the rest
point. Using the KEY takes it (it spins; the door's importance rises to 1.0). Using the DOOR then opens it; without
the key it rattles (*locked*). Rebuild with **Tools ▸ Head Pose ▸ Build Milestone 4 Room**.

Three instructed tasks share the status board, all scored against the attended object (the head-only accuracy is
reported next to it). Choose with **X** / **N**, run with **B** / **T**:

| Task | Instruction | Tests |
| --- | --- | --- |
| `look_and_reach` | Look at the cued object and reach for it (5 s per cue) | Behaviour cues help (E3) |
| `look_no_act` | Look only; hands still (4 s) | Attention ≠ intent: `intent_rate` should be ≈ 0 |
| `eyes_only` | Head stays on FIX; move only the eyes (4 s) | The known blind spot: expected to score poorly |

### Keys (AttentionRoom)

| Key | Action |
| --- | --- |
| Grip (either hand) | Use the object the hand touches; point + grip on an out-of-reach object = attempt |
| **N** (or **X**) | Next task (while none is running) |
| **F** | Use the attended object (no hands needed: editor / simulator) |

With the debug view (G / Y) readouts add `B 0.44  r0.00 h0.98 w0.00 x0.00` (ray, hand, walk, history) and
`A 0.71 (raw 0.72)`. The attended object is green and marked `(attention)` with its intent.

### Logged columns

`est_B_top`, `est_B_walk_speed`, per target `est_B_`, `est_B_ray_`, `est_B_hand_`, `est_B_walk_`, `est_B_history_`;
`est_attention_target`, `est_attention_conf`, `est_attention_dwell`, `est_A_top` (best smoothed A), `est_A_candidate`,
`est_intent_target`, `est_intent_action`, `est_intent_conf`, per target `est_A_` (smoothed) and `est_Araw_`.
Events: `behaviour_config:…` and `fusion_config:…` at recording start, `attention_select:<id>`,
`attention_switch:<from>><to>`, `attention_release:<id>`, `intent:<action>:<id>` / `intent:none`,
`interaction:<used|attempted|selected>:<id>:<source>`, `key_taken` / `key_returned`, `door_open` / `door_close` /
`door_locked`, `task_selected:<task>`, and `task_end:accuracy=…;head_accuracy=…;intent_rate=…`.

### Things to check in the headset

1. Look at each object: it turns green within about 0.2 s, and small head jitter between neighbours does not
   flicker the choice.
2. Reach towards an object without touching: `h` rises before your hand arrives; touching gives `h` ≈ 1 and intent
   *reach*. With your head between two objects, reaching for one makes it the attended object.
3. Grip on the DOOR (locked rattle), the KEY (spins), then the DOOR (opens). `x` jumps and fades over a few seconds.
4. Check the pointing ray: aim a controller at an object a metre or more away and watch `r` (if it lights up only
   when aiming below the object, the device has no pointer pose and the grip pose is used).
5. Run all three tasks once (each records itself) and check `intent_rate` of `look_no_act` is near 0.
