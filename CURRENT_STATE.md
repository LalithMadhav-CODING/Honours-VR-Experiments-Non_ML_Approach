# Current State — Non-ML Approach

Living record of where this repo stands and every change made to it.
**Update this file in the same commit as any change**: refresh the snapshot,
then add a dated entry to the top of the change log.

---

## Snapshot (as of 2026-12-31, branch `milestone-4-behaviour-fusion`)

**Active milestone:** 4 — behaviour `B` + fusion: done in code (2026-11-29), all automated tests pass, but
**not headset-verified**: the `AttentionRoom` section was not run on the headset (2026-12-31). M1–M3 were
recorded as manually checked on 2026-12-31 (no session log). Commit `15918b9` is pushed. Milestone 3 is done
in code and pushed (`milestone-3-saliency-motion`, not yet merged into `main`).

**Branches and folders** (separate clones under `D:\Unity`):

| Folder | Branch |
| --- | --- |
| `Honours-VR-Experiments-Non_ML_Approach` | `main` (Milestone 2 merged) |
| `Honours-VR-Experiments-Non_ML_Approach-milestone-3-saliency-motion` | `milestone-3-saliency-motion` |
| `Honours-VR-Experiments-Non_ML_Approach-milestone-4-behaviour-fusion` | `milestone-4-behaviour-fusion` (from Milestone 3) |

| # | Milestone | State |
| --- | --- | --- |
| 1 | Head-pose acquisition, head-locked HUD, test room | Done; exercised in the Milestone 2 headset run (2026-11-28: tracking, controls, recordings worked) and re-checked on 2026-12-31 (manual; no log). README acceptance checklist still unticked. |
| 1b | Per-frame CSV logger (shared schema, `PLAN.md` §4) | Done; verified in the editor, by play-mode tests and in the headset run (71.8 Hz, complete rows) |
| 2 | Head signal `H` | Done and run on the Quest 2 (2026-11-28). Fixes from that run (eye height, HeadPoseTest rig) re-checked on the headset 2026-12-31 (manual; no log). |
| 3 | Saliency `S` (size, contrast ×2 methods, motion, importance) | Code done; 73 automated tests pass (3 rendered-contrast tests need a GPU). **Verified on the headset 2026-12-31** (manual checks; no session log taken). |
| 4 | Behaviour `B`, fusion `A`, `AttentionRoom` + three tasks | Code done; 108 automated tests pass with a GPU (98 edit + 10 play; 1 skipped: the no-GPU fallback). **Not done on the headset** — the `AttentionRoom` section was not run (2026-12-31); no session log. |
| 5 | Quest Pro validation | Not started |
| 6 | EEG integration | Not started |

**What works**
- Fresh clone opens and compiles in Unity 6000.6.2f1 with no manual setup
  (verified by headless batch-mode import, 2026-11-27; no tracked files changed by import).
- OpenXR on Windows Standalone, loader initialised on Play, Oculus Touch profile,
  single-pass instanced rendering.
- `HeadPoseTest` scene: XR Origin → Camera Offset → Main Camera with Tracked Pose Driver,
  fixed box, five direction targets, tasks board, head-locked HUD.

**No session log exists for any milestone** — the only headset recordings are the 2026-11-28 M1/M2 logs
(`HeadPoseTest`, `HS_AngularGrid`, `HS_Spacing`). M1–M3 were recorded as manually checked on 2026-12-31 without
a log; **M4 `AttentionRoom` was not run**. Result values, frame rates and dropped-frame counts were therefore
not captured for M1–M3, and M4 has no observations at all. If a log is required for the thesis, re-run and
record the sessions; `HEADSET_SESSION.md` has the checklist and the issue log.

**Known issues / to do**
- XR Interaction Simulator has no XR tracking origin, so the camera height is the authored Camera Offset
  (1.6 m in all three scenes). On the headset `EyeHeightCalibration` moves the eyes to 1.6 m.
