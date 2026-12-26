#!/usr/bin/env python3
"""Check PERF lines from tests/perf_test.tscn against tests/perf_budgets.json.

Usage: check_perf_budgets.py <perf.log> <perf_budgets.json>

Budgets are PROVISIONAL until ratified from profiling results on a known
machine. While "gate" is false in the JSON, violations are reported but the
exit code stays 0 (report-only). Set "gate": true to fail CI on violation.
A scenario with no budget entry is reported as unbudgeted, never silently
passed over. Missing PERF lines for budgeted scenarios are violations.
"""
import json
import re
import sys

FRAME = re.compile(
    r"^PERF (?P<name>.+?) \| avg (?P<avg>[\d.]+) ms \| median (?P<median>[\d.]+) ms \| "
    r"p95 (?P<p95>[\d.]+) ms \| max [\d.]+ ms \| alloc (?P<alloc>[\d.]+) KB/frame"
)
OP = re.compile(r"^PERF (?P<name>.+?) \| (?P<ms>[\d.]+) ms/op \| alloc (?P<alloc>[\d.]+) KB/op")


def main() -> int:
    if len(sys.argv) != 3:
        print(__doc__)
        return 2
    log_path, budgets_path = sys.argv[1], sys.argv[2]
    with open(budgets_path) as f:
        config = json.load(f)
    gate = bool(config.get("gate", False))
    report_only = set(config.get("report_only_keys", []))
    budgets = config.get("scenarios", {})

    seen = {}
    with open(log_path, errors="replace") as f:
        for line in f:
            line = line.strip()
            m = FRAME.match(line)
            if m:
                seen[re.sub(r" \(\d+ KB.*\)$", "", m["name"])] = {
                    "avg_ms": float(m["avg"]),
                    "median_ms": float(m["median"]),
                    "p95_ms": float(m["p95"]),
                    "alloc_kb_frame": float(m["alloc"]),
                }
                continue
            m = OP.match(line)
            if m:
                seen[re.sub(r" \(\d+ KB.*\)$", "", m["name"])] = {
                    "ms_op": float(m["ms"]),
                    "alloc_kb_op": float(m["alloc"]),
                }

    if not seen:
        print("FAIL no PERF lines found in log — harness did not run?")
        return 1

    violations = []
    for name, got in sorted(seen.items()):
        budget = budgets.get(name)
        if budget is None:
            print(f"unbudgeted  {name}: {got}")
            continue
        for key, limit in sorted(budget.items()):
            if key not in got:
                violations.append(f"{name}: budget {key}={limit} but not measured")
            elif got[key] > limit:
                msg = f"{name}: {key} {got[key]} > budget {limit}"
                if key in report_only:
                    print("OVER (report-only) " + msg)
                else:
                    violations.append(msg)
            else:
                print(f"ok          {name}: {key} {got[key]} <= {limit}")
    for name in sorted(budgets):
        if name not in seen:
            violations.append(f"{name}: budgeted but no PERF line (skipped or renamed?)")

    for v in violations:
        print(("FAIL " if gate else "OVER ") + v)
    mode = "gate" if gate else "report-only (provisional budgets, not ratified)"
    print(f"perf budgets [{mode}]: {len(seen)} scenarios measured, "
          f"{len(violations)} violation(s)")
    return 1 if (gate and violations) else 0


if __name__ == "__main__":
    sys.exit(main())
