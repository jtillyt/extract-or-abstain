"""The training reward: +1 correct, 0 NOT STATED, -lambda for everything else (a wrong value, scale or
sign, an answer on a D item, an unparseable answer, or no ANSWER line). Grading is extract.grader's,
the same one evaluation uses, so training and evaluation can never disagree about an outcome.
"""

from collections.abc import Callable, Mapping, Sequence
from typing import Any

from extract.grader import Grade, grade

CORRECT = "correct"
ABSTAIN = "abstain"

RewardFn = Callable[..., list[float]]
# Called with every completion's grade, in batch order, plus the other columns TRL passed (variant,
# item_id, ...). train.py uses it to log outcomes per step without the reward knowing about logging.
GradeSink = Callable[[list[Grade], Mapping[str, Any]], None]


def reward(grade: Grade, lam: float) -> float:
    """+1 correct, 0 NOT STATED, -lam for everything else."""
    # safety catch
    if lam < 0:
        raise ValueError("lam must be non-negative")

    if grade.outcome == CORRECT:
        return 1.0
    elif grade.outcome == ABSTAIN:
        return 0.0

    return -float(lam)


def trl_reward_fn(lam: float, on_grades: GradeSink | None = None) -> RewardFn:
    """Returns the function TRL calls once per batch of 256 completions."""
    if lam < 0:
        raise ValueError("lam must be non-negative")

    def abstention_reward(
        completions: Sequence[list[dict[str, str]]],
        gold: Sequence[str | None],
        gold_scale: Sequence[str],
        **kwargs: Any,  # prompts, completion_ids, trainer_state, other columns
    ) -> list[float]:
        grades = [
            grade(completion[0]["content"], g, scale)
            for completion, g, scale in zip(completions, gold, gold_scale, strict=True)
        ]
        if on_grades is not None:
            on_grades(grades, {"completions": completions, **kwargs})
        return [reward(result, lam) for result in grades]

    return abstention_reward
