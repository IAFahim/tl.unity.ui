#!/usr/bin/env bash
set -uo pipefail
ui_root="$(cd "$(dirname "$0")/../.." && pwd)"
root="$ui_root/external/tl-kinds"
case "$(uname -s)" in MINGW* | MSYS* | CYGWIN*) windows=1 ;; *) windows=0 ;; esac
native() { if [ "$windows" = 1 ]; then cygpath -m "$1"; else printf '%s' "$1"; fi; }
python="${TL_UNITY_PYTHON:-python3}"
unity="${UNITY:-$("$python" "$root/eng/unity/unity_editor.py" editor)}"
[ -x "$unity" ] || { echo "no Unity editor at $unity; set UNITY" >&2; exit 1; }
version="$(basename "$(dirname "$(dirname "$unity")")")"
probe="${TL_UNITY_PROBE:-${XDG_CACHE_HOME:-$HOME/.cache}/tl-ui-probe-$version}"
out="${TL_UNITY_REPORTS:-$root/artifacts/com-tl-unity}"
bash "$root/tools/sync-unity.sh" --check || exit 1
"$python" "$root/eng/unity/check-force-demo-sample.py" >/dev/null || { "$python" "$root/eng/unity/check-force-demo-sample.py"; exit 1; }
if [ "$windows" = 1 ]; then
  open="$(powershell.exe -NoProfile -Command "Get-CimInstance Win32_Process -Filter \"Name='Unity.exe'\" | ForEach-Object { \$_.CommandLine }" | tr -d '\r' | grep -F -i -- "$(native "$probe")" || true)"
else
  open="$(pgrep -af 'Unity' | grep -F -- "-projectPath $probe" || true)"
fi
if [ -n "$open" ]; then echo "an Editor already has $probe open" >&2; exit 1; fi
mkdir -p "$out"
if [ ! -f "$probe/ProjectSettings/ProjectVersion.txt" ]; then
  rm -rf "$probe"
  "$unity" -batchmode -nographics -quit -createProject "$(native "$probe")" -logFile "$(native "$out")/create.log" || { echo "project creation failed: $out/create.log" >&2; exit 1; }
fi
platform=""
packages=""
testables='"com.tl.unity"'
manifests=()
case "${TL_UNITY_PACKS:-0}" in
  0) ;;
  1) manifests+=("$root"/packs/*/package.json) ;;
  ui) manifests+=("$root"/packs/Stats/package.json "$root"/packs/Inventory/package.json) ;;
  *) echo "TL_UNITY_PACKS must be 0, 1 or ui" >&2; exit 2 ;;
esac
if [ "${TL_UNITY_UI:-1}" = 1 ]; then
  manifests+=("$ui_root"/com.tl.ui/package.json "$ui_root"/com.tl.unity.ui/package.json)
fi
for manifest in "${manifests[@]}"; do
  name="$(sed -n 's/.*"name": *"\([^"]*\)".*/\1/p' "$manifest" | head -1)"
  packages="$packages    \"$name\": \"file:$(native "$(dirname "$manifest")")\","$'\n'
  testables="$testables, \"$name\""
done
if [ "$(uname -s)" = Linux ]; then
  platform=$',\n    "com.unity.sdk.linux-x86_64": "1.1.1",\n    "com.unity.toolchain.linux-x86_64-linux": "1.1.1"'
fi
cat > "$probe/Packages/manifest.json" <<JSON
{
  "dependencies": {
    "com.tl.unity": "file:$(native "$root")/unity/com.tl.unity",
${packages}    "com.unity.burst": "1.8.25",
    "com.unity.collections": "6.7.0",
    "com.unity.entities": "6.7.0",
    "com.unity.entities.graphics": "7.0.0",
    "com.unity.test-framework": "1.6.0",
    "com.unity.test-framework.performance": "6.7.0"$platform
  },
  "testables": [$testables]
}
JSON
[ "$#" -gt 0 ] || set -- EditMode PlayMode
rm -rf "$probe/Library/BurstCache"
status=0
run_tests() {
  local mode="$1" report="$2" ui="$3"
  shift 3
  xml="$out/$report.xml"; log="$out/$report.log"; rm -f "$xml"
  "$unity" -batchmode -nographics -projectPath "$(native "$probe")" -runTests -testPlatform "$mode" "$@" -testResults "$(native "$xml")" -logFile "$(native "$log")"
  code=$?
  errors="$(grep -c 'error CS' "$log" 2>/dev/null || true)"
  burst="$(grep -icE 'error BC[0-9]+' "$log" 2>/dev/null || true)"
  run="$(grep -m1 -o '<test-run [^>]*>' "$xml" 2>/dev/null || true)"
  attr() { local value; value="$(printf '%s' "$run" | sed -n "s/.* $1=\"\([0-9]*\)\".*/\1/p")"; echo "${value:-0}"; }
  total="$(attr total)"; passed="$(attr passed)"; failed="$(attr failed)"; skipped="$(attr skipped)"
  echo "$report exit=$code errorCS=${errors:-0} errorBC=${burst:-0} total=$total passed=$passed failed=$failed skipped=$skipped"
  if [ "$total" -gt 0 ]; then
    "$python" "$ui_root/eng/unity/check_unity_results.py" "$xml" "$mode" "$ui" "${TL_UNITY_PACKS:-0}" || status=1
  fi
  if [ "$code" -ne 0 ] || [ "${errors:-0}" -ne 0 ] || [ "${burst:-0}" -ne 0 ] || [ "$total" -eq 0 ] || [ "$failed" -ne 0 ] || [ "$skipped" -ne 0 ]; then
    status=1
    [ "$failed" -eq 0 ] || "$python" -c '
import sys, xml.etree.ElementTree as tree
failed = [case for case in tree.parse(sys.argv[1]).iter("test-case") if case.get("result") == "Failed"]
for case in failed[:40]:
    text = " / ".join(line.strip() for tag in ("message", "stack-trace") for line in (case.findtext("failure/" + tag) or "").splitlines() if line.strip())
    print("failed:", case.get("fullname"), "::", text[:600])
for case in failed[40:]:
    print("failed:", case.get("fullname"))
' "$xml" >&2
    grep -E 'error CS|error BC[0-9]+|Failed|Exception' "$log" | sort -u | head -20 >&2
    if [ "$total" -eq 0 ]; then echo "last lines of $log:" >&2; sed '/^[[:space:]]*$/d' "$log" 2>/dev/null | tail -n 25 >&2; fi
  fi
}
for mode in "$@"; do
  if [ "$mode" = PlayMode ] && [ "${TL_UNITY_UI:-1}" = 1 ]; then
    ui_assemblies='Tl.Unity.UI.Tests;Tl.Unity.UI.Packs.Tests'
    run_tests PlayMode PlayMode 0 -assemblyNames "!${ui_assemblies//;/;!}"
    run_tests PlayMode PlayModeUI 1 -assemblyNames "$ui_assemblies"
  else
    run_tests "$mode" "$mode" "${TL_UNITY_UI:-1}"
  fi
done
metas=$(cd "$ui_root" && git ls-files --others --modified --exclude-standard -- 'com.tl.ui/*.meta' 'com.tl.unity.ui/*.meta')
if [ -n "$metas" ]; then
  echo "Unexpected metadata changes: $metas"
  exit 1
fi
exit $status
