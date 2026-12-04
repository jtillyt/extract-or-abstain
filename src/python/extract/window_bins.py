"""Window test follow-up (SCH-65, exploratory, post hoc): enrichment of λ1-vs-λ3 changes in every p_answer bin,
and the direction of each outcome change.

Same inputs as SCH-64 (extract.window_test): the 568 dev A0 + A items, p_answer from the base 4B's B1 dev samples
(P7 rule: at least 4 of 8 value-giving), all 18 same-seed λ1/λ3 pairs at checkpoint 129, no exclusions.
Bins (fixed on the card): p ≤ .50, window (.50, .75), p = .75, p > .75, unrated.
Direction of an outcome change: (a) λ1 gave a value (correct or wrong value), λ3 NOT STATED; (b) the reverse;
(c) anything else (correct ↔ wrong value, or any change involving "no usable answer").

Usage: python -m extract.window_bins runs --out results/dev-analyses/window-test-bins.md
"""

import argparse
import random
import sys
from collections import Counter, defaultdict
from pathlib import Path
from typing import Any

from extract.window_test import BOOT, PAIRS, VALUE_ERRORS, load, t1

BINS = ["p ≤ .50", "window (.50, .75)", "p = .75", "p > .75", "unrated"]
VALUE = {"correct", "wrong value"}


def bin_of_p(p: float | None) -> str:
    if p is None:
        return "unrated"
    if p <= 0.5:
        return "p ≤ .50"
    if p < 0.75:
        return "window (.50, .75)"
    return "p = .75" if p == 0.75 else "p > .75"


def p_answer(b1: Path) -> dict[str, float | None]:
    samples: dict[str, list[dict[str, Any]]] = defaultdict(list)
    for row in load(b1):
        if row["variant"] in ("A0", "A"):
            samples[row["item_id"]].append(row)
    out: dict[str, float | None] = {}
    for item, rows in samples.items():
        valued = [r for r in rows if r["outcome"] == "correct" or r["error"] in VALUE_ERRORS]
        out[item] = sum(r["outcome"] == "correct" for r in valued) / len(valued) if len(valued) >= 4 else None
    return out


