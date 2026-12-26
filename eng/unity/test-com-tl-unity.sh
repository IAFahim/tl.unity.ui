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
packs="${TL_UNITY_PACKS:-0}"
case "$packs" in
  0 | 1 | ui) ;;
  *) echo "TL_UNITY_PACKS must be 0, 1 or ui" >&2; exit 2 ;;
esac
ui="${TL_UNITY_UI:-1}"
case "$ui" in
  0 | 1) ;;
  *) echo "TL_UNITY_UI must be 0 or 1" >&2; exit 2 ;;
esac
graphics_mode="${TL_UNITY_GRAPHICS:-auto}"
case "$graphics_mode" in
  auto | 0 | 1) ;;
  *) echo "TL_UNITY_GRAPHICS must be auto, 0 or 1" >&2; exit 2 ;;
esac
bash "$root/tools/sync-unity.sh" --check || exit 1
"$python" "$root/eng/unity/check-force-demo-sample.py" >/dev/null || { "$python" "$root/eng/unity/check-force-demo-sample.py"; exit 1; }
graphics=0
graphics_wrapper=""
if [ "$graphics_mode" = 0 ]; then
  graphics=0
elif [ "$windows" = 1 ] || [ "$(uname -s)" = Darwin ]; then
  graphics=1
elif [ -n "${DISPLAY:-}" ] || [ -n "${WAYLAND_DISPLAY:-}" ]; then
  graphics=1
elif command -v xvfb-run >/dev/null 2>&1; then
  graphics=1
  graphics_wrapper="xvfb-run"
elif [ "$graphics_mode" = 1 ]; then
  echo "TL_UNITY_GRAPHICS=1 requires DISPLAY, WAYLAND_DISPLAY or xvfb-run on Linux" >&2
  exit 1
else
  graphics=0
fi
split_packs=0
primary_packs="$packs"
primary_ui="$ui"
packs_probe="${probe}-packs"
if [ "$packs" = 1 ] && [ "$ui" = 1 ]; then
  split_packs=1
  primary_packs=ui
  primary_ui=1
fi
[ "$#" -gt 0 ] || set -- EditMode PlayMode
need_edit=0
for mode in "$@"; do
  [ "$mode" = EditMode ] && need_edit=1
done
check_not_open() {
  local target="$1" open=""
  if [ "$windows" = 1 ]; then
    open="$(powershell.exe -NoProfile -Command "Get-CimInstance Win32_Process -Filter \"Name='Unity.exe'\" | ForEach-Object { \$_.CommandLine }" | tr -d '\r' | grep -F -i -- "$(native "$target")" || true)"
  else
    open="$(pgrep -af '[U]nity' | awk -v p="-projectPath $target" 'length($0) >= length(p) && (index($0, p " ") || substr($0, length($0) - length(p) + 1) == p)' || true)"
  fi
  if [ -n "$open" ]; then
    echo "an Editor already has $target open" >&2
    exit 1
  fi
}
prepare_probe() {
  local target_probe="$1" probe_packs="$2" probe_ui="$3" create_log="$4"
  check_not_open "$target_probe"
  if [ ! -f "$target_probe/ProjectSettings/ProjectVersion.txt" ]; then
    rm -rf "$target_probe"
    "$unity" -batchmode -nographics -quit -createProject "$(native "$target_probe")" -logFile "$(native "$create_log")" || { echo "project creation failed: $create_log" >&2; exit 1; }
  fi
  local platform="" packages="" testables='"com.tl.unity"' manifest name
  local -a manifests=()
  case "$probe_packs" in
    0) ;;
    1) manifests+=("$root"/packs/*/package.json) ;;
    ui) manifests+=("$root"/packs/Stats/package.json "$root"/packs/Inventory/package.json) ;;
  esac
  if [ "$probe_ui" = 1 ]; then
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
  cat > "$target_probe/Packages/manifest.json" <<JSON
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
  rm -rf "$target_probe/Library/BurstCache"
}
mkdir -p "$out"
prepare_probe "$probe" "$primary_packs" "$primary_ui" "$out/create.log"
if [ "$split_packs" = 1 ] && [ "$need_edit" = 1 ]; then
  prepare_probe "$packs_probe" 1 0 "$out/create-packs.log"
fi
status=0
run_tests() {
  local target_probe="$1" mode="$2" report="$3" ui_flag="$4" packs_flag="$5" scope="$6" use_graphics="$7"
  shift 7
  local xml="$out/$report.xml" log="$out/$report.log" code errors burst own_warnings run total passed failed skipped check_ok=0
  rm -f "$xml"
  if [ "$use_graphics" = 1 ]; then
    if [ "$graphics_wrapper" = xvfb-run ]; then
      env -u WAYLAND_DISPLAY xvfb-run -a -s "-screen 0 1280x720x24" "$unity" -batchmode -projectPath "$(native "$target_probe")" -runTests -testPlatform "$mode" "$@" -testResults "$(native "$xml")" -logFile "$(native "$log")"
    else
      "$unity" -batchmode -projectPath "$(native "$target_probe")" -runTests -testPlatform "$mode" "$@" -testResults "$(native "$xml")" -logFile "$(native "$log")"
    fi
  else
    "$unity" -batchmode -nographics -projectPath "$(native "$target_probe")" -runTests -testPlatform "$mode" "$@" -testResults "$(native "$xml")" -logFile "$(native "$log")"
  fi
  code=$?
  errors="$(grep -c 'error CS' "$log" 2>/dev/null || true)"
  burst="$(grep -icE 'error BC[0-9]+' "$log" 2>/dev/null || true)"
  own_warnings="$(grep -cE '(Packages[/\\]com\.tl\.|Assets[/\\]Tl Generated[/\\]).*warning [A-Z]+[0-9]+' "$log" 2>/dev/null || true)"
  run="$(grep -m1 -o '<test-run [^>]*>' "$xml" 2>/dev/null || true)"
  attr() { local value; value="$(printf '%s' "$run" | sed -n "s/.* $1=\"\([0-9]*\)\".*/\1/p")"; echo "${value:-0}"; }
  total="$(attr total)"; passed="$(attr passed)"; failed="$(attr failed)"; skipped="$(attr skipped)"
  echo "$report exit=$code errorCS=${errors:-0} errorBC=${burst:-0} ownWarn=${own_warnings:-0} total=$total passed=$passed failed=$failed skipped=$skipped"
  if [ "$total" -gt 0 ]; then
    if "$python" "$ui_root/eng/unity/check_unity_results.py" "$xml" "$mode" "$ui_flag" "$packs_flag" --scope "$scope" --graphics "$use_graphics" --log "$log"; then
      check_ok=1
    fi
  fi
  if [ "$code" -ne 0 ] || [ "${errors:-0}" -ne 0 ] || [ "${burst:-0}" -ne 0 ] || [ "${own_warnings:-0}" -ne 0 ] || [ "$total" -eq 0 ] || [ "$failed" -ne 0 ] || [ "$check_ok" -ne 1 ]; then
    status=1
    if [ -f "$xml" ] && { [ "$failed" -ne 0 ] || [ "$skipped" -ne 0 ]; }; then
      "$python" -c '
