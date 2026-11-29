# Plan — Non-ML Attention Estimator

Honours project: **Intent-aware game control using gaze estimation and EEG motor imagery.**
Gaze estimation answers *which object*; EEG motor imagery answers *which action*.

This repository is the **non-ML** branch of the gaze side: a hand-weighted,
software-only attention estimator that runs without an eye tracker.
The ML gaze predictor lives in a separate repository
(`Honours-VR-Experiments-ML_Approach`). The two repos share the logging format
below so that the same recordings can feed both, and so this estimator can serve
as a baseline in the ML repo's ablation study.

> Claim we make: *we estimate the likely attended object from head pose, scene
> saliency, motion and behaviour.* Claim we do **not** make: *we measure eye gaze.*

---

## 1. Hardware roles

| Device | Role | Eye tracking used? |
| --- | --- | --- |
| Meta Quest 2 (Quest Link, USB) | Development and deployment target | No (has none) |
| Meta Quest Pro | **Validation only** — reference gaze to score the estimator | Yes, logged as ground truth, never an input |
| EEG headset | Motor-imagery intention (Milestone 5) | — |

The estimator must never read Quest Pro gaze at run time. Gaze columns are
written to the log for offline scoring only.

---

## 2. The estimator

For every candidate object *i*, each frame:

```
A_i = w_h·H_i + w_s·S_i + w_b·B_i        all terms in [0, 1]
S_i = (w_size·S_size + w_contrast·S_contrast + w_motion·S_motion + w_importance·S_importance) / Σw
```

Motion and novelty, first planned as a separate term `M`, are the motion factor of `S` (decided 2026-11-29,
following the four saliency factors of the approach document). Each factor is logged on its own, so `M` can
still be given its own weight in the fusion (Milestone 4) or the ablations.

