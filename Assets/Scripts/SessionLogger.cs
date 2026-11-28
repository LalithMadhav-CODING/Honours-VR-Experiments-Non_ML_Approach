using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using Debug = UnityEngine.Debug;
using XRController = UnityEngine.InputSystem.XR.XRController;

/// <summary>
/// Milestone 1b: per-frame CSV logger in the shared schema (PLAN.md §4).
///
/// Pick a <see cref="loggingRate"/> (Off, Every frame, or a fixed rate), then
/// press <see cref="toggleKey"/> (or set <see cref="recordOnPlay"/>) to start
/// and stop a recording. Nothing is written until a recording is started.
/// <see cref="targetFrameRate"/> sets the headset refresh rate (Meta Quest
/// Display Utilities) or, without a headset, the editor frame rate.
/// Each recording is its own folder:
///
///   SessionLogs/&lt;participant&gt;/&lt;participant&gt;_&lt;session&gt;_&lt;yyyyMMdd-HHmmss&gt;/
///       frames.csv     one row per rendered frame
///       session.json   metadata: device, refresh rate, units, column list
///
/// In the editor recordings go to the folder set by <see cref="editorLogRoot"/>
/// (D:\Unity\SessionLogs by default); on a device it is under
/// Application.persistentDataPath/SessionLogs.
///
/// Other scripts mark what is happening with the static API:
/// <see cref="SetTrial"/>, <see cref="SetInstructedTarget"/>, <see cref="LogEvent"/>,
/// <see cref="SetEstimate"/>, and add columns with <see cref="RegisterColumns"/>.
/// </summary>
[DefaultExecutionOrder(10000)] // after everything else has moved this frame
[DisallowMultipleComponent]
public class SessionLogger : MonoBehaviour
{
    public const string SchemaVersion = "1.0";

    public enum LogRate
    {
        [InspectorName("Off")] Off = 0,
        [InspectorName("Every frame")] EveryFrame = -1,
        [InspectorName("10 Hz")] Hz10 = 10,
        [InspectorName("30 Hz")] Hz30 = 30,
        [InspectorName("60 Hz")] Hz60 = 60,
        [InspectorName("72 Hz")] Hz72 = 72,
        [InspectorName("90 Hz")] Hz90 = 90,
        [InspectorName("120 Hz")] Hz120 = 120,
    }

    public enum FrameRate
    {
        [InspectorName("Device default")] DeviceDefault = 0,
        [InspectorName("60 Hz")] Hz60 = 60,
        [InspectorName("72 Hz (Quest 2 default)")] Hz72 = 72,
        [InspectorName("80 Hz")] Hz80 = 80,
        [InspectorName("90 Hz")] Hz90 = 90,
        [InspectorName("120 Hz")] Hz120 = 120,
    }

    [Header("Logging")]
    [Tooltip("Off: never writes files. Every frame: one row per rendered frame (recommended). " +
             "A fixed rate writes at most one row per frame, so it cannot exceed the frame rate. " +
             "Frames with an event are always written.")]
    public LogRate loggingRate = LogRate.EveryFrame;
    [Tooltip("Start recording as soon as Play starts (otherwise press the toggle key).")]
    public bool recordOnPlay = false;
    [Tooltip("Starts / stops a recording.")]
    public Key toggleKey = Key.L;

    [Header("XR controller controls")]
    [Tooltip("Right primary button (A on Quest) starts a recording, left primary (X) ends it, " +
             "right trigger ends gameplay. The keyboard toggle above still works.")]
    public bool controllerControls = true;

    [Header("Frame rate (applies even when logging is Off)")]
    [Tooltip("Headset: requested refresh rate (needs the headset to support it; Link may also need it set " +
             "in the Meta Quest Link app). No headset / simulator: caps the editor frame rate, VSync off.")]
    public FrameRate targetFrameRate = FrameRate.Hz72;

    [Header("Session")]
    public string participantId = "P00";
    public string sessionId = "S01";
    [Tooltip("Task written until a script calls SetTrial().")]
    public string defaultTask = "free_view";

