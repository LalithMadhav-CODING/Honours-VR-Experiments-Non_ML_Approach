#!/usr/bin/env python3
"""Sanity-check a SessionLogger recording (Milestone 1b).

Usage:
    python3 Tools/check_session_log.py SessionLogs/P00/P00_S01_20261128-143012
    python3 Tools/check_session_log.py "D:/Unity/SessionLogs"     # newest recording under it

Checks that frames.csv matches session.json, every row has every column,
frames and timestamps only move forward, quaternions are unit length, and
reports the effective frame rate and dropped frames. Standard library only.
"""
import csv
import json
import math
import statistics
import sys
from pathlib import Path


def newest_recording(path: Path) -> Path:
    if (path / "frames.csv").exists():
        return path
    found = sorted(path.rglob("frames.csv"), key=lambda p: p.stat().st_mtime)
    if not found:
        sys.exit(f"No frames.csv under {path}")
    return found[-1].parent


def num(row, key):
    v = row.get(key, "")
    return float(v) if v != "" else None


def main() -> int:
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    folder = newest_recording(Path(sys.argv[1]))
    problems = []

    info = json.loads((folder / "session.json").read_text(encoding="utf-8"))
    with open(folder / "frames.csv", newline="", encoding="utf-8") as f:
        reader = csv.reader(f)
        header = next(reader)
        raw_rows = list(reader)

    print(f"Recording : {folder}")
    print(f"Headset   : {info.get('headset')}  loader={info.get('xr_loader') or '-'}  "
          f"refresh={info.get('display_refresh_hz')} Hz")
    print(f"Rates     : logging={info.get('logging_rate', '-')}  target_frame_rate={info.get('target_frame_rate', '-')}")

    if header != info.get("columns"):
        problems.append("frames.csv header differs from session.json 'columns'")
    bad_len = [i for i, r in enumerate(raw_rows) if len(r) != len(header)]
    if bad_len:
        problems.append(f"{len(bad_len)} rows have the wrong number of values (first at data row {bad_len[0] + 1})")
    rows = [dict(zip(header, r)) for r in raw_rows]

    written = info.get("frames_written")
    if not info.get("end_utc"):
        problems.append("session.json has no end time: recording was not stopped cleanly (crash or still running?)")
    elif written != len(rows):
        problems.append(f"session.json says {written} frames, frames.csv has {len(rows)}")

    if not rows:
        problems.append("no data rows")
    else:
        frames = [int(r["frame"]) for r in rows]
        t_unity = [float(r["t_unity"]) for r in rows]
        t_unix = [float(r["t_unix_ms"]) for r in rows]
        if any(b <= a for a, b in zip(frames, frames[1:])):
            problems.append("frame numbers are not strictly increasing")
        if any(b < a for a, b in zip(t_unix, t_unix[1:])):
            problems.append("t_unix_ms goes backwards")

        skipped = sum(b - a - 1 for a, b in zip(frames, frames[1:]) if b - a > 1)
        dts = [b - a for a, b in zip(t_unity, t_unity[1:]) if b > a]
        duration = t_unity[-1] - t_unity[0]
        print(f"Rows      : {len(rows)} over {duration:.1f} s")
        if dts:
            med = statistics.median(dts)
            long_frames = sum(1 for d in dts if d > 1.5 * med)
            print(f"Frame rate: median {1 / med:.1f} Hz, mean {len(dts) / sum(dts):.1f} Hz; "
                  f"{long_frames} frames >1.5x median interval; {skipped} frame numbers not logged")

        head_rows = [r for r in rows if r["head_qw"] != ""]
        if len(head_rows) < len(rows):
            problems.append(f"{len(rows) - len(head_rows)} rows with no head pose (no MainCamera?)")
        norms = [math.sqrt(sum(num(r, f"head_q{c}") ** 2 for c in "xyzw")) for r in head_rows]
        if norms and max(abs(n - 1) for n in norms) > 1e-3:
            problems.append(f"head quaternion not unit length (worst |q| = {max(norms, key=lambda n: abs(n - 1)):.4f})")

        speeds = [math.sqrt(sum(num(r, f"head_angvel_{c}") ** 2 for c in "xyz"))
                  for r in head_rows if r["head_angvel_x"] != ""]
        if speeds:
            print(f"Head speed: median {statistics.median(speeds):.1f} deg/s, max {max(speeds):.1f} deg/s")
        ys = [num(r, "head_py") for r in head_rows]
        if ys:
            print(f"Head y    : {min(ys):.2f} .. {max(ys):.2f} m")
        for side in "LR":
            tracked = sum(1 for r in rows if r[f"ctrl{side}_tracked"] == "1")
            print(f"Ctrl {side}    : tracked in {100 * tracked / len(rows):.0f}% of rows")
        events = [(r["frame"], r["event"]) for r in rows if r["event"]]
        print(f"Events    : {len(events)}" + (f"  first: {events[0][1]} @ frame {events[0][0]}" if events else ""))
        if not events or "recording_start" not in events[0][1]:
            problems.append("first event is not recording_start")

    if problems:
        print("\nPROBLEMS:")
        for p in problems:
            print("  - " + p)
        return 1
    print("\nOK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
