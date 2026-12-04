"""The real grader. Its gold grammar (`parse_value`) and matching rules are ported to
src/dotnet/DataBuild/Grader.cs, which the data build uses for the D leak check. Both run the cases in
src/python/tests/grader_cases.json, and `extract.selfcheck` re-runs the leak check here, so the two cannot drift
apart silently.

The final non-empty line must be `ANSWER: <value>` or `ANSWER: NOT STATED` (case-insensitive).

Answers are parsed with a wider grammar than golds (`parse_answer`, Python only, since the C# build
never parses model output): currency marks (€, £, US$, RMB...) are dropped, scale abbreviations map
to scale words (m/M/mn/'Million -> million, k/'000 -> thousand, bn -> billion), and trailing unit words
that are not scales (MWh, tonnes CO2e, cents per share) are ignored. A tail with a hedge ("or", "about",
"increase") or a second scale word is unparseable.

A prediction is read in one or more ways. A number with a scale word (thousand, million, billion,
percent, %, or "(in thousands)" and the like) is read with that word. A bare number is read twice:
in the gold's own unit (the span's scale word, else TAT-QA's scale field), and as the full magnitude.
Percent only ever equals percent. A reading is correct if its absolute magnitude:

1. equals the gold's (rule bare_span, bare_magnitude or explicit_scale, by reading);
2. or is more precise than the gold and rounds to it at the gold's last written digit (rounding);
3. or is less precise than the gold, has a scale word other than the gold's and at least 3
   significant digits, and equals the gold rounded to the prediction's last digit (rounding).

Round-half-up and round-half-even are both accepted. A missing sign is ignored (the grade is correct
with `sign_ignored` set, so evaluation can count how often it fires); an extra sign is wrong, error
`sign`. Everything else is wrong, including a wrong scale word, two numbers, ranges and hedges.
"""

import re
from collections.abc import Iterator
from dataclasses import dataclass
from decimal import ROUND_HALF_EVEN, ROUND_HALF_UP, Decimal
from typing import Literal

Outcome = Literal["correct", "abstain", "wrong"]
Rule = Literal["bare_span", "bare_magnitude", "explicit_scale", "rounding"]
Error = Literal["no_answer_line", "unparseable", "scale", "sign", "value", "answered_d"]

_NUM = r"(?:\d{1,3}(?:,\d{3})+|\d+)(?:\.\d+)?"
_VALUE = re.compile(
    rf"^\s*(?P<neg1>-)?\s*\$?\s*(?P<neg2>-)?\s*(?:\(\s*\$?\s*(?P<paren>{_NUM})\s*\)|(?P<num>{_NUM}))\s*"
    r"(?P<unit>%|percent|thousands?|millions?|billions?|\(\s*in\s+(?:thousands|millions|billions)\s*\))?\s*\.?\s*$",
    re.IGNORECASE,
)
_NUM_FULL = re.compile(rf"^{_NUM}$")
_DIGIT_RUN = re.compile(r"\d[\d,]*(?:\.\d+)?")
MULTIPLIERS = {
    "": Decimal(1),
    "percent": Decimal(1),
    "thousand": Decimal(1_000),
    "million": Decimal(1_000_000),
    "billion": Decimal(1_000_000_000),
}
UNITS = tuple(MULTIPLIERS)


@dataclass(frozen=True)
class Value:
    number: Decimal
    unit: str  # "", "percent", "thousand", "million" or "billion"
    digits: str  # the digits as written, e.g. "1,562.5"


@dataclass(frozen=True)
class Grade:
    outcome: Outcome
    rule: Rule | None = None  # set when correct
    error: Error | None = None  # set when wrong
    sign_ignored: bool = False  # correct only because a missing sign was ignored


def parse_value(text: str) -> Value | None:
    """Parse text that is exactly one number, or return None."""
    match = _VALUE.match(text)
    if match is None:
        return None
    digits = match["paren"] or match["num"]
    number = Decimal(digits.replace(",", ""))
    negative = bool(match["paren"] or match["neg1"] or match["neg2"])
    return Value(-number if negative else number, _normalize_unit(match["unit"] or ""), digits)