    [Header("Output")]
    [Tooltip("Editor-only recording root. Recordings go to D:\\Unity\\SessionLogs by default; " +
             "change this to move them. Builds use persistentDataPath/SessionLogs instead.")]
    public string editorLogRoot = @"D:\Unity\SessionLogs";
    [Tooltip("Seconds between disk flushes (rows are always kept in order).")]
    public float flushInterval = 1f;

    // ---------------- static API for other scripts ----------------

    public static SessionLogger Instance { get; private set; }
    public bool LoggingEnabled => loggingRate != LogRate.Off;
    public static bool IsRecording => Instance != null && Instance.writer != null;
    public static double RecordingSeconds =>
        IsRecording ? Instance.clock.Elapsed.TotalSeconds : 0.0;

    /// <summary>Folder of the recording in progress, or null.</summary>
    public static string CurrentFolder => IsRecording ? Instance.folder : null;

    /// <summary>Raised with the recording folder after a recording is closed.</summary>
    public static event Action<string> RecordingStopped;

    /// <summary>Where recordings are written (D:\Unity\SessionLogs in the editor).</summary>
    public static string LogRootFolder => RootFolder();

    /// <summary>Trial id and task name, written on every row until changed.</summary>
    public static void SetTrial(string trialId, string task)
    {
        if (Instance == null) return;
        Instance.trialId = trialId;
        Instance.task = task;
    }

    /// <summary>Ground-truth target for instructed tasks (blank = none).</summary>
    public static void SetInstructedTarget(string targetName)
    {
        if (Instance != null) Instance.instructedTarget = targetName;
    }

    /// <summary>Current estimator output (Milestone 2+).</summary>
    public static void SetEstimate(string target, float confidence)
    {
        if (Instance == null) return;
        Instance.estTarget = target;
        Instance.estConf = confidence;
    }

    /// <summary>One-off event on the next row, e.g. "stimulus_onset:LEFT".
    /// Several events in one frame are joined with '|'.</summary>
    public static void LogEvent(string evt)
    {
        if (Instance != null && !string.IsNullOrEmpty(evt)) Instance.pendingEvents.Add(evt);
    }

    /// <summary>Extra columns (estimator scores, ...). Can be called before the logger
    /// exists; takes effect at the next recording.</summary>
    public static void RegisterColumns(ISessionLogColumns provider)
    {
        if (provider != null && !Providers.Contains(provider)) Providers.Add(provider);
    }

    public static void UnregisterColumns(ISessionLogColumns provider) => Providers.Remove(provider);

    // ---------------- state ----------------

    private static readonly string[] BaseColumns =
    {
        // IDs
        "participant_id", "session_id", "trial_id", "task", "frame", "t_unity", "t_unix_ms",
        // Head (world space)
        "head_px", "head_py", "head_pz",
        "head_qx", "head_qy", "head_qz", "head_qw",
        "head_fx", "head_fy", "head_fz",
        "head_angvel_x", "head_angvel_y", "head_angvel_z",
        // Controllers (world space, grip pose)
        "ctrlL_tracked", "ctrlL_px", "ctrlL_py", "ctrlL_pz", "ctrlL_qx", "ctrlL_qy", "ctrlL_qz", "ctrlL_qw",
        "ctrlR_tracked", "ctrlR_px", "ctrlR_py", "ctrlR_pz", "ctrlR_qx", "ctrlR_qy", "ctrlR_qz", "ctrlR_qw",
        // Estimator (provider columns are inserted right after these)
        "est_target", "est_conf",
    };

    private static readonly string[] TailColumns =
    {
        // Reference gaze: eye-tracking headset only, blank otherwise (Milestone 5)
        "gaze_valid", "gaze_ox", "gaze_oy", "gaze_oz", "gaze_dx", "gaze_dy", "gaze_dz", "gaze_hit_object",
        "instructed_target",
        "event",
    };

    private static readonly List<ISessionLogColumns> Providers = new List<ISessionLogColumns>();
    private readonly List<ISessionLogColumns> activeProviders = new List<ISessionLogColumns>();
    private readonly List<int> activeCounts = new List<int>(); // column count per provider, fixed at start
    private readonly List<string> pendingEvents = new List<string>();
    private readonly SessionLogRow row = new SessionLogRow();
    private readonly Stopwatch clock = new Stopwatch();

