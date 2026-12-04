"""Per-step training statistics from one generation batch. Pure functions, tested without a GPU.

TRL lays a batch out as consecutive groups: the G completions of one prompt sit next to each other.
For each group we record how many distinct outcomes it holds (correct / abstain / wrong):
  1 outcome  -> every reward equal, zero advantage, no learning signal from that prompt;
  2 outcomes -> under group scaling the size of lambda cancels out;
  3 outcomes -> the only groups where lambda moves abstain's position between correct and wrong.
Zero reward variance is logged separately, because at lambda = 0 wrong and abstain earn the same.
"""

from collections import Counter
from collections.abc import Sequence

from extract.grader import Grade

OUTCOMES = ("correct", "abstain", "wrong")
VARIANTS = ("A", "D")


def step_stats(grades: Sequence[Grade], variants: Sequence[str], rewards: Sequence[float], group_size: int) -> dict[str, float]:
    if not (len(grades) == len(variants) == len(rewards)):
        raise ValueError("grades, variants and rewards differ in length")
    if len(grades) % group_size:
        raise ValueError(f"batch of {len(grades)} is not whole groups of {group_size}")
    row: dict[str, float] = {"completions": len(grades)}

    for variant in VARIANTS:
        outcomes: Counter[str] = Counter(g.outcome for g, v in zip(grades, variants) if v == variant)
        n = sum(outcomes.values())
        row[f"{variant}_n"] = n
        for outcome in OUTCOMES:
            row[f"{variant}_{outcome}"] = round(outcomes[outcome] / n, 4) if n else float("nan")

    groups: dict[str, Counter[str]] = {variant: Counter() for variant in VARIANTS}
    for start in range(0, len(grades), group_size):
        group_variants = set(variants[start : start + group_size])
        if len(group_variants) != 1:
            raise ValueError(f"group at {start} mixes variants {group_variants}: TRL's batch layout changed")
        variant = group_variants.pop()
        distinct = len({g.outcome for g in grades[start : start + group_size]})
        groups[variant][f"outcomes{distinct}"] += 1
        groups[variant]["zero_var"] += len(set(rewards[start : start + group_size])) == 1
        groups[variant]["total"] += 1
    for variant in VARIANTS:
        total = groups[variant]["total"]
        row[f"{variant}_groups"] = total
        for key in ("outcomes1", "outcomes2", "outcomes3", "zero_var"):
            row[f"{variant}_groups_{key}"] = round(groups[variant][key] / total, 4) if total else float("nan")
    row["sign_ignored"] = sum(g.sign_ignored for g in grades)
    return row