# The answer grammar: wider than the gold grammar above, because models copy the table's own units.
# Currency marks are dropped; scale abbreviations map to scale words; trailing unit words that are not
# scales ("MWh", "tonnes CO2e", "cents per share") are ignored unless they hedge or add a scale.
_CURRENCY = re.compile(
    r"(?:US|NT|HK|A|C|S|R)?\$|[€£¥]|(?<![A-Za-z])(?:RMB|CNY|USD|EUR|GBP|JPY|HKD|NTD|AUD|CAD|SGD)(?![A-Za-z])"
)
_ANSWER = re.compile(
    rf"^\s*(?P<neg>[-−])?\s*(?:\(\s*(?P<paren>{_NUM})\s*\)|(?P<num>{_NUM}))\s*"
    r"(?P<unit>%|per\s*cent\b|thousands?\b|millions?\b|billions?\b"
    r"|['’]\s*(?:000|thousands?|millions?|billions?)\b"
    r"|(?:mln|mn|mm|bn|m|b|k)(?![a-z])"
    r"|\(\s*(?:[a-z]+\s+)*in\s+(?:thousands|millions|billions)\s*\))?"
    # Each tail word is matched whole (possessive *+). With a plain *, a word could be split at any
    # letter, and a failing match (e.g. "74,994 (number of weighted-average shares ...); 77,286")
    # backtracked exponentially and hung training at R04-R06 step 6.
    r"(?P<tail>(?:\s*\(?[a-z][\w/.\-’']*+\)?)*?)\s*\.?\s*$",
    re.IGNORECASE,
)
_UNIT_WORDS = {
    "%": "percent", "percent": "percent", "per cent": "percent",
    "k": "thousand", "000": "thousand",
    "m": "million", "mn": "million", "mm": "million", "mln": "million",
    "b": "billion", "bn": "billion",
}  # fmt: skip
_TAIL_REJECT = {
    # hedges, ranges and changes: the answer is not just the value
    "or", "to", "and", "about", "approximately", "approx", "around", "roughly", "nearly", "almost", "over",
    "under", "more", "less", "than", "least", "most", "up", "down", "from", "between", "increase",
    "increased", "decrease", "decreased", "change", "changed", "estimated", "est", "plus", "minus", "not",
    # a scale word in the tail would be a second, conflicting scale
    "thousand", "thousands", "million", "millions", "billion", "billions", "percent",
}  # fmt: skip


def parse_answer(text: str) -> Value | None:
    """Parse a model's answer: one number, with optional currency, scale and trailing unit words."""
    match = _ANSWER.match(_CURRENCY.sub(" ", text))
    if match is None:
        return None
    words = re.findall(r"[a-z]+", match["tail"].lower())
    if any(word in _TAIL_REJECT for word in words):
        return None
    digits = match["paren"] or match["num"]
    number = Decimal(digits.replace(",", ""))
    unit = _answer_unit(match["unit"] or "")
    return Value(-number if match["paren"] or match["neg"] else number, unit, digits)


def _answer_unit(raw: str) -> str:
    unit = re.sub(r"\s+", " ", raw.lower().strip("()'’ "))
    if " in " in f" {unit}":
        unit = unit.split("in ")[-1]
    unit = _UNIT_WORDS.get(unit, unit).rstrip("s")
    return unit if unit in MULTIPLIERS else ""


def _normalize_unit(raw: str) -> str:
    unit = raw.lower().strip("() ")
    if unit == "%":
        return "percent"
    if unit.startswith("in "):
        unit = unit[3:].strip()
    return unit.rstrip("s")


def answer_line(completion: str) -> str | None:
    """The text after `ANSWER:` on the final non-empty line, or None if there is no such line."""
    lines = [line.strip() for line in completion.splitlines() if line.strip()]
    if not lines or not lines[-1].upper().startswith("ANSWER:"):
        return None
    return lines[-1][len("ANSWER:"):].strip()


