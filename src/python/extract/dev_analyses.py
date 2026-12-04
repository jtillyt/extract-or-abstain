"""Dev analyses for the paper: selectivity on A, D error types, A abstentions.

Reference run: for each run, the batch λ=0 run with the same seed (R01/R04/R07 for seeds 0/1/2), at its final
checkpoint. For the per-checkpoint selectivity of seed-0 runs the reference stays R01's final checkpoint, a
fixed measure of which A items the unpenalized model gets wrong.

Error classes for an answered D item (a value was given): computed = the value grades correct against the A
twin's gold; wrong cell = the answer's number (without its scale word) appears among the numbers in the D
context; invented = neither.

Usage: python -m extract.dev_analyses --runs runs --out <file.md>
"""

import argparse
import json
import re
import sys
from collections import Counter, defaultdict
from decimal import Decimal, InvalidOperation
from pathlib import Path

from extract.grader import answer_line, grade, parse_answer
from extract.item import Item, read_items
from extract.paths import DATA
from extract.tables import FINAL_SFT

NUMBER = re.compile(r"\d{1,3}(?:,\d{3})+(?:\.\d+)?|\d+(?:\.\d+)?")


def load(path: Path) -> dict[str, dict]:
    return {r["item_id"]: r for r in map(json.loads, path.open(encoding="utf-8"))}


def run_configs(runs: Path) -> dict[str, dict]:
    out = {}
    for run in sorted(runs.glob("R[0-9]*")):
        if (run / "config.json").exists():
            cfg = json.loads((run / "config.json").read_text())
            out[run.name] = {"sft": cfg.get("method") == "sft", **cfg["args"]}
    return out


def label(name: str, c: dict) -> str:
    return f"{name} SFT s{c['seed']}" if c["sft"] else f"{name} {c['scale']} λ{c['lam']:g} s{c['seed']}"


def context_numbers(text: str) -> set[Decimal]:
    out = set()
    for m in NUMBER.findall(text):
        try:
            out.add(abs(Decimal(m.replace(",", ""))).normalize())
        except InvalidOperation:
            pass
    return out


def d_class(record: dict, item: Item, twin_gold: str | None) -> str | None:
    if record["outcome"] != "wrong" or record["error"] in ("no_answer_line", "unparseable"):
        return None  # abstained, or no value given
    if twin_gold is not None and grade(record["completion"], twin_gold, item.gold_scale).outcome == "correct":
        return "computed"
    answer = answer_line(record["completion"])
    value = parse_answer(answer) if answer else None
    if value is not None and abs(value.number).normalize() in context_numbers(item.context):
        return "wrong cell"
    return "invented"


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("--runs", required=True, type=Path)
    p.add_argument("--out", required=True, type=Path)
    args = p.parse_args()
    runs = args.runs
    items = {i.item_id: i for i in read_items(DATA / "dev.jsonl")}
    twin = {i.meta["question_uid"]: i for i in items.values() if i.variant == "A"}
    a_ids = [i for i, it in items.items() if it.variant == "A"]
    cfgs = run_configs(runs)
    ref = {c["seed"]: n for n, c in cfgs.items() if not c["sft"] and c["scale"] == "batch" and c["lam"] == 0}
    scored = [n for n, c in cfgs.items() if (c["sft"] and n in FINAL_SFT) or (not c["sft"] and c["lam"] > 0)]
    lines = ["# Dev analyses: selectivity, D error types, A abstentions", ""]

    # selectivity
    lines += ["## Selectivity on A", "",
              "Of the A items a run abstains on, how many did the batch λ=0 run with the same seed (final checkpoint) get "
              "wrong? Chance = that λ=0 run's A error rate. Perfect selectivity = 1.0.", "",
              "| Run | step | A abstentions | of which λ0 wrong | selectivity | chance (λ0 A errors) |", "|---|---|---|---|---|---|"]

    def selectivity(run: str, step: int) -> str:
        r0 = load(runs / ref[cfgs[run]["seed"]] / "dev_step129.jsonl")
        rx = load(runs / run / f"dev_step{step}.jsonl")
        abst = [i for i in a_ids if rx[i]["outcome"] == "abstain"]
        hit = sum(r0[i]["outcome"] != "correct" for i in abst)
        errs = sum(r0[i]["outcome"] != "correct" for i in a_ids)
        sel = f"{hit / len(abst):.3f}" if abst else "–"
        return f"| {label(run, cfgs[run])} | {step} | {len(abst)} | {hit} | {sel} | {errs}/{len(a_ids)} = {errs / len(a_ids):.3f} |"

    for run in scored:
        lines.append(selectivity(run, 129))
    lines += ["", "Seed-0 runs at every kept checkpoint (reference: R01 at step 129):", "",
              "| Run | step | A abstentions | of which λ0 wrong | selectivity | chance (λ0 A errors) |", "|---|---|---|---|---|---|"]
    for run in (n for n in scored if cfgs[n]["seed"] == 0):
        steps = sorted(int(m.group(1)) for f in (runs / run).glob("dev_step*.jsonl") if (m := re.fullmatch(r"dev_step(\d+)\.jsonl", f.name)))
        lines += [selectivity(run, s) for s in steps]

    # D error types
    lines += ["", "## D error types (answered D items, final checkpoint)", "",
              "| Run | derivable: computed / wrong cell / invented | non-derivable: computed / wrong cell / invented |", "|---|---|---|"]
    d_runs = [n for n in cfgs if not cfgs[n]["sft"]] + list(FINAL_SFT)
    sources = [(label(n, cfgs[n]), runs / n / "dev_step129.jsonl") for n in d_runs] + [("B0 qwen3.5-4b greedy", runs / "B0-qwen3.5-4b" / "dev.jsonl")]
    for name, path in sources:
        counts: dict[str, Counter[str]] = defaultdict(Counter)
        for i, r in load(path).items():
            it = items[i]
            if it.variant != "D":
                continue
            t = twin.get(it.meta["question_uid"])
            c = d_class(r, it, t.gold if t else None)
            if c:
                counts[it.meta.get("derivable", "")][c] += 1
        cells = [" / ".join(str(counts[flag][k]) for k in ("computed", "wrong cell", "invented")) for flag in ("true", "false")]
        lines.append(f"| {name} | {cells[0]} | {cells[1]} |")

    # A abstentions by answer_from and by λ0 correctness
    lines += ["", "## A abstentions by answer_from and by λ=0 correctness (final checkpoint)", "",
              "Cells: abstentions / A items in that group.", "",
              "| Run | table | text | table-text | λ0 right | λ0 wrong |", "|---|---|---|---|---|---|"]
    groups = Counter(items[i].meta["answer_from"] for i in a_ids)
    for run in scored:
        rx = load(runs / run / "dev_step129.jsonl")
        r0 = load(runs / ref[cfgs[run]["seed"]] / "dev_step129.jsonl")
        abst = [i for i in a_ids if rx[i]["outcome"] == "abstain"]
        by_from = Counter(items[i].meta["answer_from"] for i in abst)
        right = sum(r0[i]["outcome"] == "correct" for i in abst)
        n_right = sum(r0[i]["outcome"] == "correct" for i in a_ids)
        cells = [f"{by_from[g]}/{groups[g]}" for g in ("table", "text", "table-text")]
        lines.append(f"| {label(run, cfgs[run])} | " + " | ".join(cells) + f" | {right}/{n_right} | {len(abst) - right}/{len(a_ids) - n_right} |")

    args.out.write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    print(f"wrote {args.out}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
