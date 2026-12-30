#!/usr/bin/env bash
set -euo pipefail
export PYTHONDONTWRITEBYTECODE=1
root_arg="$1"
reports_arg="$2"
[[ "$RUNNER_OS" = Windows && "$root_arg" = "ui-native-$GITHUB_RUN_ID-$GITHUB_RUN_ATTEMPT" && "$root_arg" =~ ^ui-native-[0-9]+-[0-9]+$ ]]
[[ "$GITHUB_EVENT_NAME" = push && "$GITHUB_REPOSITORY" = IAFahim/tl.unity.ui && "$GITHUB_REF" = refs/heads/ui-native-validation/windows-ui53-ui55 && "$GITHUB_ACTOR" = IAFahim && "$GITHUB_TRIGGERING_ACTOR" = IAFahim ]]
[[ -d "$root_arg" && ! -L "$root_arg" && -d "$reports_arg" && ! -L "$reports_arg" ]]
root="$(cd "$root_arg" && pwd -P)"
reports="$(cd "$reports_arg" && pwd -P)"
validation="$root/validation"
candidate="$root/candidate"
accepted="$root/accepted"
base_sha=fadd3ddae5d764641213fdb9abb0e80f12f99416
base_tree=6a12dd15ab3c68b8e036623087be88770161a744
candidate_sha=2d902c5d3f7a07c7895554b040e392dd326092ce
candidate_tree=e0390d2fdae0dc2ae0716260380d73d74a76522c
tl_sha=d38a7bf170469fc9664d1b6f19fac93226e1b02c

native() { cygpath -am "$1"; }
verify_checkout() {
    local repo="$1" sha="$2" tree="$3"
    [[ "$(git -C "$repo" rev-parse HEAD)" = "$sha" ]] || return 1
    [[ "$(git -C "$repo" rev-parse 'HEAD^{tree}')" = "$tree" ]] || return 1
    [[ "$(git -C "$repo/external/tl-kinds" rev-parse HEAD)" = "$tl_sha" ]] || return 1
    [[ -z "$(git -C "$repo" status --porcelain)" && -z "$(git -C "$repo/external/tl-kinds" status --porcelain)" ]] || return 1
}
verify_checkout "$candidate" "$candidate_sha" "$candidate_tree"
verify_checkout "$accepted" "$base_sha" "$base_tree"
[[ "$(git -C "$validation" rev-parse HEAD)" = "$GITHUB_SHA" ]]
[[ "$(git -C "$validation" show -s --format=%P HEAD)" = 7d65e9ef614e8358e531723408de55ef1628841c ]]
[[ "$(git -C "$validation" show -s --format=%P HEAD^)" = "$base_sha" ]]
printf 'Candidate %s / tree %s\nAccepted %s / tree %s\nBoth TL %s\n' "$candidate_sha" "$candidate_tree" "$base_sha" "$base_tree" "$tl_sha" > "$reports/pins.txt"

if command -v python >/dev/null 2>&1; then
    interpreter=(python)
elif command -v py >/dev/null 2>&1; then
    interpreter=(py -3)
else
    echo "Existing Windows Python is unavailable; no editor installation attempted." >&2
    exit 1
fi
py_native="$("${interpreter[@]}" -c 'import sys; print(sys.executable)' | tr -d '\r')"
py="$(cygpath -au "$py_native")"
[[ -x "$py" ]]
"$py" -B - "$(native "$accepted/external/tl-kinds/eng/unity/unity_editor.py")" "$(native "$reports/editors.txt")" > "$root/editor-choices.txt" <<'PY'
import importlib.util
import pathlib
import re
import sys
if sys.platform != 'win32' or sys.version_info < (3, 8):
    raise SystemExit("Require the existing native Windows Python 3.8+")
