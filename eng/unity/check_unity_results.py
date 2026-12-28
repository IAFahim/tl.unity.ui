import argparse
from collections import Counter
import sys
import xml.etree.ElementTree as tree
from pathlib import Path

GRAPHICS_TEST = "Tl.Unity.Record.Tests.TlFrameRecorderTests.RecordsByteIdenticalPicturesAcrossTwoRunsWithGraphics"
RECORD_CORE_TEST = "Tl.Unity.Record.Tests.TlFrameRecorderTests.RecordsTicksAndPositionsDeterministicallyAndWarnsWithoutGraphics"
HIERARCHY_TEST = "DirectorExample.TlDirectorTests.StudioWritesSelectedHierarchyTimelines"
HIERARCHY_REASON = "GameObject hierarchy export runs in projects without Entities."
GRAPHICS_REASON = "Requires a real graphics device; run without -nographics to verify deterministic PNG pictures."
SCRATCH_TEST = "Tl.Unity.Tracks.Tests.TlTimelineTests.ProjectRateScratchReimportsAndRebakesAnExistingPlayable"
SCRATCH_REASON = "Use -tlRateScratch in an empty throwaway project"
STUDIO_TEST = "DirectorExample.TlDirectorTests.TimelineMenuAndStudioWritePortableClipsAndMarkers"
STUDIO_REASON = "Install Studio Authoring to test the Timeline JSON adapter."
EDITOR_PACKS = ("Tl.Pack.Inventory.Tests", "Tl.Pack.Stats.Tests", "Tl.Pack.Motion.Tests", "TlPacks.Motion.Tests")


def _check_summary(report, cases, mode):
    keys = ("total", "passed", "failed", "skipped", "inconclusive")
    if not any(key in report.attrib for key in keys):
        return
    if not all(key in report.attrib for key in keys):
        raise ValueError(f"{mode} report has incomplete summary attributes")
    counts = {key: int(report.attrib[key]) for key in keys}
    if counts["total"] != len(cases):
        raise ValueError(f"{mode} summary total {counts['total']} disagrees with {len(cases)} test cases")
    outcomes = Counter(case.get("result") for case in cases)
    expected = {key.capitalize(): value for key, value in counts.items() if key != "total" and value}
    if dict(outcomes) != expected:
        raise ValueError(f"{mode} summary counts {expected} disagree with test cases {dict(outcomes)}")


def _require_prefix(passed, prefix, label):
    if not any(name.startswith(prefix) for name in passed):
        raise ValueError(f"No passing tests for {label}")


def _require_packs(passed):
    for stem in EDITOR_PACKS:
        _require_prefix(passed, stem + ".", stem)
    _require_prefix(passed, "TlPacks.Tests.", "Tl.Unity.Packs.Tests")