| Term | Meaning | Source |
| --- | --- | --- |
| `H_i` head alignment | `1 - θ_i / θ_cone`, where `θ_i` is the angle between head forward and the direction to the object; 0 outside the cone. Modulated by head stability (low angular velocity → higher). | XR camera pose |
| `S_i` saliency | Four factors per visible object (not only in the cone): **size** (angular diameter), **contrast** (luminance / colour vs. background; two methods, chosen per run: *Material* = material colour vs. the surface behind, *Rendered* = pixels of a small image rendered from the head), **motion** (object's own angular speed, approach weighted ×2, onset boost when it starts moving / appears), **game importance** (per-category table, changeable from game state). No image model. | Renderer / bounds / materials, object velocity, importance table |
| `B_i` behaviour | Controller ray alignment (low weight), walking direction, proximity, recent interaction. | Controllers, XR Origin |

**Target selection:** highest `A_i` above a confidence threshold, held for a
minimum dwell time; switching to another object needs a margin over the current
target (hysteresis). Scores are smoothed (EMA) to stop frame-to-frame flicker.

**Weights:** start hand-set (e.g. head-dominant), then **fit them** on the
Quest Pro recordings with logistic regression over the same four features.
"Hand-set vs. fitted weights" is itself a result.

**EEG fusion (Milestone 5):** act only when `G ≥ T_g` **and** `E ≥ T_e`, with the
target held stable over the EEG classification window.

---

## 3. Milestones

| # | Milestone | Deliverable | Status |
| --- | --- | --- | --- |
| 1 | **Head-pose acquisition** — live position, rotation, forward; head-locked HUD; test room | `HeadPoseTest` scene, `HeadPoseTracker`, `HeadPoseHud` | **Code done; on-headset checklist in README still to be ticked** |
| 1b | **Data logger** — per-frame CSV in the shared schema (§4); session/participant IDs | `SessionLogger`, `SessionLogs/` output | Code done (off by default) |
| 2 | **Head signal `H`** — angular velocity, attention cone, angular distance to each tagged object, dwell | `AttentionTarget` component, `HeadSignal`, cone gizmo | **Done** — verified on Quest 2 2026-11-28 (E1 head-only results in `CURRENT_STATE.md`) |
| 3 | **Saliency `S`** — size, contrast (Material / Rendered, selectable), motion + onset, game importance | `SaliencySignal`, `RenderedContrastCamera`, `TargetImportanceTable`, `HS_Saliency` scene | **Code done** (2026-11-29), tests pass; not yet run on the headset |
| 4 | **Behaviour `B` + fusion** — controller/movement cues, weighted score, smoothing, hysteresis; debug overlay showing scores | `AttentionEstimator` | — |
| 5 | **Validation on Quest Pro** — log reference gaze alongside the estimator | Scored recordings, accuracy report | — |
| 6 | **EEG integration** — timestamp sync, target + intention fusion, game actions | `IntentController` | — |
| 7 | **Full game-control study** | Results chapter | — |

---

## 4. Shared logging schema (keep identical in the ML repo)

One row per rendered frame, CSV, UTF-8, invariant culture (`.` decimal).

| Column group | Columns |
| --- | --- |
| IDs | `participant_id, session_id, trial_id, task, frame, t_unity, t_unix_ms` |
| Head | `head_px, head_py, head_pz, head_qx, head_qy, head_qz, head_qw, head_fx, head_fy, head_fz, head_angvel_x, head_angvel_y, head_angvel_z` |
| Controllers | `ctrlL_*`, `ctrlR_*` (position, rotation, tracked flag) |
| Estimator | `est_target, est_conf, est_A_<object>…` (and the `H/S/B` terms per object; `S` also per factor: `est_S_size_/contrast_/motion_/importance_<object>`) |
| Reference gaze (Quest Pro only, blank otherwise) | `gaze_valid, gaze_ox, gaze_oy, gaze_oz, gaze_dx, gaze_dy, gaze_dz, gaze_hit_object` |
| Ground truth for instructed tasks | `instructed_target` |
| Events | `event` (stimulus onset, interaction, EEG decision…) |

Store quaternions as the primary orientation; Euler angles are for display only.

---

## 5. Experiments

| ID | Question | Conditions | Main metrics |
| --- | --- | --- | --- |
| E1 | How good is head direction alone? | `H` only | Object accuracy vs. instructed target, top-3 accuracy |
| E2 | Does saliency help? | `H + S` (and per factor; Material vs. Rendered contrast) | Δ accuracy over E1 |
| E3 | Does behaviour help? | `H + S + B` | Δ accuracy over E2; peripheral-stimulus reaction time |
| E4 | How close to real gaze? | All variants vs. Quest Pro gaze | Angular error (°), object agreement, selection latency, false selections |
| E5 | Fusion with EEG | Estimator + MI classifier | Successful actions, false activations |
| E6 | Full control vs. baselines | Estimator+EEG vs. controller vs. Quest Pro gaze+EEG | Completion time, errors, workload (NASA-TLX), usability (SUS) |

Tasks inside the test room: fixed-target looking, free viewing, visual search
("find the key"), and peripheral/moving stimuli at 10–50° offsets.
Report results **per participant** (and mean ± SD), not pooled frames.

---

## 6. Open items / risks

- [ ] Confirm Quest Pro gaze can be logged from Unity (Meta OpenXR eye-gaze
      feature or Meta XR SDK), at what rate, and with a validity flag. E4 depends on it.
- [ ] Decide participant numbers (pilot first).
- [ ] Choose the EEG device and the motor-imagery classes (left/right hand?).
- [ ] Ethics approval before any participant sessions.
- [ ] Verify the cited papers (Petrou et al. 2026; Xu et al. CVPR 2018; Hu et al. EHTask;
      Yashin et al. ETRA 2025; Palanichamy et al. 2026) directly — the reading list came
      from a ChatGPT conversation.
- Known limitation: eye movements without head movement, and covert peripheral
  attention, are invisible to this estimator. E4 quantifies how much that costs.