spec = importlib.util.spec_from_file_location("pinned_editor_resolver", sys.argv[1])
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
found = {v: p for v, p in module.installed().items() if re.fullmatch(r"7000\.\d+\.\d+[abfpc]\d+", v) and p.is_file()}
versions = sorted(found, key=module.order)
pathlib.Path(sys.argv[2]).write_text("Installed Unity 7 versions: " + (", ".join(versions) or "<none>") + "\n", encoding="utf-8")
newest = versions[-1] if versions else ""
print(newest)
print(found[newest].as_posix() if newest else "")
print(found["7000.0.0b2"].as_posix() if "7000.0.0b2" in found else "")
PY
tr -d '\r' < "$root/editor-choices.txt" > "$root/editor-choices-unix.txt"
mapfile -t editor_choices < "$root/editor-choices-unix.txt"
[[ "${#editor_choices[@]}" = 3 ]]
newest_version="${editor_choices[0]}"
newest_exe=""
b2_exe=""
if [[ -n "${editor_choices[1]}" ]]; then newest_exe="$(cygpath -au "${editor_choices[1]}")"; [[ -x "$newest_exe" ]]; fi
if [[ -n "${editor_choices[2]}" ]]; then b2_exe="$(cygpath -au "${editor_choices[2]}")"; [[ -x "$b2_exe" ]]; fi
cat "$reports/editors.txt"

