import json
import os
import stat
import subprocess
import sys
import tempfile
import unittest
import xml.etree.ElementTree as tree
from collections import Counter
from pathlib import Path

ENG_DIR = Path(__file__).resolve().parent
REPO_ROOT = ENG_DIR.parents[1]
RUNNER = ENG_DIR / "test-com-tl-unity.sh"
sys.path.insert(0, str(ENG_DIR))
from check_unity_results import (
    GRAPHICS_REASON, GRAPHICS_TEST, HIERARCHY_REASON, HIERARCHY_TEST, RECORD_CORE_TEST,
    SCRATCH_REASON, SCRATCH_TEST, STUDIO_REASON, STUDIO_TEST, check,
)


PACK_TESTS = ("Tl.Pack.Inventory.Tests", "Tl.Pack.Stats.Tests", "Tl.Pack.Motion.Tests", "TlPacks.Motion.Tests")
DIRECTOR_PLAY = ("TlUi.Tests.TlUiDirectorTests.Play", "Passed", None)
DIRECTOR_EDIT = ("TlUi.Tests.TlUiScreenBindingTests.Bind", "Passed", None)


def _make_report(cases, root_result=None, messages=()):
    outcomes = Counter(result for _, result, _ in cases)
    computed_root = root_result
    if computed_root is None:
        if outcomes["Failed"] or outcomes["Inconclusive"]:
            computed_root = "Failed"
        elif outcomes["Skipped"]:
            computed_root = "Skipped:Ignored"
        else:
            computed_root = "Passed"
    report = tree.Element(
        "test-run",
        {
            "result": computed_root,
            "total": str(len(cases)),
            "passed": str(outcomes["Passed"]),
            "failed": str(outcomes["Failed"]),
            "skipped": str(outcomes["Skipped"]),
            "inconclusive": str(outcomes["Inconclusive"]),
        },
    )
    for text in messages:
        node = tree.SubElement(report, "message")
        node.text = text
    for name, result, reason in cases:
        case = tree.SubElement(report, "test-case", fullname=name, result=result)
        if reason is not None:
            reason_node = tree.SubElement(case, "reason")
            msg_node = tree.SubElement(reason_node, "message")
            msg_node.text = reason
    return report


def _core_edit_cases(include_record=True, include_ui=True, packs="0", skip_graphics=False):
    cases = [
        ("Tl.Unity.Tests.Core.Run", "Passed", None),
        ("Tl.Unity.Tracks.Tests.TlTimelineTests.Run", "Passed", None),
    ]
    if include_record:
        cases.append((RECORD_CORE_TEST, "Passed", None))
        if skip_graphics:
            cases.append((GRAPHICS_TEST, "Skipped", GRAPHICS_REASON))
        else:
            cases.append((GRAPHICS_TEST, "Passed", None))
    if packs == "1":
        cases.extend(_pack_edit_cases())
    elif packs == "ui":
        cases.append(("Tl.Pack.Stats.Tests.StatsPackTests.Run", "Passed", None))
        cases.append(("Tl.Pack.Inventory.Tests.InventoryPackTests.Run", "Passed", None))
    if include_ui:
        cases.append(DIRECTOR_EDIT)
        cases.append(("TlUiPackage.EditorTests.TlUiDesignerFlowTests.Run", "Passed", None))
        cases.append(("TlUiPackage.EditorTests.TlUiDesignerHelpersTests.SceneJsonKeepsBindings", "Passed", None))
    return cases


def _pack_edit_cases():
    cases = [(f"{stem}.PackTests.Run", "Passed", None) for stem in PACK_TESTS]
    cases.append(("TlPacks.Tests.PackAdapterTests.Run", "Passed", None))
    return cases


