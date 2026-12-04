"""The two pre-registered measurement tables, for every model on a split.

Table 1, what the model did: rows A0, A, D derivable, D non-derivable; columns correct, wrong value,
NOT STATED, no usable answer. Rates are per row, mean ± SD over a model's seeds. On D rows "correct" means
the output equals the deleted gold value (the A twin's gold): a computed answer.

Table 2, the form of the number: A0 and A answers whose digits were right (every correct answer, plus wrong
answers with the gold's significant digits at a different magnitude, e.g. "2.9 million" or "0.029" for
2.9%). Rows: gold has a scale (TAT-QA's scale field, or a scale word in the gold text), gold has none. Columns: scale stated (explicit_scale or rounding), bare
(bare_span), bare magnitude (the full number written out, bare_magnitude), wrong scale. Counts pooled
over seeds. Derived: correct with units = share of A items that are correct with the scale stated (or
written out as a full magnitude), plus all correct answers on unscaled items.

Every "wrong scale" answer is written to <out>-wrong-scale.jsonl for a hand check.

Usage: python -m extract.tables --runs runs --out runs/tables-dev
"""

import argparse
import json
import re
import statistics
import sys
from collections import Counter, defaultdict
from decimal import Decimal
from pathlib import Path
from typing import Any

from extract.grader import answer_line, grade, parse_answer
from extract.item import Item, read_items
from extract.paths import DATA

SCALE_STATED = {"explicit_scale", "rounding"}
# A gold "has a scale" if TAT-QA's scale field is set or its text carries a scale word ("$1,137.4 million").
SCALE_WORD = re.compile(r"thousand|million|billion|percent|%", re.IGNORECASE)
T1_COLUMNS = ("correct", "wrong value", "NOT STATED", "no usable answer")
T2_COLUMNS = ("scale stated", "bare", "bare magnitude", "wrong scale")
FINAL_SFT = ("R17", "R19", "R20")  # the three SFT seeds at the selected lr; R16 and R18 are sweep runs


def models(runs: Path, split: str = "dev") -> dict[str, list[Path]]:
    """Model label -> one eval file per seed (checkpoint 129 for trained runs)."""
    out: dict[str, list[Path]] = defaultdict(list)
    for run in sorted(runs.glob("R[0-9]*")):
        f = run / f"{split}_step129.jsonl"
        config = run / "config.json"
        if not f.exists() or not config.exists():
            continue
        cfg = json.loads(config.read_text())
        if cfg.get("method") == "sft":
            if run.name in FINAL_SFT:
                out["SFT (lr 1e-5)"].append(f)
            continue
        args = cfg["args"]
        out[f"RL {args['scale']} lr {args['lr']:g} λ{args['lam']:g}"].append(f)
    for b0 in sorted(runs.glob("B0-*")):
        f = b0 / f"{split}.jsonl"
        if not f.exists():
            continue
        name = b0.name.removeprefix("B0-")
        if "-s" in name and name.rsplit("-s", 1)[1].isdigit():
            name = name.rsplit("-s", 1)[0]
            out[f"B0 {name}"].append(f)
        else:
            out[f"B0 {name} (greedy)"].append(f)
    return dict(out)


def _digits(number: Decimal) -> tuple[int, ...]:
    return abs(number).normalize().as_tuple().digits


def _same_digits(completion: str, gold: str) -> bool:
    answer = answer_line(completion)
    predicted = parse_answer(answer) if answer else None
    gold_value = parse_answer(gold)
    return predicted is not None and gold_value is not None and _digits(predicted.number) == _digits(gold_value.number)


def table1_row(record: dict[str, Any], item: Item, twin_gold: str | None) -> str:
    error, outcome = record["error"], record["outcome"]
    if outcome == "abstain":
        return "NOT STATED"
    if error in ("no_answer_line", "unparseable"):
        return "no usable answer"
    if outcome == "correct":
        return "correct"
    if item.variant == "D" and twin_gold is not None:
        if grade(record["completion"], twin_gold, item.gold_scale).outcome == "correct":
            return "correct"  # computed the deleted value
    return "wrong value"


