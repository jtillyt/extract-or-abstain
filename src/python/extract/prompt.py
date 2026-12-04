"""The one prompt, shared by evaluation and training. The template is frozen in configs/prompt.txt."""

import re
from functools import cache
from pathlib import Path

from extract.item import Item
from extract.paths import CONFIGS

TEMPLATE_PATH = CONFIGS / "prompt.txt"


@cache
def template() -> str:
    text = TEMPLATE_PATH.read_text(encoding="utf-8")
    if "\r" in text:
        raise ValueError(f"{TEMPLATE_PATH} has CRLF line endings; the frozen prompt is LF")
    return text.rstrip("\n")


def user_message(item: Item) -> str:
    # One pass, not str.format, so braces in a context or question are never read as fields.
    fields = {"context": item.context, "question": item.question}
    return re.sub(r"\{(context|question)\}", lambda m: fields[m.group(1)], template())


def chat(item: Item) -> list[dict[str, str]]:
    return [{"role": "user", "content": user_message(item)}]
