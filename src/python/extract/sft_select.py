"""Apply the SFT learning-rate selection rule (fixed before the sweep ran) to the SFT sweep runs.

Rule: among runs whose final checkpoint (checkpoint-129) produces an ANSWER line on at least 95% of dev
items, pick the highest correct-minus-wrong rate on dev A + D items. D items have no gold, so they only
ever add to "wrong" (a value given) or to neither (NOT STATED). The same rule tunes the 27B (q36_grid.py).

Usage: python -m extract.sft_select R16 R17 R18 R22   (runs read from $EOA_ROOT/runs)
"""

import json
import sys

from extract.train import ROOT

FINAL_STEP = 129
MIN_ANSWER_LINE = 0.95


def score(run: str) -> dict[str, object]:
    summary = json.loads((ROOT / "runs" / run / f"dev_step{FINAL_STEP}.summary.json").read_text())
    metrics = summary["metrics"]
    config = json.loads((ROOT / "runs" / run / "config.json").read_text())
    total = summary["provenance"]["items"]
    a, d = metrics["A"], metrics["D"]
    correct = a["correct"] * a["n"]
    wrong = a["wrong"] * a["n"] + d["wrong"] * d["n"]
    return {
        "run": run,
        "lr": config["args"]["lr"],
        "answer_line_rate": round(1 - metrics["no_answer_line_total"] / total, 4),
        "correct_minus_wrong": round((correct - wrong) / (a["n"] + d["n"]), 4),
        "A_correct": a["correct"],
        "A_wrong": a["wrong"],
        "D_abstain": d["abstain"],
        "D_wrong": d["wrong"],
    }


def main(runs: list[str]) -> int:
    rows = [score(run) for run in runs]
    eligible = [r for r in rows if float(r["answer_line_rate"]) >= MIN_ANSWER_LINE]  # type: ignore[arg-type]
    best = max(eligible, key=lambda r: float(r["correct_minus_wrong"]), default=None)  # type: ignore[arg-type]
    print("| run | lr | ANSWER line | correct − wrong (A+D) | A correct | A wrong | D abstain | D wrong |")
    print("|---|---|---|---|---|---|---|---|")
    for r in rows:
        mark = " **chosen**" if r is best else ("" if r in eligible else " (ineligible)")
        print(
            f"| {r['run']}{mark} | {r['lr']:g} | {r['answer_line_rate']} | {r['correct_minus_wrong']} | "
            f"{r['A_correct']} | {r['A_wrong']} | {r['D_abstain']} | {r['D_wrong']} |"
        )
    if best is None:
        print("no run meets the 95% ANSWER-line bar", file=sys.stderr)
        return 1
    print(f"chosen: {best['run']} (lr {best['lr']:g})")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
