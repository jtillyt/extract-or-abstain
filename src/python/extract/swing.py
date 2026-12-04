"""Checkpoint-to-checkpoint swing in dev A abstain, per run and per arm (training stability).

Reads only the saved dev eval summaries (runs/<run>/dev_step<k>.summary.json); no weights.
Every run R01–R45 found under the runs folder is read; missing runs are listed as not on disk.

Per run: A abstain at each checkpoint (A0 and D abstain as secondary columns), the largest |Δ A abstain|
between consecutive checkpoints and where it happened, that Δ per training step (the last interval,
120→129, is 9 steps; the others are 20), |Δ| over 120→129 alone, and FLAG = 1 if the largest |Δ| > .10.
Per arm (scaling × lr × λ, SFT by lr): runs flagged, and the mean and max of the per-run max swing.

Usage: python -m extract.swing runs --out runs/swing-table.md
"""

import argparse
import json
import statistics
import sys
from pathlib import Path
from typing import Any

STEPS = [20, 40, 60, 80, 100, 120, 129]
FLAG_AT = 0.10
# batch 1e-6 R01–R09, group 1e-6 R10–R15, SFT R16–R20, batch 3e-6 R21/R23–R27 (R22: 1e-5),
# none 1e-6 R28–R33, group 3e-6 R34–R39, none 3e-6 R40–R45
RUNS = [f"R{i:02d}" for i in range(1, 46)]


def load_run(run_dir: Path) -> dict[str, Any]:
    config = json.loads((run_dir / "config.json").read_text())
    args = config["args"]
    if config.get("method") == "sft":
        arm, lam = f"SFT lr {float(args['lr']):g}".replace("e-0", "e-"), None
    else:
        arm, lam = f"{args['scale']} lr {float(args['lr']):g}".replace("e-0", "e-"), float(args["lam"])
    points = {}
    for step in STEPS:
        path = run_dir / f"dev_step{step}.summary.json"
        if path.exists():
            m = json.loads(path.read_text())["metrics"]
            points[step] = {"A": m["A"]["abstain"], "A0": m["A0"]["abstain"], "D": m["D"]["abstain"]}
    return {"run": run_dir.name, "arm": arm, "lam": lam, "seed": int(args["seed"]), "points": points}


def swings(points: dict[int, dict[str, float]]) -> dict[str, Any] | None:
    steps = [s for s in STEPS if s in points]
    if len(steps) < 2:
        return None
    deltas = [(abs(points[b]["A"] - points[a]["A"]), a, b) for a, b in zip(steps, steps[1:])]
    d, a, b = max(deltas)
    last = abs(points[129]["A"] - points[120]["A"]) if 120 in points and 129 in points else None
    return {"max": d, "interval": f"{a}→{b}", "per_step": d / (b - a), "last": last, "flag": int(d > FLAG_AT)}


def fmt(v: float | None, places: int = 3) -> str:
    return "–" if v is None else f"{v:.{places}f}"


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("runs_dir", type=Path)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()

    rows = []
    for name in RUNS:
        run_dir = args.runs_dir / name
        if not (run_dir / "config.json").exists():
            rows.append({"run": name, "missing": True})
            continue
        r = load_run(run_dir)
        r["swing"] = swings(r["points"])
        r["finished"] = 129 in r["points"]
        rows.append(r)

    out = ["# Dev A-abstain swing between checkpoints", ""]
    out += [f"Built by `python -m extract.swing` from the saved dev eval summaries (greedy, 128 tokens). "
            f"Δ = change in dev A abstain between consecutive checkpoints; per-step = Δ / steps in the interval "
            f"(120→129 is 9 steps, the others 20). FLAG = 1 if max |Δ| > {FLAG_AT:.2f}.", ""]  # fmt: skip
    out += ["## Per run: A abstain at each checkpoint, and swing", ""]
    out.append("| run | arm | λ | seed | " + " | ".join(f"@{s}" for s in STEPS)
               + " | max abs Δ | interval | per step | abs Δ 120→129 | FLAG |")  # fmt: skip
    out.append("|" + "---|" * (4 + len(STEPS) + 5))
    for r in rows:
        if r.get("missing"):
            out.append(f"| {r['run']} | – | – | – | " + " | ".join("–" for _ in STEPS) + " | not on disk | | | | |")
            continue
        s = r["swing"]
        lam = "–" if r["lam"] is None else f"{r['lam']:g}"
        cells = [fmt(r["points"].get(st, {}).get("A")) for st in STEPS]
        tail = (f"{fmt(s['max'])} | {s['interval']} | {fmt(s['per_step'], 4)} | {fmt(s['last'])} | {s['flag']}"
                if s else "– | – | – | – | –")  # fmt: skip
        if not r["finished"]:
            tail += " (unfinished: no dev evals yet)" if not r["points"] else " (unfinished)"
        out.append(f"| {r['run']} | {r['arm']} | {lam} | {r['seed']} | " + " | ".join(cells) + f" | {tail} |")

    out += ["", "## Per run, secondary: A0 abstain / D abstain at each checkpoint", ""]
    out.append("| run | arm | λ | seed | " + " | ".join(f"@{s}" for s in STEPS) + " |")
    out.append("|" + "---|" * (4 + len(STEPS)))
    for r in rows:
        if r.get("missing") or not r["points"]:
            continue
        lam = "–" if r["lam"] is None else f"{r['lam']:g}"
        cells = [f"{fmt(p['A0'])} / {fmt(p['D'])}" if (p := r["points"].get(st)) else "–" for st in STEPS]
        out.append(f"| {r['run']} | {r['arm']} | {lam} | {r['seed']} | " + " | ".join(cells) + " |")

    arms: dict[tuple[str, str], list[dict[str, Any]]] = {}
    for r in rows:
        if r.get("missing") or not r.get("swing"):
            continue
        lam = "–" if r["lam"] is None else f"{r['lam']:g}"
        arms.setdefault((r["arm"], lam), []).append(r)
    out += ["", "## Arm summary (scaling × lr × λ; per-run max abs Δ A abstain)", ""]
    out.append("| arm | λ | runs | flagged / runs | mean max abs Δ | max max abs Δ | runs (unfinished marked *) |")
    out.append("|---|---|---|---|---|---|---|")
    for (arm, lam), rs in arms.items():
        maxes = [r["swing"]["max"] for r in rs]
        names = ", ".join(r["run"] + ("" if r["finished"] else "*") for r in rs)
        out.append(f"| {arm} | {lam} | {len(rs)} | {sum(r['swing']['flag'] for r in rs)} / {len(rs)} | "
                   f"{fmt(statistics.fmean(maxes))} | {fmt(max(maxes))} | {names} |")  # fmt: skip
    all_rl = [r["swing"]["max"] for rs in arms.values() for r in rs if not r["arm"].startswith("SFT")]
    all_runs = [r["swing"]["max"] for rs in arms.values() for r in rs]
    out += ["", f"Noise-floor reference: median per-run max abs Δ A abstain = {fmt(statistics.median(all_rl))} "
            f"over the {len(all_rl)} RL runs, {fmt(statistics.median(all_runs))} over all {len(all_runs)} runs "
            "including SFT.", ""]  # fmt: skip
    unfinished = [r["run"] for r in rows if not r.get("missing") and not r["finished"]]
    if unfinished:
        out.append(f"Unfinished at build time (not in the summary unless some checkpoints exist): {', '.join(unfinished)}.")
        out.append("")

    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text("\n".join(out), encoding="utf-8", newline="\n")
    print("\n".join(out))
    return 0


if __name__ == "__main__":
    sys.exit(main())