    private Transform head;
    private StreamWriter writer;
    private SessionInfo info;
    private string folder;
    private long startUnixMs;
    private long framesWritten;
    private float nextFlush;
    private int columnCount;

    private string trialId = "";
    private string task;
    private string instructedTarget = "";
    private string estTarget = "";
    private float estConf = float.NaN;

    private bool havePrevious;
    private Quaternion previousRotation;
    private double previousTime;
    private Vector3 angularVelocity;
    private bool angularVelocityValid;
    private double nextSampleTime;

    private int savedTargetFrameRate;
    private int savedVSync;
    private bool frameRateApplied;

    private InputAction startRecordingAction;
    private InputAction stopRecordingAction;
    private InputAction quitAction;

    // ---------------- lifecycle ----------------

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[SessionLogger] A second SessionLogger was disabled.");
            enabled = false;
            return;
        }
        Instance = this;
        task = defaultTask;
    }

    private void Start()
    {
        ApplyFrameRate();
        if (LoggingEnabled && recordOnPlay) StartRecording();
    }

    private void Update()
    {
        if (LoggingEnabled)
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb[toggleKey].wasPressedThisFrame)
            {
                if (IsRecording) StopRecording();
                else StartRecording();
            }
        }

        if (!controllerControls || startRecordingAction == null) return;

        // Right A: start a recording when none is running.
        if (!IsRecording && startRecordingAction.WasPressedThisFrame())
            StartRecording();

        // Left X: end the current recording.
        if (IsRecording && stopRecordingAction.WasPressedThisFrame())
            StopRecording();

        // Right trigger: end gameplay. OnDisable closes an open recording first.
        if (quitAction.WasPressedThisFrame())
            EndGameplay();
    }

    // LateUpdate with a late execution order: the Tracked Pose Driver and all
    // gameplay scripts have already moved things this frame.
    private void LateUpdate()
    {
        if (writer == null) return;
        if (head == null) ResolveHead();

        // Angular velocity uses every frame, whatever the logging rate.
        double t = Time.unscaledTimeAsDouble;
        UpdateAngularVelocity(t);

        bool due = loggingRate == LogRate.EveryFrame || t >= nextSampleTime;
        if (due && loggingRate != LogRate.EveryFrame)
        {
            double interval = 1.0 / (int)loggingRate;
            nextSampleTime += interval;
            if (nextSampleTime <= t) nextSampleTime = t + interval; // fell behind: no burst
        }
        if (due || pendingEvents.Count > 0) WriteFrame(t);

        if (Time.unscaledTime >= nextFlush)
        {
            writer.Flush();
            nextFlush = Time.unscaledTime + flushInterval;
        }
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused && writer != null) writer.Flush();
    }

    private void OnEnable()
    {
        if (!controllerControls) return;
        if (startRecordingAction == null) CreateControllerActions();
        startRecordingAction.Enable();
        stopRecordingAction.Enable();
        quitAction.Enable();
    }

    private void OnDisable()
    {
        StopRecording();
        DisableControllerActions();
    }

    private void OnDestroy()
    {
        StopRecording();
        RestoreFrameRate();
        DisableControllerActions();
        startRecordingAction?.Dispose();
        stopRecordingAction?.Dispose();
        quitAction?.Dispose();
        if (Instance == this) Instance = null;
    }

    // Bound by usage so these work with a real OpenXR controller and with the
    // XR Interaction Simulator's simulated controllers.
    private void CreateControllerActions()
    {
        startRecordingAction = new InputAction("Start Recording", InputActionType.Button,
            "<XRController>{RightHand}/primaryButton");
        stopRecordingAction = new InputAction("Stop Recording", InputActionType.Button,
            "<XRController>{LeftHand}/primaryButton");
        quitAction = new InputAction("End Gameplay", InputActionType.Button,
            "<XRController>{RightHand}/triggerButton");
    }

    private void DisableControllerActions()
    {
        quitAction?.Disable();
        stopRecordingAction?.Disable();
        startRecordingAction?.Disable();
    }

    private static void EndGameplay()
    {
#if UNITY_EDITOR
        // Stopping Play calls OnDisable, which closes an open recording first.
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---------------- frame rate ----------------

    private void ApplyFrameRate()
    {
        savedTargetFrameRate = Application.targetFrameRate;
        savedVSync = QualitySettings.vSyncCount;
        frameRateApplied = true;
        int hz = (int)targetFrameRate;

        // Without a headset (simulator / flat screen). Ignored by the XR compositor.
        if (hz > 0)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = hz;
        }

        XRDisplaySubsystem display = RunningDisplay();
        if (display == null || hz <= 0) return;

        string actual = display.TryGetDisplayRefreshRate(out float now) ? now.ToString("F0", CultureInfo.InvariantCulture) : "?";
        if (Mathf.Approximately(now, hz)) return;

        bool requested = false;
        var feature = UnityEngine.XR.OpenXR.OpenXRSettings.Instance != null
            ? UnityEngine.XR.OpenXR.OpenXRSettings.Instance.GetFeature<UnityEngine.XR.OpenXR.Features.Meta.DisplayUtilitiesFeature>()
            : null;
        if (feature != null && feature.enabled)
            requested = UnityEngine.XR.OpenXR.Features.Meta.MetaOpenXRDisplaySubsystemExtensions
                .TryRequestDisplayRefreshRate(display, hz);

        if (requested)
            Debug.Log("[SessionLogger] Requested headset refresh rate " + hz + " Hz (was " + actual + " Hz).");
        else
            Debug.LogWarning("[SessionLogger] Could not set headset refresh rate to " + hz + " Hz (running at " + actual +
                             " Hz). Set it in the Meta Quest Link app (Devices ▸ Graphics preferences) instead.");
    }

    private void RestoreFrameRate()
    {
        if (!frameRateApplied) return;
        Application.targetFrameRate = savedTargetFrameRate;
        QualitySettings.vSyncCount = savedVSync;
        frameRateApplied = false;
    }

    private static XRDisplaySubsystem RunningDisplay()
    {
        var displays = new List<XRDisplaySubsystem>();
        SubsystemManager.GetSubsystems(displays);
        foreach (XRDisplaySubsystem d in displays)
            if (d.running) return d;
        return null;
    }

    // ---------------- recording ----------------

    public void StartRecording()
    {
        if (writer != null || !LoggingEnabled) return;
        ResolveHead();

        DateTime startUtc = DateTime.UtcNow;
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string pid = Sanitise(participantId, "P00");
        string sid = Sanitise(sessionId, "S01");
        folder = Path.Combine(RootFolder(), pid, pid + "_" + sid + "_" + stamp);

        try
        {
            Directory.CreateDirectory(folder);
            writer = new StreamWriter(Path.Combine(folder, "frames.csv"), false,
                new UTF8Encoding(false), 1 << 16) { NewLine = "\n" };
        }
        catch (Exception e)
        {
            Debug.LogError("[SessionLogger] Could not create " + folder + ": " + e.Message);
            writer = null;
            return;
        }

        activeProviders.Clear();
        activeProviders.AddRange(Providers);
        List<string> columns = BuildColumns();
        columnCount = columns.Count;
        writer.WriteLine(string.Join(",", columns));

        startUnixMs = new DateTimeOffset(startUtc).ToUnixTimeMilliseconds();
        clock.Restart();
        framesWritten = 0;
        havePrevious = false;
        angularVelocityValid = false;
        nextSampleTime = Time.unscaledTimeAsDouble;
        nextFlush = Time.unscaledTime + flushInterval;
        pendingEvents.Insert(0, "recording_start");

        info = new SessionInfo
        {
            schema_version = SchemaVersion,
            participant_id = participantId,
            session_id = sessionId,
            default_task = defaultTask,
            folder = Path.GetFileName(folder),
            start_utc = startUtc.ToString("o", CultureInfo.InvariantCulture),
            start_unix_ms = startUnixMs,
            unity_version = Application.unityVersion,
            app_version = Application.version,
            platform = Application.platform.ToString(),
            scene = SceneManager.GetActiveScene().name,
            xr_loader = XRSettings.loadedDeviceName,
            headset = HeadsetName(),
            display_refresh_hz = RefreshRate(),
            logging_rate = loggingRate == LogRate.EveryFrame ? "every_frame" : ((int)loggingRate) + "_hz",
            target_frame_rate = targetFrameRate == FrameRate.DeviceDefault ? "device_default" : ((int)targetFrameRate) + "_hz",
            coordinate_space = "Unity world space, metres, left-handed, +Y up, +Z forward",
            rotation_format = "quaternion x,y,z,w (primary); head_f* = head forward unit vector",
            angular_velocity_units = "deg/s, world axes, from frame-to-frame rotation (every rendered frame, whatever the logging rate); blank on first frame",
            row_rule = "every_frame: one row per rendered frame. N_hz: at most one row per frame on an N Hz schedule, plus any frame with an event",
            time_columns = "t_unity = Time.unscaledTimeAsDouble (s); t_unix_ms = UTC wall clock at sampling (ms, monotonic within a recording)",
            controller_pose = "grip pose from Input System XRController, converted to world space; blank when not tracked",
            columns = columns.ToArray(),
        };
        WriteInfo();

        Debug.Log("[SessionLogger] Recording to " + folder);
    }

    public void StopRecording()
    {
        if (writer == null) return;
        try
        {
            writer.Flush();
            writer.Dispose();
        }
        catch (Exception e)
        {
            Debug.LogError("[SessionLogger] Error closing log: " + e.Message);
        }
        writer = null;
        clock.Stop();

        info.end_utc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        info.end_unix_ms = startUnixMs + (long)clock.Elapsed.TotalMilliseconds;
        info.duration_s = clock.Elapsed.TotalSeconds;
        info.frames_written = framesWritten;
        WriteInfo();

        Debug.Log("[SessionLogger] Stopped: " + framesWritten + " frames, " +
                  clock.Elapsed.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture) + " s → " + folder +
                  "\nCheck it: Tools ▸ Head Pose ▸ Session Logs");
        RecordingStopped?.Invoke(folder);
    }

    private List<string> BuildColumns()
    {
        List<string> columns = new List<string>(BaseColumns);
        activeCounts.Clear();
        foreach (ISessionLogColumns p in activeProviders)
        {
            // Read once per recording: providers may fix their column set here.
            IReadOnlyList<string> names = p.ColumnNames;
            activeCounts.Add(names.Count);
            columns.AddRange(names);
        }
        columns.AddRange(TailColumns);
        return columns;
    }

    private void UpdateAngularVelocity(double t)
    {
        if (head == null) return;
        Quaternion q = head.rotation;
        angularVelocityValid = havePrevious && t > previousTime;
        if (angularVelocityValid) angularVelocity = HeadSignalMath.AngularVelocity(previousRotation, q, (float)(t - previousTime));
        previousRotation = q;
        previousTime = t;
        havePrevious = true;
    }

    private void WriteFrame(double t)
    {
        double unixMs = startUnixMs + clock.Elapsed.TotalMilliseconds;

        row.Clear();
        row.Add(participantId);
        row.Add(sessionId);
        row.Add(trialId);
        row.Add(task);
        row.Add((long)Time.frameCount);
        row.Add(t);
        row.Add(unixMs, "0.###");

        if (head != null)
        {
            Vector3 p = head.position;
            Quaternion q = head.rotation;
            Vector3 f = head.forward;
            row.Add(p.x); row.Add(p.y); row.Add(p.z);
            row.Add(q.x); row.Add(q.y); row.Add(q.z); row.Add(q.w);
            row.Add(f.x); row.Add(f.y); row.Add(f.z);

            if (angularVelocityValid)
            {
                row.Add(angularVelocity.x); row.Add(angularVelocity.y); row.Add(angularVelocity.z);
            }
            else
            {
                row.AddBlank(3);
            }
        }
        else
        {
            row.AddBlank(13);
        }

        WriteController(XRController.leftHand);
        WriteController(XRController.rightHand);

        row.Add(estTarget);
        row.Add(estConf);

        for (int i = 0; i < activeProviders.Count; i++)
        {
            ISessionLogColumns p = activeProviders[i];
            int before = row.Count;
            int expected = activeCounts[i];
            p.WriteValues(row);
            int written = row.Count - before;
            if (written < expected) row.AddBlank(expected - written);
            else if (written > expected)
                Debug.LogError("[SessionLogger] " + p.GetType().Name + " wrote " + written +
                               " values for " + expected + " columns; the CSV is now misaligned.");
        }

        row.AddBlank(8); // gaze: filled in Milestone 5
        row.Add(instructedTarget);
        row.Add(pendingEvents.Count > 0 ? string.Join("|", pendingEvents) : "");
        pendingEvents.Clear();

        writer.WriteLine(row.Text);
        framesWritten++;
    }

    private void WriteController(XRController controller)
    {
        bool tracked = controller != null && controller.added && controller.isTracked.isPressed;
        row.Add(tracked);
        if (!tracked)
        {
            row.AddBlank(7);
            return;
        }

        // Device poses are in tracking space; the camera's parent (Camera Offset) is that space.
        Vector3 p = controller.devicePosition.ReadValue();
        Quaternion q = controller.deviceRotation.ReadValue();
        Transform space = head != null ? head.parent : null;
        if (space != null)
        {
            p = space.TransformPoint(p);
            q = space.rotation * q;
        }
        row.Add(p.x); row.Add(p.y); row.Add(p.z);
        row.Add(q.x); row.Add(q.y); row.Add(q.z); row.Add(q.w);
    }

    // ---------------- helpers ----------------

    private void ResolveHead()
    {
        Camera cam = Camera.main;
        head = cam != null ? cam.transform : null;
    }

    private void WriteInfo()
    {
        try
        {
            File.WriteAllText(Path.Combine(folder, "session.json"),
                JsonUtility.ToJson(info, true), new UTF8Encoding(false));
        }
        catch (Exception e)
        {
            Debug.LogError("[SessionLogger] Could not write session.json: " + e.Message);
        }
    }

    /// <summary>Tests: write recordings here instead of SessionLogs/. Null = default.</summary>
    public static string RootOverride;

    private static string RootFolder()
    {
        if (!string.IsNullOrEmpty(RootOverride)) return RootOverride;
#if UNITY_EDITOR
        // Keep participant data outside the repo. Static callers (the log viewer)
        // use the default even when no SessionLogger instance exists.
        string root = Instance != null && !string.IsNullOrWhiteSpace(Instance.editorLogRoot)
            ? Instance.editorLogRoot
            : @"D:\Unity\SessionLogs";
        return Path.GetFullPath(root);
#else
        return Path.Combine(Application.persistentDataPath, "SessionLogs");
#endif
    }

    private static string Sanitise(string s, string fallback)
    {
        if (string.IsNullOrWhiteSpace(s)) return fallback;
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s.Trim().Replace(' ', '_');
    }

    private static string HeadsetName()
    {
        UnityEngine.XR.InputDevice hmd = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        if (hmd.isValid) return hmd.name;
        var simulated = UnityEngine.InputSystem.InputSystem.GetDevice<UnityEngine.InputSystem.XR.XRHMD>();
        return simulated != null ? simulated.name : "none";
    }

    private static float RefreshRate()
    {
        var displays = new List<XRDisplaySubsystem>();
        SubsystemManager.GetSubsystems(displays);
        foreach (XRDisplaySubsystem d in displays)
            if (d.running && d.TryGetDisplayRefreshRate(out float hz)) return hz;
        return 0f;
    }

    [Serializable]
    private class SessionInfo
    {
        public string schema_version;
        public string participant_id;
        public string session_id;
        public string default_task;
        public string folder;
        public string start_utc;
        public long start_unix_ms;
        public string end_utc;
        public long end_unix_ms;
        public double duration_s;
        public long frames_written;
        public string unity_version;
        public string app_version;
        public string platform;
        public string scene;
        public string xr_loader;
        public string headset;
        public float display_refresh_hz;
        public string logging_rate;
        public string target_frame_rate;
        public string row_rule;
        public string coordinate_space;
        public string rotation_format;
        public string angular_velocity_units;
        public string time_columns;
        public string controller_pose;
        public string[] columns;
    }
}
