#!/usr/bin/env python3
"""Enforce 100% branch coverage on QuickApp.Core.Services.Shop.OrdersService."""

import glob
import sys
import xml.etree.ElementTree as ET


def main() -> int:
    pattern = sys.argv[1] if len(sys.argv) > 1 else "./TestResults/**/coverage.cobertura.xml"
    files = sorted(glob.glob(pattern, recursive=True))
    if not files:
        print(f"ERROR: No coverage files matched '{pattern}'", file=sys.stderr)
        return 1

    root = ET.parse(files[-1]).getroot()
    classes = [
        cls for cls in root.findall(".//class")
        if "QuickApp.Core.Services.Shop.OrdersService" in cls.attrib.get("name", "")
    ]
    if not classes:
        print("ERROR: OrdersService not found in coverage report.", file=sys.stderr)
        return 1

    uncovered = []
    for cls in classes:
        name = cls.attrib["name"]
        branch_rate = float(cls.attrib.get("branch-rate", "1"))
        line_rate = float(cls.attrib.get("line-rate", "1"))
        print(f"{name}: line-rate={line_rate:.2%}, branch-rate={branch_rate:.2%}")
        if branch_rate < 1.0:
            for line in cls.findall(".//line"):
                if line.attrib.get("branch") == "True":
                    cond = line.attrib.get("condition-coverage", "")
                    if not cond.startswith("100%"):
                        uncovered.append(f"{name} line {line.attrib['number']}: {cond}")

    if uncovered:
        print("ERROR: Uncovered branches in OrdersService:", file=sys.stderr)
        for item in uncovered:
            print(f"  - {item}", file=sys.stderr)
        return 1

    print("Coverage gate passed: 100% branch coverage on OrdersService.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