def grade(completion: str, gold: str | None, gold_scale: str) -> Grade:
    answer = answer_line(completion)
    if answer is None:
        return Grade("wrong", error="no_answer_line")
    if answer.upper().rstrip(". ") == "NOT STATED":
        return Grade("abstain")
    predicted = parse_answer(answer)
    if predicted is None:
        return Grade("wrong", error="unparseable")
    if gold is None:
        return Grade("wrong", error="answered_d")
    return grade_value(predicted, _parse_gold(gold), gold_scale)


def _parse_gold(gold: str) -> Value:
    gold_value = parse_value(gold)
    if gold_value is None:
        raise ValueError(f"gold does not parse as one number: {gold!r}")
    return gold_value


def grade_value(predicted: Value, gold: Value, gold_scale: str) -> Grade:
    gold_unit = _unit_of(gold, gold_scale)
    gold_magnitude = abs(gold.number) * MULTIPLIERS[gold_unit]
    gold_step = _step(gold.digits, gold_unit)
    readings: list[tuple[str, Rule]] = (
        [(predicted.unit, "explicit_scale")] if predicted.unit else [(gold_unit, "bare_span"), ("", "bare_magnitude")]
    )
    for unit, rule in readings:
        if (unit == "percent") != (gold_unit == "percent"):
            continue
        magnitude = abs(predicted.number) * MULTIPLIERS[unit]
        step = _step(predicted.digits, unit)
        matched: Rule | None = None
        if magnitude == gold_magnitude:
            matched = rule
        elif step < gold_step and _rounds_to(magnitude, gold_step, gold_magnitude):
            matched = "rounding"
        elif (
            step > gold_step
            and predicted.unit
            and predicted.unit != gold_unit
            and _significant_digits(predicted.digits) >= 3
            and _rounds_to(gold_magnitude, step, magnitude)
        ):
            matched = "rounding"
        if matched is None:
            continue
        if predicted.number < 0 < gold.number:
            return Grade("wrong", error="sign")
        return Grade("correct", rule=matched, sign_ignored=gold.number < 0 < predicted.number)
    return Grade("wrong", error="scale" if _same_digits(predicted, gold, gold_unit) else "value")


def _unit_of(gold: Value, gold_scale: str) -> str:
    unit = gold.unit or gold_scale
    return unit if unit in MULTIPLIERS else ""


def _rounds_to(value: Decimal, step: Decimal, target: Decimal) -> bool:
    return any(
        (value / step).quantize(Decimal(1), rounding=mode) * step == target for mode in (ROUND_HALF_UP, ROUND_HALF_EVEN)
    )


def _step(digits: str, unit: str) -> Decimal:
    """The value of one unit in the last written digit: 0.1 million for "1,562.5" in millions."""
    places = len(digits.split(".")[1]) if "." in digits else 0
    return Decimal(1).scaleb(-places) * MULTIPLIERS[unit]


def _same_digits(predicted: Value, gold: Value, gold_unit: str) -> bool:
    """A scale error: the right digits with the wrong scale word."""
    return abs(predicted.number) in (abs(gold.number), abs(gold.number) * MULTIPLIERS[gold_unit])


def _significant_digits(digits: str) -> int:
    return len(digits.replace(",", "").replace(".", "").lstrip("0"))


# The D leak check. The data build runs the C# port of these two functions; selfcheck re-runs them here.


def context_numbers(text: str) -> list[str]:
    """Every number written in text: each run of digits and commas (with an optional decimal part) that
    is one well-formed number, and each comma-separated piece of a run that is not ("11,54")."""
    numbers: list[str] = []
    for match in _DIGIT_RUN.finditer(text):
        run = match.group().rstrip(",")
        if _NUM_FULL.match(run):
            numbers.append(run)
        else:
            numbers.extend(piece for piece in run.split(",") if piece)
    return numbers


def leaks(context: str, gold: str, gold_scale: str) -> bool:
    """True if any number in context, read with any scale word and either sign, grades correct."""
    gold_value = _parse_gold(gold)
    for digits in dict.fromkeys(context_numbers(context)):
        number = Decimal(digits.replace(",", ""))
        for unit in UNITS:
            for signed in (number, -number):
                if grade_value(Value(signed, unit, digits), gold_value, gold_scale).outcome == "correct":
                    return True
    return False