def _write_fake_unity(path, records_path):
    script = f"""#!/usr/bin/env python3
import json
import os
import sys
import xml.etree.ElementTree as tree
from collections import Counter
from pathlib import Path

args = sys.argv[1:]
records = Path({str(records_path)!r})
def arg_value(flag):
    if flag in args:
        idx = args.index(flag)
        if idx + 1 < len(args):
            return args[idx + 1]
    return None

execute_method = arg_value("-executeMethod")
entry = {{"args": args, "display": os.environ.get("DISPLAY"), "wayland": os.environ.get("WAYLAND_DISPLAY"), "xvfb": os.environ.get("FAKE_XVFB")}}
if execute_method == "TlProbeUrpSetup.Ensure":
    project = Path(arg_value("-projectPath"))
    setup_cs = project / "Assets/TlProbeUrpSetup/Editor/TlProbeUrpSetup.cs"
    setup_exists = setup_cs.is_file()
    setup_text = setup_cs.read_text(encoding="utf-8") if setup_exists else ""
    manifest_data = json.loads((project / "Packages/manifest.json").read_text(encoding="utf-8"))
    entry["setup_exists"] = setup_exists
    entry["setup_source_has_comments"] = ("//" in setup_text) or ("/*" in setup_text)
    entry["has_urp_dep"] = "com.unity.render-pipelines.universal" in manifest_data.get("dependencies", {{}})
with records.open("a", encoding="utf-8") as handle:
    handle.write(json.dumps(entry) + "\\n")

log_path = arg_value("-logFile")
fault = os.environ.get("FAKE_FAULT", "")
if "-createProject" in args:
    project = Path(arg_value("-createProject"))
    (project / "ProjectSettings").mkdir(parents=True, exist_ok=True)
    (project / "Packages").mkdir(parents=True, exist_ok=True)
    (project / "ProjectSettings/ProjectVersion.txt").write_text("m_EditorVersion: 7000.0.0a23\\n", encoding="utf-8")
    if log_path:
        Path(log_path).write_text("created\\n", encoding="utf-8")
    sys.exit(0)

if "-quit" in args and execute_method != "TlProbeUrpSetup.Ensure":
    Path(log_path).write_text("imported\\n", encoding="utf-8")
    sys.exit(0)

if execute_method == "TlProbeUrpSetup.Ensure":
    project = Path(arg_value("-projectPath"))
    urp_dir = project / "Assets/TlProbeUrp"
    urp_dir.mkdir(parents=True, exist_ok=True)
    (urp_dir / "TlProbeUrp.asset").write_text("urp\\n", encoding="utf-8")
    if fault == "urp_setup_exit":
        if log_path:
            Path(log_path).write_text("setup failed\\n", encoding="utf-8")
        sys.exit(1)
    if fault == "urp_setup_missing_marker":
        if log_path:
            Path(log_path).write_text("finished without marker\\n", encoding="utf-8")
        sys.exit(0)
    if fault == "urp_setup_warning":
        if log_path:
            Path(log_path).write_text("Assets/TlProbeUrpSetup/Editor/TlProbeUrpSetup.cs(10,5): warning CS0168: unused\\nTL-PROBE-URP ok asset=Assets/TlProbeUrp/TlProbeUrp.asset levels=6\\n", encoding="utf-8")
        sys.exit(0)
    if fault == "urp_setup_error_cs":
        if log_path:
            Path(log_path).write_text("Assets/TlProbeUrpSetup/Editor/TlProbeUrpSetup.cs(10,5): error CS0103: nope\\n", encoding="utf-8")
        sys.exit(0)
    if log_path:
        Path(log_path).write_text("TL-PROBE-URP ok asset=Assets/TlProbeUrp/TlProbeUrp.asset levels=6\\n", encoding="utf-8")
    sys.exit(0)

mode = arg_value("-testPlatform")
assemblies = arg_value("-assemblyNames") or ""
xml_path = arg_value("-testResults")
nographics = "-nographics" in args
report_name = Path(xml_path).stem if xml_path else ""

def build_cases():
    if mode == "EditMode":
        if assemblies == "Tl.Unity.Record.Tests":
            if fault == "graphics_skip":
                return [
                    ({RECORD_CORE_TEST!r}, "Passed", None),
                    ({GRAPHICS_TEST!r}, "Skipped", {GRAPHICS_REASON!r}),
                ]
            return [
                ({RECORD_CORE_TEST!r}, "Passed", None),
                ({GRAPHICS_TEST!r}, "Passed", None),
            ]
        if "Tl.Unity.Packs.Tests" in assemblies.split(";"):
            cases = [(f"{{stem}}.Suite.Run", "Passed", None) for stem in {PACK_TESTS!r}]
            if fault != "missing_tl_packs":
                cases.append(("TlPacks.Tests.PackAdapterTests.Run", "Passed", None))
            return cases
        excluded = set(part.lstrip("!") for part in assemblies.split(";") if part.startswith("!"))
        cases = [
            ("Tl.Unity.Tests.Core.Run", "Passed", None),
            ("Tl.Unity.Tracks.Tests.TlTimelineTests.Run", "Passed", None),
        ]
        if "Tl.Unity.Record.Tests" not in excluded:
            cases.append(({RECORD_CORE_TEST!r}, "Passed", None))
            cases.append(({GRAPHICS_TEST!r}, "Skipped" if nographics else "Passed", {GRAPHICS_REASON!r} if nographics else None))
        project = Path(arg_value("-projectPath"))
        manifest = json.loads((project / "Packages/manifest.json").read_text(encoding="utf-8"))
        deps = manifest["dependencies"]
        if "com.tl.pack.stats" in deps and "Tl.Pack.Stats.Tests" not in excluded:
            cases.append(("Tl.Pack.Stats.Tests.Suite.Run", "Passed", None))
        if "com.tl.pack.inventory" in deps and "Tl.Pack.Inventory.Tests" not in excluded:
            cases.append(("Tl.Pack.Inventory.Tests.Suite.Run", "Passed", None))
        if "com.tl.pack.motion" in deps:
            for stem in {PACK_TESTS!r}:
                if stem not in ("Tl.Pack.Stats.Tests", "Tl.Pack.Inventory.Tests"):
                    cases.append((f"{{stem}}.Suite.Run", "Passed", None))
            cases.append(("TlPacks.Tests.PackAdapterTests.Run", "Passed", None))
        if "com.tl.unity.ui" in deps and fault != "missing_ui_editor":
            cases.append({DIRECTOR_EDIT!r})
            cases.append(("TlUiPackage.EditorTests.TlUiDesignerFlowTests.Run", "Passed", None))
            cases.append(("TlUiPackage.EditorTests.TlUiDesignerHelpersTests.SceneJsonKeepsBindings", "Passed", None))
        if "com.iafahim.studio.editor" in deps:
            cases.append(({STUDIO_TEST!r}, "Passed", None))
        if fault == "unexpected_skip":
            cases.append(("Tl.Unity.Tests.Core.Unexpected", "Skipped", "unexpected"))
        return cases
    if mode == "PlayMode":
        if "Tl.Unity.UI.Tests" in assemblies and not assemblies.startswith("!"):
            cases = [{DIRECTOR_PLAY!r}, ("TlUiPackage.Tests.Panel.Show", "Passed", None)]
            project = Path(arg_value("-projectPath"))
            manifest = json.loads((project / "Packages/manifest.json").read_text(encoding="utf-8"))
            if "com.tl.pack.stats" in manifest["dependencies"]:
                cases.append(("TlUiPackage.Tests.Packs.Views.Bag", "Passed", None))
            return cases
        return [
            ("Tl.Unity.Library.Tests.Core.Run", "Passed", None),
            ("KindGame.ControlTests.Run", "Passed", None),
        ]
    return [("Custom.Suite.Run", "Passed", None)]

cases = build_cases()
outcomes = Counter(result for _, result, _ in cases)
root_result = "Passed"
if fault == "failed_child" and report_name == "EditMode":
    root_result = "Failed(Child)"
elif outcomes["Skipped"]:
    root_result = "Skipped:Ignored"

root = tree.Element("test-run", {{
    "result": root_result,
    "total": str(len(cases)),
    "passed": str(outcomes["Passed"]),
    "failed": str(outcomes["Failed"]),
    "skipped": str(outcomes["Skipped"]),
    "inconclusive": str(outcomes["Inconclusive"]),
}})
for name, result, reason in cases:
    case = tree.SubElement(root, "test-case", fullname=name, result=result)
    if reason is not None:
        r = tree.SubElement(case, "reason")
        m = tree.SubElement(r, "message")
        m.text = reason
Path(xml_path).parent.mkdir(parents=True, exist_ok=True)
tree.ElementTree(root).write(xml_path, encoding="utf-8", xml_declaration=True)

log_lines = ["done"]
if fault == "error_cs" and report_name == "EditMode":
    log_lines.append("Assets/Broken.cs(1,1): error CS0103: nope")
if fault == "error_bc" and report_name == "EditMode":
    log_lines.append("error BC1064: unsupported")
if fault == "own_warning" and report_name == "EditMode":
    log_lines.append("Packages/com.tl.unity.ui/Tl.Unity.UI/Foo.cs(2,3): warning CS0168: unused")
if fault == "packs_overflow_log" and report_name == "EditModePacks":
    log_lines.append("Tl: 53 test-only kinds from Foo are left out of the timeline kinds, because with them this project has 66 kinds and Tl allows 64.")
if fault == "graphics_no_pipeline_log" and report_name == "EditModeGraphics":
    log_lines.append("No Render Pipeline Asset is assigned, so cameras render nothing.")
if fault == "graphics_null_device_log" and report_name == "EditModeGraphics":
    log_lines.append("Renderer: Null Device")
Path(log_path).write_text("\\n".join(log_lines) + "\\n", encoding="utf-8")
sys.exit(0)
"""
    path.write_text(script, encoding="utf-8")
    path.chmod(path.stat().st_mode | stat.S_IEXEC)


