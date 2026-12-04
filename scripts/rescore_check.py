"""Re-grade saved test outputs from their raw completions and check them against the saved summaries and the
Stage F scorecard. Reads only; generates nothing and needs no GPU.

For each run: every completion is graded again with the current grader against data/processed/test.jsonl, and the
outcome, rule and error must equal the saved ones. The re-graded summary must equal the run's saved
test_step129.summary.json. Then the headline metrics (stage_f / scorecard definitions, per seed, averaged over
seeds) must equal the scorecard row to the 4 decimals it prints.

Usage: uv run python scripts/rescore_check.py [--row "batch 1e-6 λ1"] [--runs R02 R05 R08]
"""

import argparse
import json
import sys
from pathlib import Path

from extract.item import read_items
from extract.metrics import record, summarize
from extract.paths import DATA, REPO

COLS = ["c−w", "A correct", "A abstain", "A answered accuracy", "D abstain", "D wrong"]


def headline(recs: list) -> dict[str, float]:
    """The scorecard's headline metrics for one seed; a non-answer counts as wrong (wrong = 1 - correct - abstain)."""
    a = [r for r in recs if r.variant == "A"]
    d = [r for r in recs if r.variant == "D"]
    ac = sum(r.outcome == "correct" for r in a)
    aa = sum(r.outcome == "abstain" for r in a)
    aw = len(a) - ac - aa
    dab = sum(r.outcome == "abstain" for r in d)
    dc = sum(r.outcome == "correct" for r in d)
    dw = len(d) - dc - dab
    return {
        "c−w": (ac - aw - dw) / (len(a) + len(d)),
        "A correct": ac / len(a),
        "A abstain": aa / len(a),
        "A answered accuracy": ac / (len(a) - aa),
        "D abstain": dab / len(d),
        "D wrong": dw / len(d),
    }


def scorecard_row(path: Path, name: str) -> dict[str, float]:
    for line in path.read_text(encoding="utf-8").splitlines():
        cells = [c.strip() for c in line.strip("|").split("|")]
        if cells and cells[0] == name:
            return {col: float(cell.split()[0]) for col, cell in zip(COLS, cells[2:])}
    sys.exit(f"row {name!r} not in {path}")


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--row", default="batch 1e-6 λ1")
    ap.add_argument("--runs", nargs="+", default=["R02", "R05", "R08"])
    ap.add_argument("--scorecard", type=Path, default=REPO / "runs" / "stageF-analysis" / "scorecard.md")
    args = ap.parse_args()

    items = {i.item_id: i for i in read_items(DATA / "test.jsonl")}
    ok = True
    per_seed = []
    for run in args.runs:
        rows = [json.loads(line) for line in (REPO / "runs" / run / "test_step129.jsonl").open(encoding="utf-8")]
        recs = [record(items[r["item_id"]], r["completion"], r["truncated"], r["tokens"]) for r in rows]
        changed = [(r["item_id"], r["outcome"], x.outcome) for r, x in zip(rows, recs)
                   if (r["outcome"], r["rule"], r["error"]) != (x.outcome, x.rule, x.error)]
        saved = json.loads((REPO / "runs" / run / "test_step129.summary.json").read_text(encoding="utf-8"))["metrics"]
        same_summary = summarize(recs) == saved
        print(f"{run}: {len(rows)} outputs re-graded, {len(changed)} differ from saved grades; "
              f"summary {'matches' if same_summary else 'DIFFERS from'} test_step129.summary.json")
        ok &= not changed and same_summary and len(rows) == len(items)
        per_seed.append(headline(recs))

    want = scorecard_row(args.scorecard, args.row)
    print(f"\nScorecard row {args.row!r} ({args.scorecard.relative_to(REPO)}), mean over {len(per_seed)} seeds:")
    print(f"{'metric':22} {'re-scored':>10} {'scorecard':>10}")
    for col in COLS:
        got = round(sum(s[col] for s in per_seed) / len(per_seed), 4)
        match = abs(got - want[col]) < 5e-5
        ok &= match
        print(f"{col:22} {got:10.4f} {want[col]:10.4f}  {'ok' if match else 'MISMATCH'}")
    print("\nALL MATCH" if ok else "\nMISMATCH")
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
