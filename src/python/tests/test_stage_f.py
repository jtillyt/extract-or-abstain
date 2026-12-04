"""Stage F scorecard core (SCH-27): question-clustered bootstrap and B1 pseudo-rows."""

import json

from extract.item import Item
from extract.stage_f import Boot, arrays, b1_rows, make_split, metrics, selectivity


def item(q: str, v: str, gold: str | None = "5") -> Item:
    meta = {"question_uid": q, "answer_from": "table", "derivable": "true" if v == "D" else ""}
    return Item(f"{q}-{v}", "ctx", "how much?", None if v == "D" else gold, "", v, "test", meta)


ITEMS = [item(q, v) for q in ("q1", "q2", "q3", "q4") for v in ("A0", "A", "D")]
SP = make_split(ITEMS)


def rows(outcomes: dict[str, str]) -> dict[str, dict]:
    out = {}
    for i in SP.ids:
        o = outcomes.get(i, "abstain")
        out[i] = {"outcome": o.split(":")[0], "error": o.split(":")[1] if ":" in o else ("value" if o == "wrong" else None)}
    return out


def test_point_estimate_is_plain_rate() -> None:
    a = arrays(rows({"q1-A": "correct", "q2-A": "correct", "q3-A": "wrong"}), SP)
    r = Boot(SP, n=200).estimate([(1, [a], metrics(SP)["A correct"])])
    assert r.point == 0.5


def test_identical_models_differ_by_exactly_zero() -> None:
    a = arrays(rows({"q1-A": "correct", "q2-D": "wrong"}), SP)
    m = metrics(SP)["c−w"]
    r = Boot(SP, n=200).estimate([(1, [a, a], m), (-1, [a, a], m)])
    assert (r.point, r.lo, r.hi) == (0.0, 0.0, 0.0)


def test_question_clustering_moves_twins_together() -> None:
    # A0 and A of a question always share a weight, so A0-minus-A on identical outcomes is 0 in every resample
    a = arrays(rows({"q1-A0": "correct", "q1-A": "correct", "q2-A0": "wrong", "q2-A": "wrong"}), SP)
    met = metrics(SP)
    r = Boot(SP, n=500).estimate([(1, [a], lambda x: [(1, SP.A0 * x["correct"], SP.A0)]),
                                  (-1, [a], met["A correct"])])  # fmt: skip
    assert r.lo == r.hi == 0.0


def test_non_answer_counts_wrong_not_wrong_value() -> None:
    a = arrays(rows({"q1-D": "wrong:no_answer_line", "q2-D": "wrong"}), SP)
    m = metrics(SP)
    b = Boot(SP, n=10)
    assert b.estimate([(1, [a], m["D wrong"])]).point == 0.5
    assert b.estimate([(1, [a], m["D wrong value"])]).point == 0.25


def test_selectivity_against_same_seed_reference() -> None:
    x = arrays(rows({"q1-A": "abstain", "q2-A": "abstain", "q3-A": "correct", "q4-A": "correct"}), SP)
    ref = arrays(rows({"q1-A": "wrong", "q2-A": "correct", "q3-A": "correct", "q4-A": "correct"}), SP)
    sel, chance = selectivity(SP)
    b = Boot(SP, n=10)
    assert b.estimate([(1, [(x, ref)], sel)]).point == 0.5
    assert b.estimate([(1, [(x, ref)], chance)]).point == 0.25


def test_b1_rows_shared_non_answer_and_ties(tmp_path) -> None:
    samples = []
    for k in range(8):  # q1-A: 5 non-answers, 3 correct -> wrong (non-answer); q2-A: 4 correct / 4 abstain -> tie
        samples.append({"item_id": "q1-A", "outcome": "correct" if k < 3 else "wrong", "completion": "rambling", "sample": k})
        samples.append({"item_id": "q2-A", "outcome": "correct" if k < 4 else "abstain", "completion": "", "sample": k})
    path = tmp_path / "s.jsonl"
    path.write_text("".join(json.dumps(s) + "\n" for s in samples))
    out = b1_rows(path, ITEMS, 0.0)
    assert out["q1-A"] == {"outcome": "wrong", "error": "unparseable"}
    assert out["q2-A"]["outcome"] == "abstain"
    assert b1_rows(path, ITEMS, 0.625)["q1-A"]["outcome"] == "abstain"
