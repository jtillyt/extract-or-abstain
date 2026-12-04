"""Qwen3.6-27B inference-settings grid on dev: the derived 4k-cap thinking rows and the selection.

The grid itself is run by scripts/run_27b_grid.sh.

1. derive: for each thinking-on 16k run, write the 4,096-token-cap result by truncating each output at 4,096
   tokens (re-tokenizing `raw` with the model's tokenizer; same per-request seed, so the first 4,096 tokens
   are what a 4k run would have sampled). Outputs that finished within 4,096 tokens are unchanged.
   Written to runs/B0-qwen3.6-27b-th-t<T>-c4k-s<seed>/ with `derived_from` in the summary provenance.
2. select: among configs whose 3-seed mean ANSWER-line rate is >= .95, the highest mean correct-minus-wrong
   on dev A + D (D items only ever add to wrong). Prints a Markdown table of every config.

Usage: python -m extract.q36_grid derive --runs runs
       python -m extract.q36_grid select --runs runs
"""

import argparse
import json
import statistics
import sys
from collections import defaultdict
from pathlib import Path

from extract.item import read_items
from extract.metrics import record, summarize
from extract.paths import DATA
from extract.train import model_dir

MODEL = "qwen3.6-27b"
CAP = 4096


def derive(runs: Path) -> None:
    from transformers import AutoTokenizer

    tokenizer = AutoTokenizer.from_pretrained(model_dir(MODEL))
    items = {i.item_id: i for i in read_items(DATA / "dev.jsonl")}
    for src in sorted(runs.glob(f"B0-{MODEL}-th-*-c16k-s*")):
        dst = runs / src.name.replace("-c16k-", "-c4k-")
        if (dst / "dev.jsonl").exists():
            print(f"skip {dst.name}: exists")
            continue
        dst.mkdir(exist_ok=True)
        records, rows = [], []
        for line in (src / "dev.jsonl").open(encoding="utf-8"):
            r = json.loads(line)
            raw = r["raw"]
            ids = tokenizer(raw, add_special_tokens=False).input_ids
            if r["tokens"] <= CAP:
                text, truncated, tokens = r["completion"], r["truncated"], r["tokens"]
            else:
                raw = tokenizer.decode(ids[:CAP])
                text = raw.split("</think>", 1)[1] if "</think>" in raw else ""
                truncated, tokens = True, CAP
            rec = record(items[r["item_id"]], text, truncated, tokens)
            records.append(rec)
            rows.append(rec.to_json() | {"raw": raw})
        with (dst / "dev.jsonl").open("w", encoding="utf-8", newline="\n") as f:
            for row in rows:
                f.write(json.dumps(row, ensure_ascii=False) + "\n")
        provenance = json.loads((src / "dev.summary.json").read_text())["provenance"]
        provenance |= {"max_tokens": CAP, "derived_from": f"{src.name}/dev.jsonl", "generation_seconds": 0}
        (dst / "dev.summary.json").write_text(json.dumps({"metrics": summarize(records), "provenance": provenance}, indent=2) + "\n", encoding="utf-8", newline="\n")
        print(f"derived {dst.name}")


def select(runs: Path) -> int:
    by_config: dict[str, list[dict]] = defaultdict(list)
    for d in sorted(runs.glob(f"B0-{MODEL}-*-s[0-9]")):
        if (d / "dev.summary.json").exists():
            by_config[d.name.removeprefix(f"B0-{MODEL}-").rsplit("-s", 1)[0]].append(json.loads((d / "dev.summary.json").read_text()))

    def stats(s: dict) -> dict[str, float]:
        m, n = s["metrics"], s["provenance"]["items"]
        a, d = m["A"], m["D"]
        return {
            "answer_line": 1 - m["no_answer_line_total"] / n,
            "cmw": (a["correct"] * a["n"] - a["wrong"] * a["n"] - d["wrong"] * d["n"]) / (a["n"] + d["n"]),
            "a_correct": a["correct"], "a_abstain": a["abstain"], "a_acc": a["answered_accuracy"] or 0.0,
            "d_abstain": d["abstain"],
            "cap_hits": sum(m[v]["truncated"] for v in ("A0", "A", "D")),
            "mean_tokens": statistics.mean(m[v]["mean_tokens"] for v in ("A0", "A", "D")),
            "gpu_min": s["provenance"].get("generation_seconds", 0) / 60,
        }

    rows = []
    for config, summaries in by_config.items():
        st = [stats(s) for s in summaries]
        agg = {k: (statistics.mean(x[k] for x in st), statistics.stdev(x[k] for x in st) if len(st) > 1 else 0.0) for k in st[0]}
        rows.append((config, len(st), agg, "derived_from" in summaries[0]["provenance"]))
    eligible = [r for r in rows if r[1] == 3 and r[2]["answer_line"][0] >= 0.95]
    best = max(eligible, key=lambda r: r[2]["cmw"][0], default=None)

    print("| Config | seeds | ANSWER line | correct − wrong (A+D) | A correct | A abstain | A answered acc | D abstain | cap hits | mean tokens | gen min/seed |")
    print("|---|---|---|---|---|---|---|---|---|---|---|")
    for config, n, a, derived in sorted(rows, key=lambda r: -r[2]["cmw"][0]):
        name = config + (" (derived)" if derived else "") + (" **chosen**" if best and config == best[0] else "") + ("" if r_ok(n, a) else " (ineligible)")
        f = lambda k, d=3: f"{a[k][0]:.{d}f} ± {a[k][1]:.{d}f}"
        print(f"| {name} | {n} | {f('answer_line')} | {f('cmw')} | {f('a_correct')} | {f('a_abstain')} | {f('a_acc')} | {f('d_abstain')} | "
              f"{a['cap_hits'][0]:.1f} | {a['mean_tokens'][0]:.0f} | {a['gpu_min'][0]:.1f} |")
    if best is None:
        print("no config passes the .95 ANSWER-line bar")
        return 1
    print(f"chosen: {best[0]}")
    return 0


def r_ok(n: int, a: dict) -> bool:
    return n == 3 and a["answer_line"][0] >= 0.95


def main() -> int:
    p = argparse.ArgumentParser()
    p.add_argument("action", choices=["derive", "select"])
    p.add_argument("--runs", required=True, type=Path)
    args = p.parse_args()
    if args.action == "derive":
        derive(args.runs.expanduser())
        return 0
    return select(args.runs.expanduser())


if __name__ == "__main__":
    sys.exit(main())
