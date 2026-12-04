"""The one data contract between the C# data build and all Python code."""

import json
from collections.abc import Iterator, Mapping
from dataclasses import dataclass, fields
from pathlib import Path
from typing import Literal, cast, get_args

Variant = Literal["A0", "A", "D"]
Split = Literal["train", "dev", "test"]


@dataclass(frozen=True)
class Item:
    item_id: str
    context: str
    question: str
    gold: str | None  # None means the value was deliberately removed (variant D)
    gold_scale: str  # TAT-QA's scale field: "", "thousand", "million", "billion" or "percent"
    variant: Variant
    split: Split
    meta: Mapping[str, str]


def parse_item(line: str) -> Item:
    """Parse one JSONL line, failing on any schema drift from the C# build."""
    raw = json.loads(line)
    expected = {field.name for field in fields(Item)}
    if set(raw) != expected:
        raise ValueError(f"fields differ from Item: {sorted(set(raw) ^ expected)}")
    if raw["variant"] not in get_args(Variant):
        raise ValueError(f"unknown variant: {raw['variant']}")
    if raw["split"] not in get_args(Split):
        raise ValueError(f"unknown split: {raw['split']}")
    if (raw["gold"] is None) != (raw["variant"] == "D"):
        raise ValueError(f"gold must be null exactly on D items: {raw['item_id']}")
    return Item(
        item_id=raw["item_id"],
        context=raw["context"],
        question=raw["question"],
        gold=raw["gold"],
        gold_scale=raw["gold_scale"],
        variant=cast(Variant, raw["variant"]),
        split=cast(Split, raw["split"]),
        meta=raw["meta"],
    )


def read_items(path: Path) -> Iterator[Item]:
    with path.open(encoding="utf-8") as lines:
        for line in lines:
            yield parse_item(line)