def _write_fake_xvfb_run(path):
    script = """#!/usr/bin/env bash
set -euo pipefail
while [ "$#" -gt 0 ]; do
  case "$1" in
    -a) shift ;;
    -s) shift 2 ;;
    *) break ;;
  esac
done
FAKE_XVFB=1 DISPLAY=:99 exec "$@"
"""
    path.write_text(script, encoding="utf-8")
    path.chmod(path.stat().st_mode | stat.S_IEXEC)


def _build_restricted_path(bin_dir):
    for name in ("bash", "sh", "env", "python3", "grep", "sed", "awk", "git", "basename", "dirname", "rm", "mkdir", "cat", "sort", "head", "tail", "uname", "pgrep", "tr", "cmp", "cut", "mktemp", "diff", "base64", "find"):
        for directory in ("/usr/bin", "/bin", "/usr/local/bin"):
            candidate = Path(directory) / name
            if candidate.exists():
                target = bin_dir / name
                if not target.exists():
                    target.symlink_to(candidate)
                break
    return str(bin_dir)


class CheckUnityResultsTests(unittest.TestCase):
    def test_accepts_valid_modes_and_scopes(self):
        check(_make_report(_core_edit_cases(include_record=True, include_ui=True, packs="ui", skip_graphics=True)), "EditMode", True, "ui", scope="all", graphics=False)
        check(_make_report(_core_edit_cases(include_record=False, include_ui=True, packs="0")), "EditMode", True, "0", scope="core", graphics=False)
        check(_make_report([(RECORD_CORE_TEST, "Passed", None), (GRAPHICS_TEST, "Passed", None)]), "EditMode", False, "0", scope="graphics", graphics=True)
        check(_make_report(_pack_edit_cases()), "EditMode", False, "1", scope="packs", graphics=False)
        check(_make_report([("Tl.Unity.Library.Tests.Core.Run", "Passed", None), ("KindGame.ControlTests.Run", "Passed", None)]), "PlayMode", False, "ui", scope="core", graphics=False)
        check(_make_report([DIRECTOR_PLAY, ("TlUiPackage.Tests.Panel.Show", "Passed", None)]), "PlayMode", True, "0", scope="ui", graphics=False)
        check(_make_report([DIRECTOR_PLAY, ("TlUiPackage.Tests.Panel.Show", "Passed", None), ("TlUiPackage.Tests.Packs.Views.Bag", "Passed", None)]), "PlayMode", True, "ui", scope="ui", graphics=False)

    def test_rejects_kind_limit_in_xml_and_log(self):
        report = _make_report(_core_edit_cases(), messages=("This project has more kinds than Tl allows",))
        with self.assertRaisesRegex(ValueError, "64-kind"):
            check(report, "EditMode", True, "0")
        with self.assertRaisesRegex(ValueError, "64-kind"):
            check(_make_report(_pack_edit_cases()), "EditMode", False, "1", scope="packs", log_text="Tl: 53 test-only kinds are left out of the timeline kinds")
        with self.assertRaisesRegex(ValueError, "64-kind"):
            check(_make_report([("Tl.Unity.Library.Tests.Core.Run", "Passed", None), ("KindGame.ControlTests.Run", "Passed", None)]), "PlayMode", False, "0", log_text="more kinds than Tl allows")
        cases = _core_edit_cases()
        cases.append(("Tl.Unity.Tracks.Tests.TlTimelineTests.Skip", "Skipped", "This project has more kinds than Tl allows"))
        with self.assertRaisesRegex(ValueError, "64-kind"):
            check(_make_report(cases), "EditMode", True, "0")

    def test_exact_host_gaps_are_reported_and_never_counted_as_passes(self):
        for name, reason in ((HIERARCHY_TEST, HIERARCHY_REASON), (SCRATCH_TEST, SCRATCH_REASON), (STUDIO_TEST, STUDIO_REASON)):
            cases = _core_edit_cases(include_record=False) + [(name, "Skipped", reason)]
            self.assertEqual({name: reason}, check(_make_report(cases), "EditMode", True, "0", scope="core", mixed_host=True))
            for bad in [(name + "Extra", reason), (name, reason + " extra"), (name, "")]:
                with self.assertRaisesRegex(ValueError, "unexpectedly skipped"):
                    check(_make_report(_core_edit_cases(include_record=False) + [(bad[0], "Skipped", bad[1])]), "EditMode", True, "0", scope="core", mixed_host=True)
            for mode, scope, mixed in [("EditMode", "core", False), ("EditMode", "packs", True), ("PlayMode", "ui", True)]:
                with self.assertRaisesRegex(ValueError, "unexpectedly skipped"):
                    check(_make_report(cases), mode, True, "0", scope=scope, mixed_host=mixed)
        for extra in [[], [(STUDIO_TEST, "Skipped", STUDIO_REASON)], [(STUDIO_TEST, "Failed", None)]]:
            with self.assertRaises(ValueError):
                check(_make_report(_core_edit_cases() + extra), "EditMode", True, "0", mixed_host=True, studio=True)
        cases = _core_edit_cases(skip_graphics=True) + [(STUDIO_TEST, "Passed", None), (HIERARCHY_TEST, "Skipped", HIERARCHY_REASON), (SCRATCH_TEST, "Skipped", SCRATCH_REASON)]
        self.assertEqual(3, len(check(_make_report(cases), "EditMode", True, "0", mixed_host=True, studio=True)))

    def test_rejects_disallowed_skips_and_graphics_skip_when_enabled(self):
        with self.assertRaisesRegex(ValueError, "unexpectedly skipped"):
            check(_make_report([(RECORD_CORE_TEST, "Passed", None), (GRAPHICS_TEST, "Skipped", GRAPHICS_REASON)]), "EditMode", False, "0", scope="graphics", graphics=True)
        with self.assertRaisesRegex(ValueError, "unexpectedly skipped"):
            check(_make_report(_core_edit_cases(include_record=True, skip_graphics=True)), "EditMode", True, "0", scope="core", graphics=False)
        bad_reason = _core_edit_cases()
        bad_reason[-1] = (GRAPHICS_TEST, "Skipped", "other reason")
        cases = _core_edit_cases(include_record=False) + [(RECORD_CORE_TEST, "Passed", None), (GRAPHICS_TEST, "Skipped", "other reason")]
        with self.assertRaisesRegex(ValueError, "unexpectedly skipped"):
            check(_make_report(cases), "EditMode", True, "0", scope="all", graphics=False)
        wrong_name = _core_edit_cases(include_record=False) + [(RECORD_CORE_TEST, "Passed", None), ("Other.Test", "Skipped", GRAPHICS_REASON)]
        with self.assertRaisesRegex(ValueError, "unexpectedly skipped"):
            check(_make_report(wrong_name), "EditMode", True, "0", scope="all", graphics=False)
        with self.assertRaisesRegex(ValueError, "unexpectedly skipped"):
            check(_make_report(_pack_edit_cases() + [("Tl.Pack.Motion.Tests.Extra", "Skipped", "ignored")]), "EditMode", False, "1", scope="packs")
        with self.assertRaisesRegex(ValueError, "unexpectedly skipped"):
            check(_make_report([DIRECTOR_PLAY, ("TlUiPackage.Tests.Panel.Show", "Passed", None), ("TlUiPackage.Tests.Other", "Skipped", "ignored")]), "PlayMode", True, "0", scope="ui")

    def test_rejects_missing_required_suites(self):
        with self.assertRaisesRegex(ValueError, "graphics enabled"):
            check(_make_report([(RECORD_CORE_TEST, "Passed", None), (GRAPHICS_TEST, "Passed", None)]), "EditMode", False, "0", scope="graphics", graphics=False)
        with self.assertRaisesRegex(ValueError, GRAPHICS_TEST):
            check(_make_report([(RECORD_CORE_TEST, "Passed", None)]), "EditMode", False, "0", scope="graphics", graphics=True)
        with self.assertRaisesRegex(ValueError, RECORD_CORE_TEST):
            check(_make_report([(GRAPHICS_TEST, "Passed", None)]), "EditMode", False, "0", scope="graphics", graphics=True)
        with self.assertRaisesRegex(ValueError, "Tl.Unity.Packs.Tests"):
            check(_make_report(_pack_edit_cases()[:-1]), "EditMode", False, "1", scope="packs")
        with self.assertRaisesRegex(ValueError, "Tl.Pack."):
            check(_make_report(_pack_edit_cases()[1:]), "EditMode", False, "1", scope="packs")
        with self.assertRaisesRegex(ValueError, "Tl.Pack.Stats.Tests"):
            check(_make_report(_core_edit_cases(packs="0")), "EditMode", True, "ui", scope="all")
        with self.assertRaisesRegex(ValueError, "TlUiDesignerFlowTests"):
            check(_make_report([("Tl.Unity.Tests.Core.Run", "Passed", None), ("Tl.Unity.Tracks.Tests.Run", "Passed", None), (RECORD_CORE_TEST, "Passed", None), ("TlUiPackage.EditorTests.TlUiDesignerHelpersTests.SceneJsonA", "Passed", None), DIRECTOR_EDIT]), "EditMode", True, "0", scope="all")
        with self.assertRaisesRegex(ValueError, "SceneJson"):
            check(_make_report([("Tl.Unity.Tests.Core.Run", "Passed", None), ("Tl.Unity.Tracks.Tests.Run", "Passed", None), (RECORD_CORE_TEST, "Passed", None), ("TlUiPackage.EditorTests.TlUiDesignerFlowTests.Run", "Passed", None)]), "EditMode", True, "0", scope="all")
        with self.assertRaisesRegex(ValueError, "UI pack tests"):
            check(_make_report([DIRECTOR_PLAY, ("TlUiPackage.Tests.Panel.Show", "Passed", None)]), "PlayMode", True, "ui", scope="ui")
        with self.assertRaisesRegex(ValueError, "TlUiPackage.Tests"):
            check(_make_report([("TlUiPackage.Tests.Packs.Views.Bag", "Passed", None)]), "PlayMode", True, "ui", scope="ui")

    def test_director_assemblies_must_run_on_the_ui_host(self):
        with self.assertRaisesRegex(ValueError, "Tl.Ui.Director.Editor.Tests"):
            check(_make_report([case for case in _core_edit_cases() if case != DIRECTOR_EDIT]), "EditMode", True, "0", scope="all")
        with self.assertRaisesRegex(ValueError, "Tl.Ui.Director.Tests"):
            check(_make_report([("TlUiPackage.Tests.Panel.Show", "Passed", None)]), "PlayMode", True, "0", scope="ui")

    def test_rejects_failed_child_inconclusive_and_bad_xml_counts(self):
        with self.assertRaisesRegex(ValueError, "Failed\\(Child\\)"):
            check(_make_report(_core_edit_cases(), root_result="Failed(Child)"), "EditMode", True, "0", scope="all")
        with self.assertRaisesRegex(ValueError, "Inconclusive"):
            check(_make_report(_core_edit_cases() + [("Tl.Unity.Tests.Inc", "Inconclusive", None)], root_result="Skipped:Ignored"), "EditMode", True, "0", scope="all")
        mismatch = _make_report(_core_edit_cases())
        mismatch.set("passed", "999")
        with self.assertRaisesRegex(ValueError, "disagree"):
            check(mismatch, "EditMode", True, "0", scope="all")
        with self.assertRaisesRegex(ValueError, "no test cases"):
            check(tree.Element("test-run"), "EditMode", True, "0", scope="all")
        with self.assertRaisesRegex(ValueError, "expected an NUnit test-run"):
            check(tree.Element("other"), "EditMode", True, "0", scope="all")

    def test_rejects_graphics_log_without_pipeline_or_device(self):
        report = _make_report([(RECORD_CORE_TEST, "Passed", None), (GRAPHICS_TEST, "Passed", None)])
        with self.assertRaisesRegex(ValueError, "no Render Pipeline Asset"):
            check(report, "EditMode", False, "0", scope="graphics", graphics=True, log_text="No Render Pipeline Asset is assigned, so cameras render nothing.")
        with self.assertRaisesRegex(ValueError, "Null graphics device"):
            check(report, "EditMode", False, "0", scope="graphics", graphics=True, log_text="Renderer: Null Device")
        with self.assertRaisesRegex(ValueError, "Null graphics device"):
            check(report, "EditMode", False, "0", scope="graphics", graphics=True, log_text="Forcing GfxDevice: Null")


