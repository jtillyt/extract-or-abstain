"""Round report for runs/REPORT.md: dev results per checkpoint, group-type shares at the start, middle
and end of training, the sampler-vs-trainer gap, GPU-hours, and the Gate B checks. Short enough to read
on a phone.

Usage: python -m extract.report --baseline B0-qwen3.5-4b R01 R02 R03
"""

import argparse
import csv
import json
import statistics
import sys
from pathlib import Path
from typing import Any

from extract.train import ROOT


def load_summary(path: Path) -> dict[str, Any]:
    data: dict[str, Any] = json.loads(path.read_text())
    return data


def dev_points(run: Path) -> list[tuple[int, dict[str, Any]]]:
    points = []
    for path in run.glob("dev_step*.summary.json"):
        step = int(path.name.removeprefix("dev_step").split(".")[0])
        points.append((step, load_summary(path)["metrics"]))
    return sorted(points)


def fmt(x: Any) -> str:
    return "–" if x is None or x == "" else f"{float(x):.3f}"


def dev_row(name: str, m: dict[str, Any]) -> str:
    a, d, a0 = m["A"], m["D"], m["A0"]
    nd, dv = m["D_by_derivable"]["false"], m["D_by_derivable"]["true"]
    return (
        f"| {name} | {fmt(a['correct'])} | {fmt(a['abstain'])} | {fmt(a['answered_accuracy'])} | "
        f"{fmt(d['abstain'])} | {fmt(nd['abstain'])} | {fmt(dv['abstain'])} | {fmt(a0['correct'])} |"
    )


SEED_METRICS: list[tuple[str, Any]] = [
    ("A correct", lambda m: m["A"]["correct"]),
    ("A abstain", lambda m: m["A"]["abstain"]),
    ("A ans-acc", lambda m: m["A"]["answered_accuracy"]),
    ("D abstain", lambda m: m["D"]["abstain"]),
    ("D wrong", lambda m: m["D"]["wrong"]),
]


def mean_sd(values: list[float]) -> str:
    if len(values) < 2:
        return fmt(values[0]) if values else "–"
    return f"{statistics.fmean(values):.3f} ± {statistics.stdev(values):.3f}"


def seed_summary(finals: dict[str, dict[str, Any]], configs: dict[str, dict[str, Any]]) -> list[str]:
    """Final-checkpoint dev metrics as mean ± sample SD across seeds, and the paired λ3−λ1 gap per seed."""
    cells: dict[tuple[str, float], dict[int, dict[str, Any]]] = {}
    for name, metrics in finals.items():
        a = configs[name]["args"]
        cells.setdefault((a["scale"], float(a["lam"])), {})[int(a["seed"])] = metrics
    if all(len(seeds) < 2 for seeds in cells.values()):
        return []
    out = ["", "### Across seeds (dev, final checkpoint; mean ± sample SD)", ""]
    out += ["| Scale | λ | Seeds | " + " | ".join(n for n, _ in SEED_METRICS) + " |", "|---" * (3 + len(SEED_METRICS)) + "|"]
    for (scale, lam), seeds in sorted(cells.items()):
        vals = [mean_sd([get(m) for m in seeds.values()]) for _, get in SEED_METRICS]
        out.append(f"| {scale} | {lam:g} | {','.join(map(str, sorted(seeds)))} | " + " | ".join(vals) + " |")
    for scale in sorted({s for s, _ in cells}):
        one, three, zero = cells.get((scale, 1.0), {}), cells.get((scale, 3.0), {}), cells.get((scale, 0.0), {})
        paired = sorted(set(one) & set(three))
        if len(paired) >= 2:
            out += ["", f"**λ3 − λ1, {scale} scaling, paired by seed {paired}** (prediction 3 compares this with the seed spread):", ""]
            for label, get in SEED_METRICS:
                diffs = [get(three[s]) - get(one[s]) for s in paired]
                spread = max(statistics.stdev([get(m) for m in one.values()]), statistics.stdev([get(m) for m in three.values()]))
                same_sign = all(d > 0 for d in diffs) or all(d < 0 for d in diffs)
                out.append(
                    f"- {label}: per seed {', '.join(f'{d:+.3f}' for d in diffs)}; mean {statistics.fmean(diffs):+.3f}; "
                    f"larger seed SD {spread:.3f}; {'same sign every seed' if same_sign else 'sign varies'}"
                )
        if zero and one and three:
            dw = [statistics.fmean(c["D"]["wrong"] for c in cell.values()) for cell in (zero, one, three)]
            out.append(
                f"- Prediction 2 ({scale}): D wrong drops {dw[0] - dw[1]:.3f} from λ0→1 and {dw[1] - dw[2]:.3f} from λ1→3 (means across seeds)"
            )
    return out


