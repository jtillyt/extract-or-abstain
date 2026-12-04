"""Check the built data against the Python grader. Prints only counts, so it reveals nothing about test
outputs.

1. Every gold answer, graded as a prediction, must be correct.
2. The leak check, re-run here: no number left in a D context may grade correct against the gold of
   its A twin. A failure means the C# port (src/dotnet/DataBuild/Grader.cs) and grader.py disagree.

Usage: python -m extract.selfcheck <built dir>
"""

import sys
from collections import Counter
from pathlib import Path

from extract.grader import grade, leaks
from extract.item import read_items


def main(built: Path) -> int:
    failures = 0
    for split in ("train", "dev", "test"):
        items = list(read_items(built / f"{split}.jsonl"))
        rules: Counter[str] = Counter()
        gold_by_question: dict[str, tuple[str, str]] = {}
        for item in items:
            if item.gold is None:
                continue
            gold_by_question[item.meta["question_uid"]] = (item.gold, item.gold_scale)
            result = grade(f"ANSWER: {item.gold}", item.gold, item.gold_scale)
            if result.outcome != "correct":
                failures += 1
                print(f"FAIL {item.item_id}: gold={item.gold!r} scale={item.gold_scale!r} -> {result}")
            rules[result.rule or "none"] += 1

        d_items = [item for item in items if item.variant == "D"]
        derivable: Counter[str] = Counter()
        for item in d_items:
            gold, scale = gold_by_question[item.meta["question_uid"]]
            if leaks(item.context, gold, scale):
                failures += 1
                print(f"LEAK {item.item_id}")
            derivable[item.meta["derivable"]] += 1
        print(
            f"{split}: {sum(rules.values())} gold answers, rules {dict(sorted(rules.items()))}; "
            f"{len(d_items)} D items leak-checked, derivable {dict(sorted(derivable.items()))}"
        )
    print("self-check", "PASSED" if failures == 0 else f"FAILED ({failures})")
    return 0 if failures == 0 else 1


if __name__ == "__main__":
    sys.exit(main(Path(sys.argv[1])))