class RunnerScriptTests(unittest.TestCase):
    def _run_runner(self, tmp, env_extra, args=(), include_xvfb=False):
        tmp_path = Path(tmp)
        bin_dir = tmp_path / "bin"
        bin_dir.mkdir(exist_ok=True)
        path_str = _build_restricted_path(bin_dir)
        records = tmp_path / "calls.jsonl"
        if records.exists():
            records.unlink()
        fake_unity = tmp_path / "fake-unity"
        _write_fake_unity(fake_unity, records)
        if include_xvfb:
            _write_fake_xvfb_run(bin_dir / "xvfb-run")
        env = {
            "HOME": str(tmp_path / "home"),
            "PATH": path_str,
            "UNITY": str(fake_unity),
            "TL_UNITY_PROBE": str(tmp_path / "probe"),
            "TL_UNITY_REPORTS": str(tmp_path / "reports"),
            "TL_UNITY_PYTHON": sys.executable,
            "DISPLAY": "",
            "WAYLAND_DISPLAY": "",
        }
        env.update(env_extra)
        result = subprocess.run(["bash", str(RUNNER), *args], cwd=REPO_ROOT, env=env, capture_output=True, text=True)
        calls = [json.loads(line) for line in records.read_text(encoding="utf-8").splitlines()] if records.exists() else []
        return result, calls, tmp_path

    def test_local_studio_is_validated_and_not_listed_as_a_testable(self):
        for directory in ("Editor", "Studio.Authoring.Editor"):
            with self.subTest(directory=directory), tempfile.TemporaryDirectory() as tmp:
                studio = Path(tmp) / "UI export"
                (studio / directory).mkdir(parents=True)
                manifest = studio / "package.json"
                assembly = studio / directory / "Studio.Authoring.Editor.asmdef"
                config = {"TL_UNITY_STUDIO": str(studio), "TL_UNITY_GRAPHICS": "0"}
                manifest.write_text(json.dumps({"name": "com.tl.unrelated"}))
                result, calls, _ = self._run_runner(tmp, config)
                self.assertEqual(2, result.returncode, result.stdout + result.stderr)
                self.assertIn("com.iafahim.studio.editor", result.stderr)
                self.assertFalse(calls)
                manifest.write_text(json.dumps({"name": "com.iafahim.studio.editor"}))
                assembly.write_text(json.dumps({"name": "Studio.Unrelated.Editor"}))
                result, calls, _ = self._run_runner(tmp, config)
                self.assertEqual(2, result.returncode, result.stdout + result.stderr)
                self.assertIn("Studio.Authoring.Editor", result.stderr)
                self.assertFalse(calls)
                assembly.write_text(json.dumps({"name": "Studio.Authoring.Editor"}))
                result, calls, root = self._run_runner(tmp, config)
                self.assertEqual(0, result.returncode, result.stdout + result.stderr)
                project = json.loads((root / "probe/Packages/manifest.json").read_text(encoding="utf-8"))
                self.assertEqual("file:" + studio.as_posix(), project["dependencies"]["com.iafahim.studio.editor"])
                self.assertNotIn("com.iafahim.studio.editor", project["testables"])

    def test_split_with_display_runs_all_five_phases_zero_skips(self):
        with tempfile.TemporaryDirectory() as tmp:
            result, calls, root = self._run_runner(tmp, {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"})
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            primary_manifest = json.loads((root / "probe/Packages/manifest.json").read_text(encoding="utf-8"))
            primary = primary_manifest["dependencies"]
            packs = json.loads((root / "probe-packs/Packages/manifest.json").read_text(encoding="utf-8"))["dependencies"]
            self.assertNotIn("com.iafahim.studio.editor", primary)
            self.assertIn("com.tl.pack.stats", primary)
            self.assertIn("com.tl.pack.inventory", primary)
            self.assertIn("com.tl.unity.ui", primary)
            self.assertIn("com.unity.render-pipelines.universal", primary)
            self.assertNotIn("com.unity.render-pipelines.universal", primary_manifest["testables"])
            self.assertNotIn("com.unity.render-pipelines.universal", packs)
            self.assertNotIn("com.tl.pack.motion", primary)
            self.assertNotIn("com.tl.pack.force", primary)
            self.assertNotIn("com.tl.pack.clock", primary)
            self.assertNotIn("com.tl.pack.influence", primary)
            for pack in ("inventory", "motion", "stats"):
                self.assertIn(f"com.tl.pack.{pack}", packs)
            self.assertEqual({"com.tl.pack.motion", "com.tl.pack.stats", "com.tl.pack.inventory"}, {name for name in packs if name.startswith("com.tl.pack.")})
            self.assertTrue(primary["com.tl.pack.stats"].endswith("/demos/shared/Stats"))
            self.assertTrue(primary["com.tl.pack.inventory"].endswith("/demos/shared/Inventory"))
            self.assertTrue(packs["com.tl.pack.motion"].endswith("/packs/Motion"))
            self.assertNotIn("com.tl.unity.ui", packs)
            urp_indices = [idx for idx, c in enumerate(calls) if "TlProbeUrpSetup.Ensure" in c["args"]]
            test_indices = [idx for idx, c in enumerate(calls) if "-runTests" in c["args"]]
            sync_index = next(idx for idx, c in enumerate(calls) if "Tl.Unity.Editor.TlMenuStubFiles.Sync" in c["args"])
            self.assertIn("-quit", calls[sync_index]["args"])
            self.assertIn("-quit", calls[sync_index + 1]["args"])
            self.assertNotIn("-executeMethod", calls[sync_index + 1]["args"])
            self.assertLess(sync_index + 1, test_indices[0])
            self.assertEqual(1, len(urp_indices))
            self.assertLess(urp_indices[0], test_indices[0])
            urp_call = calls[urp_indices[0]]
            self.assertIn("-batchmode", urp_call["args"])
            self.assertIn("-nographics", urp_call["args"])
            self.assertIn("-quit", urp_call["args"])
            self.assertIn("TlProbeUrpSetup.Ensure", urp_call["args"])
            self.assertTrue(urp_call["setup_exists"])
            self.assertFalse(urp_call["setup_source_has_comments"])
            self.assertTrue(urp_call["has_urp_dep"])
            self.assertFalse((root / "probe/Assets/TlProbeUrpSetup").exists())
            self.assertIn("UrpSetup exit=0 errorCS=0 errorBC=0 ownWarn=0 ok=1", result.stdout)
            test_calls = [calls[idx]["args"] for idx in test_indices]
            self.assertEqual(5, len(test_calls))
            self.assertIn("-nographics", test_calls[0])
            self.assertNotIn("-force-vulkan", test_calls[0])
            self.assertIn("!Tl.Unity.Record.Tests;!Tl.Pack.Inventory.Tests;!Tl.Pack.Stats.Tests", test_calls[0])
            self.assertNotIn("-nographics", test_calls[1])
            if sys.platform.startswith("linux"):
                self.assertIn("-force-vulkan", test_calls[1])
            self.assertIn("Tl.Unity.Record.Tests", test_calls[1])
            self.assertIn("-nographics", test_calls[2])
            self.assertNotIn("-force-vulkan", test_calls[2])
            self.assertIn(str(root / "probe-packs"), test_calls[2])
            self.assertIn("Tl.Unity.Packs.Tests", test_calls[2][test_calls[2].index("-assemblyNames") + 1])
            self.assertIn("-nographics", test_calls[3])
            self.assertNotIn("-force-vulkan", test_calls[3])
            self.assertIn("PlayMode", test_calls[3])
            self.assertIn("-nographics", test_calls[4])
            self.assertNotIn("-force-vulkan", test_calls[4])
            self.assertIn("Tl.Ui.Director.Tests", test_calls[4][test_calls[4].index("-assemblyNames") + 1].split(";"))
            self.assertIn("PlayModeUI", Path(test_calls[4][test_calls[4].index("-testResults") + 1]).name)
            self.assertIn("skipped=0", result.stdout)
            self.assertNotIn("skipped=1", result.stdout)

    def test_xvfb_wraps_only_graphics_pass_on_headless_linux(self):
        with tempfile.TemporaryDirectory() as tmp:
            result, calls, _ = self._run_runner(tmp, {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1"}, include_xvfb=True)
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            urp_calls = [c for c in calls if "TlProbeUrpSetup.Ensure" in c["args"]]
            self.assertEqual(1, len(urp_calls))
            self.assertIsNone(urp_calls[0]["xvfb"])
            self.assertIn("-nographics", urp_calls[0]["args"])
            test_calls = [c for c in calls if "-runTests" in c["args"]]
            self.assertEqual(5, len(test_calls))
            self.assertIsNone(test_calls[0]["xvfb"])
            self.assertEqual("1", test_calls[1]["xvfb"])
            self.assertNotIn("-nographics", test_calls[1]["args"])
            if sys.platform.startswith("linux"):
                self.assertIn("-force-vulkan", test_calls[1]["args"])
            self.assertIsNone(test_calls[1]["wayland"])
            self.assertIsNone(test_calls[2]["xvfb"])
            self.assertIsNone(test_calls[3]["xvfb"])
            self.assertIsNone(test_calls[4]["xvfb"])

    def test_headless_auto_and_explicit_zero_fallback(self):
        for mode in ("auto", "0"):
            with self.subTest(graphics_mode=mode), tempfile.TemporaryDirectory() as tmp:
                result, calls, _ = self._run_runner(tmp, {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "TL_UNITY_GRAPHICS": mode})
                self.assertEqual(0, result.returncode, result.stdout + result.stderr)
                self.assertEqual(0, len([c for c in calls if "TlProbeUrpSetup.Ensure" in c["args"]]))
                test_calls = [c["args"] for c in calls if "-runTests" in c["args"]]
                self.assertEqual(4, len(test_calls))
                self.assertIn("EditMode exit=0 errorCS=0 errorBC=0 ownWarn=0 total=7 passed=6 failed=0 skipped=1", result.stdout)
                self.assertIn("EditModePacks exit=0 errorCS=0 errorBC=0 ownWarn=0 total=5 passed=5 failed=0 skipped=0", result.stdout)

    def test_graphics_one_fails_without_display_or_xvfb(self):
        with tempfile.TemporaryDirectory() as tmp:
            result, _, _ = self._run_runner(tmp, {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "TL_UNITY_GRAPHICS": "1"})
            self.assertNotEqual(0, result.returncode)
            self.assertIn("TL_UNITY_GRAPHICS=1 requires", result.stderr)

    def test_matrix_modes_and_playmode_only_skips_packs_probe(self):
        with tempfile.TemporaryDirectory() as tmp:
            result, calls, root = self._run_runner(tmp, {"TL_UNITY_PACKS": "0", "TL_UNITY_UI": "1", "TL_UNITY_GRAPHICS": "0"})
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertFalse((root / "probe-packs").exists())
            self.assertEqual(0, len([c for c in calls if "TlProbeUrpSetup.Ensure" in c["args"]]))
            self.assertEqual(3, len([c for c in calls if "-runTests" in c["args"]]))
        with tempfile.TemporaryDirectory() as tmp:
            result, calls, root = self._run_runner(tmp, {"TL_UNITY_PACKS": "ui", "TL_UNITY_UI": "1", "TL_UNITY_GRAPHICS": "0"})
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertFalse((root / "probe-packs").exists())
            self.assertEqual(0, len([c for c in calls if "TlProbeUrpSetup.Ensure" in c["args"]]))
            self.assertEqual(3, len([c for c in calls if "-runTests" in c["args"]]))
        with tempfile.TemporaryDirectory() as tmp:
            result, calls, root = self._run_runner(tmp, {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "0", "TL_UNITY_GRAPHICS": "0"})
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertFalse((root / "probe-packs").exists())
            self.assertEqual(0, len([c for c in calls if "TlProbeUrpSetup.Ensure" in c["args"]]))
            self.assertEqual(2, len([c for c in calls if "-runTests" in c["args"]]))
        with tempfile.TemporaryDirectory() as tmp:
            result, calls, root = self._run_runner(tmp, {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "TL_UNITY_GRAPHICS": "0"}, args=("PlayMode",))
            self.assertEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertFalse((root / "probe-packs").exists())
            self.assertEqual(0, len([c for c in calls if "TlProbeUrpSetup.Ensure" in c["args"]]))
            self.assertEqual(2, len([c for c in calls if "-runTests" in c["args"]]))

    def test_deliberate_runner_failures(self):
        cases = (
            ("error_cs", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"}, "errorCS=1"),
            ("error_bc", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"}, "errorBC=1"),
            ("own_warning", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"}, "ownWarn=1"),
            ("packs_overflow_log", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"}, "64-kind"),
            ("graphics_skip", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"}, "unexpectedly skipped"),
            ("unexpected_skip", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "TL_UNITY_GRAPHICS": "0"}, "unexpectedly skipped"),
            ("failed_child", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"}, "Failed(Child)"),
            ("missing_ui_editor", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"}, "TlUiPackage.EditorTests"),
            ("missing_tl_packs", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"}, "Tl.Unity.Packs.Tests"),
            ("urp_setup_exit", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"}, "UrpSetup exit=1"),
            ("urp_setup_missing_marker", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"}, "ok=0"),
            ("urp_setup_warning", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"}, "ownWarn=1"),
            ("urp_setup_error_cs", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"}, "errorCS=1"),
            ("graphics_no_pipeline_log", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"}, "no Render Pipeline Asset"),
            ("graphics_null_device_log", {"TL_UNITY_PACKS": "1", "TL_UNITY_UI": "1", "DISPLAY": ":0"}, "Null graphics device"),
        )
        for fault, env_extra, expected in cases:
            with self.subTest(fault=fault), tempfile.TemporaryDirectory() as tmp:
                env = dict(env_extra)
                env["FAKE_FAULT"] = fault
                result, _, root = self._run_runner(tmp, env)
                self.assertNotEqual(0, result.returncode, result.stdout + result.stderr)
                self.assertIn(expected, result.stdout + result.stderr)
                self.assertFalse((root / "probe/Assets/TlProbeUrpSetup").exists())

    def test_rejects_invalid_env_values(self):
        for env_extra in ({"TL_UNITY_PACKS": "bad"}, {"TL_UNITY_UI": "2"}, {"TL_UNITY_GRAPHICS": "bad"}):
            with self.subTest(env=env_extra), tempfile.TemporaryDirectory() as tmp:
                result, _, _ = self._run_runner(tmp, env_extra)
                self.assertEqual(2, result.returncode, result.stdout + result.stderr)


if __name__ == "__main__":
    unittest.main()