def check(report, mode, ui, packs, scope="all", graphics=False, log_text=None, mixed_host=False, studio=False):
    if report.tag != "test-run":
        raise ValueError(f"{mode} expected an NUnit test-run root, got {report.tag}")
    for message in report.iter("message"):
        if "more kinds than Tl allows" in "".join(message.itertext()):
            raise ValueError(f"{mode} exceeded the 64-kind limit and omitted test kinds")
    if log_text and ("are left out of the timeline kinds" in log_text or "more kinds than Tl allows" in log_text):
        raise ValueError(f"{mode} log reported 64-kind limit overflow and omitted test kinds")
    cases = list(report.iter("test-case"))
    if not cases:
        raise ValueError(f"{mode} reported no test cases")
    _check_summary(report, cases, mode)
    allowed = {}
    deferred = {}
    if mode == "EditMode":
        if scope == "all" and not graphics:
            allowed[GRAPHICS_TEST] = GRAPHICS_REASON
        if mixed_host and scope in ("core", "all"):
            allowed[HIERARCHY_TEST] = HIERARCHY_REASON
            allowed[SCRATCH_TEST] = SCRATCH_REASON
            if not studio:
                allowed[STUDIO_TEST] = STUDIO_REASON
    passed = set()
    for case in cases:
        name = case.get("fullname", "")
        result = case.get("result")
        if result == "Passed":
            passed.add(name)
            continue
        if result == "Skipped":
            reason_node = case.find("reason/message")
            if reason_node is None:
                reason_node = case.find("reason")
            reason = "".join(reason_node.itertext()).strip() if reason_node is not None else ""
            if "more kinds than Tl allows" in reason:
                raise ValueError(f"{mode} exceeded the 64-kind limit and omitted test kinds")
            if name in allowed and reason == allowed[name] and name not in deferred:
                deferred[name] = reason
                continue
            raise ValueError(f"{mode} unexpectedly skipped {name}: {reason or 'no reason'}")
        raise ValueError(f"{mode} {name} reported {result}")
    outcome = report.get("result")
    if outcome is not None:
        if deferred:
            if outcome not in ("Passed", "Skipped", "Skipped:Ignored"):
                raise ValueError(f"{mode} NUnit root reported {outcome}")
        elif outcome != "Passed":
            raise ValueError(f"{mode} NUnit root reported {outcome}")
    if passed.intersection(deferred):
        raise ValueError(f"{mode} reported the same test as skipped and passing")
    if not passed:
        raise ValueError(f"{mode} reported no passing tests")
    if mode == "EditMode":
        if scope == "graphics":
            if not graphics:
                raise ValueError("EditMode graphics scope requires graphics enabled")
            if log_text:
                if "No Render Pipeline Asset is assigned" in log_text:
                    raise ValueError("EditMode graphics log reported no Render Pipeline Asset assigned")
                if "Renderer: Null Device" in log_text or "Forcing GfxDevice: Null" in log_text:
                    raise ValueError("EditMode graphics log ran on a Null graphics device")
            if GRAPHICS_TEST not in passed:
                raise ValueError(f"EditMode graphics scope missing passing {GRAPHICS_TEST}")
            if RECORD_CORE_TEST not in passed:
                raise ValueError(f"EditMode graphics scope missing passing {RECORD_CORE_TEST}")
        elif scope == "packs":
            _require_packs(passed)
        elif scope in ("all", "core"):
            if studio and STUDIO_TEST not in passed:
                raise ValueError(f"EditMode missing passing {STUDIO_TEST}")
            _require_prefix(passed, "Tl.Unity.Tests.", "Tl.Unity.Tests")
            _require_prefix(passed, "Tl.Unity.Tracks.Tests.", "Tl.Unity.Tracks.Tests")
            if scope == "all" and RECORD_CORE_TEST not in passed:
                raise ValueError(f"EditMode missing passing {RECORD_CORE_TEST}")
            if packs == "1":
                _require_packs(passed)
            elif packs == "ui":
                _require_prefix(passed, "Tl.Pack.Stats.Tests.", "Tl.Pack.Stats.Tests")
                _require_prefix(passed, "Tl.Pack.Inventory.Tests.", "Tl.Pack.Inventory.Tests")
            if ui:
                _require_prefix(passed, "TlUiPackage.EditorTests.", "TlUiPackage.EditorTests.")
                _require_prefix(passed, "TlUiPackage.EditorTests.TlUiDesignerFlowTests.", "TlUiDesignerFlowTests")
                _require_prefix(passed, "TlUiPackage.EditorTests.TlUiDesignerHelpersTests.SceneJson", "TlUiDesignerHelpersTests.SceneJson")
                _require_prefix(passed, "TlUi.Tests.TlUiScreenBindingTests.", "Tl.Ui.Director.Editor.Tests")
        else:
            raise ValueError(f"Unsupported EditMode scope: {scope}")
    elif mode == "PlayMode":
        if ui:
            pack_prefix = "TlUiPackage.Tests.Packs."
            regular_passed = any(name.startswith("TlUiPackage.Tests.") and not name.startswith(pack_prefix) for name in passed)
            views_passed = any(name.startswith(pack_prefix) for name in passed)
            if not regular_passed:
                raise ValueError("PlayMode reported no passing TlUiPackage.Tests. tests")
            _require_prefix(passed, "TlUi.Tests.TlUiDirectorTests.", "Tl.Ui.Director.Tests")
            if packs != "0" and not views_passed:
                raise ValueError("PlayMode reported no passing UI pack tests")
        else:
            _require_prefix(passed, "Tl.Unity.Library.Tests.", "Tl.Unity.Library.Tests")
            _require_prefix(passed, "KindGame.", "Tl.Unity.Kinds.Tests")


    else:
        raise ValueError(f"Unsupported mode: {mode}")
    return deferred


def main(argv=None):
    parser = argparse.ArgumentParser()
    parser.add_argument("xml")
    parser.add_argument("mode")
    parser.add_argument("ui")
    parser.add_argument("packs")
    parser.add_argument("--scope", default="all")
    parser.add_argument("--graphics", default="0", choices=("0", "1"))
    parser.add_argument("--log", default=None)
    parser.add_argument("--mixed-host", action="store_true")
    parser.add_argument("--studio", action="store_true")
    args = parser.parse_args(argv)
    log_text = Path(args.log).read_text(encoding="utf-8", errors="replace") if args.log else None
    deferred = check(
        tree.parse(args.xml).getroot(), args.mode, args.ui == "1", args.packs,
        scope=args.scope, graphics=args.graphics == "1", log_text=log_text,
        mixed_host=args.mixed_host, studio=args.studio,
    )
    for name, reason in deferred.items():
        print(f"Deferred in this host: {name} :: {reason}")


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, tree.ParseError) as error:
        sys.exit(str(error))