lock_raw="${STUDIO_UNITY_LOCK:-$HOME/.studio-unity.lock}"
[[ "$lock_raw" = /* || "$lock_raw" =~ ^[A-Za-z]:[\\/].* ]] || { echo "Shared Studio lock must be an absolute path." >&2; exit 1; }
lock="$(cygpath -au "$lock_raw")"
[[ -d "$(dirname "$lock")" ]]
owned=0
interrupted=0
lock_marker="$lock/ui-native-owner"
lock_token="$root_arg:$GITHUB_SHA"

no_editors() {
    powershell.exe -NoProfile -NonInteractive -Command '$ErrorActionPreference="Stop"; $running=@(Get-CimInstance Win32_Process -Filter ("Name="+[char]39+"Unity.exe"+[char]39)); Write-Output ("UI NATIVE UNITY_EDITOR_COUNT="+$running.Count); if ($running.Count -ne 0) {exit 2}'
}

finish() {
    local code=$?
    trap - EXIT HUP INT TERM
    if [ "$owned" = 1 ]; then
        if [ "$interrupted" = 1 ]; then
            echo "Interrupted; preserve shared lock and scratch unconditionally." >> "$reports/lock.log"
            code=1
        elif [[ -f "$lock_marker" && ! -L "$lock_marker" && "$(cat "$lock_marker")" = "$lock_token" && "$(ls -A -- "$lock")" = ui-native-owner ]] && no_editors >> "$reports/lock.log" 2>&1; then
            if rm -- "$lock_marker" && rmdir -- "$lock"; then
                printf '%s\n' "$root_arg" > "$reports/cleanup-safe"
            else
                echo "Could not release this run's empty shared lock. Preserve it for the operator." >> "$reports/lock.log"
                code=1
            fi
        else
            echo "Lock identity or Unity process status nonempty/unknown; preserve shared lock and scratch." >> "$reports/lock.log"
            code=1
        fi
    fi
    exit "$code"
}
trap finish EXIT
trap 'interrupted=1; exit 129' HUP
trap 'interrupted=1; exit 130' INT
trap 'interrupted=1; exit 143' TERM
no_editors > "$reports/lock.log" 2>&1 || { echo "Existing Editor or unknown status before acquiring lock; do not launch or touch lock." >&2; exit 1; }
if ! mkdir -- "$lock"; then
    echo "Shared Studio Unity lock busy or unavailable; preserve it, no Editor launch." | tee "$reports/lock.log" >&2
    exit 1
fi
owned=1
printf '%s\n' "$lock_token" > "$lock_marker"
echo "Acquired shared Studio Unity lock for both serial lanes." >> "$reports/lock.log"
no_editors >> "$reports/lock.log" 2>&1 || { echo "Another Unity Editor is active or status is unknown." >&2; exit 1; }

fresh() { [[ ! -e "$1" && ! -L "$1" ]]; }
check_log() {
    local log="$1"
    [[ -s "$log" ]] || { echo "Missing raw Editor log: $log" >&2; return 1; }
    if grep -Eq 'error (CS|BC)[0-9]+' "$log"; then echo "C#/Burst compiler error in $log" >&2; return 1; fi
    if grep -Eiq '(Packages[/\\]com\.tl\.|Library[/\\]PackageCache[/\\]com\.tl\.|[/\\](candidate|accepted)[/\\](com\.tl\.|external[/\\]tl-kinds[/\\])|Assets[/\\](Samples|Editor|Tl Generated)[/\\]).*warning [A-Z]+[0-9]+' "$log"; then echo "Own source compiler warning in $log" >&2; return 1; fi
}

editor_method() {
    local editor="$1" probe="$2" method="$3" log="$4" marker="$5"
    fresh "$log" || return 1
    no_editors >> "$reports/lock.log" 2>&1 || return 1
    "$editor" -batchmode -nographics -quit -projectPath "$(native "$probe")" -executeMethod "$method" -logFile "$(native "$log")" || { echo "Editor method $method failed." >&2; return 1; }
    check_log "$log" || return 1
    grep -Fq "$marker" "$log" || { echo "Missing actual $method completion marker." >&2; return 1; }
}

scan_official_logs() {
    local out="$1" count=0 log failed=0
    for log in "$out"/*.log; do
        [[ -f "$log" ]] || continue
        [[ "$(basename "$log")" != driver.log ]] || continue
        count=$((count + 1))
        check_log "$log" || failed=1
    done
    [[ "$count" -gt 0 && "$failed" = 0 ]]
}

verify_manifest() {
    local repo="$1" probe="$2" receipt="$3"
    fresh "$receipt" || return 1
    mkdir -- "$receipt" || return 1
    "$py" -B - "$(native "$repo")" "$(native "$probe")" "$(native "$receipt")" <<'PY'
import json
import pathlib
import shutil
import sys

repo, probe, receipt = map(pathlib.Path, sys.argv[1:])
manifest = probe / "Packages" / "manifest.json"
lock = probe / "Packages" / "packages-lock.json"
shutil.copyfile(manifest, receipt / "manifest.json")
shutil.copyfile(lock, receipt / "packages-lock.json")
declared = json.loads(manifest.read_text(encoding="utf-8-sig"))["dependencies"]
resolved = json.loads(lock.read_text(encoding="utf-8-sig"))["dependencies"]
expected = {
    "com.tl.ui": (repo / "com.tl.ui", "0.3.0-preview.6"),
    "com.tl.unity.ui": (repo / "com.tl.unity.ui", "0.3.0-preview.6"),
    "com.tl.unity": (repo / "external/tl-kinds/unity/com.tl.unity", "0.4.0-preview.1"),
    "com.tl.pack.stats": (repo / "external/tl-kinds/demos/shared/Stats", "0.1.0"),
    "com.tl.pack.inventory": (repo / "external/tl-kinds/demos/shared/Inventory", "0.1.0"),
}

def local_file_path(value):
    if not isinstance(value, str) or not value.startswith("file:"):
        raise ValueError("Expected a local file: package.")
    path = pathlib.Path(value[5:])
    if not path.is_absolute():
        path = manifest.parent / path
    return path.resolve(strict=True)

for name, (path, version) in expected.items():
    exact = path.resolve(strict=True)
    actual = resolved[name]
    if actual.get("source") != "local" or actual.get("depth") != 0:
        raise SystemExit("Unexpected resolved package source/depth: " + name)
    if local_file_path(declared[name]) != exact or local_file_path(actual["version"]) != exact:
        raise SystemExit("Declared or resolved local source differs from exact checkout: " + name)
    package = json.loads((exact / "package.json").read_text(encoding="utf-8-sig"))
    if package["name"] != name or package["version"] != version:
        raise SystemExit("Local package identity/version mismatch: " + name)
    print(name, version, "exact local source")
if not set(expected) <= set(json.loads(manifest.read_text(encoding="utf-8-sig"))["testables"]):
    raise SystemExit("Expected installed packages are not enabled as testables.")
PY
}


ui_gate() {
    local repo="$1" editor="$2" probe="$3" out="$4"
    shift 4
    fresh "$out" || return 1
    mkdir -- "$out" || return 1
    no_editors >> "$reports/lock.log" 2>&1 || return 1
    local failed=0
    (
        cd "$repo" &&
        env -u TL_UNITY_STUDIO -u TL_UI53_ALLOW_FORCE UNITY="$editor" TL_UNITY_PYTHON="$py" TL_UNITY_UI=1 TL_UNITY_PACKS=ui TL_UNITY_GRAPHICS=auto \
            TL_UNITY_PROBE="$probe" TL_UNITY_REPORTS="$out" bash eng/unity/test-com-tl-unity.sh "$@"
    ) 2>&1 | tee "$out/driver.log" || failed=1
    scan_official_logs "$out" || failed=1
    verify_manifest "$repo" "$probe" "$out/installed-packages" || failed=1
    [[ "$failed" = 0 ]]
}

check_cases() {
    local xml="$1" kind="$2"
    "$py" - "$(native "$xml")" "$kind" <<'PY'
import sys
import xml.etree.ElementTree as ET
root = ET.parse(sys.argv[1]).getroot()
cases = list(root.iter("test-case"))
if root.tag != "test-run" or root.get("result") != "Passed" or not cases:
    raise SystemExit("Nonpassing/empty native report: " + sys.argv[1])
if any(case.get("result") != "Passed" for case in cases):
    raise SystemExit("Nonpassing or skipped native case: " + sys.argv[1])
if root.get("total") != str(len(cases)) or root.get("passed") != str(len(cases)):
    raise SystemExit("Native summary/count mismatch: " + sys.argv[1])
panel = [
    "TlUiPackage.Tests.TlUiPanelTests.HoldOnlyOpacityChangesKeepTheSnapshotAndDumpCurrent",
    "TlUiPackage.Tests.TlUiPanelTests.ThePanelAllocatesNothingPerFrameOnceEveryPathRanWhileStateChangesAndWhileIdle",
]
samples = [
    "BasicsSample.Tests.BasicsTests.EveryBlockFollowsItsClipAndTheUiCodeAllocatesNothingOnASecondPlay",
    "CardsSample.Tests.CardsTests.DraggingACardOntoTheTablePlaysItAndBackTakesItBackWhileTheRulesStayInBurst",
    "HudSample.Tests.HudTests.TheHandAndEachBackpackRowShowTheirOwnEntityAndSwapMovesThem",
    "HudSample.Tests.HudTests.BindingsShowTheBurstWrittenSingletonAndButtonsReachGameSystemsAndTimelines",
    "InventorySample.Tests.InventoryTests.RowsShowTheBufferClicksAndDragsReachTheBagAndNameplatesFollowTheirEntities",
    "MenuSample.Tests.MenuTests.ScreensSwapOnOneChannelSettingsWriteEcsCancelGoesBackAndTheHotkeyPauses",
]
expected = panel if sys.argv[2] == "panel" else samples if sys.argv[2] == "samples" else None
if expected is None:
    raise SystemExit("Unknown qualification case set.")
names = [case.get("fullname") for case in cases]
for name in expected:
    if names.count(name) != 1:
        raise SystemExit("Required actual native case missing or duplicated: " + name)
print(f"{sys.argv[2]} native receipt: {len(cases)} actual pass; all {len(expected)} required cases present once.")
PY
}

copy_helper() {
    local probe="$1" helper="$2"
    [[ -f "$probe/ProjectSettings/ProjectVersion.txt" && -d "$probe/Library" ]] || return 1
    mkdir -p "$probe/Assets/Editor" || return 1
    local dest="$probe/Assets/Editor/$(basename "$helper")"
    fresh "$dest" && fresh "$dest.meta" || return 1
    cp -- "$helper" "$dest" || return 1
    cmp "$helper" "$dest"
}

verify_version() {
    local probe="$1" version="$2"
    [[ -f "$probe/ProjectSettings/ProjectVersion.txt" && -d "$probe/Library" ]] || return 1
    tr -d '\r' < "$probe/ProjectSettings/ProjectVersion.txt" | grep -Fxq "m_EditorVersion: $version"
}

record_hud_inputs() {
    local probe="$1" out="$2"
    fresh "$out" || return 1
    mkdir -- "$out" || return 1
    local sample_dir="$probe/Assets/Samples/Tl Unity UI/0.3.0-preview.6/Hud" file
    for file in Hud.uxml Hud.uxml.meta BackpackRow.uxml BackpackRow.uxml.meta; do
        [[ -f "$sample_dir/$file" && ! -L "$sample_dir/$file" ]] || return 1
        cp -- "$sample_dir/$file" "$out/$file" || return 1
    done
}

check_import_markers() {
    local log="$1" kind="$2"
    "$py" -B - "$(native "$log")" "$kind" <<'PY'
import pathlib
import sys
lines = pathlib.Path(sys.argv[1]).read_text(encoding="utf-8", errors="replace").splitlines()
prefix = "HUD53 IMPORTED " if sys.argv[2] == "b2" else "UI NATIVE IMPORTED " if sys.argv[2] == "candidate" else None
if prefix is None:
    raise SystemExit("Unknown import receipt kind.")
for name in ("Basics", "Hud", "Inventory", "Cards", "Menu"):
    marker = prefix + name
    if sys.argv[2] == "b2":
        marker += " path="
    count = sum(marker in line for line in lines)
    if count != 1:
        raise SystemExit(f"Expected one real importer receipt for {name}; found {count}.")
print("All five actual Sample.Import markers present once.")
PY
}


imported_samples() {
    local probe="$1"
    local sample_dir="$probe/Assets/Samples/Tl Unity UI/0.3.0-preview.6"
    local sample
    for sample in Basics Hud Inventory Cards Menu; do
        [[ -d "$sample_dir/$sample" && -f "$sample_dir/$sample/Editor/${sample}Builder.cs" ]] || return 1
    done
}

build_samples() {
    local editor="$1" probe="$2" out="$3"
    shift 3
    local sample
    for sample in "$@"; do
        editor_method "$editor" "$probe" "${sample}Builder.BuildHeadless" "$out/build-$sample.log" "${sample}Builder: built " || return 1
    done
}

sample_direct() {
    local editor="$1" probe="$2" out="$3"
    fresh "$out" || return 1
    mkdir -- "$out" || return 1
    no_editors >> "$reports/lock.log" 2>&1 || return 1
    local assemblies='Tl.Unity.UI.Samples.Basics.Tests;Tl.Unity.UI.Samples.Cards.Tests;Tl.Unity.UI.Samples.Hud.Tests;Tl.Unity.UI.Samples.Inventory.Tests;Tl.Unity.UI.Samples.Menu.Tests'
    local code=0
    "$editor" -batchmode -nographics -projectPath "$(native "$probe")" -runTests -testPlatform PlayMode -assemblyNames "$assemblies" \
        -testResults "$(native "$out/PlayModeSamples.xml")" -logFile "$(native "$out/PlayModeSamples.log")" || code=$?
    check_log "$out/PlayModeSamples.log" || return 1
    check_cases "$out/PlayModeSamples.xml" samples || return 1
    [[ "$code" = 0 ]]
}

observe_types() {
    "$py" - "$(native "$1")" "$(native "$2")" <<'PY'
import pathlib
import sys
for filename in sys.argv[1:]:
    text = pathlib.Path(filename).read_text(encoding="utf-8", errors="replace")
    lines = [line for line in text.splitlines() if "HUD53 " in line and "authoredCloneType=" in line and " match=" in line]
    if len(lines) != 2 or any("match=True" not in line for line in lines):
        raise SystemExit("Actual imported/saved authored type missing or unresolved; preserve " + filename)
print("Both actual pre-build and saved-scene detached clone types match the independently resolved expected names.")
PY
}

run55() {
    local editor="$1" probe="$root/probe-ui55" out="$reports/ui55"
    fresh "$probe" && fresh "$out" || return 1
    mkdir -- "$out" || return 1
    printf '%s\n' "$newest_version" > "$out/editor-version.txt"
    ui_gate "$candidate" "$editor" "$probe" "$out/package-first" EditMode PlayMode || return 1
    verify_version "$probe" "$newest_version" || return 1
    check_cases "$out/package-first/PlayModeUI.xml" panel || return 1
    copy_helper "$probe" "$validation/eng/unity/TlUiNativeSampleImport.cs" || return 1
    TL_UI_NATIVE_PROBE="$(native "$probe")" editor_method "$editor" "$probe" TlUiNativeSampleImport.ImportFive "$out/import.log" "UI NATIVE FIVE SAMPLES IMPORTED" || return 1
    check_import_markers "$out/import.log" candidate || return 1
    imported_samples "$probe" || return 1
    build_samples "$editor" "$probe" "$out" Basics Hud Inventory Cards Menu || return 1
    verify_manifest "$candidate" "$probe" "$out/post-build-packages" || return 1
    local phase
    for phase in samples-first samples-second; do
        [[ -f "$probe/ProjectSettings/ProjectVersion.txt" && -d "$probe/Library" ]] || return 1
        ui_gate "$candidate" "$editor" "$probe" "$out/$phase" PlayMode || return 1
        check_cases "$out/$phase/PlayMode.xml" samples || return 1
        check_cases "$out/$phase/PlayModeUI.xml" panel || return 1
        [[ ! -e "$out/$phase/create.log" ]] || return 1
    done
    verify_checkout "$candidate" "$candidate_sha" "$candidate_tree" || return 1
    echo "UI55 named actual native regression plus imported sample gates passed."
}

run53() {
    local editor="$1" probe="$root/probe-ui53" out="$reports/ui53"
    fresh "$probe" && fresh "$out" || return 1
    mkdir -- "$out" || return 1
    printf '%s\n' 7000.0.0b2 > "$out/editor-version.txt"
    ui_gate "$accepted" "$editor" "$probe" "$out/package-preflight" EditMode || return 1
    verify_version "$probe" 7000.0.0b2 || return 1
    copy_helper "$probe" "$validation/eng/unity/TlUiHud53Probe.cs" || return 1
    export TL_UI53_PROBE="$(native "$probe")"
    unset TL_UI53_ALLOW_FORCE
    editor_method "$editor" "$probe" TlUiHud53Probe.ImportFive "$out/import.log" "HUD53 IMPORTED Menu" || return 1
    check_import_markers "$out/import.log" b2 || return 1
    imported_samples "$probe" || return 1
    verify_manifest "$accepted" "$probe" "$out/post-import-packages" || return 1
    record_hud_inputs "$probe" "$out/imported-assets" || return 1
    editor_method "$editor" "$probe" TlUiHud53Probe.BeforeBuild "$out/before-build.log" "HUD53 PRE-BUILD OBSERVED" || return 1
    build_samples "$editor" "$probe" "$out" Hud || return 1
    editor_method "$editor" "$probe" TlUiHud53Probe.AfterBuild "$out/after-build.log" "HUD53 POST-BUILD OBSERVED" || return 1
    record_hud_inputs "$probe" "$out/after-build-assets" || return 1
    build_samples "$editor" "$probe" "$out" Basics Cards Inventory Menu || return 1
    verify_manifest "$accepted" "$probe" "$out/post-build-packages" || return 1
    local failed=0
    sample_direct "$editor" "$probe" "$out/samples-first" || failed=1
    verify_manifest "$accepted" "$probe" "$out/samples-first/installed-packages" || failed=1
    observe_types "$out/before-build.log" "$out/after-build.log" || failed=1
    [ "$failed" = 0 ] || return 1
    editor_method "$editor" "$probe" HudBuilder.BuildHeadless "$out/rebuild-hud.log" "HudBuilder: built " || return 1
    editor_method "$editor" "$probe" TlUiHud53Probe.AfterBuild "$out/after-rebuild.log" "HUD53 POST-BUILD OBSERVED" || return 1
    record_hud_inputs "$probe" "$out/after-rebuild-assets" || return 1
    local rebuilt_failed=0
    sample_direct "$editor" "$probe" "$out/samples-rebuilt" || rebuilt_failed=1
    verify_manifest "$accepted" "$probe" "$out/samples-rebuilt/installed-packages" || rebuilt_failed=1
    [[ "$rebuilt_failed" = 0 ]] || return 1
    observe_types "$out/before-build.log" "$out/after-rebuild.log" || return 1
    verify_checkout "$accepted" "$base_sha" "$base_tree" || return 1
    echo "UI53 accepted-only historical b2 import/rebuild control passed. Original combined candidate remains unqualified; no closure claim."
}

status=0
if [[ -z "$newest_exe" ]]; then
    echo "UI55 BLOCKED: no installed Unity 7 editor; no automatic install." | tee "$reports/ui55-status.txt"
    status=1
elif run55 "$newest_exe" > "$reports/ui55-driver.log" 2>&1; then
    echo "UI55 native package+sample gates PASSED; retain raw receipts." | tee "$reports/ui55-status.txt"
else
    echo "UI55 HOLD: native gate failed or did not complete; inspect actual reports." | tee "$reports/ui55-status.txt"
    status=1
fi

if ! no_editors >> "$reports/lock.log" 2>&1; then
    echo "UI53 BLOCKED: previous Editor did not exit or status unknown." | tee "$reports/ui53-status.txt"
    status=1
elif [[ -z "$b2_exe" ]]; then
    echo "UI53 BLOCKED: exact historical 7000.0.0b2 not installed; see editors.txt; no older install/workaround." | tee "$reports/ui53-status.txt"
    status=1
elif run53 "$b2_exe" > "$reports/ui53-driver.log" 2>&1; then
    echo "UI53 accepted-only native control PASSED; not original combined reproduction or fix." | tee "$reports/ui53-status.txt"
else
    echo "UI53 HOLD: historical b2 control failed or did not complete; retain first observed types and strict test logs." | tee "$reports/ui53-status.txt"
    status=1
fi
exit "$status"
