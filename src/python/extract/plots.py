"""Figures for a round of runs, from the runs' logs.

Layout (one folder per round; copy the round's run folders from runs/ into data/):
    results/<round>/data/<run>/{steps.csv, trainer_log.jsonl, config.json, dev_step<k>.summary.json}
    results/<round>/data/B0-<model>/dev.summary.json
    results/<round>/plots/*.png, dev_curves.csv   <- written here

Usage (CPU only; matplotlib is in the analysis group):
    python -m extract.plots results/round1 [--baseline B0-qwen3.5-4b]
"""

from __future__ import annotations

import argparse
import csv
import json
from pathlib import Path
from typing import Any

import matplotlib

matplotlib.use("Agg")
import matplotlib.pyplot as plt  # noqa: E402

# Categorical slots 1-3 (validated: CVD dE >= 9.2, normal >= 27.6). Aqua is under 3:1 on white,
# so every line is also direct-labeled and a legend is always present.
RUN_COLORS = ["#2a78d6", "#eb6834", "#1baf7a", "#eda100", "#e87ba4", "#008300"]
BASE_COLOR = "#8a8a85"
OUTCOME_RAMP = ["#b7d3f6", "#5598e7", "#184f95"]  # 1, 2, 3 distinct outcomes (ordinal)
INK, MUTED, GRID = "#1f1f1e", "#6b6b66", "#e6e6e2"
SMOOTH = 7

plt.rcParams.update({
    "figure.dpi": 150, "savefig.dpi": 150, "font.size": 9, "axes.titlesize": 10,
    "axes.edgecolor": MUTED, "axes.labelcolor": INK, "xtick.color": MUTED, "ytick.color": MUTED,
    "axes.grid": True, "grid.color": GRID, "grid.linewidth": 0.8,
    "axes.spines.top": False, "axes.spines.right": False, "lines.linewidth": 2,
    "legend.frameon": False, "figure.facecolor": "white", "axes.facecolor": "white",
})


class Run:
    def __init__(self, path: Path, color: str) -> None:
        self.name = path.name
        self.color = color
        cfg = json.loads((path / "config.json").read_text())["args"]
        self.lam, self.scale, self.seed = cfg["lam"], cfg["scale"], cfg["seed"]
        self.label = f"{self.name} λ={self.lam:g}" + ("" if self.scale == "batch" else f" {self.scale}")
        with (path / "steps.csv").open() as f:
            self.steps = list(csv.DictReader(f))
        self.dev = sorted(
            (int(p.name.removeprefix("dev_step").split(".")[0]), json.loads(p.read_text())["metrics"])
            for p in path.glob("dev_step*.summary.json")
        )

    def series(self, key: str) -> tuple[list[int], list[float]]:
        xs, ys = [], []
        for row in self.steps:
            if row.get(key, "") != "":
                xs.append(int(row["step"]))
                ys.append(float(row[key]))
        return xs, ys


def smooth(ys: list[float], k: int = SMOOTH) -> list[float]:
    """Trailing mean, so a point never uses steps after it."""
    out = []
    for i in range(len(ys)):
        w = ys[max(0, i - k + 1): i + 1]
        out.append(sum(w) / len(w))
    return out


def end_label(ax: Any, x: float, y: float, text: str, color: str) -> None:
    """Mark a line's last point; the text is placed later by spread_labels so labels never overlap."""
    ax.plot([x], [y], "o", color=color, markersize=4)
    ax.__dict__.setdefault("_end_labels", []).append((x, y, text))


