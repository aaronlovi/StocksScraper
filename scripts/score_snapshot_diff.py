#!/usr/bin/env python3
"""Compare two score snapshots written by `--snapshot-scores --out <prefix>`.

Usage: score_snapshot_diff.py <a.csv> <b.csv> value|moat [--split financials|group]

Reports:
  - how many scores changed, with a histogram of the change;
  - entries and exits (with tickers) for the top three groups: value 14+, 15+, 16/16 on the
    shared core's 16 checks (13+, 14+, 15/15 when either file has only c01..c15), moat 11+, 12+, 13/13;
  - per-check flips (e.g. "c01 P>F 315");
  - companies present in only one file.

With --split financials the report is repeated for financials and for non-financials,
using the is_financial column of <b.csv> (a missing column or value counts as
non-financial). With --split group it is repeated per scorecard (Ordinary, Bank, Lender,
Insurer, Investment) from the scorecard column of <b.csv>; a row without one (a file from
before the core) counts as Financial or Ordinary by is_financial.

Standard library only.
"""

import csv
import sys
from collections import Counter

MOAT_CHECKS = 13
SPLITS = ("financials", "group")
MAX_TICKERS = 25


def load(path):
    with open(path, newline="") as f:
        return {row["company_id"]: row for row in csv.DictReader(f)}


def label(row):
    return row["ticker"] or f"#{row['company_id']}"


def ticker_list(rows):
    names = sorted(label(r) for r in rows)
    more = " ..." if len(names) > MAX_TICKERS else ""
    return " ".join(names[:MAX_TICKERS]) + more


def is_financial(row):
    return (row.get("is_financial") or "") == "1"


def value_check_count(a, b):
    """16 when both files carry c16 (the shared core's checks), else 15 (EDGAR's checks before it)."""
    both = all("c16" in next(iter(rows.values()), {}) for rows in (a, b))
    return 16 if both else 15


def group_of(row):
    return row.get("scorecard") or ("Financial" if is_financial(row) else "Ordinary")


def report(a, b, common, n, groups):
    deltas = Counter()
    for cid in common:
        d = int(b[cid]["score"]) - int(a[cid]["score"])
        if d:
            deltas[d] += 1
    changed = sum(deltas.values())
    hist = ", ".join(f"{d:+d} x{k}" for d, k in sorted(deltas.items()))
    print(f"{changed} of {len(common)} scores changed" + (f": {hist}" if hist else ""))

    for g in groups:
        before = sum(1 for cid in common if int(a[cid]["score"]) >= g)
        after = sum(1 for cid in common if int(b[cid]["score"]) >= g)
        entered = [b[cid] for cid in common if int(a[cid]["score"]) < g <= int(b[cid]["score"])]
        exited = [b[cid] for cid in common if int(b[cid]["score"]) < g <= int(a[cid]["score"])]
        name = f"{g}/{n}" if g == n else f"{g}+"
        line = f"  {name}: {before} -> {after}"
        if entered:
            line += f"  +{len(entered)} ({ticker_list(entered)})"
        if exited:
            line += f"  -{len(exited)} ({ticker_list(exited)})"
        print(line)

    flips = []
    for i in range(1, n + 1):
        col = f"c{i:02d}"
        counts = Counter((a[cid][col], b[cid][col]) for cid in common if a[cid][col] != b[cid][col])
        if counts:
            flips.append(f"{col} " + " ".join(f"{x}>{y} {k}" for (x, y), k in counts.most_common()))
    print("  flips: " + ("; ".join(flips) if flips else "none"))


def main(argv):
    split = None
    if len(argv) == 6 and argv[4] == "--split" and argv[5] in SPLITS:
        split = argv[5]
        argv = argv[:4]
    if len(argv) != 4 or argv[3] not in ("value", "moat"):
        print(__doc__.strip(), file=sys.stderr)
        return 2
    a, b = load(argv[1]), load(argv[2])
    n = value_check_count(a, b) if argv[3] == "value" else MOAT_CHECKS
    groups = [n - 2, n - 1, n]
    common = [cid for cid in a if cid in b]

    if split:
        print("== all ==")
    report(a, b, common, n, groups)
    if split == "financials":
        financial = [cid for cid in common if is_financial(b[cid])]
        other = [cid for cid in common if not is_financial(b[cid])]
        print("== financials ==")
        report(a, b, financial, n, groups)
        print("== non-financials ==")
        report(a, b, other, n, groups)
    elif split == "group":
        by_group = {}
        for cid in common:
            by_group.setdefault(group_of(b[cid]), []).append(cid)
        for name in sorted(by_group):
            print(f"== {name} ==")
            report(a, b, by_group[name], n, groups)

    only_a = [a[cid] for cid in a if cid not in b]
    only_b = [b[cid] for cid in b if cid not in a]
    if only_a:
        print(f"  only in {argv[1]}: {len(only_a)} ({ticker_list(only_a)})")
    if only_b:
        print(f"  only in {argv[2]}: {len(only_b)} ({ticker_list(only_b)})")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