- Debug readouts of very close targets (5° pair) overlap; acceptable for a debug view.
- `productName` / `companyName` are still the URP template defaults.
- `TutorialInfo/` holds the template's readme inspector, now used for the project guide (`Readme.asset`); `SampleScene` removed 2026-11-28.
- Android / standalone-Quest XR not configured (Link only).
- `HeadPoseTracker`'s Console log still uses `Update()`, `Time.time` and the system locale — it is
  debug output only; `SessionLogger` is the data source (LateUpdate, invariant culture, wall clock).

**Environment**
Unity 6000.6.2f1 · URP 17.6 · OpenXR 1.19 · XR Interaction Toolkit 3.7 · Meta OpenXR 2.7 ·
Input System 1.20 (active input handling: Input System only).

---

## Change log

Newest first. One entry per change set; reference the commit when there is one.

### 2026-12-31 — Headset verification (M1–M3; M4 not done; no log)

- M1–M3 checked manually on the headset (`HEADSET_SESSION.md`, sections 1–3 ticked); **M4 `AttentionRoom` was
  not done** — section 4 remains unticked and is marked "Not done".
- **No session log was taken** — no CSV/JSON recording — so result values, frame rates and dropped-frame
  counts were not captured. `HEADSET_SESSION.md` records this, leaves result cells blank and marks section 5
  as not done. The only headset logs remain the 2026-11-28 M1/M2 recordings.
- `CURRENT_STATE.md` snapshot and status rows updated; M4 is reverted to "not done on the headset".

### 2026-11-29 — Headset session checklist
- New `HEADSET_SESSION.md`: one ~70 min Quest 2 session covering everything not yet checked on the headset
  (simulator auto-add, Milestone 1 acceptance, Milestone 2 eye-height / rig fixes, Milestone 3 saliency with both
  contrast methods, Milestone 4 room, interactions and tasks), with result blanks and an issue log. Linked from README.
- Milestone 4 entry below is commit `15918b9`.

