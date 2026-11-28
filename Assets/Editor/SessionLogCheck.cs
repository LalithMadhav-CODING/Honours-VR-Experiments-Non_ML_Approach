#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

/// <summary>
/// C# port of Tools/check_session_log.py, used by the Session Logs window.
/// Streams frames.csv once and reports a summary plus any problems.
/// </summary>
public sealed class SessionLogReport
{
    public readonly List<string> Summary = new List<string>();
    public readonly List<string> Problems = new List<string>();
    public readonly List<string> Events = new List<string>();
    public int Rows;
    public double DurationSeconds;
    public double MedianHz;
    public bool Ok => Problems.Count == 0;

    public const int MaxEventsShown = 200;
}

/// <summary>session.json, as written by SessionLogger.</summary>
[Serializable]
public class SessionLogMeta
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
    public string[] columns;

    public static SessionLogMeta Load(string folder)
    {
        string path = Path.Combine(folder, "session.json");
        if (!File.Exists(path)) return null;
        try { return JsonUtility.FromJson<SessionLogMeta>(File.ReadAllText(path)); }
        catch { return null; }
    }
}

public static class SessionLogCheck
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static SessionLogReport Analyse(string folder, SessionLogMeta meta, bool stillRecording)
    {
        var r = new SessionLogReport();
        string csvPath = Path.Combine(folder, "frames.csv");
        if (meta == null) r.Problems.Add("session.json missing or unreadable");
        if (!File.Exists(csvPath))
        {
            r.Problems.Add("frames.csv missing");
            return r;
        }

        string[] header;
        var dts = new List<double>();
        var speeds = new List<double>();
        int badLength = 0, firstBad = -1, headMissing = 0, nonIncreasing = 0, unixBackwards = 0;
        bool lastRowBad = false;
        long skipped = 0;
        double worstQ = 0, yMin = double.MaxValue, yMax = double.MinValue;
        int trackedL = 0, trackedR = 0, eventCount = 0;
        string firstEvent = null;
        long? firstFrame = null, prevFrame = null;
        double? firstT = null, prevT = null, prevUnix = null;

        // Share access so a file still being written can be read.
        using (var fs = new FileStream(csvPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var reader = new StreamReader(fs, Encoding.UTF8))
        {
            string line = reader.ReadLine();
            if (line == null)
            {
                r.Problems.Add("frames.csv is empty");
                return r;
            }
            header = SplitCsv(line).ToArray();
            if (meta != null && meta.columns != null && !header.SequenceEqual(meta.columns))
                r.Problems.Add("frames.csv header differs from session.json 'columns'");

            var col = new Dictionary<string, int>();
            for (int i = 0; i < header.Length; i++) col[header[i]] = i;
            int C(string name)
            {
                if (col.TryGetValue(name, out int i)) return i;
                if (!r.Problems.Contains("missing column " + name)) r.Problems.Add("missing column " + name);
                return -1;
            }

            int iFrame = C("frame"), iT = C("t_unity"), iUnix = C("t_unix_ms");
            int iQx = C("head_qx"), iQy = C("head_qy"), iQz = C("head_qz"), iQw = C("head_qw");
            int iPy = C("head_py");
            int iWx = C("head_angvel_x"), iWy = C("head_angvel_y"), iWz = C("head_angvel_z");
            int iL = C("ctrlL_tracked"), iR = C("ctrlR_tracked"), iEvent = C("event");

            while ((line = reader.ReadLine()) != null)
            {
                if (line.Length == 0) continue;
                List<string> v = SplitCsv(line);
                r.Rows++;
                lastRowBad = v.Count != header.Length;
                if (lastRowBad)
                {
                    badLength++;
                    if (firstBad < 0) firstBad = r.Rows;
                    continue;
                }

                if (TryLong(v, iFrame, out long frame))
                {
                    if (firstFrame == null) firstFrame = frame;
                    if (prevFrame != null)
                    {
                        if (frame <= prevFrame) nonIncreasing++;
                        else skipped += frame - prevFrame.Value - 1;
                    }
                    prevFrame = frame;
                }
                if (TryNum(v, iT, out double t))
                {
                    if (firstT == null) firstT = t;
                    if (prevT != null && t > prevT) dts.Add(t - prevT.Value);
                    prevT = t;
                }
                if (TryNum(v, iUnix, out double unix))
                {
                    if (prevUnix != null && unix < prevUnix) unixBackwards++;
                    prevUnix = unix;
                }

                if (TryNum(v, iQx, out double qx) && TryNum(v, iQy, out double qy) &&
                    TryNum(v, iQz, out double qz) && TryNum(v, iQw, out double qw))
                    worstQ = Math.Max(worstQ, Math.Abs(Math.Sqrt(qx * qx + qy * qy + qz * qz + qw * qw) - 1));
                else
                    headMissing++;

                if (TryNum(v, iPy, out double y))
                {
                    yMin = Math.Min(yMin, y);
                    yMax = Math.Max(yMax, y);
                }
                if (TryNum(v, iWx, out double wx) && TryNum(v, iWy, out double wy) && TryNum(v, iWz, out double wz))
                    speeds.Add(Math.Sqrt(wx * wx + wy * wy + wz * wz));

                if (iL >= 0 && v[iL] == "1") trackedL++;
                if (iR >= 0 && v[iR] == "1") trackedR++;

                if (iEvent >= 0 && v[iEvent].Length > 0)
                {
                    eventCount++;
                    if (firstEvent == null) firstEvent = v[iEvent];
                    if (r.Events.Count < SessionLogReport.MaxEventsShown)
                        r.Events.Add("frame " + v[iFrame] + ":  " + v[iEvent]);
                }
            }
        }

        // ---- problems ----
        if (stillRecording && lastRowBad)
        {
            badLength--; // half-written final line of a live recording
            r.Rows--;
        }
        if (badLength > 0)
            r.Problems.Add(badLength + " rows have the wrong number of values (first at data row " + firstBad + ")");
        if (meta != null && !stillRecording)
        {
            if (string.IsNullOrEmpty(meta.end_utc))
                r.Problems.Add("no end time: recording was not stopped cleanly (crash or Unity closed?)");
            else if (meta.frames_written != r.Rows)
                r.Problems.Add("session.json says " + meta.frames_written + " frames, frames.csv has " + r.Rows);
        }
        if (r.Rows == 0) r.Problems.Add("no data rows");
        if (nonIncreasing > 0) r.Problems.Add("frame numbers go backwards or repeat (" + nonIncreasing + " times)");
        if (unixBackwards > 0) r.Problems.Add("t_unix_ms goes backwards (" + unixBackwards + " times)");
        if (headMissing > 0) r.Problems.Add(headMissing + " rows with no head pose (no MainCamera?)");
        if (worstQ > 1e-3) r.Problems.Add("head quaternion not unit length (worst error " + worstQ.ToString("F4", Inv) + ")");
        if (r.Rows > 0 && (firstEvent == null || !firstEvent.Contains("recording_start")))
            r.Problems.Add("first event is not recording_start");

        // ---- summary ----
        if (firstT != null && prevT != null) r.DurationSeconds = prevT.Value - firstT.Value;
        r.Summary.Add(string.Format(Inv, "Rows:  {0:N0} over {1:F1} s", r.Rows, r.DurationSeconds));
        if (dts.Count > 0)
        {
            double median = Median(dts);
            r.MedianHz = 1.0 / median;
            int longFrames = dts.Count(d => d > 1.5 * median);
            r.Summary.Add(string.Format(Inv,
                "Frame rate:  median {0:F1} Hz, mean {1:F1} Hz;  {2} long frames (>1.5× median);  {3} frame numbers not logged",
                r.MedianHz, dts.Count / dts.Sum(), longFrames, skipped));
        }
        if (speeds.Count > 0)
            r.Summary.Add(string.Format(Inv, "Head speed:  median {0:F1} deg/s, max {1:F1} deg/s", Median(speeds), speeds.Max()));
        if (yMin <= yMax)
            r.Summary.Add(string.Format(Inv, "Head height (y):  {0:F2} – {1:F2} m", yMin, yMax));
        if (r.Rows > 0)
            r.Summary.Add(string.Format(Inv, "Controllers tracked:  left {0:F0}%,  right {1:F0}%",
                100.0 * trackedL / r.Rows, 100.0 * trackedR / r.Rows));
        r.Summary.Add("Events:  " + eventCount + (eventCount > SessionLogReport.MaxEventsShown
            ? " (first " + SessionLogReport.MaxEventsShown + " shown)" : ""));
        return r;
    }

    private static bool TryNum(List<string> v, int i, out double x)
    {
        x = 0;
        return i >= 0 && v[i].Length > 0 && double.TryParse(v[i], NumberStyles.Float, Inv, out x);
    }

    private static bool TryLong(List<string> v, int i, out long x)
    {
        x = 0;
        return i >= 0 && v[i].Length > 0 && long.TryParse(v[i], NumberStyles.Integer, Inv, out x);
    }

    private static double Median(List<double> values)
    {
        var sorted = values.OrderBy(x => x).ToList();
        int n = sorted.Count;
        return n % 2 == 1 ? sorted[n / 2] : 0.5 * (sorted[n / 2 - 1] + sorted[n / 2]);
    }

    /// <summary>Splits one CSV line, honouring "quoted, values" and "" escapes.</summary>
    public static List<string> SplitCsv(string line)
    {
        var values = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else quoted = false;
                }
                else sb.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { values.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        values.Add(sb.ToString());
        return values;
    }
}
#endif