def spread_labels(fig: Any, min_gap_pt: float = 9.0) -> None:
    """Write each axis's end labels, pushing them apart vertically by at least min_gap_pt."""
    fig.canvas.draw()
    for ax in fig.axes:
        items = ax.__dict__.pop("_end_labels", [])
        if not items:
            continue
        to_pt = 72 / fig.dpi
        disp = sorted(((ax.transData.transform((x, y))[1] * to_pt, x, y, t) for x, y, t in items))
        placed: list[float] = []
        for ypt, *_ in disp:
            placed.append(max(ypt, placed[-1] + min_gap_pt) if placed else ypt)
        shift = max(0.0, (sum(placed) - sum(d[0] for d in disp)) / len(placed))
        for (ypt, x, y, t), yp in zip(disp, placed):
            ax.annotate(t, (x, y), xytext=(5, yp - shift - ypt), textcoords="offset points",
                        va="center", fontsize=7.5, color=INK)


def finish(fig: Any, out: Path, title: str, note: str = "") -> None:
    spread_labels(fig)
    fig.suptitle(title, x=0.01, ha="left", fontsize=11, color=INK)
    if note:
        fig.text(0.01, 0.005, note, fontsize=7.5, color=MUTED, ha="left", va="bottom")
    fig.tight_layout(rect=(0, 0.03 if note else 0, 1, 0.97))
    fig.savefig(out, bbox_inches="tight")
    plt.close(fig)
    print(f"wrote {out}")


