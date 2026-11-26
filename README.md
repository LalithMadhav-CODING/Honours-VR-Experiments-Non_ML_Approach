# Honours VR Experiments

## Module 1 — HeadPoseTracking / Milestone 1

Target: Meta Quest 2 + Quest Link (USB) + Unity 6 (6000.x) + XR Interaction Toolkit + OpenXR.

Goal: read live headset position, rotation and forward direction and see them **inside the headset**, against stationary reference objects.

### What is in this repo

This is a complete Unity 6 project — clone/open the repo folder in Unity Hub, no manual package or XR setup needed.

- `Assets/Scenes/HeadPoseTest.unity` — the test scene, with **XR Origin → Camera Offset → Main Camera** already present and tracked by a Tracked Pose Driver.
- `Assets/XR/` — OpenXR enabled for Windows standalone, with the Oculus Touch Controller Profile.
- `Assets/Scripts/HeadPoseTracker.cs` — your original implementation: logs `HEAD POSE | ...` once per second and draws a green forward ray in the Scene view.
- `Assets/Scripts/HeadPoseHud.cs` — a **head-locked** info panel: a large dark rectangle with light text, fixed ~2 m ahead and slightly below your line of sight so it does not hide what you look at. Shows POS (x,y,z in metres), PITCH / YAW / ROLL (degrees, -180 to 180), FWD (x,y,z) and QUAT (x,y,z,w) at 10 Hz. It is built when you press Play, so it is not visible in edit mode.
- `Assets/Scripts/HeadPoseText.cs` + `Assets/Resources/HeadPoseUnlit.shader` — stereo-capable URP text rendering for the panel, labels and board.
- `Assets/Scripts/HeadPoseBootstrap.cs` — on Play, finds the XR camera and points the HUD at it. No script attachment needed.
- `Assets/Materials/*.mat` — pastel materials (URP shaders).
- `Assets/Editor/HeadPoseTestSceneBuilder.cs` — regenerates the scene and XR Origin if needed.
- `Assets/Editor/HeadPoseProjectSetup.cs` — re-applies the OpenXR configuration if needed.
- `Packages/manifest.json` + `packages-lock.json` — XR Plug-in Management, OpenXR, XR Interaction Toolkit, Meta OpenXR.

### Run it

1. Open this repo folder as a project in Unity 6 Hub (first import may take a few minutes).
2. Open `Assets/Scenes/HeadPoseTest.unity` (Unity may open a different or empty scene first).
3. In the Meta Quest Link desktop app: Settings → General → OpenXR Runtime → **Set Meta Quest Link as active**. This is the one thing that must be set on the PC and cannot be stored in the project.
4. Connect the Quest 2 by USB 3, accept the data-access prompt, and start Quest Link from inside the headset. Wait until you see the Link home environment, **then** press **Play** in Unity.
   - Set your floor height in the headset's boundary setup; the scene uses a floor-level tracking origin.
   - Face the direction you want to be "forward" and recenter in the headset (hold the Meta button) so FIXED BOX is in front of you.
5. The scene contains a soft sage floor, a stationary **FIXED BOX** straight ahead, targets **LEFT** and **RIGHT** (90°), **BACK** (180°), **UP** and **DOWN** (about 45°), a Test Tasks Board to the front-left and the head-locked info panel. Positions assume a standing eye height of about 1.6 m.

### Things to do to test

1. Stand at the centre and look straight at **FIXED BOX**. POS y should be about your eye height, YAW near 0, FWD near (0, 0, 1).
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
| Camera does not move | XR Origin (VR) present with Tracked Pose Driver; no second Main Camera |
| Black screen | Meta Link set as active OpenXR runtime; Link started before pressing Play; OpenXR enabled for Windows standalone |
| Numbers frozen at zero | Headset awake and being worn; stop Play, restart Link, press Play again |
| Floor too high or low | Redo floor height in the headset's boundary setup |
| Headset not detected | USB 3 cable and Quest Link launched |
| Green ray not visible | Scene view with Gizmos enabled (it is a debug ray, not drawn in the headset) |

Send a screenshot of XR Plug-in Management settings and the Console output if any check fails.
