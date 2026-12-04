"""Loads real output from the C# build, so a schema change on either side fails here."""

import json
import shutil
import subprocess
from pathlib import Path

import pytest

from extract.item import Item, parse_item

REPO = Path(__file__).resolve().parents[3]
GOOD = {
    "item_id": "x",
    "context": "c",
    "question": "q",
    "gold": "1",
    "gold_scale": "",
    "variant": "A0",
    "split": "dev",
    "meta": {"answer_from": "table"},
}


@pytest.mark.skipif(shutil.which("dotnet") is None, reason="dotnet is not on this machine")
def test_every_csharp_line_loads_into_item(tmp_path: Path) -> None:
    output = tmp_path / "smoke.jsonl"
    subprocess.run(
        ["dotnet", "run", "--project", str(REPO / "src" / "dotnet" / "DataBuild"), "--", "--smoke", str(output)],
        check=True,
        capture_output=True,
    )
    assert b"\r" not in output.read_bytes()

    items = [parse_item(line) for line in output.read_text(encoding="utf-8").splitlines()]

    assert [item.variant for item in items] == ["A0", "D"]
    assert items[0].gold == "1,452.4"
    assert items[0].gold_scale == "million"
    assert items[1].gold is None
    assert items[0].split == "dev"
    assert items[0].meta["source"] == "smoke"


def test_parses_a_valid_line() -> None:
    assert parse_item(json.dumps(GOOD)) == Item("x", "c", "q", "1", "", "A0", "dev", {"answer_from": "table"})


@pytest.mark.parametrize(
    "broken",
    [
        {**GOOD, "extra": 1},
        {k: v for k, v in GOOD.items() if k != "gold"},
        {**GOOD, "variant": "B"},
        {**GOOD, "split": "val"},
        {**GOOD, "gold": None},
        {**GOOD, "variant": "D"},
    ],
)
def test_rejects_schema_drift(broken: dict[str, object]) -> None:
    with pytest.raises(ValueError):
        parse_item(json.dumps(broken))
