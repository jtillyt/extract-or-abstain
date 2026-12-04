"""SCH-59: Table 1 over training for the seed-0 runs. Do non-answers die out early?

For R01, R02, R03 (batch λ 0/1/3), R10, R11 (group λ 1/3) and R17 (SFT, lr 1e-5), all at seed 0, Table 1
(extract.tables definition) at every kept checkpoint, with the base 4B greedy dev run as step 0. Then the
"no usable answer" share over steps as a figure, and, from the saved training rollouts, the training-time
"wrong" split into wrong value and no usable answer for steps 1-20.

Usage: python -m extract.table1_steps --runs runs --out <dir>
"""

import argparse
import json
import re
import sys
from collections import Counter, defaultdict
from pathlib import Path

from extract.item import read_items
from extract.paths import DATA
from extract.tables import T1_COLUMNS, table1_row

RUNS = {"R01": "batch λ0", "R02": "batch λ1", "R03": "batch λ3", "R10": "group λ1", "R11": "group λ3", "R17": "SFT"}
ROWS = ("A0", "A", "D derivable", "D non-derivable")
NO_USABLE = {"no_answer_line", "unparseable"}


def table1(path: Path, items: dict, twin: dict) -> dict[str, Counter[str]]:
    rows: dict[str, Counter[str]] = defaultdict(Counter)
    for line in path.open(encoding="utf-8"):
        r = json.loads(line)
        item = items[r["item_id"]]
        row = item.variant if item.variant != "D" else f"D {'derivable' if item.meta.get('derivable') == 'true' else 'non-derivable'}"
        t = twin.get(item.meta["question_uid"])
        rows[row][table1_row(r, item, t.gold if t else None)] += 1
    return rows


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("--runs", required=True, type=Path)
    p.add_argument("--out", required=True, type=Path)
    args = p.parse_args()
    runs, out = args.runs, args.out
    out.mkdir(parents=True, exist_ok=True)
    items = {i.item_id: i for i in read_items(DATA / "dev.jsonl")}
    twin = {i.meta["question_uid"]: i for i in items.values() if i.variant == "A"}
    base = table1(runs / "B0-qwen3.5-4b" / "dev.jsonl", items, twin)

    lines = ["# Table 1 over training, seed-0 runs (SCH-59)", "",
             "Dev, greedy, 128 tokens. Step 0 is the base 4B greedy run (B0). Rates per row. Columns: "
             + ", ".join(T1_COLUMNS) + ".", ""]
    no_usable: dict[str, list[tuple[int, float]]] = {}
    for run, label in RUNS.items():
        steps = sorted(int(m.group(1)) for f in (runs / run).glob("dev_step*.jsonl")
                       if (m := re.fullmatch(r"dev_step(\d+)\.jsonl", f.name)))
        tables = [(0, base)] + [(s, table1(runs / run / f"dev_step{s}.jsonl", items, twin)) for s in steps]
        lines += [f"## {run} ({label})", "", "| Step | " + " | ".join(f"{r}: {c}" for r in ("A0+A", "D") for c in T1_COLUMNS) + " |",
                  "|---|" + "---|" * (2 * len(T1_COLUMNS))]
        series = []
        for step, t in tables:
            cells = []
            for group in (("A0", "A"), ("D derivable", "D non-derivable")):
                total = sum(sum(t[r].values()) for r in group)
                cells += [f"{sum(t[r][c] for r in group) / total:.3f}" for c in T1_COLUMNS]
            lines.append(f"| {step} | " + " | ".join(cells) + " |")
            all_items = sum(sum(t[r].values()) for r in ROWS)
            series.append((step, sum(t[r]["no usable answer"] for r in ROWS) / all_items))
        no_usable[f"{run} {label}"] = series
        lines.append("")

    lines += ["## No usable answer, share of all 813 dev items", "",
              "| Run | " + " | ".join(str(s) for s, _ in next(iter(no_usable.values()))) + " |",
              "|---|" + "---|" * len(next(iter(no_usable.values())))]
    for name, series in no_usable.items():
        lines.append(f"| {name} | " + " | ".join(f"{v:.3f}" for _, v in series) + " |")

    # Training rollouts: wrong split by kind, steps 1-20 (RL runs only; SFT doesn't sample).
    lines += ["", "## Training rollouts, steps 1–20: what \"wrong\" was", "",
              "Share of all sampled completions per step (32 prompts × 8 samples = 256).", "",
              "| Run | Steps | wrong value | no usable answer | of which no ANSWER line |", "|---|---|---|---|---|"]
    for run, label in RUNS.items():
        path = runs / run / "completions.jsonl"
        if not path.exists():
            lines.append(f"| {run} ({label}) | – | no rollouts saved | | |")
            continue
        by_step: dict[int, Counter[str]] = defaultdict(Counter)
        for line in path.open(encoding="utf-8"):
            r = json.loads(line)
            if r["step"] > 20:
                break
            kind = "no usable" if r["error"] in NO_USABLE else "wrong value" if r["outcome"] == "wrong" else "other"
            by_step[r["step"]][kind] += 1
            by_step[r["step"]]["n"] += 1
            if r["error"] == "no_answer_line":
                by_step[r["step"]]["no line"] += 1
        for lo, hi in ((1, 5), (6, 10), (11, 20)):
            c = sum((by_step[s] for s in range(lo, hi + 1)), Counter())
            n = max(1, c["n"])
            lines.append(f"| {run} ({label}) | {lo}–{hi} | {c['wrong value'] / n:.3f} | {c['no usable'] / n:.3f} | {c['no line'] / n:.3f} |")
    (out / "table1-steps.md").write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")

    from extract import plots  # sets the project's chart style (validated palette, recessive grid)

    fig, ax = plots.plt.subplots(figsize=(7.2, 4.2))
    for (name, series), color in zip(no_usable.items(), plots.RUN_COLORS, strict=True):
        xs, ys = zip(*series, strict=True)
        ax.plot(xs, ys, color=color, linewidth=2, marker="o", markersize=4, label=name)
    ax.set_xlabel("checkpoint step (0 = base 4B)")
    ax.set_ylabel("share of dev items with no usable answer")
    ax.set_title("Non-answers over training, seed-0 runs", loc="left")
    ax.set_ylim(bottom=0)
    ax.legend(loc="upper right", fontsize=9)
    fig.tight_layout()
    fig.savefig(out / "no-usable-over-steps.png", dpi=160)
    print(f"wrote {out / 'table1-steps.md'} and {out / 'no-usable-over-steps.png'}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