### 2026-11-29 — Milestone 4: behaviour `B`, fusion, AttentionRoom (branch `milestone-4-behaviour-fusion`)
- `Scripts/Attention/BehaviourMath.cs` + `BehaviourSignal.cs` (order 9200): `B_i` from four cues, weights 0.15 / 0.45 /
  0.10 / 0.30 normalised: controller **ray** (pointer pose if the device has one, else grip; 10° cone), **hand**
  approach (proximity to the object's bounds within 0.45 m, or closing speed gated to 1.2 m; either hand), **walk**
  direction (horizontal head velocity, 30° cone, 0.25–0.8 m/s), interaction **history** (used / attempted /
  selected, decay 4 s, repeats combine as 1 − Π(1 − w)). `ReportInteraction` static API; jumps > 5 m/s ignored.
- `AttentionSelector.cs`: generic, scene-free selection: EMA 0.15 s, threshold 0.25, minimum dwell 0.15 s, switch
  margin 0.10, cooldown 0.30 s, release after 0.30 s below the threshold.
- `AttentionEstimator.cs` (order 9300): `A = (w_h·H + w_s·S + w_b·B) / Σw` (0.6 / 0.2 / 0.2), *Terms* H / H+S / H+S+B
  for E1–E3 (missing signals drop out of Σw); `EstimatedAttentionTarget` replaces the head-only `est_target`;
  `EstimatedIntent` placeholder from interaction evidence (interact within 1 s of a use / attempt, reach at hand ≥ 0.6).
- `HandInteraction.cs` (grip = use what the hand touches within 0.12 m, else attempt what it points at; F = use the
  attended object), `RoomGameState.cs` (key taken → door importance 1.0; door opens only with the key),
  `TaskSelector.cs` (X / N cycles tasks sharing one board).
- `InstructedTargetTask`: *Score With* (head target or attended object), title / instruction texts, head-only
  accuracy and intent rate per trial (`task_end:…;head_accuracy=…;intent_rate=…`). `[DisallowMultipleComponent]`
  removed so several tasks can share a rig. Existing scenes unchanged (defaults reproduce the old texts).
- `HeadSignalDebugView`: B and A readout lines; with an estimator the attended object is the green one.
  `HeadSignal` / `SaliencySignal`: `Get(AttentionTarget)` lookup.
- New scene `AttentionRoom` (`Editor/AttentionRoomBuilder.cs`, Tools ▸ Head Pose ▸ Build Milestone 4 Room), added to
  Build Settings: DOOR / KEY / NEUTRAL / BRIGHT / MOVING on pedestals 0.6 m away at −40…+40°, about 30° below eye
  level, FIX 2.5 m ahead 15° down; tasks `look_and_reach`, `look_no_act`, `eyes_only`, all scored with the estimator.
- Logged: `est_B_*`, `est_attention_*`, `est_A_top`, `est_A_candidate`, `est_intent_*`, `est_A_` / `est_Araw_` per
  target; events `behaviour_config`, `fusion_config`, `attention_select/switch/release`, `intent:…`,
  `interaction:…`, room and task-selection events.
- Tests: `BehaviourSignalTests` (maths + signal), `AttentionSelectorTests`, `AttentionEstimatorTests` (S and B
  break head ties, intent vs. attention), `AttentionRoomTests` (wiring, layout, each object selected),
  `AttentionRoomPlayTests` (looking around in play, key / door, complete log with all events; task selector and a
  full estimator-scored task).
- Bug found while building: a second `InstructedTargetTask` could not be added (attribute above). Bug found by the
  tests: `fusion_config` contained a comma, so the event was CSV-quoted; it now uses `;` like the other configs.
- Verified (Unity 6000.6.2f1, Windows, from WSL): `-nographics` edit 97/99 (2 skipped) and play 9/10 (1 skipped);
  `GPU=1` edit 98/99 (1 skipped: the no-GPU fallback test), play 10/10. Rendered screenshot of `AttentionRoom`
  reviewed. **Not yet run on the Quest 2.**

### 2026-11-29 — Milestone 4 branch; plan updated with the approach document's gaps
- Pushed `milestone-3-saliency-motion` (no PR). Created `milestone-4-behaviour-fusion` from it, pushed, cloned
  into its own folder (`Library` copied from the Milestone 3 folder for a fast first open).
- `PLAN.md`: behaviour cues (hand approach, interaction history), switch cooldown, separate
  `EstimatedAttentionTarget` / `EstimatedIntent` outputs, Milestone 4 scope (five-object room, eyes-only /
  look-and-reach / look-without-acting tasks), precision / recall / F1, EEG-alone baseline, explicit
  ground-truth protocol for E4, shared-schema open item. Fixed "EEG fusion (Milestone 5)" → 6.
- This file: snapshot for the new branch, folders, headset to-do list; Milestone 1 / 1b status updated from
  the 2026-11-28 headset run.

### 2026-11-29 — No-headset camera control restored (simulator added automatically)
- Reported by the user: no camera control in Play without a headset. Cause: since 2026-11-28
  `HeadPoseSceneSetup` set *Automatically Instantiate Simulator Prefab* back to off after every script compile,
  so ticking it (the documented workaround) was silently undone. No package was missing.
- New `Editor/SimulatorAutoSpawn.cs`: 1 s after entering Play, if no headset is active (no XR loader, no running
  display, or no real head device), adds the XR Interaction Simulator (DontDestroyOnLoad, like XRI does);
  with a headset it adds nothing, so the "camera stuck" bug cannot return. Skipped in batch mode / tests.
  Off switch: Tools ▸ Head Pose ▸ Simulator When No Headset (EditorPrefs, default on).
- `HeadPoseSceneSetup` no longer touches the XRI setting (still points it at the sample prefab, editor-only).
- Verified (Unity 6000.6.2f1, Windows, no headset connected): Play in `HeadPoseTest` adds the simulator
  ("no XR loader running"); the camera's only HMD is `XRSimulatedHMD` and its rotation follows the simulated
  head state. Edit/play-mode tests pass. **Not checked:** with the Quest connected over Link (expected: Console
  says "Headset active", no simulator), nor the Link app running with the Quest unplugged.

### 2026-11-29 — Milestone 3: saliency `S` (branch `milestone-3-saliency-motion`)
- `Scripts/Attention/SaliencySignal.cs`: `S_i` for every visible target (±50° × ±47° of head forward, 10 m, not
  hidden) from four factors, weights normalised to sum to 1 (default 0.2 / 0.3 / 0.3 / 0.2):
  size `1 − exp(−d/10°)`; contrast `max(Michelson, ΔE/100)`; motion `max(1 − exp(−(sideways + 2·approach)/15 °/s), onset)`
  from the object's own velocity (head turns never count; jumps > 20 m/s are appearances, not speed);
  importance from `TargetImportanceTable` by category, else the target's value, overridable at run time
  (`AttentionTarget.SetImportance`, logged). Motion/novelty (`M` in the plan) is now the motion factor of `S`.
- **Two contrast methods, selectable before a run** (*Contrast Method* on the Saliency Signal), since only one
  can feed `S`: *Material* (material base + emission vs. the first surface behind the target, ray cast; ignores
  lighting) and *Rendered* (`RenderedContrastCamera`: hidden 128² HDR camera at the head every 3rd frame, async
  readback, target disc vs. surrounding ring; HUD / readouts / LineRenderers hidden and the debug tint lifted
  while it renders). Rendered falls back to Material without a GPU. The first 4 images / 0.5 s are ignored:
  on a cold shader cache the editor renders not-yet-compiled shaders in placeholder colours (found in testing:
  images 1–2 wrong, `ShaderUtil.anythingCompiling` stays false, so it cannot be detected; forcing synchronous
  compilation did not help).
- Logged: `est_S_top`, `est_S_contrast_method` (`material` / `rendered` / `rendered_pending` / `material_fallback`),
  per target `est_S_`, `est_S_visible_`, `est_S_size_`, `est_S_contrast_`, `est_S_motion_`, `est_S_importance_`;
  events `saliency_config:…` (method, weights, scales) at recording start, `motion_onset:` / `appear:`,
  `importance:`, `contrast_method:`.
- Occlusion test moved from `HeadSignal` into `AttentionVisibility` (shared, unchanged behaviour).
- Debug view readouts add `S … z c m i`; readouts carry `ExcludeFromSaliency`.
- New scene `HS_Saliency` (`Editor/SaliencySceneBuilder.cs`, Tools ▸ Head Pose ▸ Build Milestone 3 Test Scene):
  four stations of top/bottom pairs differing in one factor each (SIZE, CONTRAST, MOTION with `SaliencyMover`,
  IMPORTANCE); `Assets/Settings/TargetImportance.asset` (enemy 1.0, key 0.8, door 0.6, neutral 0.3, decor 0.1).
  Added to Build Settings.
- `Tools/run_unity_tests.sh`: runs from WSL with the Windows editor; `GPU=1` drops `-nographics` so the
  rendered tests run; skipped tests are no longer printed as FAIL.
- Docs: README Module 3, `PLAN.md` (estimator, milestone 3, E2/E3, schema), project guide (`Readme.asset`; also
  corrected "HS_ scenes: logging is Off" — they log every frame).
- Verified (Unity 6000.6.2f1, Windows, from WSL): edit mode 64/65 pass + 1 skipped (the no-GPU fallback test),
  play mode 8/8, with the GPU and a **cold shader cache**; under `-nographics` 63 + 7 pass and the 3 rendered tests
  skip. Screenshot of `HS_Saliency` reviewed. **Not yet run on the Quest 2.**

### 2026-11-28 — HeadPoseTest: Record On Play off
- Set by the user: a recording starts only with A / L or with the task, so each task run is its own recording.
  README and `Readme.asset` updated to match.

### 2026-11-28 — Milestone 2 headset run (Quest 2) and fixes from it
Run by the user on the Quest 2 over Link; all controls, the camera fix, the arrow and the recordings worked.
Three recordings (`D:\Unity\SessionLogs\P00`), all pass `check_session_log.py`; HS scenes 71.8 Hz, no dropped
frame numbers. Head-only (E1) results, single participant P00:

| Scene | Trials | Accuracy (scored frames) | Median time to target |
| --- | --- | --- | --- |
| HS_AngularGrid | 32 | 92 % (≈ 98 % without the first U25 / D25 trials) | 0.46 s |
| HS_Spacing | 12 | 100 % | 0.72 s (10° pair ≈ 2 s) |
| HeadPoseTest | 10 | 93 % (BACK 50 % / 82 %: 3 s cue too short for 180°) | 0.59 s |

- Pair competition while looking at a pair (both H > 0): 5° 97 %, 10° 95 %, 15° 60 %, 20° 39 %, 30° 1 % —
  instructed aiming still picks the right one even at 5°; free viewing is ambiguous below ~15–20° (for S/M/B).
- H of the head target vs head speed: ≈ 0.9 below 10 °/s, 0.6 at 60–120 °/s, 0.3–0.46 above 120 °/s.
- FAR never selected; PEEK selected when looked at; BEHIND selected in 9 frames (0.1 %) because of eye height.

Problems found and fixed (not re-run on the headset at the time; re-checked 2026-12-31):
- Eye height was 1.08–1.22 m in the HS scenes (scenes assume 1.6 m), so targets sat ~9° high and BEHIND showed
  under NEAR. New `Scripts/EyeHeightCalibration.cs` (added by `HeadPoseBootstrap`): once a headset is tracked
  (after 0.5 s), and again at each task start, moves the XR Origin so the eyes are at 1.6 m. Logs
  `eye_height_calibrated:head=…,shift=…`. Does nothing without a tracked headset (tests, simulator).
- `HeadPoseTest` XR Origin was raised to y = 1 m (head at 2.3 m): now 0; Camera Offset 1.6 m like the HS scenes
  (the earlier "1.0 m Camera Offset" note was wrong — it was the origin).
- `HeadPoseTest` task: hold 6 s, settle 2.5 s (BACK is 180° away), also in the scene builder / setup.

### 2026-11-28 — Task direction arrow; longer cues in HS_Spacing
- `InstructedTargetTask`: head-locked orange chevron (drawn on top, 1.5 m ahead, ~11° off-centre towards the cue)
  while the cued target is > `arrowShowAngle` (20°) from head forward; hidden otherwise and when the task ends.
  Options: *Show Direction Arrow*, *Arrow Show Angle*. Cue text adds "follow the orange arrow".
- `HS_Spacing` task: hold 6 s, settle 2.5 s (was 3 s / 1 s) — its stations surround the viewer. Builder takes
  `holdSeconds` / `settleSeconds`.
- New play-mode test: arrow shows for a cue behind the viewer, hides when looking at it and when the task ends.

### 2026-11-28 — A toggles recording; X freed
- `Scripts/SessionLogger.cs`: right primary (A) now starts **and** stops a recording, like L. The left-primary (X)
  stop binding is removed; X is unassigned.
- Hints updated everywhere: `ControlHints`, HUD (`A stop` while recording), `HS_` info boards, Session Logs window,
  `Readme.asset`, README.

### 2026-11-28 — Quest button hints in the scenes
- `Scripts/ControlHints.cs`: one pair of hint lines (Quest buttons, keyboard keys) used by every board.
- Task status board (all three scenes) shows both lines while idle; `HS_AngularGrid` / `HS_Spacing` info boards
  (scenes and `HeadSignalSceneBuilder`) show both instead of keys only; HUD shows `A / L = record` and `X stop`
  while recording; the Session Logs window mentions A / X.

### 2026-11-28 — Scenes in the Hierarchy on open; in-editor project guide
- `Editor/ProjectStartup.cs`: once per editor launch (not in batch mode), opens `HeadPoseTest` if nothing is open
  and lists the other Build Settings scenes beneath it **unloaded** (one XR rig at a time). Leaves non-test scenes
  alone; never discards unsaved work. Menu: Tools ▸ Head Pose ▸ Show All Test Scenes.
- `Assets/Readme.asset` (shown in the Inspector on open by the template's `ReadmeEditor`) rewritten as the project
  guide: start here, how a scene runs, scenes, controls, tasks for Milestones 1 / 1b / 2, where data is stored.
  The template's *Remove Readme Assets* button was removed so the guide cannot be deleted by a click.
- README: link to the guide, scenes open automatically, new *Where data is stored (by milestone)* section.

### 2026-11-28 — Controller buttons for the task, head-signal view and HUD
- `Scripts/Attention/InstructedTargetTask.cs`: right secondary (B) starts / aborts the task, like T; the board
  prompt says "T or B (right controller)".
- `Scripts/Attention/HeadSignalDebugView.cs`: left secondary (Y) shows / hides the view, like G.
- `Scripts/HeadPoseHud.cs`: left trigger shows / hides the head-pose HUD, like U.
- All bound by usage (`<XRController>{RightHand|LeftHand}/...`), on by default via *Controller Controls*.
- Verified: compiles; edit- and play-mode tests pass (Unity 6000.6.2f1, Windows). **Buttons not yet tested on the Quest 2.**

### 2026-11-28 — Recordings now saved to D:\Unity\SessionLogs
- `Scripts/SessionLogger.cs`: added *Editor Log Root* (default `D:\Unity\SessionLogs`), used by `RootFolder()` and
  therefore by `LogRootFolder`, the log viewer and the checker. Builds still use `persistentDataPath/SessionLogs`.
  Existing recordings under the project folder are left alone; only new recordings use the new root.
- Verified in Unity 6000.6.2f1 batch mode: no compile errors; editor probe confirmed `SessionLogger.LogRootFolder`
  resolves to `D:\Unity\SessionLogs` and the scene serializes the same value. **Not yet verified with a real
  recording** (no headset); press right A / L in Play, then check Tools ▸ Head Pose ▸ Session Logs.

### 2026-11-28 — Controller controls for recording and quitting
- `Scripts/SessionLogger.cs`: three Input System actions bound by usage so they work with OpenXR and the XR
  Interaction Simulator: right primary (A) starts a recording when idle, left primary (X) ends the current
  recording, right trigger ends gameplay (`EditorApplication.isPlaying = false` in the editor, `Application.Quit()`
  in a build). Enabled/disabled with the component; keyboard L toggle kept. Quit closes any open recording first.
- Verified in Unity 6000.6.2f1 batch mode: no compile errors; a temporary editor probe confirmed all three actions
  are created, enabled, have the expected `<XRController>{...}` bindings, and resolve to controls on simulated
  left/right controllers. **Button presses not yet tested with a real headset.**
- Scene note: *Record On Play* is currently enabled on the Session Logger, so a recording is already running when
  Play starts — press left X to close it before right A can start a new one.


### 2026-11-28 — Fix VR camera stuck facing one direction
- Root cause: `HeadPoseSceneSetup` forced the XR Interaction Simulator to auto-instantiate
  on every editor compile. With a headset connected, the simulator's
  `SimulatedDeviceLifecycleManager` (`m_RemoveOtherHMDDevices: 1`) removed the real
  OpenXR HMD and fed the camera's Input System `TrackedPoseDriver` a static simulated HMD.
- Fix: the simulator is opt-in. The setup script now writes
  `m_AutomaticallyInstantiateSimulatorPrefab: 0` (so it cannot silently re-enable on
  compile), the settings asset ships with 0, and the simulator prefab no longer removes
  other HMD devices (`m_RemoveOtherHMDDevices: 0`) as a second layer of protection.
- No-headset testing still works: tick Project Settings ▸ XR Plug-in Management ▸ XR
  Interaction Toolkit ▸ Automatically Instantiate Simulator Prefab, then hold right mouse
  to look and WASD/QE to move.
- Verified: config assertions RED before / GREEN after; Unity 6000.6.2f1 batch-mode import
  exit 0, no compile errors, setting unchanged after import. **Headset rotation not yet
  verified on device** — tick the README checklist.

### 2026-11-28 — Milestone 2: head signal `H` (branch `milestone-2-head-signal`)
- Runtime code moved into an assembly definition `Assets/Scripts/HeadPose.asmdef` so tests can reference it.
- `Scripts/Attention/AttentionTarget.cs`: marks candidates; static registry; size from a single collider
  (unaffected by rotation and by static batching), else renderer bounds.
- `Scripts/Attention/HeadSignalMath.cs`: angle, angular radius, alignment, stability, angular velocity, EMA.
- `Scripts/Attention/HeadSignal.cs`: per-target θ, size-corrected angle, range (10 m), occlusion (5 rays),
  cone (15°), stability-weighted `H`, dwell, head target + its dwell; writes `est_target`/`est_conf`
  (head-only E1 estimator) and `est_head_*`, `est_H_/theta_/dwell_<id>` columns; scene-view cone gizmo.
- `Scripts/Attention/HeadSignalDebugView.cs` (G): head-locked cone ring, tint by H, per-target readouts.
- `Scripts/Attention/InstructedTargetTask.cs` (T): cued trials with fixation rest, accuracy/latency scoring,
  logs trial/instructed target/events, records itself.
- `Scripts/FitTextToBox.cs`: board text never overflows. HUD: `HEAD TARGET` line, U hides the panel.
- SessionLogger: column providers registered statically (before the logger exists), column set read once per
  recording; `RootOverride` for tests; angular velocity via `HeadSignalMath`.
- Scenes: new `HS_AngularGrid`, `HS_Spacing` (`Editor/HeadSignalSceneBuilder.cs`, Tools ▸ Head Pose ▸ Build
  Milestone 2 Test Scenes); `HeadPoseTest` upgraded (six objects are targets, no longer static; Head Signal rig).
  All in Build Settings.
- Tests: `Assets/Tests/EditMode` (34) and `Assets/Tests/PlayMode` (5); `Tools/run_unity_tests.sh` runs both headless.
- Bugs found and fixed while testing: MaterialPropertyBlock in a field initializer (Unity forbids it);
  target radius wrong in Play because static batching rewrites renderer bounds (cue ring was drawn inside the
  target and H used too-small sizes); board text overflowing; labels/readouts mis-sized.
- Verified: all 39 tests pass headless (Unity 6000.6.2f1, Linux); screenshots of every scene reviewed;
  a task recording passes `Tools/check_session_log.py` (72.0 Hz, 102 columns, all events).
  **Not yet run on the Quest 2.**

### 2026-11-28 — Milestone 1b: per-frame session logger (optional)
- `Scripts/SessionLogger.cs`: one CSV row per frame in the `PLAN.md` §4 schema (48 base columns),
  plus `session.json` metadata. Nothing is written until a recording is started: press **L** in Play
  (or tick *Record On Play*). HUD title shows `REC mm:ss`.
- *Session Logger* inspector: **Logging Rate** dropdown (Off / **Every frame** (default) / 10–120 Hz; a fixed
  rate writes at most one row per frame, plus every frame with an event; angular velocity still uses every
  frame) and **Target Frame Rate** (Device default / 60 / **72** (default) / 80 / 90 / 120 Hz). Headset: requested
  through Meta Quest Display Utilities (enabled for Windows by the setup script; falls back to a warning to set it
  in the Meta Quest Link app). No headset: caps the editor frame rate with VSync off, restored on exit.
- Output: `SessionLogs/<participant>/<participant>_<session>_<yyyyMMdd-HHmmss>/{frames.csv, session.json}`
  under `D:\Unity\SessionLogs` in the editor (configurable via *Editor Log Root* on the Session Logger),
  `persistentDataPath/SessionLogs/` on device. Outside the repo, so no participant data is git-ignored by accident.
- Samples in `LateUpdate` at execution order 10000; invariant culture; `t_unix_ms` from a stopwatch
  anchored to UTC at start (monotonic); head pose world space; angular velocity deg/s, world axes;
  controllers = Input System grip pose converted to world space.
- Static API for later milestones: `SetTrial`, `SetInstructedTarget`, `SetEstimate`, `LogEvent`,
  and `RegisterColumns(ISessionLogColumns)` for per-object estimator columns (`Scripts/SessionLogColumns.cs`).
  Gaze columns are written blank until Milestone 5.
- `Editor/HeadPoseSimulatorSetup.cs` renamed `HeadPoseSceneSetup.cs` (menu: Tools ▸ Head Pose ▸ Update Test Scene);
  it now also adds the *Session Logger* object to `HeadPoseTest`. Scene builder adds it too.
- **Tools ▸ Head Pose ▸ Session Logs** (`Editor/SessionLogWindow.cs`, `Editor/SessionLogCheck.cs`): lists every
  recording by participant, newest first, with OK / issues status; details pane shows metadata, the same
  checks as the Python script, events, and buttons for Show in folder / Open CSV / Copy Python command.
  Refreshes on focus, live while recording, and selects + checks a recording as soon as it stops.
- `Tools/check_session_log.py`: checks a recording (columns, row count, monotonic frames/time,
  unit quaternions, frame rate, dropped frames, controller tracking).
- Verified: runtime + editor scripts compile (dotnet build against the project's Unity references);
  Python and C# checkers tested on a synthetic recording (identical results). **Not yet run in Unity or on the headset.**

### 2026-11-28 — XR Interaction Simulator (test without a headset)
- Copied the XRI 3.7.0 **XR Interaction Simulator** sample into
  `Assets/Samples/XR Interaction Toolkit/3.7.0/` (standard Package Manager location).
- Added `Editor/HeadPoseSimulatorSetup.cs` (since renamed `HeadPoseSceneSetup.cs`; runs on load, and from Tools ▸ Head Pose ▸
  Update Test Scene): spawns the simulator automatically in Play mode, **editor only**;
  replaces the camera's legacy SpatialTracking `TrackedPoseDriver` with the Input System
  `TrackedPoseDriver` (`<XRHMD>/centerEye*`), which follows both the simulated HMD and a real headset.
- `HeadPoseTestSceneBuilder` now adds the Input System driver too.
- Verified in the editor (2026-11-28): compiles, simulator spawns on Play and drives the HUD. Not yet checked in the headset.
- Also committed Unity-generated settings from the 6000.6.2f1 editor (XRI/XR simulation/Composition Layers settings, OpenXR editor settings, quality-settings migration with 4× MSAA on PC, Unity Purchasing removed from the manifest).

### 2026-11-27 — Fix HUD text hidden behind its background
- Milestone 1 code review. Bug: `AddComponent<HeadPoseText>()` runs `OnEnable → Apply()`
  before `drawOnTop` is set, and `Apply()` only applied it when creating the material.
  The HUD text got queue 3000 / ZTest LessEqual, so the opaque background
  (queue 4000 / ZTest Always) drew over it — the panel would show no numbers.
- Fix in `HeadPoseText.Apply()`: set `_ZTest` and `renderQueue` from `drawOnTop` on every call.
- Verified headless (editor probe): HUD text queue 4001 / ZTest Always, background 4000 /
  Always, scene labels unchanged at 3000 / LessEqual. Not yet checked in the headset.

### 2026-11-27 — `74edcac` Docs: README, plan and this file
- Rewrote the top of `README.md`: repo purpose, link to `PLAN.md` and the ML repo,
  device roles, milestone status table, toolchain. Removed conversational wording.
- Added `CURRENT_STATE.md` (this file).

### 2026-11-27 — `5bea508` Add PLAN.md
- `PLAN.md`: scope (non-ML only; ML in its own repo), hardware roles
  (Quest Pro = validation only), estimator definition, milestones,
  shared logging schema, experiments E1–E6, open items.

### 2026-11-27 — Repo moved to `Honours-VR-Experiments-Non_ML_Approach`
- Same history as the earlier `Honours-VR-Experiments` repo (HEAD `268b293`).
- Verified: clean clone imports and compiles headless with exit code 0.

### 2026-11-27 — `268b293` Milestone 1 VR fixes
- Added `HeadPoseText.cs` and `Resources/HeadPoseUnlit.shader` for stereo-correct URP text.
- Reworked `HeadPoseHud.cs` (auto-fit text, signed angles, quaternion line) and the scene builder.
- Regenerated `HeadPoseTest.unity`; added it to Build Settings.

### 2026-11-27 — `d88c8cd` Runnable with Quest Link out of the box
- Committed full Unity project: XR settings (OpenXR loader, package settings), URP assets,
  packages manifest and lock, ProjectSettings, `.gitignore`.
- Added `Editor/HeadPoseProjectSetup.cs` (re-applies OpenXR config).

### 2026-11-27 — `6b41274` Generated Milestone 1 test scene
- Committed `HeadPoseTest.unity`, materials and script `.meta` files.

### 2026-11-27 — `00571b1` Milestone 1 scene and HUD
- Added `HeadPoseTracker.cs`, `HeadPoseHud.cs`, `HeadPoseBootstrap.cs`,
  `Editor/HeadPoseTestSceneBuilder.cs`; README run instructions.

### 2026-11-27 — `3c9fb92` Initial commit
- README stub.
