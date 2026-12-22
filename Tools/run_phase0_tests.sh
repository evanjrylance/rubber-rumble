#!/bin/bash
# Runs the Phase 0 PlayMode tests without opening the editor and prints pass or fail.
# Usage: Tools/run_phase0_tests.sh            (close the project in Unity first)
#        UNITY=/path/to/Unity Tools/run_phase0_tests.sh
set -u
PROJECT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$PROJECT/Logs/Phase0"
RESULTS="$OUT/results.xml"
SETUP_FILE="$PROJECT/Assets/_Project/Editor/ProjectSetup.cs"
mkdir -p "$OUT"

if [ -z "${UNITY:-}" ]; then
  UNITY="$(ls -d /Applications/Unity/Hub/Editor/6000.3.*/Unity.app/Contents/MacOS/Unity 2>/dev/null | sort -V | tail -1)"
fi
if [ -z "$UNITY" ] || [ ! -x "$UNITY" ]; then
  echo "Unity 6000.3 not found in /Applications/Unity/Hub/Editor. Install it with Unity Hub or set UNITY=/path/to/Unity." >&2
  exit 2
fi
echo "Unity: $UNITY"

# The lock file can outlive a crash, so ask the process list instead.
if pgrep -if "Unity.*-projectpath $PROJECT" >/dev/null 2>&1; then
  echo "The project is open in Unity. Close it and run this again." >&2
  exit 2
fi

# First run only: generate the settings, profiles and sandbox scene.
if [ -f "$SETUP_FILE" ] && ! find "$PROJECT/Assets/_Project" -name 'Phase0_RagdollSandbox.unity' | grep -q .; then
  METHOD=RunBatch
  if grep -q "public static void $METHOD()" "$SETUP_FILE"; then
    echo "Setting up the project (ProjectSetup.$METHOD), this can take a few minutes..."
    # No -quit: the setup closes Unity itself once the TextMeshPro import is done.
    if ! "$UNITY" -batchmode -projectPath "$PROJECT" -executeMethod "Brawler.EditorTools.ProjectSetup.$METHOD" -logFile "$OUT/setup.log"; then
      echo "Project setup failed:" >&2
      grep -E "error CS|Exception|Error" "$OUT/setup.log" | sort -u | head -20 >&2
      echo "Full log: $OUT/setup.log" >&2
      exit 2
    fi
  fi
fi

rm -f "$RESULTS"
echo "Running the PlayMode tests..."
# -runTests closes Unity by itself. Adding -quit would end it before the tests start.
"$UNITY" -batchmode -projectPath "$PROJECT" -runTests -testPlatform PlayMode \
  -assemblyNames Brawler.Tests.PlayMode -testResults "$RESULTS" -logFile "$OUT/tests.log"

if [ ! -s "$RESULTS" ]; then
  echo "FAILED: no test results. The scripts probably did not compile:" >&2
  grep -E "error CS|Aborting batchmode|Exception" "$OUT/tests.log" | sort -u | head -20 >&2
  echo "Full log: $OUT/tests.log" >&2
  exit 1
fi

attribute() { grep -m1 '<test-run' "$RESULTS" | sed -nE "s/.* $1=\"([^\"]*)\".*/\1/p"; }

grep -o '<test-case [^>]*' "$RESULTS" | sed -nE 's/.* name="([^"]*)".* result="([^"]*)".*/\2  \1/p'
grep 'Phase 0 sign-off' "$OUT/tests.log" | head -1
echo "Passed $(attribute passed) of $(attribute total), failed $(attribute failed)"
if [ "$(attribute failed)" = "0" ] && [ "$(attribute passed)" != "0" ]; then
  echo "PHASE 0: PASS"
  exit 0
fi
sed -nE '/<failure>/,/<\/failure>/p' "$RESULTS" | grep -A20 '<message>' | sed -E 's/<!\[CDATA\[|\]\]>|<\/?[a-z-]+>//g' | head -40
echo "PHASE 0: FAIL (details: $RESULTS)"
exit 1