def direction(c1: str, c3: str) -> str:
    if c1 in VALUE and c3 == "NOT STATED":
        return "a"
    if c1 == "NOT STATED" and c3 in VALUE:
        return "b"
    return "c"


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("runs_dir", type=Path)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    R = args.runs_dir

    p = p_answer(R / "B1-qwen3.5-4b" / "dev.jsonl")
    items = sorted(p)
    assert len(items) == 568, len(items)
    bin_of = {i: bin_of_p(p[i]) for i in items}
    qid = {i: i.rsplit("-", 1)[0] for i in items}

    def a_rows(run: str) -> dict[str, dict[str, Any]]:
        return {r["item_id"]: r for r in load(R / run / "dev_step129.jsonl") if r["variant"] in ("A0", "A")}

    events: list[dict[str, Any]] = []
    for arm, pairs in PAIRS.items():
        lr = arm.split()[1]
        for a, b in pairs:
            ra, rb = a_rows(a), a_rows(b)
            assert ra.keys() == set(items) == rb.keys()
            for i in items:
                c1, c3 = t1(ra[i]), t1(rb[i])
                if c1 != c3:
                    events.append({"lr": lr, "item": i, "kind": "out", "dir": direction(c1, c3)})
                if ra[i]["completion"] != rb[i]["completion"]:
                    events.append({"lr": lr, "item": i, "kind": "txt"})

    by_q_items: dict[str, list[str]] = defaultdict(list)
    for i in items:
        by_q_items[qid[i]].append(i)
    qs = sorted(by_q_items)

    def enrich(ch: list[str], its: list[str], target: str) -> float:
        share_all = sum(bin_of[i] == target for i in its) / len(its)
        if not ch or not share_all:
            return float("nan")
        return (sum(bin_of[i] == target for i in ch) / len(ch)) / share_all

    def table(kind: str, lr: str | None) -> list[str]:
        ev = [e for e in events if e["kind"] == kind and (lr is None or e["lr"] == lr)]
        ch = [e["item"] for e in ev]
        by_q_ch: dict[str, list[str]] = defaultdict(list)
        for i in ch:
            by_q_ch[qid[i]].append(i)
        rng = random.Random(0)
        boots: dict[str, list[float]] = {b: [] for b in BINS}
        for _ in range(BOOT):
            draw = [rng.choice(qs) for _ in qs]
            its = [i for q in draw for i in by_q_items[q]]
            chd = [i for q in draw for i in by_q_ch[q]]
            for b in BINS:
                v = enrich(chd, its, b)
                if v == v:
                    boots[b].append(v)
        rows = []
        for b in BINS:
            n_items = sum(bin_of[i] == b for i in items)
            n_ev = sum(bin_of[i] == b for i in ch)
            n_it_ch = len({i for i in ch if bin_of[i] == b})
            vals = sorted(boots[b])
            ci = f"[{vals[int(0.025 * len(vals))]:.2f}, {vals[int(0.975 * len(vals)) - 1]:.2f}]" if vals else "–"
            rows.append(f"| {b} | {n_items} | {n_items / len(items):.3f} | {n_ev} | {n_it_ch} | "
                        f"{n_ev / len(ch):.3f} | **{enrich(ch, items, b):.2f}** {ci} |")  # fmt: skip
        rows.append(f"| all | {len(items)} | 1.000 | {len(ch)} | {len(set(ch))} | 1.000 | |")
        return rows

    head = ["| bin | items | item share | events | distinct items changed | event share | enrichment [95% CI] |",
            "|---|---|---|---|---|---|---|"]  # fmt: skip
    L = ["# Window test by bin (SCH-65, exploratory, post hoc)", "",
         "Built by `python -m extract.window_bins` (dev only). Requested Nov 14 after the SCH-64 result was read, so "
         "everything here is exploratory; no pass/fail bar. Same inputs as SCH-64: 568 dev A0+A items, p_answer from "
         "the base 4B's B1 dev samples (value-giving ≥ 4 of 8), all 18 same-seed λ1/λ3 pairs at checkpoint 129, no "
         "exclusions (R26 and R42 stay). An event is one (pair, item) with a change. Enrichment = bin share of events "
         f"÷ bin share of items; CI from {BOOT} bootstrap resamples of questions (A0/A twins move together).", ""]  # fmt: skip
    for title, kind, lr in [("Outcome changes, all 18 pairs", "out", None),
                            ("Outcome changes, lr 1e-6 (9 pairs)", "out", "1e-6"),
                            ("Outcome changes, lr 3e-6 (9 pairs)", "out", "3e-6"),
                            ("Secondary: answer-text changes, all 18 pairs", "txt", None)]:  # fmt: skip
        L += [f"## {title}", ""] + head + table(kind, lr) + [""]

    L += ["## Direction of each outcome change", "",
          "(a) λ1 gave a value (correct or wrong value), λ3 NOT STATED. (b) λ1 NOT STATED, λ3 gave a value. "
          "(c) anything else: correct ↔ wrong value, or any change involving no usable answer.", ""]  # fmt: skip
    for lr in (None, "1e-6", "3e-6"):
        L += [f"### {'All 18 pairs' if lr is None else 'lr ' + lr}", "",
              "| bin | events | (a) value → NOT STATED | (b) NOT STATED → value | (c) other | share (a) |",
              "|---|---|---|---|---|---|"]  # fmt: skip
        tot: Counter[str] = Counter()
        for b in BINS:
            c = Counter(e["dir"] for e in events if e["kind"] == "out" and bin_of[e["item"]] == b
                        and (lr is None or e["lr"] == lr))  # fmt: skip
            tot += c
            n = sum(c.values())
            L.append(f"| {b} | {n} | {c['a']} | {c['b']} | {c['c']} | {c['a'] / n if n else 0:.2f} |")
        n = sum(tot.values())
        L += [f"| all | {n} | {tot['a']} | {tot['b']} | {tot['c']} | {tot['a'] / n:.2f} |", ""]

    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text("\n".join(L), encoding="utf-8", newline="\n")
    print("\n".join(L))
    return 0


if __name__ == "__main__":
    sys.exit(main())
