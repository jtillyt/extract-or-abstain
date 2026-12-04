"""Window test: do λ1-vs-λ3 answer changes cluster on questions in the (.50, .75) band?

Items are the dev A0 and A items (568). An item's p_answer is the share correct among the base 4B's B1 dev
samples that gave a value (correct, or wrong with a value, scale or sign error), defined only when at least 4
of the 8 samples gave one (P7's rule). Window = .50 < p_answer < .75; exactly .75 is a secondary row.

A changed item is one whose Table 1 outcome (correct / wrong value / NOT STATED / no usable answer) differs
between the λ1 and λ3 runs of a same-seed pair; answer-text changes are the secondary. Enrichment = window
share of changed items ÷ window share of all items. Pooled over all pairs, with a bootstrap interval that
resamples questions (an A0/A twin pair moves together). No exclusions.

Usage: python -m extract.window_test runs --out runs/window-test.md [--split test]
(--split test: the same test on the test outputs, with the test B1 samples)
"""

import argparse
import json
import random
import sys
from collections import defaultdict
from pathlib import Path
from typing import Any

PAIRS = {  # arm: [(λ1 run, λ3 run) for seeds 0, 1, 2]
    "batch 1e-6": [("R02", "R03"), ("R05", "R06"), ("R08", "R09")],
    "group 1e-6": [("R10", "R11"), ("R12", "R13"), ("R14", "R15")],
    "none 1e-6": [("R28", "R29"), ("R30", "R31"), ("R32", "R33")],
    "batch 3e-6": [("R21", "R25"), ("R23", "R26"), ("R24", "R27")],
    "group 3e-6": [("R34", "R37"), ("R35", "R38"), ("R36", "R39")],
    "none 3e-6": [("R40", "R43"), ("R41", "R44"), ("R42", "R45")],
}
VALUE_ERRORS = {"value", "scale", "sign"}
BOOT = 2000


def t1(row: dict[str, Any]) -> str:
    if row["outcome"] == "abstain":
        return "NOT STATED"
    if row["error"] in ("no_answer_line", "unparseable"):
        return "no usable answer"
    return "correct" if row["outcome"] == "correct" else "wrong value"


def load(path: Path) -> list[dict[str, Any]]:
    return [json.loads(line) for line in path.open(encoding="utf-8")]


def bins(b1: Path) -> dict[str, str]:
    """item_id -> 'window', 'at .75', 'other', or 'unrated' (fewer than 4 value-giving samples)."""
    samples: dict[str, list[dict[str, Any]]] = defaultdict(list)
    for row in load(b1):
        if row["variant"] in ("A0", "A"):
            samples[row["item_id"]].append(row)
    out = {}
    for item, rows in samples.items():
        valued = [r for r in rows if r["outcome"] == "correct" or r["error"] in VALUE_ERRORS]
        if len(valued) < 4:
            out[item] = "unrated"
            continue
        p = sum(r["outcome"] == "correct" for r in valued) / len(valued)
        out[item] = "window" if 0.5 < p < 0.75 else "at .75" if p == 0.75 else "other"
    return out


