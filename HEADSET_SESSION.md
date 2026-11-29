# Headset session checklist — Milestones 1–4 (Quest 2 over Link)

One sitting that covers everything not yet checked on the headset (see *Not verified on the headset* in
`CURRENT_STATE.md`). About 60–75 minutes. Work top to bottom; tick boxes as you go and note anything odd in the
issue log at the end. Branch: `milestone-4-behaviour-fusion` (contains Milestones 2–4).

Participant id **P00** (pilot, yourself). Recordings go to `D:\Unity\SessionLogs\P00\`.
Load **one scene at a time** (right-click in the Hierarchy ▸ Load / Unload Scene).

---

## 0. Before putting the headset on (10 min)

- [ ] `git pull` in `Honours-VR-Experiments-Non_ML_Approach-milestone-4-behaviour-fusion`; open it in Unity 6000.6.2f1; Console has no compile errors
- [ ] Meta Quest Link app ▸ Settings ▸ General ▸ OpenXR Runtime: **Meta Quest Link is active**
- [ ] Quest 2 charged; USB 3 cable; boundary and floor height set; play space clear for one step in each direction
- [ ] Session Logger *Participant Id* = `P00` in each scene you record (it is per scene)
- [ ] Note the Link refresh rate (Link app ▸ Devices ▸ Graphics preferences): ______ Hz (scenes ask for 72 Hz)

### 0.1 Simulator auto-add, without the headset first

- [ ] Quest **unplugged**, Link app **closed**: press Play in `HeadPoseTest`. After ~1 s Console says
      `[HeadPose] No headset (…): XR Interaction Simulator added`; right mouse looks around. Stop Play.
- [ ] Quest **unplugged**, Link app **running**: press Play. Note what the Console says: ______________________
      (expected: simulator added — no real head device). Stop Play.

---

## 1. `HeadPoseTest` — Milestone 1 + Milestone 2 fixes (10 min)

Connect the Quest, start Link in the headset, wait for the Link home, recenter facing forward (hold the Meta
button), then press Play.

- [ ] Console says **`Headset active`** and no simulator is added; the view follows your head (not stuck)
- [ ] Console shows `eye_height_calibrated` (or the HUD POS y jumps to ≈ 1.6 about 0.5 s after tracking starts)

Milestone 1 checks (README *Things to do to test*):

- [ ] Look at FIXED BOX: POS y ≈ **1.6**, YAW ≈ 0, FWD ≈ (0, 0, 1) — *was the rig-height bug: head at 2.3 m*
- [ ] LEFT / RIGHT: YAW ≈ −90 / +90, FWD x ≈ −1 / +1
- [ ] UP / DOWN: PITCH negative looking up, positive looking down
- [ ] Tilt: ROLL positive tilting left; YAW stays put
- [ ] Step towards / away from FIXED BOX: POS z rises and falls
- [ ] Head still 5 s: numbers steady
- [ ] HUD readable; left trigger hides / shows it

Then tick the **Acceptance checklist** in README Module 1 (all nine boxes) — it has never been ticked formally.

Task:

- [ ] Press **B**: the task records itself. Follow the orange ring / arrow (10 trials). BACK is now held 6 s with 2.5 s
      settle — last time it scored 50 % / 82 %.
      Result: overall ____ %   BACK ____ %   median time ____ s

---

## 2. `HS_AngularGrid` and `HS_Spacing` — eye-height fix (10 min)

Last run the eyes were at 1.08–1.22 m, so targets sat ~9° high and BEHIND showed under NEAR.

`HS_AngularGrid`:

- [ ] HUD POS y ≈ 1.6 after calibration; the centre sphere C0 is straight ahead at eye level
- [ ] Press **B**, run the task. Result: ____ % (last run 92 %, ≈ 98 % without the first U25 / D25 trials)

`HS_Spacing`:

- [ ] At the occlusion station BEHIND is fully hidden behind NEAR (it was visible under it); BEHIND never turns green
- [ ] Press **B**, run the task. Result: ____ % (last run 100 %)

---

## 3. `HS_Saliency` — Milestone 3 (15 min)

Select **Head Signal ▸ Saliency Signal ▸ Contrast Method** *before* pressing Play.

Run 1 — **Material**:

- [ ] Debug view is on at start (**Y** toggles it). Each readout has the line `S … z c m i`
- [ ] Face each station: only that station's factor differs between top and bottom
      SIZE: z ☐   CONTRAST: c ☐   MOTION: m ☐   IMPORTANCE: i ☐
- [ ] MO_MOVING: `m` rises while it moves, jumps to 1 when it starts after a pause, falls to 0 while still
- [ ] Turn your head quickly past the spheres: `m` stays ≈ 0 for every sphere (head turns never count)
- [ ] Record **A**, ~60 s looking at each station in turn, **A** to stop

Run 2 — **Rendered** (stop Play, change the method, Play again):

- [ ] `c` of CT_LOW rises a little (shading now counts); CT_HIGH stays high
- [ ] HUD and readouts never flicker
- [ ] Frame rate feels smooth; record **A** ~60 s as above, **A** to stop. Frame rate from the checker: ______ Hz

---

## 4. `AttentionRoom` — Milestone 4 (25 min)

Press Play, recenter facing the pedestals. Debug view is on at start (**Y** toggles it). Hide the HUD (**left trigger**) — the objects are
~30° below eye level and the HUD sits low.

- [ ] Five objects within reach on pedestals (DOOR, KEY, NEUTRAL, BRIGHT, MOVING); FIX (blue ball) ahead on the wall
- [ ] Readouts show `B … r h w x` and `A … (raw …)`

Selection:

- [ ] Look at each object: it turns green and is marked `(attention)` within ~0.2 s
      DOOR ☐ KEY ☐ NEUTRAL ☐ BRIGHT ☐ MOVING ☐ FIX ☐
- [ ] Look between two neighbours and jitter your head slightly: the choice does not flicker
- [ ] Look up and away from everything: the green goes off after ~0.3–0.5 s

Behaviour cues:

- [ ] Reach slowly towards an object without touching: `h` rises before your hand arrives
- [ ] Touch it: `h` ≈ 1 and the readout shows `intent: reach`
- [ ] Head between two objects, reach for one: that one becomes the attended object
- [ ] **Pointing ray:** step back ~1 m, aim a controller at BRIGHT from the side. `r` rises when the controller
      points *at* it ☐, or only when aimed noticeably *below* it ☐ (the second means there is no pointer pose and the
      grip pose is used; note it)
- [ ] Walk a step towards an object: `w` rises briefly; leaning or swaying alone keeps `w` at 0

Interactions (grip):

- [ ] Grip on the DOOR: it rattles (locked); `x` jumps
- [ ] Grip on the KEY: it spins (taken)
- [ ] Grip on the DOOR again: it opens; `intent: interact` shows for ~1 s; `x` fades over a few seconds
- [ ] Grip while only pointing at a far object (not touching): counts as an attempt (`x` rises a little)

Tasks (choose with **X**, run with **B**; each records itself):

| Task | Do | Attended-object accuracy | Head-only accuracy | Intent rate |
| --- | --- | --- | --- | --- |
| LOOK AND REACH | look and reach for each cued object | ____ % | ____ % | ____ % |
| LOOK WITHOUT ACTING | look only, hands by your sides | ____ % | ____ % | ____ % (expect ≈ 0) |
| EYES ONLY | head on FIX, move only your eyes | ____ % | ____ % | ____ % |

- [ ] Fusion conditions (optional if time allows): set **Attention Estimator ▸ Terms** to **H**, then **H+S**, and run
      LOOK AND REACH once each. Accuracy: H ____ %   H+S ____ %   H+S+B (above) ____ %

---

## 5. After the session (10 min)

- [ ] Check every recording: `python3 Tools/check_session_log.py "D:\Unity\SessionLogs"` (newest), or
      **Tools ▸ Head Pose ▸ Session Logs** — all OK, ~72 Hz, no dropped frames
- [ ] In one AttentionRoom recording, the first row's `event` has `fusion_config`, `behaviour_config` and
      `saliency_config`; `est_target` matches `est_attention_target`
- [ ] Copy the results above and the issue log into a new dated entry in `CURRENT_STATE.md`; tick what passed
      in its *Not verified on the headset* list and in README

## Issue log

| Scene | What happened | Expected | Severity |
| --- | --- | --- | --- |
|  |  |  |  |
|  |  |  |  |
|  |  |  |  |
