"""Mean |advantage| per training step, rebuilt offline from a run's logged rewards (SCH-62).

TRL forms advantages as reward - mean of its group of 8, then divides by the group std
(scale_rewards="group"), by one std over the whole batch of 256 ("batch"), or not at all ("none").
completions.jsonl logs every sampled completion's reward in order, 8 per prompt, 256 per step, so the
advantages can be recomputed exactly (TRL's eps 1e-4 included) without touching the trainer.

Usage: python -m extract.advantage runs/R02 runs/R28 ...
"""

import argparse
import json
import statistics
import sys
from collections import defaultdict
from pathlib import Path

GROUP = 8
EPS = 1e-4


def step_advantages(rewards: list[float], scale: str) -> list[float]:
    """Advantages for one step's rewards, in logged order (consecutive groups of GROUP)."""
    if len(rewards) % GROUP:
        raise ValueError(f"{len(rewards)} rewards is not a multiple of {GROUP}")
    batch_std = statistics.stdev(rewards) if len(rewards) > 1 else 0.0
    out = []
    for i in range(0, len(rewards), GROUP):
        group = rewards[i : i + GROUP]
        mean = statistics.fmean(group)
        if scale == "group":
            div = statistics.stdev(group) + EPS
        elif scale == "batch":
            div = batch_std + EPS
        elif scale == "none":
            div = 1.0
        else:
            raise ValueError(f"unknown scale {scale}")
        out.extend((r - mean) / div for r in group)
    return out


def mean_abs_by_step(run: Path) -> tuple[str, dict[int, float]]:
    scale = json.loads((run / "config.json").read_text())["args"]["scale"]
    rewards: dict[int, list[float]] = defaultdict(list)
    for line in (run / "completions.jsonl").open(encoding="utf-8"):
        row = json.loads(line)
        rewards[row["step"]].append(row["reward"])
    return scale, {s: statistics.fmean(abs(a) for a in step_advantages(r, scale)) for s, r in sorted(rewards.items())}


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("runs", type=Path, nargs="+")
    args = parser.parse_args()
    print("| run | scale | λ | mean |adv| (all steps) | steps 1–20 | steps 110–129 |")
    print("|---|---|---|---|---|---|")
    for run in args.runs:
        scale, by_step = mean_abs_by_step(run)
        lam = json.loads((run / "config.json").read_text())["args"]["lam"]
        vals = list(by_step.values())
        print(f"| {run.name} | {scale} | {float(lam):g} | {statistics.fmean(vals):.4f} | "
              f"{statistics.fmean(vals[:20]):.4f} | {statistics.fmean(vals[-20:]):.4f} |")  # fmt: skip
    return 0


if __name__ == "__main__":
    sys.exit(main())
