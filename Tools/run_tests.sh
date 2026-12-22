#!/bin/bash
# Runs all PlayMode tests (physics, combat, items, arenas, matches, whole game) without opening the editor and prints pass or fail.
# Usage: Tools/run_tests.sh            (close the project in Unity first)
#        UNITY=/path/to/Unity Tools/run_tests.sh
#        Tools/run_tests.sh -testFilter Phase1CombatTests   (more arguments go to Unity)
set -u
PROJECT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$PROJECT/Logs/Tests"
RESULTS="$OUT/results.xml"
SETUP_FILE="$PROJECT/Assets/_Project/Editor/ProjectSetup.cs"
SCENES="$PROJECT/Assets/_Project/Scenes"
mkdir -p "$OUT"

if [ -z "${UNITY:-}" ]; then
  # The project targets 6000.7. 6000.3 is only a fallback.
  for VERSION in 6000.7 6000.3; do
    UNITY="$(ls -d /Applications/Unity/Hub/Editor/$VERSION.*/Unity.app/Contents/MacOS/Unity 2>/dev/null | sort -V | tail -1)"
    [ -n "$UNITY" ] && break
  done
fi
if [ -z "$UNITY" ] || [ ! -x "$UNITY" ]; then
  echo "Unity 6000.7 not found in /Applications/Unity/Hub/Editor. Install it with Unity Hub or set UNITY=/path/to/Unity." >&2
  exit 2
fi
echo "Unity: $UNITY"

# The lock file can outlive a crash, so ask the process list instead.
if pgrep -if "Unity.*-projectpath $PROJECT" >/dev/null 2>&1; then
  echo "The project is open in Unity. Close it and run this again." >&2
  exit 2
fi

# Generate the settings, assets and scenes that do not exist yet.
if [ -f "$SETUP_FILE" ] && { [ ! -f "$SCENES/Phase0_RagdollSandbox.unity" ] || [ ! -f "$SCENES/Phase1_CombatSandbox.unity" ] || [ ! -f "$SCENES/MainMenu.unity" ]; }; then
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
  -assemblyNames Brawler.Tests.PlayMode -testResults "$RESULTS" -logFile "$OUT/tests.log" "$@"

if [ ! -s "$RESULTS" ]; then
  echo "FAILED: no test results. The scripts probably did not compile:" >&2
  grep -E "error CS|Aborting batchmode|Exception" "$OUT/tests.log" | sort -u | head -20 >&2
  echo "Full log: $OUT/tests.log" >&2
  exit 1
fi

attribute() { grep -m1 '<test-run' "$RESULTS" | sed -nE "s/.* $1=\"([^\"]*)\".*/\1/p"; }

grep -o '<test-case [^>]*' "$RESULTS" | sed -nE 's/.* name="([^"]*)".* result="([^"]*)".*/\2  \1/p'
grep -E '^Phase (0 sign-off|1 [A-Za-z]+) (PASSED|FAILED)' "$OUT/tests.log" | sort -u
echo "Passed $(attribute passed) of $(attribute total), failed $(attribute failed)"
if [ "$(attribute failed)" = "0" ] && [ "$(attribute passed)" != "0" ]; then
  echo "ALL TESTS: PASS"
  exit 0
fi
sed -nE '/<failure>/,/<\/failure>/p' "$RESULTS" | grep -A20 '<message>' | sed -E 's/<!\[CDATA\[|\]\]>|<\/?[a-z-]+>//g' | head -40
echo "TESTS: FAIL (details: $RESULTS)"
exit 1
