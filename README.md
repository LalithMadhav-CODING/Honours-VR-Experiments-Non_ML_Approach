# Honours VR Experiments

## Module 1 — HeadPoseTracking / Milestone 1

Target: Meta Quest 2 + Quest Link (USB) + Unity 6 (6000.x) + XR Interaction Toolkit + OpenXR.

Goal: read live headset position, rotation and forward direction and see them **inside the headset**, against stationary reference objects.

### What is in this repo

- `Assets/Scripts/HeadPoseTracker.cs` — your original implementation: logs `HEAD POSE | ...` once per second and draws a green forward ray in the Scene view.
- `Assets/Scripts/HeadPoseHud.cs` — a **head-locked** info panel: a large dark square with light text, fixed in your view at ~2 m. Shows POS (x,y,z), YPR (pitch/yaw/roll), FWD (x,y,z) and QUAT (x,y,z,w) at 10 Hz.
- `Assets/Scripts/HeadPoseBootstrap.cs` — on Play, finds the XR camera, adds `HeadPoseTracker` if missing, and points the HUD at the camera. No manual script attachment needed.
- `Assets/Scenes/HeadPoseTest.unity` — the generated test scene, ready to open.
- `Assets/Materials/*.mat` — pastel materials used by that scene (URP shaders).
- `Assets/Editor/HeadPoseTestSceneBuilder.cs` — Editor menu that regenerates the scene and materials if needed.

### Open the test scene

1. In Unity 6, open/create a project and install: **XR Plug-in Management**, **OpenXR Plugin**, **XR Interaction Toolkit** (Meta OpenXR optional). A **Universal 3D (URP)** project is recommended: the committed materials use URP shaders. If your project uses the Built-in Render Pipeline, run the builder menu below once so the materials are recreated with the Standard shader.
2. Project Settings → XR Plug-in Management → **PC, Mac and Linux Standalone** → enable **OpenXR**. Add the **Oculus Touch Controller Profile** under OpenXR → Windows.
3. In the Meta Quest Link desktop app: Settings → General → OpenXR Runtime → **Set Meta Quest Link as active**.
4. Open `Assets/Scenes/HeadPoseTest.unity`. It contains:
   - a soft sage floor, flat pastel ambient light and a directional light with soft shadows;
   - a **FIXED BOX** (stationary blue cube at 3 m) — your world reference;
   - stationary targets **LEFT, RIGHT, BACK, UP, DOWN** with labels;
   - a **Test Tasks Board** with the checklist below;
   - a **Head Pose Bootstrap** object.
5. In the scene: **GameObject → XR → XR Origin (VR)**. Remove/disable any other `Main Camera`; the XR camera must be tagged `MainCamera`. The bootstrap discovers it automatically.
6. Connect the Quest 2 by USB, launch Quest Link, open `HeadPoseTest`, press Play, put on the headset.

### Things to do to test

1. Look straight at **FIXED BOX**. POS should settle around the room-scale offset; FWD should point toward it.
2. Turn left until **LEFT** is centred. YPR yaw should change by roughly +/−90°, FWD x should flip sign.
3. Turn right until **RIGHT** is centred. Yaw should move the opposite way.
4. Look up at **UP**, then down at **DOWN**. YPR pitch should change sign between them.
5. Tilt your head left/right without turning. Roll (YPR z) should change; yaw should stay near its previous value.
6. Step closer to, then farther from, FIXED BOX. POS should change; the box itself never moves.
7. Leave your head still for 5 seconds. The numbers should be steady, not drifting.

Keep the XR Origin stationary during tests 2–7: if the origin moves, POS changes reflect origin motion, not head movement. Euler angles wrap at 0°/360°, so prefer QUAT and FWD for continuity checks. Head pose is not eye gaze.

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
| No info panel in headset | XR camera tagged `MainCamera`; `Head Pose Bootstrap` present |
| Panel unreadable / too small | Select `Head Pose Bootstrap`, raise HUD `panelWidth`, `panelHeight`, or lower `distance` |
| Camera does not move | XR Origin (VR) present with Tracked Pose Driver; no second Main Camera |
| Black screen | Meta Link set as active OpenXR runtime; OpenXR enabled for Windows standalone |
| Headset not detected | USB 3 cable and Quest Link launched |
| Green ray not visible | Scene view with Gizmos enabled (it is Scene-view only, not in-headset) |

Send a screenshot of XR Plug-in Management settings and the Console output if any check fails.
