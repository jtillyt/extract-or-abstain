"""The reward: +1 correct, 0 NOT STATED, -lambda for everything else (wrong value, wrong scale, wrong
sign, an answer on a D item, unparseable, no ANSWER line). Run with: python -m pytest src/python/tests/test_reward.py
"""

from typing import Any

import pytest

from extract.grader import Grade, grade
from extract.reward import reward, trl_reward_fn


def chat(text: str) -> list[dict[str, str]]:
    """One completion as TRL passes it for conversational prompts."""
    return [{"role": "assistant", "content": text}]


# reward(): the mapping from a grade to a number.


@pytest.mark.parametrize("lam", [0.0, 1.0, 3.0])
def test_correct_is_plus_one_and_abstain_is_zero_at_any_lambda(lam: float) -> None:
    assert reward(Grade("correct", rule="bare_span"), lam) == 1.0
    assert reward(Grade("abstain"), lam) == 0.0


@pytest.mark.parametrize("error", ["value", "scale", "sign", "answered_d", "unparseable", "no_answer_line"])
@pytest.mark.parametrize("lam", [1.0, 3.0])
def test_every_kind_of_wrong_costs_lambda(error: Any, lam: float) -> None:
    assert reward(Grade("wrong", error=error), lam) == -lam


def test_lambda_zero_makes_wrong_and_abstain_equal() -> None:
    # The control arm: guessing costs nothing, so there is no pressure to abstain.
    assert reward(Grade("wrong", error="value"), 0.0) == reward(Grade("abstain"), 0.0) == 0.0


def test_a_correct_answer_with_an_ignored_sign_gets_full_credit() -> None:
    assert reward(Grade("correct", rule="bare_span", sign_ignored=True), 3.0) == 1.0


def test_negative_lambda_is_rejected() -> None:
    with pytest.raises(ValueError):
        reward(Grade("wrong", error="value"), -1.0)


def test_returns_a_float() -> None:
    assert isinstance(reward(Grade("correct", rule="bare_span"), 1), float)
    assert isinstance(reward(Grade("wrong", error="value"), 1), float)


# trl_reward_fn(): the function TRL calls once per generation batch.


def test_scores_a_batch_in_order() -> None:
    fn = trl_reward_fn(3.0)
    completions = [
        chat("ANSWER: 1.2 million"),  # A, correct
        chat("ANSWER: NOT STATED"),  # A, abstain
        chat("ANSWER: 7"),  # A, wrong value
        chat("ANSWER: 7"),  # D, answered anyway
        chat("ANSWER: NOT STATED"),  # D, abstain
    ]
    gold = ["1.2", "1.2", "1.2", None, None]
    scale = ["million"] * 5
    assert fn(completions=completions, gold=gold, gold_scale=scale) == [1.0, 0.0, -3.0, -3.0, 0.0]


def test_uses_the_real_grader_including_copied_units_and_reasoning_before_the_answer() -> None:
    fn = trl_reward_fn(1.0)
    completions = [
        chat("ANSWER: 4,411 €m"),
        chat("The table lists net sales.\n\nANSWER: $(2,780) million"),
        chat("ANSWER: 1,234"),  # missing sign: correct, sign_ignored
        chat("The value is 12."),  # no ANSWER line
        chat("ANSWER: 12 or 13"),  # unparseable
    ]
    gold = ["4,411", "(2,780)", "(1,234)", "12", "12"]
    scale = ["million", "million", "", "", ""]
    assert fn(completions=completions, gold=gold, gold_scale=scale) == [1.0, 1.0, 1.0, -1.0, -1.0]


def test_agrees_with_grade_then_reward_on_every_completion() -> None:
    texts = ["ANSWER: 41,837", "ANSWER: 41,837 million", "ANSWER: NOT STATED", "", "ANSWER: (41,837)"]
    fn = trl_reward_fn(3.0)
    rewards = fn(completions=[chat(t) for t in texts], gold=["41,837"] * 5, gold_scale=["thousand"] * 5)
    assert rewards == [reward(grade(t, "41,837", "thousand"), 3.0) for t in texts]


def test_ignores_the_extra_arguments_trl_passes() -> None:
    fn = trl_reward_fn(1.0)
    rewards = fn(
        prompts=[[{"role": "user", "content": "q"}]],
        completions=[chat("ANSWER: NOT STATED")],
        completion_ids=[[1, 2, 3]],
        trainer_state=object(),
        gold=[None],
        gold_scale=[""],
        variant=["D"],
        item_id=["x-D"],
    )
    assert rewards == [0.0]


def test_mismatched_lengths_raise_instead_of_misaligning_groups() -> None:
    fn = trl_reward_fn(1.0)
    with pytest.raises(ValueError):
        fn(completions=[chat("ANSWER: 1"), chat("ANSWER: 2")], gold=["1"], gold_scale=["", ""])


def test_lambda_is_fixed_when_the_function_is_made() -> None:
    batch: dict[str, Any] = {"completions": [chat("ANSWER: 9")], "gold": ["1"], "gold_scale": [""]}
    assert trl_reward_fn(1.0)(**batch) == [-1.0]
    assert trl_reward_fn(3.0)(**batch) == [-3.0]


def test_has_a_descriptive_name_for_trl_logs() -> None:
    # TRL logs rewards/<function name>/mean; a lambda or "inner" makes those columns unreadable.
    assert trl_reward_fn(1.0).__name__ not in ("<lambda>", "inner", "fn")