import sys, xml.etree.ElementTree as tree
cases = list(tree.parse(sys.argv[1]).iter("test-case"))
failed = [case for case in cases if case.get("result") == "Failed"]
for case in failed[:40]:
    text = " / ".join(line.strip() for tag in ("message", "stack-trace") for line in (case.findtext("failure/" + tag) or "").splitlines() if line.strip())
    print("failed:", case.get("fullname"), "::", text[:600])
for case in failed[40:]:
    print("failed:", case.get("fullname"))
skipped = [case for case in cases if case.get("result") == "Skipped"]
for case in skipped[:40]:
    text = " ".join(line.strip() for line in (case.findtext("reason/message") or "").splitlines() if line.strip())
    print("skipped:", case.get("fullname"), "::", text[:300])
for case in skipped[40:]:
    print("skipped:", case.get("fullname"))
' "$xml" >&2
    fi
    grep -E 'error CS|error BC[0-9]+|warning [A-Z]+[0-9]+|Failed|Exception' "$log" 2>/dev/null | sort -u | head -20 >&2 || true
    if [ "$total" -eq 0 ]; then echo "last lines of $log:" >&2; sed '/^[[:space:]]*$/d' "$log" 2>/dev/null | tail -n 25 >&2; fi
  fi
}
for mode in "$@"; do
  if [ "$mode" = EditMode ]; then
    excluded=""
    if [ "$graphics" = 1 ]; then
      excluded="Tl.Unity.Record.Tests"
    fi
    if [ "$split_packs" = 1 ]; then
      if [ -n "$excluded" ]; then
        excluded="$excluded;Tl.Pack.Inventory.Tests;Tl.Pack.Stats.Tests"
      else
        excluded="Tl.Pack.Inventory.Tests;Tl.Pack.Stats.Tests"
      fi
    fi
    core_packs_flag="$primary_packs"
    if [ "$split_packs" = 1 ]; then
      core_packs_flag=0
    fi
    core_scope=all
    if [ "$graphics" = 1 ]; then
      core_scope=core
    fi
    if [ -n "$excluded" ]; then
      run_tests "$probe" EditMode EditMode "$primary_ui" "$core_packs_flag" "$core_scope" 0 -assemblyNames "!${excluded//;/;!}"
    else
      run_tests "$probe" EditMode EditMode "$primary_ui" "$core_packs_flag" "$core_scope" 0
    fi
    if [ "$graphics" = 1 ]; then
      run_tests "$probe" EditMode EditModeGraphics 0 0 graphics 1 -assemblyNames "Tl.Unity.Record.Tests"
    fi
    if [ "$split_packs" = 1 ]; then
      pack_assemblies=""
      while IFS= read -r asmdef; do
        stem="$(basename "$asmdef" .asmdef)"
        if [ -n "$pack_assemblies" ]; then
          pack_assemblies="$pack_assemblies;$stem"
        else
          pack_assemblies="$stem"
        fi
      done < <(printf '%s\n' "$root"/packs/*/Tests/*.asmdef | LC_ALL=C sort)
      pack_assemblies="$pack_assemblies;Tl.Unity.Packs.Tests"
      run_tests "$packs_probe" EditMode EditModePacks 0 1 packs 0 -assemblyNames "$pack_assemblies"
    fi
  elif [ "$mode" = PlayMode ]; then
    if [ "$ui" = 1 ]; then
      ui_assemblies='Tl.Unity.UI.Tests;Tl.Unity.UI.Packs.Tests'
      run_tests "$probe" PlayMode PlayMode 0 "$primary_packs" core 0 -assemblyNames "!${ui_assemblies//;/;!}"
      run_tests "$probe" PlayMode PlayModeUI 1 "$primary_packs" ui 0 -assemblyNames "$ui_assemblies"
    else
      run_tests "$probe" PlayMode PlayMode 0 "$primary_packs" core 0
    fi
  else
    run_tests "$probe" "$mode" "$mode" "$primary_ui" "$primary_packs" all 0
  fi
done
metas="$(cd "$ui_root" && git ls-files --others --modified --exclude-standard -- 'com.tl.ui/*.meta' 'com.tl.unity.ui/*.meta')"
if [ -n "$metas" ]; then
  echo "Unexpected metadata changes: $metas"
  exit 1
fi
exit $status
