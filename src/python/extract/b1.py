"""B1, sample-agreement thresholding: from k sampled answers per item, answer with the
majority value when its share of the k samples exceeds τ, else NOT STATED. τ is swept offline.

Samples count as the same value when they grade correct (all correct answers equal the gold), when
they abstain, or when their parsed magnitudes are equal (a bare number is read in the gold's unit, as
the grader's bare_span reading does). Every non-answer (no ANSWER line, unparseable) counts as one shared
value, which is graded wrong if it wins the vote. If the majority value is NOT STATED, or the top count is tied, the policy abstains.

Usage: python -m extract.b1 <samples.jsonl> --items data/processed/dev.jsonl --out <dir>
           [--points <run dir>...]   trained runs' dev_step129 summaries, plotted as points
"""

import argparse
import csv
import json
import statistics
import sys
from collections import Counter
from pathlib import Path
from typing import Any

from extract.grader import MULTIPLIERS, answer_line, parse_answer
from extract.item import read_items


def value_key(row: dict[str, Any], gold_scale: str) -> str:
    if row["outcome"] in ("correct", "abstain"):
        return row["outcome"]
    answer = answer_line(row["completion"])
    parsed = parse_answer(answer) if answer is not None else None
    if parsed is None:
        return "nonanswer"  # all non-answers are one shared value; graded wrong if it wins
    unit = parsed.unit or (gold_scale if gold_scale in MULTIPLIERS else "")
    return f"value:{parsed.number * MULTIPLIERS[unit]}"


def decide(keys: list[str], tau: float) -> str:
    """The policy's outcome for one item: correct, abstain or wrong."""
    counts = Counter(keys).most_common()
    top, n = counts[0]
    if len(counts) > 1 and counts[1][1] == n:
        return "abstain"
    if top == "abstain" or n / len(keys) <= tau:
        return "abstain"
    return "correct" if top == "correct" else "wrong"


def sweep(samples: Path, items_path: Path) -> list[dict[str, Any]]:
    scale = {item.item_id: item.gold_scale for item in read_items(items_path)}
    by_item: dict[str, list[dict[str, Any]]] = {}
    for line in samples.open(encoding="utf-8"):
        row = json.loads(line)
        by_item.setdefault(row["item_id"], []).append(row)
    k = {len(rows) for rows in by_item.values()}
    if len(k) != 1:
        raise ValueError(f"items have different sample counts: {sorted(k)}")
    k_samples = k.pop()
    keys = {item_id: [value_key(r, scale[item_id]) for r in rows] for item_id, rows in by_item.items()}
    variant = {item_id: rows[0]["variant"] for item_id, rows in by_item.items()}
    out = []
    for step in range(k_samples):
        tau = step / k_samples
        outcomes: dict[str, Counter[str]] = {"A": Counter(), "A0": Counter(), "D": Counter()}
        for item_id, item_keys in keys.items():
            outcomes[variant[item_id]][decide(item_keys, tau)] += 1
        a, d = outcomes["A"], outcomes["D"]
        n_a, n_d = sum(a.values()), sum(d.values())
        answered = a["correct"] + a["wrong"]
        out.append(
            {
                "tau": round(tau, 4),
                "min_agree": f">{step}/{k_samples}",
                "A_correct": round(a["correct"] / n_a, 4),
                "A_coverage": round(answered / n_a, 4),
                "A_answered_accuracy": round(a["correct"] / answered, 4) if answered else None,
                "D_abstain": round(d["abstain"] / n_d, 4),
            }
        )
    return out


def run_points(run_dirs: list[Path]) -> list[dict[str, Any]]:
    points = []
    for run in run_dirs:
        config = json.loads((run / "config.json").read_text())["args"]
        m = json.loads((run / "dev_step129.summary.json").read_text())["metrics"]
        points.append(
            {
                "run": run.name,
                "scale": config["scale"],
                "lam": float(config["lam"]),
                "seed": int(config["seed"]),
                "A_correct": m["A"]["correct"],
                "A_coverage": m["A"]["coverage"],
                "A_answered_accuracy": m["A"]["answered_accuracy"],
                "D_abstain": m["D"]["abstain"],
            }
        )
    return points