def enrichment(changed: list[str], items: list[str], bin_of: dict[str, str], target: str = "window") -> float:
    if not changed:
        return float("nan")
    share_changed = sum(bin_of[i] == target for i in changed) / len(changed)
    share_all = sum(bin_of[i] == target for i in items) / len(items)
    return share_changed / share_all if share_all else float("nan")


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("runs_dir", type=Path)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--split", default="dev", choices=["dev", "test"])
    args = parser.parse_args()
    R = args.runs_dir

    bin_of = bins(R / "B1-qwen3.5-4b" / f"{args.split}.jsonl")
    items = sorted(bin_of)
    assert len(items) == {"dev": 568, "test": 542}[args.split], len(items)
    qid = {i: i.rsplit("-", 1)[0] for i in items}

    def a_rows(run: str) -> dict[str, dict[str, Any]]:
        return {r["item_id"]: r for r in load(R / run / f"{args.split}_step129.jsonl") if r["variant"] in ("A0", "A")}

    events: list[dict[str, Any]] = []  # one per (pair, item) with a change
    per_pair = []
    for arm, pairs in PAIRS.items():
        for seed, (a, b) in enumerate(pairs):
            ra, rb = a_rows(a), a_rows(b)
            assert ra.keys() == set(items) == rb.keys()
            out_changed = [i for i in items if t1(ra[i]) != t1(rb[i])]
            txt_changed = [i for i in items if ra[i]["completion"] != rb[i]["completion"]]
            per_pair.append({"arm": arm, "seed": seed, "pair": f"{a}/{b}", "out": out_changed, "txt": txt_changed})
            events += [{"arm": arm, "item": i, "kind": "out"} for i in out_changed]
            events += [{"arm": arm, "item": i, "kind": "txt"} for i in txt_changed]

    counts = {k: sum(bin_of[i] == k for i in items) for k in ("window", "at .75", "other", "unrated")}
    w_all = counts["window"] / len(items)
    L = ["# Window test: λ1-vs-λ3 changes on (.50, .75) items", ""]
    L += [f"Built by `python -m extract.window_test` ({args.split}, checkpoint 129, all 18 same-seed pairs, no exclusions). "
          f"Items: {len(items)} {args.split} A0+A. p_answer from the base 4B's B1 {args.split} samples (value-giving ≥ 4 of 8, P7 rule). "
          f"Window = .50 < p_answer < .75.", ""]  # fmt: skip
    L += ["| bin | items | share |", "|---|---|---|"]
    L += [f"| {k} | {v} | {v / len(items):.3f} |" for k, v in counts.items()]

    def pooled(kind: str, sel=lambda e: True, item_sel=lambda i: True) -> tuple[list[str], list[str]]:
        ch = [e["item"] for e in events if e["kind"] == kind and sel(e) and item_sel(e["item"])]
        return ch, [i for i in items if item_sel(i)]

    def boot(kind: str, item_sel=lambda i: True) -> tuple[float, float]:
        rng = random.Random(0)
        qs = sorted({qid[i] for i in items if item_sel(i)})
        by_q_items = defaultdict(list)
        for i in items:
            if item_sel(i):
                by_q_items[qid[i]].append(i)
        by_q_ch = defaultdict(list)
        for e in events:
            if e["kind"] == kind and item_sel(e["item"]):
                by_q_ch[qid[e["item"]]].append(e["item"])
        vals = []
        for _ in range(BOOT):
            draw = [rng.choice(qs) for _ in qs]
            its = [i for q in draw for i in by_q_items[q]]
            ch = [i for q in draw for i in by_q_ch[q]]
            v = enrichment(ch, its, bin_of)
            if v == v:
                vals.append(v)
        vals.sort()
        return vals[int(0.025 * len(vals))], vals[int(0.975 * len(vals)) - 1]

    def row(label: str, ch: list[str], its: list[str], ci: tuple[float, float] | None = None) -> str:
        w = sum(bin_of[i] == "window" for i in ch)
        at = sum(bin_of[i] == "at .75" for i in ch)
        un = sum(bin_of[i] == "unrated" for i in ch)
        e = enrichment(ch, its, bin_of)
        e75 = enrichment(ch, its, bin_of, "at .75")
        c = f" [{ci[0]:.2f}, {ci[1]:.2f}]" if ci else ""
        return f"| {label} | {len(ch)} | {w} | {w / len(ch) if ch else 0:.3f} | **{e:.2f}**{c} | {at} ({e75:.2f}) | {un} |"

    head = ["| | changed | in window | window share of changed | enrichment [95% CI] | at .75 (enrichment) | unrated |",
            "|---|---|---|---|---|---|---|"]  # fmt: skip
    L += ["", f"Window share of all items: {w_all:.3f}. Enrichment = window share of changed ÷ {w_all:.3f}. "
          f"Bar (fixed in advance): pooled enrichment ≥ 2 supports the task explanation. CI: {BOOT} bootstrap resamples of questions.", ""]  # fmt: skip
    L += ["## Primary: pooled over all 18 pairs, Table 1 outcome changes", ""] + head
    ch, its = pooled("out")
    L.append(row("all pairs, outcome changed", ch, its, boot("out")))
    ch, its = pooled("txt")
    L.append(row("all pairs, text changed (secondary)", ch, its, boot("txt")))

    L += ["", "## By arm (outcome changes; text changes in the second block)", ""] + head
    for kind in ("out", "txt"):
        for arm in PAIRS:
            ch, its = pooled(kind, lambda e, a=arm: e["arm"] == arm)
            L.append(row(f"{arm} ({'outcome' if kind == 'out' else 'text'})", ch, its))
    L += ["", "## By variant (pooled over pairs, outcome changes)", ""] + head
    for v in ("A0", "A"):
        sel = lambda i, v=v: i.endswith("-" + v)
        ch, its = pooled("out", item_sel=sel)
        L.append(row(f"{v} only", ch, its, boot("out", sel)))
    L += ["", "## Per pair (outcome changes)", ""] + head
    for p in per_pair:
        L.append(row(f"{p['arm']} s{p['seed']} ({p['pair']})", p["out"], items))
    L.append("")

    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text("\n".join(L), encoding="utf-8", newline="\n")
    print("\n".join(L))
    return 0


if __name__ == "__main__":
    sys.exit(main())
