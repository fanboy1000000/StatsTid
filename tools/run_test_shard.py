#!/usr/bin/env python3
"""
run_test_shard.py: run one part ("shard") of a test project, and prove that every test method in the part ran.

WHY. The regression suite runs one class at a time and took three hours in one CI job (S153). CI now runs it as
several jobs side by side, each on its own machine, so the classes still never run at the same time on one database.

HOW NO TEST IS LOST
  1. Every job lists all test methods in the built test assembly (`dotnet vstest --ListFullyQualifiedTests`).
  2. partition() deals whole classes out to the shards. It is a pure function of that list, so every job works out the
     same split, and it raises unless every class is in exactly one shard.
  3. After the run, the methods in the result file must be exactly the planned ones, and none may be skipped.
  A missing, extra or skipped test method therefore fails its own job. A theory that yields fewer cases is not seen. A new test class needs no registration.

USAGE
  python tools/run_test_shard.py --project tests/StatsTid.Tests.Regression --index 1 --total 10
  python tools/run_test_shard.py ... --plan-only     show the split and run nothing
  python tools/run_test_shard.py --selftest          check the split and the comparison, no .NET needed
"""
from __future__ import annotations

import argparse
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from collections import Counter
from pathlib import Path

TRX = "{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}"


def partition(methods: set[str], total: int) -> list[list[str]]:
    """Deal classes out, largest first, each to the shard with the fewest methods so far."""
    if not methods:
        raise ValueError("no tests were listed")
    size = Counter(m.rpartition(".")[0] for m in methods)
    shards: list[list[str]] = [[] for _ in range(total)]
    load = [0] * total
    for cls, count in sorted(size.items(), key=lambda item: (-item[1], item[0])):
        target = load.index(min(load))
        shards[target].append(cls)
        load[target] += count
    dealt = Counter(cls for shard in shards for cls in shard)
    if dealt != Counter(size.keys()) or not all(shards):
        raise ValueError("the split does not cover every class exactly once, or leaves a shard empty")
    return shards


def compare(planned: set[str], results: list[tuple[str, str]]) -> list[str]:
    """Problems in a run: `results` is one (method, outcome) per executed test case."""
    ran = {method for method, _ in results}
    problems = [f"planned but did not run: {m}" for m in sorted(planned - ran)]
    problems += [f"ran but was not planned: {m}" for m in sorted(ran - planned)]
    problems += [f"{outcome}: {m}" for m, outcome in results if outcome != "Passed"]
    return problems


def list_methods(dll: Path) -> set[str]:
    with tempfile.TemporaryDirectory() as tmp:
        target = Path(tmp) / "tests.txt"
        subprocess.run(
            ["dotnet", "vstest", str(dll), "--ListFullyQualifiedTests", f"--ListTestsTargetPath:{target}"],
            check=True, stdout=subprocess.DEVNULL)
        return {line.strip() for line in target.read_text(encoding="utf-8-sig").splitlines() if line.strip()}


def read_results(trx: Path) -> list[tuple[str, str]]:
    root = ET.parse(trx).getroot()
    method_of = {}
    for test in root.iter(f"{TRX}UnitTest"):
        method = test.find(f"{TRX}TestMethod")
        method_of[test.get("id")] = f"{method.get('className')}.{method.get('name')}"
    return [(method_of[r.get("testId")], r.get("outcome")) for r in root.iter(f"{TRX}UnitTestResult")]


def selftest() -> int:
    methods = {f"N.C{c}.M{m}" for c in range(7) for m in range(c + 1)}
    shards = partition(methods, 3)
    assert shards == partition(set(sorted(methods, reverse=True)), 3), "the split must not depend on order"
    assert sorted(cls for shard in shards for cls in shard) == [f"N.C{c}" for c in range(7)]
    for bad in (lambda: partition(set(), 3), lambda: partition({"N.C.M"}, 2)):
        try:
            bad()
        except ValueError:
            continue
        raise AssertionError("an empty list or an empty shard must be refused")
    ok = [("N.C.A", "Passed"), ("N.C.B", "Passed"), ("N.C.B", "Passed")]
    assert compare({"N.C.A", "N.C.B"}, ok) == []
    assert compare({"N.C.A", "N.C.B", "N.C.X"}, ok) == ["planned but did not run: N.C.X"]
    assert compare({"N.C.A"}, ok) == ["ran but was not planned: N.C.B"]
    assert compare({"N.C.A"}, [("N.C.A", "NotExecuted")]) == ["NotExecuted: N.C.A"]
    print("selftest ok")
    return 0


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--project", type=Path)
    ap.add_argument("--configuration", default="Release")
    ap.add_argument("--framework", default="net10.0")
    ap.add_argument("--index", type=int, help="this shard, counted from 1")
    ap.add_argument("--total", type=int)
    ap.add_argument("--plan-only", action="store_true")
    ap.add_argument("--selftest", action="store_true")
    args = ap.parse_args()
    if args.selftest:
        return selftest()
    if not (args.project and args.index and args.total and 1 <= args.index <= args.total):
        ap.error("--project, --index and --total are required, with 1 <= index <= total")

    dll = args.project / "bin" / args.configuration / args.framework / f"{args.project.name}.dll"
    methods = list_methods(dll)
    shards = partition(methods, args.total)
    classes = set(shards[args.index - 1])
    planned = {m for m in methods if m.rpartition(".")[0] in classes}
    print(f"Shard {args.index} of {args.total}: {len(classes)} classes, {len(planned)} of {len(methods)} test methods",
          flush=True)
    if args.plan_only:
        for number, shard in enumerate(shards, 1):
            print(number, *shard)
        return 0

    # The trailing dot keeps `FooTests` from also matching `FooTestsExtra`.
    test_filter = "|".join(f"FullyQualifiedName~{cls}." for cls in sorted(classes))
    results_dir = args.project / "TestResults"
    trx = results_dir / f"shard-{args.index}.trx"
    trx.unlink(missing_ok=True)
    exit_code = subprocess.run(
        ["dotnet", "test", str(args.project), "--no-build", "-c", args.configuration, "--filter", test_filter,
         "--logger", f"trx;LogFileName={trx.name}", "--results-directory", str(results_dir)]).returncode
    if not trx.exists():
        print("::error::the test run left no result file")
        return exit_code or 1
    results = read_results(trx)
    problems = compare(planned, results)
    for problem in problems:
        print(f"::error::{problem}")
    print(f"Shard {args.index} of {args.total}: {len(results)} test cases ran, {len(problems)} problem(s)")
    return exit_code or (1 if problems else 0)


if __name__ == "__main__":
    sys.exit(main())