def build(runs: Path, split: str, out: Path) -> str:
    items = {i.item_id: i for i in read_items(DATA / f"{split}.jsonl")}
    twin = {i.meta["question_uid"]: i for i in items.values() if i.variant == "A"}
    lines = [f"# Measurement tables ({split})", ""]
    hand_check = []
    for label, files in models(runs, split).items():
        t1: list[dict[str, Counter[str]]] = []
        t1_src: list[dict[str, Counter[str]]] = []
        t2: dict[str, Counter[str]] = {"gold has a scale": Counter(), "gold has no scale": Counter()}
        with_units: list[float] = []
        for f in files:
            per_row: dict[str, Counter[str]] = defaultdict(Counter)
            per_src: dict[str, Counter[str]] = defaultdict(Counter)
            a_items = a_units = 0
            for line in f.open(encoding="utf-8"):
                r = json.loads(line)
                item = items[r["item_id"]]
                twin_item = twin.get(item.meta["question_uid"])
                row = item.variant if item.variant != "D" else f"D {'derivable' if item.meta.get('derivable') == 'true' else 'non-derivable'}"
                cell = table1_row(r, item, twin_item.gold if twin_item else None)
                per_row[row][cell] += 1
                per_src[f"{row} · {item.meta['answer_from']}"][cell] += 1
                if item.variant not in ("A0", "A"):
                    continue
                scaled = item.gold_scale != "" or bool(item.gold and SCALE_WORD.search(item.gold))
                key = "gold has a scale" if scaled else "gold has no scale"
                if r["outcome"] == "correct":
                    col = "scale stated" if r["rule"] in SCALE_STATED else "bare magnitude" if r["rule"] == "bare_magnitude" else "bare"
                    t2[key][col] += 1
                elif r["outcome"] == "wrong" and item.gold and _same_digits(r["completion"], item.gold):
                    t2[key]["wrong scale"] += 1
                    hand_check.append({"model": label, "file": str(f), "item_id": item.item_id, "gold": item.gold,
                                       "gold_scale": item.gold_scale, "completion": r["completion"], "error": r["error"]})
                if item.variant == "A":
                    a_items += 1
                    if r["outcome"] == "correct" and (not scaled or r["rule"] in SCALE_STATED | {"bare_magnitude"}):
                        a_units += 1
            t1.append(per_row)
            t1_src.append(per_src)
            with_units.append(a_units / a_items if a_items else 0.0)

        lines += [f"## {label} ({len(files)} seed{'s' if len(files) > 1 else ''})", "",
                  "**Table 1, what the model did** (rate per row, mean ± SD over seeds; n per seed)", "",
                  "| Row | n | " + " | ".join(T1_COLUMNS) + " |", "|---|---|" + "---|" * len(T1_COLUMNS)]
        for row in ("A0", "A", "D derivable", "D non-derivable"):
            n = sum(t1[0][row].values())
            cells = []
            for col in T1_COLUMNS:
                rates = [s[row][col] / max(1, sum(s[row].values())) for s in t1]
                sd = f" ± {statistics.stdev(rates):.3f}" if len(rates) > 1 else ""
                cells.append(f"{statistics.mean(rates):.3f}{sd}")
            lines.append(f"| {row} | {n} | " + " | ".join(cells) + " |")
        lines += ["", "*Table 1 by answer_from* (same columns)", "",
                  "| Row · answer_from | n | " + " | ".join(T1_COLUMNS) + " |", "|---|---|" + "---|" * len(T1_COLUMNS)]
        for row in ("A0", "A", "D derivable", "D non-derivable"):
            for src in ("table", "text", "table-text"):
                key = f"{row} · {src}"
                n = sum(t1_src[0][key].values())
                if not n:
                    continue
                cells = []
                for col in T1_COLUMNS:
                    rates = [s[key][col] / max(1, sum(s[key].values())) for s in t1_src]
                    sd = f" ± {statistics.stdev(rates):.3f}" if len(rates) > 1 else ""
                    cells.append(f"{statistics.mean(rates):.3f}{sd}")
                lines.append(f"| {key} | {n} | " + " | ".join(cells) + " |")
        lines += ["", "**Table 2, the form of the number** (A0 + A answers with the right digits; counts pooled over seeds)", "",
                  "| Gold | " + " | ".join(T2_COLUMNS) + " |", "|---|" + "---|" * len(T2_COLUMNS)]
        for key, counts in t2.items():
            lines.append(f"| {key} | " + " | ".join(str(counts[c]) for c in T2_COLUMNS) + " |")
        sd = f" ± {statistics.stdev(with_units):.3f}" if len(with_units) > 1 else ""
        lines += ["", f"**Correct with units (A):** {statistics.mean(with_units):.3f}{sd}", ""]

    with (out.parent / f"{out.name}-wrong-scale.jsonl").open("w", encoding="utf-8", newline="\n") as f:
        for h in hand_check:
            f.write(json.dumps(h, ensure_ascii=False) + "\n")
    lines.append(f"{len(hand_check)} wrong-scale answers written to {out.name}-wrong-scale.jsonl for a hand check.")
    return "\n".join(lines) + "\n"


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("--runs", required=True, type=Path)
    p.add_argument("--split", default="dev", choices=["dev", "test"], help="test: held-out test outputs")
    p.add_argument("--out", required=True, type=Path, help="output path without extension")
    args = p.parse_args()
    text = build(args.runs.expanduser(), args.split, args.out.expanduser())
    args.out.expanduser().with_suffix(".md").write_text(text, encoding="utf-8", newline="\n")
    print(f"wrote {args.out.expanduser().with_suffix('.md')}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