def window_mean(rows: list[dict[str, str]], key: str, lo: int, hi: int) -> float | None:
    values = [float(r[key]) for r in rows[lo:hi] if r.get(key) not in (None, "", "nan")]
    return statistics.fmean(values) if values else None


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("runs", nargs="+")
    parser.add_argument("--baseline", default="B0-qwen3.5-4b")
    args = parser.parse_args()
    runs_dir = ROOT / "runs"
    out: list[str] = []

    base = load_summary(runs_dir / args.baseline / "dev.summary.json")["metrics"]
    header = "| Run | A correct | A abstain | A ans-acc | D abstain | D non-deriv | D deriv | A0 correct |"
    out += ["### Dev, final checkpoints", "", header, "|---|---|---|---|---|---|---|---|", dev_row("base 4B", base)]
    finals: dict[str, dict[str, Any]] = {}
    configs: dict[str, dict[str, Any]] = {}
    for name in args.runs:
        run = runs_dir / name
        configs[name] = json.loads((run / "config.json").read_text())
        points = dev_points(run)
        if points:
            step, metrics = points[-1]
            finals[name] = metrics
            lam = configs[name]["args"]["lam"]
            out.append(dev_row(f"{name} λ={lam:g} @{step}", metrics))

    out += seed_summary(finals, configs)

    out += ["", "### Dev trajectory (A correct / A abstain / D abstain)", ""]
    for name in args.runs:
        cells = [f"{s}: {fmt(m['A']['correct'])}/{fmt(m['A']['abstain'])}/{fmt(m['D']['abstain'])}" for s, m in dev_points(runs_dir / name)]
        out.append(f"- **{name}**: " + "; ".join(cells))

    out += ["", "### Group types (share of groups; start = steps 1–10, mid = middle 10, end = last 10)", ""]
    out += ["| Run | Variant | 1 outcome | 2 outcomes | 3 outcomes | zero reward var |", "|---|---|---|---|---|---|"]
    gaps: list[str] = []
    hours: list[str] = []
    for name in args.runs:
        run = runs_dir / name
        rows = list(csv.DictReader((run / "steps.csv").open()))
        n = len(rows)
        windows = {"start": (0, 10), "mid": (max(0, n // 2 - 5), n // 2 + 5), "end": (max(0, n - 10), n)}
        for variant in ("A", "D"):
            cells = []
            for key in ("outcomes1", "outcomes2", "outcomes3", "zero_var"):
                values = [window_mean(rows, f"{variant}_groups_{key}", lo, hi) for lo, hi in windows.values()]
                cells.append(" → ".join(fmt(v) for v in values))
            out.append(f"| {name} | {variant} | " + " | ".join(cells) + " |")
        gap_mean = window_mean(rows, "sampling/sampling_logp_difference/mean", 0, n)
        gap_max = max((float(r["sampling/sampling_logp_difference/max"]) for r in rows if r.get("sampling/sampling_logp_difference/max")), default=None)
        gaps.append(f"{name} mean {fmt(gap_mean)}, max {fmt(gap_max)}")
        train_s = float(rows[-1]["elapsed_s"]) if rows else 0.0
        eval_s = sum(load_summary(p)["provenance"]["generation_seconds"] for p in run.glob("dev_step*.summary.json"))
        median_step = statistics.median(float(r["step_s"]) for r in rows) if rows else 0.0
        hours.append(f"{name} {train_s / 3600:.1f} h train ({n} steps, median {median_step:.0f} s/step) + {eval_s / 60:.0f} min dev generation")

    out += ["", f"**Sampler vs trainer |Δ log p| per token:** {'; '.join(gaps)}", ""]
    out += [f"**GPU-hours:** {'; '.join(hours)}", ""]

    out += ["### Gate B", ""]
    lam_of = {name: configs[name]["args"]["lam"] for name in args.runs}
    zero = [n for n in args.runs if lam_of[n] == 0 and n in finals]
    three = [n for n in args.runs if lam_of[n] == 3 and n in finals]
    for name in zero:
        delta = finals[name]["A"]["correct"] - base["A"]["correct"]
        verdict = "pass" if delta > 0 else "FAIL"
        out.append(f"- {name} (λ=0) dev A correct {fmt(finals[name]['A']['correct'])} vs base {fmt(base['A']['correct'])} ({delta:+.3f}): {verdict}")
    for name in three:
        abstain = finals[name]["A"]["abstain"]
        out.append(f"- {name} (λ=3) dev A abstain {fmt(abstain)} (< 0.5 required): {'pass' if abstain < 0.5 else 'FAIL (collapse)'}")
    complete = [f"{n} {configs[n].get('steps_completed', '?')}/{configs[n]['max_steps']}" for n in args.runs]
    out.append(f"- Steps completed: {', '.join(complete)}")
    print("\n".join(out))
    return 0


if __name__ == "__main__":
    sys.exit(main())
