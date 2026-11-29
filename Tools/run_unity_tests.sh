#!/usr/bin/env bash
# Runs the Unity edit-mode and play-mode tests headless and prints a summary.
# Unity must NOT have this project open (batch mode needs the project lock).
#
#   Tools/run_unity_tests.sh                 # both suites
#   Tools/run_unity_tests.sh EditMode        # one suite
#   UNITY=/path/to/Unity Tools/run_unity_tests.sh
#   GPU=1 Tools/run_unity_tests.sh           # with a graphics device: also runs the
#                                            # rendered-contrast tests (skipped under -nographics)
#
# Works from Linux, macOS, Git Bash and WSL (Windows Unity.exe; paths are converted).
#
# Results (NUnit XML) and logs go to Logs/TestResults/ (Unity deletes Temp/ on exit).
set -u
cd "$(dirname "$0")/.."

UNITY="${UNITY:-}"
if [ -z "$UNITY" ]; then
  for candidate in \
      "/mnt/SSD-Storage/Unity-Storage/Editors/6000.6.2f1/Editor/Unity" \
      "$HOME/Unity/Hub/Editor/6000.6.2f1/Editor/Unity" \
      "/Applications/Unity/Hub/Editor/6000.6.2f1/Unity.app/Contents/MacOS/Unity" \
      "/c/Program Files/Unity/Hub/Editor/6000.6.2f1/Editor/Unity.exe" \
      "/mnt/c/Program Files/Unity/Hub/Editor/6000.6.2f1/Editor/Unity.exe"; do
    if [ -x "$candidate" ]; then UNITY="$candidate"; break; fi
  done
fi
if [ -z "$UNITY" ]; then
  echo "Unity 6000.6.2f1 not found; set UNITY=/path/to/Unity" >&2
  exit 2
fi

OUT="$(pwd)/Logs/TestResults"
mkdir -p "$OUT"
# Windows Unity.exe called from WSL needs Windows paths.
winpath() { if [[ "$UNITY" == /mnt/* ]] && command -v wslpath >/dev/null; then wslpath -w "$1"; else echo "$1"; fi; }
PROJECT="$(winpath "$(pwd)")"
GRAPHICS=(-nographics)
[ "${GPU:-0}" = "1" ] && GRAPHICS=()
platforms=("${@:-EditMode PlayMode}")
status=0
for platform in ${platforms[@]}; do
  echo "== $platform =="
  "$UNITY" -batchmode "${GRAPHICS[@]}" -projectPath "$PROJECT" -runTests -testPlatform "$platform" \
    -testResults "$(winpath "$OUT/$platform.xml")" -logFile "$(winpath "$OUT/$platform.log")"
  code=$?
  python3 - "$OUT/$platform.xml" <<'PY' || status=1
import sys, xml.etree.ElementTree as ET
try:
    r = ET.parse(sys.argv[1]).getroot()
except Exception as e:
    print("  no results:", e); sys.exit(1)
print(f"  {r.get('passed')}/{r.get('total')} passed, {r.get('failed')} failed, {r.get('skipped')} skipped")
for tc in r.iter("test-case"):
    if tc.get("result") not in ("Passed", "Skipped"):
        msg = tc.find(".//message")
        print("  FAIL", tc.get("fullname"))
        if msg is not None and msg.text:
            print("      ", msg.text.strip().splitlines()[0][:300])
sys.exit(0 if r.get("failed") == "0" else 1)
PY
  [ $code -ne 0 ] && status=1
done
exit $status
