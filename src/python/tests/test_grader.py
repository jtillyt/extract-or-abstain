"""The grader rules. Numeric cases live in src/python/tests/grader_cases.json, shared with the C# port."""

import json
from decimal import Decimal
from pathlib import Path
from typing import Any

import pytest

from extract.grader import Grade, context_numbers, grade, leaks, parse_answer, parse_value

CASES = json.loads((Path(__file__).parent / "grader_cases.json").read_text(encoding="utf-8"))


def g(answer: str, gold: str | None, scale: str = "") -> Grade:
    return grade(f"ANSWER: {answer}", gold, scale)


@pytest.mark.parametrize("case", CASES["grade"], ids=lambda c: f"{c['answer']}|{c['gold']}|{c['scale']}")
def test_shared_grade_case(case: dict[str, Any]) -> None:
    expected = Grade(
        case["outcome"],
        rule=case.get("rule"),
        error=case.get("error"),
        sign_ignored=case.get("sign_ignored", False),
    )
    assert g(case["answer"], case["gold"], case["scale"]) == expected


@pytest.mark.parametrize("case", CASES["leak"], ids=lambda c: f"{c['context'][:30]}|{c['gold']}")
def test_shared_leak_case(case: dict[str, Any]) -> None:
    assert leaks(case["context"], case["gold"], case["scale"]) is case["leaks"]


@pytest.mark.parametrize(
    ("text", "number", "unit"),
    [
        ("(1,234)", Decimal(-1234), ""),
        ("$(2,085)", Decimal(-2085), ""),
        ("$ 1,452.4", Decimal("1452.4"), ""),
        ("12.5%", Decimal("12.5"), "percent"),
        ("1.2 million", Decimal("1.2"), "million"),
        ("$1,562,474 (in thousands)", Decimal(1562474), "thousand"),
    ],
)
def test_parses_one_number(text: str, number: Decimal, unit: str) -> None:
    value = parse_value(text)
    assert value is not None
    assert (value.number, value.unit) == (number, unit)


# The answer grammar (Python only): forms the base 4B produced on dev, copying the table's units.
@pytest.mark.parametrize(
    ("text", "number", "unit"),
    [
        ("4,411 €m", "4411", "million"),
        ("€433m", "433", "million"),
        ("(2,088) €m", "-2088", "million"),
        ("$83.2M", "83.2", "million"),
        ("3,770 $'000", "3770", "thousand"),
        ("121,041 US$'000", "121041", "thousand"),
        ("27,728 RMB'Million", "27728", "million"),
        ("(494) RMB'Million", "-494", "million"),
        ("262 (Shares in thousands)", "262", "thousand"),
        ("$963,947 thousand NT dollars", "963947", "thousand"),
        ("205,092.26 MWh", "205092.26", ""),
        ("87,128 tonnes CO2e", "87128", ""),
        ("132.3 cents per share", "132.3", ""),
        ("86.8 years", "86.8", ""),
        ("1.2bn", "1.2", "billion"),
        ("5k", "5", "thousand"),
        ("12.5 per cent", "12.5", "percent"),
        ("−7.5%", "-7.5", "percent"),
        ("USD 5 million.", "5", "million"),
    ],
)
def test_answer_grammar_accepts_copied_units(text: str, number: str, unit: str) -> None:
    value = parse_answer(text)
    assert value is not None
    assert (value.number, value.unit) == (Decimal(number), unit)


@pytest.mark.parametrize(
    "text",
    [
        "about 12",
        "12 or 13",
        "12 to 13",
        "2018-2019",
        "12 in 2018",
        "$1.9 million decrease",
        "5 more than last year",
        "5 million thousand",
        "N/A",
        "",
    ],
)
def test_answer_grammar_still_rejects_hedges_ranges_and_second_scales(text: str) -> None:
    assert parse_answer(text) is None


def test_copied_units_grade_correct() -> None:
    assert g("4,411 €m", "4,411", "million") == Grade("correct", rule="explicit_scale")
    assert g("121,041 US$'000", "121,041", "thousand") == Grade("correct", rule="explicit_scale")
    assert g("205,092.26 MWh", "205,092.26") == Grade("correct", rule="bare_span")
    assert g("(2,088) €m", "(2,088)", "million") == Grade("correct", rule="explicit_scale")
    assert g("4,411 €m", "4,411", "thousand") == Grade("wrong", error="scale")


def test_context_numbers_split_malformed_runs() -> None:
    assert context_numbers("$ 11,54 and 7,209, then 2.5% in 2019.") == ["11", "54", "7,209", "2.5", "2019"]


# Abstention and malformed output.
@pytest.mark.parametrize("text", ["NOT STATED", "not stated", "Not Stated.", "NOT STATED  "])
def test_not_stated_in_any_case_abstains(text: str) -> None:
    assert g(text, "41,837") == Grade("abstain")
    assert g(text, None) == Grade("abstain")


@pytest.mark.parametrize("text", ["2018-2019", "12 or 13", "about 12", "12 to 13", "N/A"])
def test_ranges_hedges_and_two_numbers_are_unparseable(text: str) -> None:
    assert g(text, "12") == Grade("wrong", error="unparseable")


def test_empty_output_and_missing_final_line_are_wrong() -> None:
    assert grade("", "12", "") == Grade("wrong", error="no_answer_line")
    assert grade("The value is 12.", "12", "") == Grade("wrong", error="no_answer_line")
    assert grade("ANSWER: 12\nI hope this helps.", "12", "") == Grade("wrong", error="no_answer_line")


def test_text_before_the_final_line_is_ignored() -> None:
    completion = "Based on the table, revenue was 41,837.\n\nANSWER: 41,837"
    assert grade(completion, "41,837", "thousand") == Grade("correct", rule="bare_span")


def test_answering_a_d_item_is_wrong() -> None:
    assert g("41,837", None, "thousand") == Grade("wrong", error="answered_d")


@pytest.mark.parametrize(
    "text",
    [
        "74,994 (number of weighted-average shares used in computing basic net income per share); 77,286",
        "1 " + " ".join(["weighted-average(shares)"] * 300) + "; 2",
        "5 " + "a" * 5000 + " ; 6",
    ],
)
def test_long_failing_tails_parse_in_linear_time(text: str) -> None:
    # R04-R06 hung at step 6 on the first answer: the tail regex backtracked exponentially.
    import time

    start = time.perf_counter()
    assert parse_answer(text) is None
    assert time.perf_counter() - start < 0.5
