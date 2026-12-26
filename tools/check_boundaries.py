#!/usr/bin/env python3
"""Module boundary check for Parkour-Movement. See MODULES.md.

Scans addons/**/*.cs for cross-module namespace references and fails
(exit 1, file:line list) on any reference not in ALLOWED below.
Addons must also never reference demo code (Demo* types).

Stdlib only. Run from anywhere:  python3 tools/check_boundaries.py
CI wiring lands in the CI PR; until then run it before pushing a PR
that touches more than one addon.
"""
import re
import sys
from pathlib import Path

# Module folder -> namespace it owns.
NAMESPACES = {
    "agent_ai": "AgentAi",
    "building_module": "BuildingModule",
    "capture_tool": "CaptureTool",
    "parkour_classes": "ParkourClasses",
    "parkour_movement": "ParkourMovement",
    "parkour_weapons": "ParkourWeapons",
    "weapon_crafting": "WeaponCrafting",
}

# Module folder -> other module folders it may reference.
# Mirror of the graph table in MODULES.md. Changing this map is a
# design decision: update MODULES.md and the module contract too.
ALLOWED = {
    "agent_ai": set(),
    "building_module": set(),
    "capture_tool": set(),
    "parkour_movement": set(),
    "parkour_weapons": {"parkour_movement"},
    "weapon_crafting": {"parkour_weapons"},  # WeaponFamiliarity only
    "parkour_classes": {"parkour_movement", "parkour_weapons", "agent_ai"},
}

ROOT = Path(__file__).resolve().parent.parent
ADDONS = ROOT / "addons"


def strip_comments_and_strings(line: str) -> str:
    """Best-effort: drop // comments and "..." string contents."""
    line = re.sub(r'"(?:\\.|[^"\\])*"', '""', line)
    return line.split("//", 1)[0]


def main() -> int:
    violations = []
    checked = 0
    for module, namespace in sorted(NAMESPACES.items()):
        module_dir = ADDONS / module
        if not module_dir.is_dir():
            violations.append(f"addons/{module}: folder missing (stale NAMESPACES entry?)")
            continue
        for path in sorted(module_dir.rglob("*.cs")):
            checked += 1
            text = path.read_text(encoding="utf-8", errors="ignore")
            # Block comments can span lines; blank them out first.
            text = re.sub(r"/\*.*?\*/", lambda m: "\n" * m.group(0).count("\n"),
                          text, flags=re.S)
            for lineno, raw in enumerate(text.splitlines(), 1):
                line = strip_comments_and_strings(raw)
                rel = path.relative_to(ROOT)
                for other, other_ns in NAMESPACES.items():
                    if other == module or other in ALLOWED[module]:
                        continue
                    if re.search(rf"\b{re.escape(other_ns)}\b", line):
                        violations.append(
                            f"{rel}:{lineno}: {module} references {other_ns} "
                            f"({other}) — not in allowed dependencies")
                if re.search(r"\bDemo[A-Z]\w*", line):
                    violations.append(
                        f"{rel}:{lineno}: {module} references demo code — "
                        f"addons must never depend on demo/")
    if violations:
        print(f"BOUNDARY CHECK FAILED: {len(violations)} violation(s)")
        for v in violations:
            print(" ", v)
        print("Fix the reference, or change the graph in MODULES.md + "
              "tools/check_boundaries.py + the module contract together.")
        return 1
    print(f"Boundary check passed: {checked} files in "
          f"{len(NAMESPACES)} modules, no forbidden references.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
