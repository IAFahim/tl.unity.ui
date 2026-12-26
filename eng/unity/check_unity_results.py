import sys
import xml.etree.ElementTree as tree
from pathlib import Path


def check(report, mode, ui, packs):
    for message in report.iter("message"):
        if "more kinds than Tl allows" in "".join(message.itertext()):
            raise ValueError(f"{mode} exceeded the 64-kind limit and omitted test kinds")
    if mode == "EditMode" and packs == "1":
        passed = [case.get("fullname", "") for case in report.iter("test-case") if case.get("result") == "Passed"]
        for assembly in (Path(__file__).resolve().parents[2] / "external/tl-kinds/packs").glob("*/Tests/*.asmdef"):
            if not any(name.startswith(assembly.stem + ".") for name in passed):
                raise ValueError(f"No passing tests for {assembly.stem}")
    if not ui:
        return
    prefix = "TlUiPackage.EditorTests." if mode == "EditMode" else "TlUiPackage.Tests."
    pack_prefix = "TlUiPackage.Tests.Packs."
    regular_passed = False
    views_passed = False
    for case in report.iter("test-case"):
        name = case.get("fullname", "")
        if not name.startswith(prefix):
            continue
        if case.get("result") != "Passed":
            raise ValueError(f"{mode} {name} reported {case.get('result')}")
        if name.startswith(pack_prefix):
            views_passed = True
        else:
            regular_passed = True
    if not regular_passed:
        raise ValueError(f"{mode} reported no passing {prefix} tests")
    if mode == "PlayMode" and packs != "0" and not views_passed:
        raise ValueError("PlayMode reported no passing UI pack tests")


if __name__ == "__main__":
    xml, mode, ui, packs = sys.argv[1:]
    try:
        check(tree.parse(xml).getroot(), mode, ui == "1", packs)
    except ValueError as error:
        sys.exit(str(error))