def overlay(runs: list[Run], panels: list[tuple[str, str]], out: Path, title: str, note: str,
            raw: bool = True, cols: int = 2) -> None:
    rows = -(-len(panels) // cols)
    fig, axes = plt.subplots(rows, cols, figsize=(4.2 * cols, 2.8 * rows), squeeze=False, sharex=True)
    for ax, (key, name) in zip(axes.flat, panels):
        for r in runs:
            xs, ys = r.series(key)
            if not xs:
                continue
            if raw:
                ax.plot(xs, ys, color=r.color, linewidth=0.8, alpha=0.25)
            sm = smooth(ys)
            ax.plot(xs, sm, color=r.color, label=r.label)
            end_label(ax, xs[-1], sm[-1], r.name, r.color)
        ax.set_title(name, loc="left")
        ax.margins(x=0.08)
    for ax in axes.flat[len(panels):]:
        ax.set_visible(False)
    for ax in axes[-1]:
        ax.set_xlabel("training step (129 = one epoch)")
    axes.flat[0].legend(loc="best", fontsize=7.5)
    finish(fig, out, title, note)


def dev_curves(runs: list[Run], base: dict[str, Any] | None, out_dir: Path) -> None:
    panels = [
        (lambda m: m["A"]["correct"], "A correct"),
        (lambda m: m["A"]["abstain"], "A abstain"),
        (lambda m: m["A"]["answered_accuracy"], "A accuracy when answering"),
        (lambda m: m["D"]["abstain"], "D abstain (higher is better)"),
        (lambda m: m["D_by_derivable"]["false"]["abstain"], "D abstain, not derivable"),
        (lambda m: m["D_by_derivable"]["true"]["abstain"], "D abstain, derivable"),
    ]
    fig, axes = plt.subplots(2, 3, figsize=(12, 5.6), squeeze=False, sharex=True)
    for ax, (get, name) in zip(axes.flat, panels):
        if base is not None:
            ax.axhline(get(base), color=BASE_COLOR, linewidth=1.2, linestyle="--", label="base 4B")
        for r in runs:
            xs = ([0] if base is not None else []) + [s for s, _ in r.dev]
            ys = ([get(base)] if base is not None else []) + [get(m) for _, m in r.dev]
            ax.plot(xs, ys, color=r.color, marker="o", markersize=4, label=r.label)
            end_label(ax, xs[-1], ys[-1], r.name, r.color)
        ax.set_title(name, loc="left")
        ax.margins(x=0.1)
    for ax in axes[-1]:
        ax.set_xlabel("checkpoint step (0 = base model)")
    axes.flat[0].legend(loc="best", fontsize=7.5)
    finish(fig, out_dir / "dev_curves.png", "Dev set, greedy, per checkpoint",
           "Dashed gray: base model. Derivable = the gold can be built from other same-column values.")

    with (out_dir / "dev_curves.csv").open("w", newline="") as f:
        w = csv.writer(f)
        w.writerow(["run", "lam", "scale", "seed", "step"] + [n for _, n in panels])
        if base is not None:
            w.writerow(["base", "", "", "", 0] + [get(base) for get, _ in panels])
        for r in runs:
            for s, m in r.dev:
                w.writerow([r.name, r.lam, r.scale, r.seed, s] + [get(m) for get, _ in panels])
    print(f"wrote {out_dir / 'dev_curves.csv'}")


def group_types(runs: list[Run], out: Path) -> None:
    fig, axes = plt.subplots(2, len(runs), figsize=(3.6 * len(runs), 5.2), squeeze=False, sharex=True, sharey=True)
    for col, r in enumerate(runs):
        for row, v in enumerate(["A", "D"]):
            ax = axes[row][col]
            xs, _ = r.series(f"{v}_groups_outcomes1")
            layers = [smooth(r.series(f"{v}_groups_outcomes{k}")[1]) for k in (1, 2, 3)]
            ax.stackplot(xs, layers, colors=OUTCOME_RAMP, edgecolor="white", linewidth=0.5,
                         labels=["1 outcome (no signal)", "2 outcomes", "3 outcomes (λ matters)"])
            ax.set_ylim(0, 1)
            ax.set_title(f"{r.label}: {v} groups", loc="left")
            ax.grid(False)
    for ax in axes[-1]:
        ax.set_xlabel("training step")
    for ax in axes[:, 0]:
        ax.set_ylabel("fraction of groups")
    axes[0][0].legend(loc="lower left", fontsize=7)
    finish(fig, out, "Distinct outcomes among the 8 samples of each group",
           "A group with one outcome has zero advantage and contributes no gradient. "
           f"Trailing {SMOOTH}-step mean.")


def baselines(data: Path, out: Path) -> None:
    names, a_cor, d_abs = [], [], []
    for p in sorted(data.glob("B0-*/dev.summary.json"), key=lambda p: _size(p.parent.name)):
        m = json.loads(p.read_text())["metrics"]
        names.append(p.parent.name.removeprefix("B0-"))
        a_cor.append(m["A"]["correct"])
        d_abs.append(m["D"]["abstain"])
    if not names:
        return
    fig, ax = plt.subplots(figsize=(7, 3.4))
    w = 0.38
    xs = range(len(names))
    for off, vals, color, label in [(-w / 2 - 0.01, a_cor, RUN_COLORS[0], "A correct"),
                                    (w / 2 + 0.01, d_abs, RUN_COLORS[1], "D abstain")]:
        bars = ax.bar([x + off for x in xs], vals, width=w, color=color, label=label)
        for b, v in zip(bars, vals):
            ax.annotate(f"{v:.2f}", (b.get_x() + b.get_width() / 2, v), xytext=(0, 2),
                        textcoords="offset points", ha="center", fontsize=7, color=INK)
    ax.set_xticks(list(xs), names)
    ax.set_ylim(0, 1.05)
    ax.grid(axis="x", visible=False)
    ax.legend(loc="upper left", ncols=2, fontsize=8)
    finish(fig, out, "B0 baselines on dev (no training)", "27B FP8 loses points to missing ANSWER lines and truncation.")


def seeds_figure(runs: list[Run], base: dict[str, Any] | None, out: Path) -> None:
    """Final-checkpoint dev metrics: one dot per seed at each λ, a bar at the mean."""
    lams = sorted({r.lam for r in runs})
    seeds = sorted({r.seed for r in runs})
    panels = [
        (lambda m: m["A"]["correct"], "A correct"),
        (lambda m: m["A"]["abstain"], "A abstain"),
        (lambda m: m["A"]["answered_accuracy"], "A accuracy when answering"),
        (lambda m: m["D"]["abstain"], "D abstain (higher is better)"),
    ]
    fig, axes = plt.subplots(1, 4, figsize=(13, 3.4), squeeze=False)
    for ax, (get, name) in zip(axes[0], panels):
        if base is not None:
            ax.axhline(get(base), color=BASE_COLOR, linewidth=1.2, linestyle="--", label="base 4B")
        for xi, lam in enumerate(lams):
            vals = []
            for si, seed in enumerate(seeds):
                r = next((r for r in runs if r.lam == lam and r.seed == seed and r.dev), None)
                if r is None:
                    continue
                v = get(r.dev[-1][1])
                vals.append(v)
                ax.plot(xi + (si - (len(seeds) - 1) / 2) * 0.12, v, "o", color=RUN_COLORS[si], markersize=6,
                        markeredgecolor="white", markeredgewidth=1, label=f"seed {seed}" if xi == 0 else None)
            if vals:
                m = sum(vals) / len(vals)
                ax.plot([xi - 0.25, xi + 0.25], [m, m], color=INK, linewidth=2)
                ax.annotate(f"{m:.3f}", (xi + 0.27, m), va="center", fontsize=7.5, color=INK)
        ax.set_xticks(range(len(lams)), [f"λ={l:g}" for l in lams])
        ax.set_xlim(-0.5, len(lams) - 0.2)
        ax.set_title(name, loc="left")
        ax.grid(axis="x", visible=False)
    axes[0][0].legend(loc="best", fontsize=7.5)
    scales = "/".join(sorted({r.scale for r in runs}))
    finish(fig, out, f"Final checkpoint on dev, by λ and seed ({scales} reward scaling)",
           "Dots: one run per seed. Black bar and number: mean across seeds. Dashed gray: base model.")


def _size(name: str) -> float:
    for part in name.split("-"):
        if part.endswith("b") and part[:-1].replace(".", "").isdigit():
            return float(part[:-1])
    return 0.0


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("round_dir", type=Path)
    p.add_argument("--baseline", default="B0-qwen3.5-4b")
    p.add_argument("--seeds-only", action="store_true", help="only the across-seed figure (many runs)")
    args = p.parse_args()
    data = args.round_dir / "data"
    out = args.round_dir / "plots"
    out.mkdir(parents=True, exist_ok=True)

    paths = sorted(d for d in data.iterdir() if (d / "steps.csv").exists())
    runs = [Run(d, RUN_COLORS[i % len(RUN_COLORS)]) for i, d in enumerate(paths)]
    base_path = data / args.baseline / "dev.summary.json"
    base = json.loads(base_path.read_text())["metrics"] if base_path.exists() else None
    if len({r.seed for r in runs}) > 1:
        seeds_figure(runs, base, out / "seeds_dev.png")
    if args.seeds_only:
        return 0
    smooth_note = f"Thick: trailing {SMOOTH}-step mean. Faint: per step (32 prompts x 8 samples)."

    overlay(runs, [("reward", "mean reward (scale depends on λ)"), ("reward_std", "reward std"),
                   ("loss", "loss (DAPO, β=0: not a convergence signal)"), ("grad_norm", "grad norm")],
            out / "train_reward_loss.png", "Training reward and loss", smooth_note)
    overlay(runs, [("A_correct", "A correct"), ("A_abstain", "A abstain"),
                   ("A_wrong", "A wrong"), ("D_abstain", "D abstain")],
            out / "train_outcomes.png", "Training-sample outcomes (temperature 1.0)", smooth_note)
    overlay(runs, [("entropy", "token entropy"), ("completions/mean_length", "mean completion tokens"),
                   ("completions/clipped_ratio", "hit the 32-token cap"),
                   ("sampling/sampling_logp_difference/mean", "vLLM vs trainer log-prob gap"),
                   ("sampling/importance_sampling_ratio/mean", "IS ratio, mean"),
                   ("step_s", "seconds per step")],
            out / "train_health.png", "Training health checks", smooth_note, cols=3)
    group_types(runs, out / "group_types.png")
    dev_curves(runs, base, out)
    baselines(data, out / "baselines_dev.png")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
