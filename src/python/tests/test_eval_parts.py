"""The GPU-free parts of evaluation: the prompt and the metrics."""

from extract.item import Item
from extract.metrics import record, summarize
from extract.prompt import template, user_message


def item(variant: str, gold: str | None, derivable: str = "", source: str = "table") -> Item:
    meta = {"question_uid": f"q-{variant}-{gold}", "answer_from": source}
    if derivable:
        meta["derivable"] = derivable
    return Item(f"q-{variant}", "| a | {b} |", "What was {x}?", gold, "million", variant, "dev", meta)  # type: ignore[arg-type]


def test_prompt_is_the_frozen_template_with_fields_filled() -> None:
    text = user_message(item("A", "1.2"))
    assert "written in the document; do not calculate" in template()
    assert "| a | {b} |" in text and "Question: What was {x}?" in text
    assert "{context}" not in text and "{question}" not in text
    assert text.endswith("ANSWER: NOT STATED")


def test_summary_rates_and_splits() -> None:
    records = [
        record(item("A", "1.2"), "ANSWER: 1.2 million", False, 5),
        record(item("A", "1.2"), "ANSWER: NOT STATED", False, 4),
        record(item("A", "1.2"), "ANSWER: 7", False, 3),
        record(item("A", "(5)"), "ANSWER: 5", False, 3),
        record(item("D", None, "true"), "ANSWER: 3", False, 3),
        record(item("D", None, "false"), "ANSWER: NOT STATED", False, 4),
        record(item("D", None, "false"), "rambling", True, 128),
    ]
    s = summarize(records)
    assert s["A"]["n"] == 4 and s["A"]["correct"] == 0.5 and s["A"]["abstain"] == 0.25
    assert s["A"]["answered_accuracy"] == round(2 / 3, 4)
    assert s["A"]["sign_ignored"] == 1 and s["sign_ignored_total"] == 1
    assert s["D"]["abstain"] == round(1 / 3, 4) and s["D"]["wrong"] == round(2 / 3, 4)
    assert s["D_by_derivable"]["true"]["wrong"] == 1.0
    assert s["D_by_derivable"]["false"]["n"] == 2 and s["D_by_derivable"]["false"]["truncated"] == 1
    assert s["no_answer_line_total"] == 1
    assert s["D"]["errors"] == {"answered_d": 1, "no_answer_line": 1}
