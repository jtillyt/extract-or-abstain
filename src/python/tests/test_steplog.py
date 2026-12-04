import math

import pytest

from extract.grader import Grade
from extract.reward import reward
from extract.steplog import step_stats

C, X, W = Grade("correct", rule="bare_span"), Grade("abstain"), Grade("wrong", error="value")


def stats(grades: list[Grade], variants: list[str], lam: float = 1.0, size: int = 4) -> dict[str, float]:
    return step_stats(grades, variants, [reward(g, lam) for g in grades], size)


def test_rates_and_group_types_split_by_variant() -> None:
    grades = [C, C, C, C] + [C, X, W, W] + [X, X, W, W]
    row = stats(grades, ["A"] * 8 + ["D"] * 4)
    assert row["A_n"] == 8 and row["A_correct"] == 0.625 and row["A_wrong"] == 0.25
    assert row["A_groups_outcomes1"] == 0.5 and row["A_groups_outcomes3"] == 0.5
    assert row["A_groups_zero_var"] == 0.5
    assert row["D_groups_outcomes2"] == 1.0 and row["D_wrong"] == 0.5


def test_lambda_zero_makes_abstain_and_wrong_groups_zero_variance() -> None:
    row = stats([X, X, W, W], ["D"] * 4, lam=0.0)
    assert row["D_groups_outcomes2"] == 1.0 and row["D_groups_zero_var"] == 1.0
    assert math.isnan(row["A_correct"])


def test_mixed_variant_group_is_an_error() -> None:
    with pytest.raises(ValueError, match="mixes variants"):
        stats([C, C, X, X], ["A", "A", "D", "D"])


def test_partial_group_is_an_error() -> None:
    with pytest.raises(ValueError, match="whole groups"):
        stats([C, C, C], ["A"] * 3)
