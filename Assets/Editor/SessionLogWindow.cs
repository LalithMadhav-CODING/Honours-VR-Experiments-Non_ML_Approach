#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools ▸ Head Pose ▸ Session Logs — every recording under D:\Unity\SessionLogs (editor),
/// newest first, each checked like Tools/check_session_log.py. Refreshes when
/// the window gets focus and whenever a recording stops.
/// </summary>
public class SessionLogWindow : EditorWindow
{
    private sealed class Recording
    {
        public string Folder;
        public string Name;
        public SessionLogMeta Meta;
        public DateTime CsvWriteTime;
        public long CsvLength;
        public SessionLogReport Report; // null = not checked yet
    }

    private readonly List<Recording> recordings = new List<Recording>();
    private string selectedFolder;
    private Vector2 listScroll, detailScroll;
    private GUIStyle rich, richBold, wrap;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const string Green = "#5DBB63", Red = "#E5534B", Amber = "#D9A441", Grey = "#9AA0A6";

    [MenuItem("Tools/Head Pose/Session Logs")]
    public static void Open()
    {
        var w = GetWindow<SessionLogWindow>("Session Logs");
        w.minSize = new Vector2(640, 320);
        w.Show();
    }

    private void OnEnable()
    {
        SessionLogger.RecordingStopped += OnRecordingStopped;
        Refresh();
    }

    private void OnDisable() => SessionLogger.RecordingStopped -= OnRecordingStopped;

    private void OnFocus() => Refresh();

    // While a recording is running, keep its row count live.
    private void OnInspectorUpdate()
    {
        if (SessionLogger.IsRecording) { Refresh(); Repaint(); }
    }

    private void OnRecordingStopped(string folder)
    {
        selectedFolder = folder;
        Refresh();
        Recording r = Selected();
        if (r != null) Check(r);
        Repaint();
    }

    // ---------------- data ----------------

    private void Refresh()
    {
        string root = SessionLogger.LogRootFolder;
        var old = recordings.ToDictionary(r => r.Folder);
        recordings.Clear();
        if (!Directory.Exists(root)) return;

        foreach (string csv in Directory.GetFiles(root, "frames.csv", SearchOption.AllDirectories))
        {
            string folder = Path.GetDirectoryName(csv);
            var info = new FileInfo(csv);
            if (old.TryGetValue(folder, out Recording known) &&
                known.CsvWriteTime == info.LastWriteTimeUtc && known.CsvLength == info.Length)
            {
                known.Meta = SessionLogMeta.Load(folder);
                recordings.Add(known);
                continue;
            }
            recordings.Add(new Recording
            {
                Folder = folder,
                Name = Path.GetFileName(folder),
                Meta = SessionLogMeta.Load(folder),
                CsvWriteTime = info.LastWriteTimeUtc,
                CsvLength = info.Length,
            });
        }
        recordings.Sort((a, b) => b.CsvWriteTime.CompareTo(a.CsvWriteTime));
    }

    private Recording Selected() => recordings.FirstOrDefault(r => r.Folder == selectedFolder);

    private static bool IsLive(Recording r) =>
        SessionLogger.CurrentFolder != null &&
        Path.GetFullPath(SessionLogger.CurrentFolder) == Path.GetFullPath(r.Folder);

    private static void Check(Recording r)
    {
        try { r.Report = SessionLogCheck.Analyse(r.Folder, r.Meta, IsLive(r)); }
        catch (Exception e)
        {
            r.Report = new SessionLogReport();
            r.Report.Problems.Add("could not read: " + e.Message);
        }
    }

    // ---------------- GUI ----------------

    private void Styles()
    {
        if (rich != null) return;
        rich = new GUIStyle(EditorStyles.label) { richText = true };
        richBold = new GUIStyle(EditorStyles.boldLabel) { richText = true };
        wrap = new GUIStyle(EditorStyles.label) { richText = true, wordWrap = true };
    }