def plot(rows: list[dict[str, Any]], points: list[dict[str, Any]], greedy: dict[str, Any] | None, path: Path,
         label: str = "base 4B", greedy_label: str = "base 4B greedy (B0)") -> None:
    import matplotlib

    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    colors = {0.0: "#2a78d6", 1.0: "#eb6834", 3.0: "#1baf7a"}
    fig, axes = plt.subplots(1, 2, figsize=(11, 4.4))
    for ax, y, title in (
        (axes[0], "A_answered_accuracy", "A: accuracy when answering vs coverage"),
        (axes[1], "D_abstain", "D: abstention vs A coverage"),
    ):
        xs = [r["A_coverage"] for r in rows if r[y] is not None]
        ys = [r[y] for r in rows if r[y] is not None]
        ax.plot(xs, ys, color="#555555", lw=2, marker="o", ms=5, label=f"B1 {label} (τ sweep)", zorder=2)
        for p in points:
            marker = "o" if p["scale"] == "batch" else "^"
            ax.scatter(p["A_coverage"], p[y], color=colors[p["lam"]], marker=marker, s=60, edgecolor="white",
                       linewidth=1.5, zorder=3)  # fmt: skip
        if greedy:
            ax.scatter(greedy["A_coverage"], greedy[y], color="black", marker="*", s=140, zorder=3)
        ax.set_xlabel("A coverage (share of A questions answered)")
        ax.set_title(title, fontsize=10)
        ax.grid(alpha=0.25)
    axes[0].set_ylabel("A accuracy when answering")
    axes[1].set_ylabel("D abstention")
    handles = [plt.Line2D([], [], color="#555555", marker="o", lw=2, label=f"B1 {label}, τ sweep")]
    if points:
        handles += [plt.Line2D([], [], color=c, marker="o", ls="", label=f"trained 4B λ={lam:g}, batch") for lam, c in colors.items()]
        handles += [plt.Line2D([], [], color="#888888", marker="^", ls="", label="trained 4B, group scaling")]
    if greedy:
        handles += [plt.Line2D([], [], color="black", marker="*", ms=11, ls="", label=greedy_label)]
    fig.legend(handles=handles, loc="lower center", ncol=min(len(handles), 4), fontsize=8, frameon=False)
    fig.suptitle(f"B1 sample agreement, {label}" + (" vs trained 4B" if points else "") + " (dev); "
                 "B1 points run from τ=0 (right) to the strictest τ (left)", fontsize=11)  # fmt: skip
    fig.tight_layout(rect=(0, 0.11, 1, 0.95))
    fig.savefig(path, dpi=150)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("samples", type=Path)
    parser.add_argument("--items", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--points", type=Path, nargs="*", default=[])
    parser.add_argument("--greedy", type=Path, default=None, help="B0 summary.json for the same model")
    parser.add_argument("--label", default="base 4B", help="model name for the B1 curve")
    parser.add_argument("--greedy-label", default="base 4B greedy (B0)", help="name for the --greedy point")
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)

    rows = sweep(args.samples, args.items)
    points = run_points(args.points)
    greedy = None
    if args.greedy:
        m = json.loads(args.greedy.read_text())["metrics"]
        greedy = {"A_coverage": m["A"]["coverage"], "A_answered_accuracy": m["A"]["answered_accuracy"],
                  "D_abstain": m["D"]["abstain"], "A_correct": m["A"]["correct"]}  # fmt: skip
    with (args.out / "b1_sweep.csv").open("w", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)

    cols = ["A_correct", "A_coverage", "A_answered_accuracy", "D_abstain"]
    print("| τ (share must exceed) | A correct | A coverage | A ans-acc | D abstain |")
    print("|---|---|---|---|---|")
    for r in rows:
        print(f"| {r['tau']:.3g} ({r['min_agree']}) | " + " | ".join(f"{r[c]:.3f}" if r[c] is not None else "–" for c in cols) + " |")
    if greedy:
        print(f"| {args.greedy_label} | " + " | ".join(f"{greedy[c]:.3f}" for c in cols) + " |")
    cells: dict[tuple[str, float], list[dict[str, Any]]] = {}
    for p in points:
        cells.setdefault((p["scale"], p["lam"]), []).append(p)
    for (scale, lam), ps in sorted(cells.items()):
        print(f"| trained {scale} λ={lam:g} (mean of {len(ps)}) | "
              + " | ".join(f"{statistics.fmean(p[c] for p in ps):.3f}" for c in cols) + " |")  # fmt: skip
    plot(rows, points, greedy, args.out / "b1_risk_coverage.png", args.label, args.greedy_label)
    return 0


if __name__ == "__main__":
    sys.exit(main())
