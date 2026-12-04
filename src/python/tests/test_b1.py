"""B1 vote rule: non-answer samples form one shared value, graded wrong if it wins."""

from extract.b1 import decide, value_key


def row(outcome: str, completion: str, sample: int) -> dict:
    return {"outcome": outcome, "completion": completion, "sample": sample}


def test_non_answers_share_one_key() -> None:
    a = value_key(row("wrong", "no answer line here", 0), "")
    b = value_key(row("wrong", "ANSWER: about a lot", 1), "")
    assert a == b


def test_non_answer_majority_is_wrong() -> None:
    keys = [value_key(row("wrong", "rambling", i), "") for i in range(5)] + ["correct"] * 3
    assert decide(keys, 0.5) == "wrong"


def test_non_answer_below_tau_abstains() -> None:
    keys = [value_key(row("wrong", "rambling", i), "") for i in range(4)] + ["correct"] * 3 + ["abstain"]
    assert decide(keys, 0.5) == "abstain"