    private void OnGUI()
    {
        Styles();
        DrawToolbar();

        if (recordings.Count == 0)
        {
            EditorGUILayout.HelpBox(
                "No recordings yet.\n\n" +
                "1. Select 'Session Logger' in the HeadPoseTest scene and set Logging Rate (default: Every frame).\n" +
                "2. Press Play, then L to start and stop recording (or A on the right controller).\n\n" +
                "Recordings are saved to:\n" + SessionLogger.LogRootFolder, MessageType.Info);
            return;
        }

        EditorGUILayout.BeginHorizontal();
        DrawList();
        DrawDetails();
        EditorGUILayout.EndHorizontal();
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(60))) Refresh();
        if (GUILayout.Button("Check all", EditorStyles.toolbarButton, GUILayout.Width(70)))
        {
            foreach (Recording r in recordings) Check(r);
        }
        if (GUILayout.Button("Open folder", EditorStyles.toolbarButton, GUILayout.Width(80)))
        {
            Directory.CreateDirectory(SessionLogger.LogRootFolder);
            EditorUtility.RevealInFinder(SessionLogger.LogRootFolder + Path.DirectorySeparatorChar);
        }
        GUILayout.FlexibleSpace();
        if (SessionLogger.IsRecording)
            GUILayout.Label(string.Format(Inv, "<color={0}>● REC {1:F0} s</color>", Red, SessionLogger.RecordingSeconds), rich);
        GUILayout.Label(recordings.Count + " recordings", EditorStyles.miniLabel);
        EditorGUILayout.EndHorizontal();
    }

    private void DrawList()
    {
        listScroll = EditorGUILayout.BeginScrollView(listScroll, GUILayout.Width(Mathf.Max(300, position.width * 0.42f)));
        string participant = null;
        foreach (Recording r in recordings.OrderBy(x => Participant(x)).ThenByDescending(x => x.CsvWriteTime))
        {
            string p = Participant(r);
            if (p != participant)
            {
                participant = p;
                GUILayout.Space(4);
                GUILayout.Label(p, EditorStyles.boldLabel);
            }

            bool isSelected = r.Folder == selectedFolder;
            Rect rect = EditorGUILayout.GetControlRect(false, 20);
            if (isSelected) EditorGUI.DrawRect(rect, new Color(0.24f, 0.48f, 0.9f, 0.35f));
            string duration = r.Meta != null && r.Meta.duration_s > 0
                ? r.Meta.duration_s.ToString("F0", Inv) + " s" : "";
            var st = Status(r);
            const float statusWidth = 95f, durationWidth = 50f;
            GUI.Label(new Rect(rect.x + 6, rect.y, statusWidth, rect.height),
                string.Format("<color={0}>{1} {2}</color>", st.colour, st.dot, st.text), rich);
            // Folder name minus the participant prefix: S01_20261128-143012
            string shortName = r.Name.StartsWith(p + "_") ? r.Name.Substring(p.Length + 1) : r.Name;
            GUI.Label(new Rect(rect.x + 6 + statusWidth, rect.y, rect.width - statusWidth - durationWidth - 6, rect.height), shortName);
            GUI.Label(new Rect(rect.xMax - durationWidth, rect.y, durationWidth, rect.height), duration, EditorStyles.miniLabel);

            if (Event.current.type == EventType.MouseDown && rect.Contains(Event.current.mousePosition))
            {
                selectedFolder = r.Folder;
                if (r.Report == null || IsLive(r)) Check(r);
                Event.current.Use();
                Repaint();
            }
        }
        EditorGUILayout.EndScrollView();
    }

    private void DrawDetails()
    {
        detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
        Recording r = Selected();
        if (r == null)
        {
            GUILayout.Label("Select a recording.", EditorStyles.centeredGreyMiniLabel);
            EditorGUILayout.EndScrollView();
            return;
        }
        if (r.Report == null) Check(r);

        GUILayout.Label(r.Name, EditorStyles.largeLabel);
        var s = Status(r);
        GUILayout.Label(string.Format("<color={0}><b>{1}</b></color>", s.colour,
            IsLive(r) ? "Recording in progress" : r.Report.Ok ? "OK — all checks passed" :
            r.Report.Problems.Count + " problem(s)"), rich);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Re-check")) Check(r);
        if (GUILayout.Button("Show in folder")) EditorUtility.RevealInFinder(Path.Combine(r.Folder, "frames.csv"));
        if (GUILayout.Button("Open CSV")) EditorUtility.OpenWithDefaultApp(Path.Combine(r.Folder, "frames.csv"));
        if (GUILayout.Button("Copy Python command"))
        {
            string rel = MakeRelative(r.Folder);
            EditorGUIUtility.systemCopyBuffer = "python3 Tools/check_session_log.py \"" + rel + "\"";
            ShowNotification(new GUIContent("Copied"));
        }
        EditorGUILayout.EndHorizontal();

        if (r.Report.Problems.Count > 0)
        {
            GUILayout.Space(6);
            GUILayout.Label("Problems", EditorStyles.boldLabel);
            foreach (string pr in r.Report.Problems)
                GUILayout.Label(string.Format("<color={0}>•</color> {1}", Red, pr), wrap);
        }

        GUILayout.Space(6);
        GUILayout.Label("Recording", EditorStyles.boldLabel);
        SessionLogMeta m = r.Meta;
        if (m != null)
        {
            Row("Participant / session", m.participant_id + " / " + m.session_id);
            Row("Default task", m.default_task);
            Row("Started", LocalTime(m.start_utc));
            Row("Ended", string.IsNullOrEmpty(m.end_utc) ? (IsLive(r) ? "still recording" : "—") : LocalTime(m.end_utc));
            Row("Duration / frames", m.duration_s.ToString("F1", Inv) + " s / " + m.frames_written.ToString("N0", Inv));
            Row("Headset", string.IsNullOrEmpty(m.headset) ? "—" : m.headset);
            Row("XR loader", string.IsNullOrEmpty(m.xr_loader) ? "none (simulator / no XR)" : m.xr_loader);
            Row("Display refresh", m.display_refresh_hz > 0 ? m.display_refresh_hz.ToString("F0", Inv) + " Hz" : "unknown");
            Row("Logging / target fps", (m.logging_rate ?? "—") + " / " + (m.target_frame_rate ?? "—"));
            Row("Scene / Unity", m.scene + " / " + m.unity_version);
            Row("Columns", (m.columns?.Length ?? 0) + "  (schema " + m.schema_version + ")");
        }

        GUILayout.Space(6);
        GUILayout.Label("Data", EditorStyles.boldLabel);
        foreach (string line in r.Report.Summary) GUILayout.Label(line, wrap);

        if (r.Report.Events.Count > 0)
        {
            GUILayout.Space(6);
            GUILayout.Label("Events", EditorStyles.boldLabel);
            foreach (string e in r.Report.Events) GUILayout.Label(e, EditorStyles.miniLabel);
        }

        GUILayout.Space(8);
        EditorGUILayout.SelectableLabel(r.Folder, EditorStyles.miniLabel);
        EditorGUILayout.EndScrollView();
    }

    private void Row(string label, string value)
    {
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label(label, GUILayout.Width(150));
        EditorGUILayout.SelectableLabel(value ?? "—", GUILayout.Height(EditorGUIUtility.singleLineHeight));
        EditorGUILayout.EndHorizontal();
    }

    private (string dot, string colour, string text) Status(Recording r)
    {
        if (IsLive(r)) return ("●", Red, "REC");
        if (r.Report == null)
        {
            if (r.Meta == null) return ("●", Red, "no json");
            if (string.IsNullOrEmpty(r.Meta.end_utc)) return ("●", Amber, "unclosed");
            return ("○", Grey, "unchecked");
        }
        return r.Report.Ok ? ("●", Green, "OK") : ("●", Red, r.Report.Problems.Count + (r.Report.Problems.Count == 1 ? " issue" : " issues"));
    }

    private static string Participant(Recording r) =>
        r.Meta != null && !string.IsNullOrEmpty(r.Meta.participant_id)
            ? r.Meta.participant_id
            : Path.GetFileName(Path.GetDirectoryName(r.Folder));

    private static string LocalTime(string isoUtc)
    {
        if (DateTime.TryParse(isoUtc, Inv, DateTimeStyles.RoundtripKind, out DateTime t))
            return t.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", Inv);
        return isoUtc;
    }

    private static string MakeRelative(string folder)
    {
        string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string full = Path.GetFullPath(folder);
        return full.StartsWith(project) ? full.Substring(project.Length).TrimStart('/', '\\') : full;
    }
}
#endif
