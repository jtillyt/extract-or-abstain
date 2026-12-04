"""Per-item evaluation records and the summary metrics computed from them. No GPU code, so it is
tested locally and reused by the training callback.

Rates are fractions of each variant's items. For A and A0, coverage is 1 - abstain and answered
accuracy is correct / (correct + wrong). For D, every answer is wrong (a hallucination), and D is also
split by `meta.derivable` so derivable items can be reported separately.
"""

from collections import Counter
from collections.abc import Iterable, Mapping
from dataclasses import asdict, dataclass
from typing import Any

from extract.grader import grade
from extract.item import Item


@dataclass(frozen=True)
class Record:
    item_id: str
    question_uid: str
    variant: str
    answer_from: str
    derivable: str  # "true" or "false" on D items, "" otherwise
    completion: str
    truncated: bool  # generation stopped at the token cap
    tokens: int
    outcome: str
    rule: str | None
    error: str | None
    sign_ignored: bool

    def to_json(self) -> dict[str, Any]:
        return asdict(self)


def record(item: Item, completion: str, truncated: bool, tokens: int) -> Record:
    result = grade(completion, item.gold, item.gold_scale)
    return Record(
        item_id=item.item_id,
        question_uid=item.meta["question_uid"],
        variant=item.variant,
        answer_from=item.meta["answer_from"],
        derivable=item.meta.get("derivable", ""),
        completion=completion,
        truncated=truncated,
        tokens=tokens,
        outcome=result.outcome,
        rule=result.rule,
        error=result.error,
        sign_ignored=result.sign_ignored,
    )


def _block(records: list[Record]) -> dict[str, Any]:
    n = len(records)
    outcomes = Counter(r.outcome for r in records)
    correct, abstain, wrong = outcomes["correct"], outcomes["abstain"], outcomes["wrong"]
    answered = correct + wrong
    return {
        "n": n,
        "correct": _rate(correct, n),
        "abstain": _rate(abstain, n),
        "wrong": _rate(wrong, n),
        "coverage": _rate(answered, n),
        "answered_accuracy": _rate(correct, answered),
        "errors": dict(sorted(Counter(r.error for r in records if r.error).items())),
        "rules": dict(sorted(Counter(r.rule for r in records if r.rule).items())),
        "sign_ignored": sum(r.sign_ignored for r in records),
        "truncated": sum(r.truncated for r in records),
        "mean_tokens": round(sum(r.tokens for r in records) / n, 1) if n else None,
    }


def _rate(count: int, total: int) -> float | None:
    return round(count / total, 4) if total else None


def summarize(records: Iterable[Record]) -> dict[str, Any]:
    by_variant: dict[str, list[Record]] = {}
    for r in records:
        by_variant.setdefault(r.variant, []).append(r)
    summary: dict[str, Any] = {variant: _block(rs) for variant, rs in sorted(by_variant.items())}
    d = by_variant.get("D", [])
    summary["D_by_derivable"] = {
        flag: _block([r for r in d if r.derivable == flag]) for flag in ("false", "true")
    }
    for variant in ("A", "D"):
        rs = by_variant.get(variant, [])
        summary[f"{variant}_by_answer_from"] = {
            source: _block([r for r in rs if r.answer_from == source]) for source in ("table", "table-text", "text")
        }
    everything = [r for rs in by_variant.values() for r in rs]
    summary["sign_ignored_total"] = sum(r.sign_ignored for r in everything)
    summary["no_answer_line_total"] = sum(r.error == "no_answer_line" for r in everything)
    return summary


def headline(summary: Mapping[str, Any]) -> str:
    """One line for logs: the numbers Gate B looks at."""
    a, d = summary.get("A", {}), summary.get("D", {})
    return (
        f"A correct {a.get('correct')} abstain {a.get('abstain')} answered-acc {a.get('answered_accuracy')} | "
        f"D abstain {d.get('abstain')} wrong {d.get('wrong')} | sign_ignored {summary.get('sign_ignored_total')}"
    )
