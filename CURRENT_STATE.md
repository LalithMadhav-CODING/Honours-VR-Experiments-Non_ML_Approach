# Current State — Non-ML Approach

Living record of where this repo stands and every change made to it.
**Update this file in the same commit as any change**: refresh the snapshot,
then add a dated entry to the top of the change log.

---

## Snapshot (as of 2026-11-27)

**Active milestone:** 1b — per-frame CSV logger (not started).

| # | Milestone | State |
| --- | --- | --- |
| 1 | Head-pose acquisition, head-locked HUD, test room | Code done; compiles clean. **On-headset checklist not yet run.** |
| 1b | Per-frame CSV logger (shared schema, `PLAN.md` §4) | Not started |
| 2 | Head signal `H` | Not started |
| 3 | Saliency `S`, motion `M` | Not started |
| 4 | Behaviour `B`, fusion | Not started |
| 5 | Quest Pro validation | Not started |
| 6 | EEG integration | Not started |

**What works**
- Fresh clone opens and compiles in Unity 6000.6.2f1 with no manual setup
  (verified by headless batch-mode import, 2026-11-27; no tracked files changed by import).
- OpenXR on Windows Standalone, loader initialised on Play, Oculus Touch profile,
  single-pass instanced rendering.
- `HeadPoseTest` scene: XR Origin → Camera Offset → Main Camera with Tracked Pose Driver,
  fixed box, five direction targets, tasks board, head-locked HUD.

**Not verified**
- Behaviour inside the headset over Quest Link (README acceptance checklist).

**Known issues / to do**
- `productName` / `companyName` are still the URP template defaults.
- `SampleScene` is in Build Settings; `TutorialInfo/` and `Readme.asset` are template leftovers.
- Camera uses the legacy `UnityEngine.SpatialTracking.TrackedPoseDriver`; switch to the
  Input System `TrackedPoseDriver` before adding controller input.
- Android / standalone-Quest XR not configured (Link only).
- Pose is only logged to the Console once per second — no data file yet.

**Environment**
Unity 6000.6.2f1 · URP 17.6 · OpenXR 1.19 · XR Interaction Toolkit 3.7 · Meta OpenXR 2.7 ·
Input System 1.20 (active input handling: Input System only).

---

## Change log

Newest first. One entry per change set; reference the commit when there is one.

### 2026-11-27 — Docs: README, plan and this file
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
