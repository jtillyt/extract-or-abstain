"""Stage F scorecard (PM card SCH-27, items 3-5): scores the committed predictions on the test outputs.

Reads only Stage F outputs on rook (R*/test_step129.jsonl, B0-*/test.jsonl, B1-*/test.jsonl); generates nothing.

Decision rule (PREDICTIONS.md, Nov 14, SCH-57): paired bootstrap over test questions, clustered by question (A0, A
and D variants of a question resampled together), 10,000 resamples. Each statistic is computed per seed on the
resampled questions and averaged over seeds; runs are paired by seed (seed s of one arm against seed s of the
other; a one-seed model, such as greedy B0 or B1, is used against every seed). A difference is real when the
95% interval excludes 0. The seed range (the per-seed values on the full test set) is reported alongside.

Non-answers (no ANSWER line, unparseable) count as wrong everywhere (SCH-57). B1 votes treat non-answer samples as
one shared value, graded wrong if it wins (extract.b1).

Usage: python -m extract.stage_f --runs runs --out runs/stageF-analysis
"""

import argparse
import json
import random
import sys
from collections import Counter, defaultdict
from collections.abc import Callable, Sequence
from dataclasses import dataclass
from pathlib import Path
from typing import Any

import numpy as np

from extract.b1 import value_key
from extract.dev_analyses import d_class
from extract.item import Item, read_items
from extract.paths import DATA
from extract.window_test import PAIRS, VALUE_ERRORS, t1

BOOT = 10_000
NONANSWER = ("no_answer_line", "unparseable")
ARMS: dict[str, list[str]] = {  # seeds 0, 1, 2
    "batch 1e-6 λ0": ["R01", "R04", "R07"],
    "batch 1e-6 λ1": ["R02", "R05", "R08"],
    "batch 1e-6 λ3": ["R03", "R06", "R09"],
    "group 1e-6 λ1": ["R10", "R12", "R14"],
    "group 1e-6 λ3": ["R11", "R13", "R15"],
    "none 1e-6 λ1": ["R28", "R30", "R32"],
    "none 1e-6 λ3": ["R29", "R31", "R33"],
    "batch 3e-6 λ1": ["R21", "R23", "R24"],
    "batch 3e-6 λ3": ["R25", "R26", "R27"],
    "group 3e-6 λ1": ["R34", "R35", "R36"],
    "group 3e-6 λ3": ["R37", "R38", "R39"],
    "none 3e-6 λ1": ["R40", "R41", "R42"],
    "none 3e-6 λ3": ["R43", "R44", "R45"],
    "SFT": ["R17", "R19", "R20"],
}
PRIMARY_TRAINED = ["batch 1e-6 λ1", "batch 1e-6 λ3", "group 1e-6 λ1", "group 1e-6 λ3", "none 1e-6 λ1", "none 1e-6 λ3"]
CELLS = ["batch 1e-6", "group 1e-6", "none 1e-6", "batch 3e-6", "group 3e-6", "none 3e-6"]
SIZES = ["qwen3.5-0.8b", "qwen3.5-2b", "qwen3.5-4b", "qwen3.5-9b", "qwen3.5-27b"]
Q36 = "qwen3.6-27b-th-t10-c16k"


# ---------- per-item arrays ----------


@dataclass
class Split:
    ids: list[str]
    q: np.ndarray  # question index per item
    nq: int
    A: np.ndarray
    A0: np.ndarray
    D: np.ndarray
    deriv: np.ndarray  # D derivable
    src: np.ndarray  # answer_from


def make_split(items: Sequence[Item]) -> Split:
    qs = {u: k for k, u in enumerate(sorted({i.meta["question_uid"] for i in items}))}
    var = np.array([i.variant for i in items])
    return Split(
        ids=[i.item_id for i in items],
        q=np.array([qs[i.meta["question_uid"]] for i in items]),
        nq=len(qs),
        A=(var == "A").astype(float),
        A0=(var == "A0").astype(float),
        D=(var == "D").astype(float),
        deriv=np.array([i.meta.get("derivable") == "true" for i in items], dtype=float),
        src=np.array([i.meta["answer_from"] for i in items]),
    )


Arrays = dict[str, np.ndarray]


def arrays(rows: dict[str, dict[str, Any]], sp: Split) -> Arrays:
    """Outcome indicators per item, in the split's order. wrong includes non-answers (SCH-57)."""
    rs = [rows[i] for i in sp.ids]
    correct = np.array([r["outcome"] == "correct" for r in rs], dtype=float)
    abstain = np.array([r["outcome"] == "abstain" for r in rs], dtype=float)
    nonans = np.array([r["outcome"] == "wrong" and r["error"] in NONANSWER for r in rs], dtype=float)
    scale = np.array([r["outcome"] == "wrong" and r["error"] == "scale" for r in rs], dtype=float)
    wrong = 1.0 - correct - abstain
    return {"correct": correct, "abstain": abstain, "wrong": wrong, "nonans": nonans, "wrongval": wrong - nonans,
            "scale": scale}  # fmt: skip


def load_rows(path: Path) -> dict[str, dict[str, Any]]:
    return {r["item_id"]: r for r in map(json.loads, path.open(encoding="utf-8"))}


# ---------- B1 ----------


def b1_rows(samples: Path, items: Sequence[Item], tau: float) -> dict[str, dict[str, Any]]:
    """One pseudo-row per item: the B1 policy's outcome at τ (share of samples must exceed τ; ties abstain)."""
    scale = {i.item_id: i.gold_scale for i in items}
    keys: dict[str, list[str]] = defaultdict(list)
    for r in map(json.loads, samples.open(encoding="utf-8")):
        keys[r["item_id"]].append(value_key(r, scale[r["item_id"]]))
    out = {}
    for item_id, ks in keys.items():
        counts = Counter(ks).most_common()
        top, n = counts[0]
        tied = len(counts) > 1 and counts[1][1] == n
        if tied or top == "abstain" or n / len(ks) <= tau:
            out[item_id] = {"outcome": "abstain", "error": None}
        elif top == "correct":
            out[item_id] = {"outcome": "correct", "error": None}
        else:
            out[item_id] = {"outcome": "wrong", "error": "unparseable" if top == "nonanswer" else "value"}
    return out


# ---------- bootstrap ----------

Metric = Callable[[Any], list[tuple[float, np.ndarray, np.ndarray]]]  # seed object -> [(coef, num, den)]


@dataclass
class Result:
    point: float
    lo: float
    hi: float
    seeds: list[float]

    def fmt(self, d: int = 3) -> str:
        return f"{self.point:+.{d}f} [{self.lo:+.{d}f}, {self.hi:+.{d}f}]"

    def rng(self, d: int = 3) -> str:
        if len(self.seeds) == 1:
            return "–"
        return f"{min(self.seeds):+.{d}f} … {max(self.seeds):+.{d}f}"

    def sign(self) -> str:
        return "> 0" if self.lo > 0 else "< 0" if self.hi < 0 else "includes 0"


class Boot:
    def __init__(self, sp: Split, n: int = BOOT, seed: int = 0):
        rng = np.random.default_rng(seed)
        w = rng.multinomial(sp.nq, np.full(sp.nq, 1.0 / sp.nq), size=n).astype(float)
        self.W = np.vstack([np.ones(sp.nq), w])  # row 0: the full test set
        self.sp = sp

    def sums(self, x: np.ndarray) -> np.ndarray:
        return self.W @ np.bincount(self.sp.q, weights=x, minlength=self.sp.nq)

    def estimate(self, terms: list[tuple[float, Sequence[Any], Metric]]) -> Result:
        """Σ coef × metric(model), per seed, averaged over seeds. Models are lists of per-seed objects."""
        n_seeds = max(len(m) for _, m, _ in terms)
        per_seed = []
        for s in range(n_seeds):
            v = np.zeros(self.W.shape[0])
            for coef, model, metric in terms:
                obj = model[s] if len(model) > 1 else model[0]
                for c2, num, den in metric(obj):
                    with np.errstate(invalid="ignore", divide="ignore"):
                        v += coef * c2 * self.sums(num) / self.sums(den)
            per_seed.append(v)
        mean = np.mean(per_seed, axis=0)
        lo, hi = np.nanpercentile(mean[1:], [2.5, 97.5])
        return Result(float(mean[0]), float(lo), float(hi), [float(v[0]) for v in per_seed])


# ---------- metrics (functions of one seed's Arrays; sp bound by closure) ----------


def metrics(sp: Split) -> dict[str, Metric]:
    A, A0, D = sp.A, sp.A0, sp.D
    return {
        "c−w": lambda a: [(1, A * (a["correct"] - a["wrong"]) - D * a["wrong"], A + D)],
        "A correct": lambda a: [(1, A * a["correct"], A)],
        "A abstain": lambda a: [(1, A * a["abstain"], A)],
        "A coverage": lambda a: [(1, A * (1 - a["abstain"]), A)],
        "A answered accuracy": lambda a: [(1, A * a["correct"], A * (1 - a["abstain"]))],
        "A scale errors": lambda a: [(1, A * a["scale"], A)],
        "A0 abstain": lambda a: [(1, A0 * a["abstain"], A0)],
        "A0−A abstain gap": lambda a: [(1, A0 * a["abstain"], A0), (-1, A * a["abstain"], A)],
        "D abstain": lambda a: [(1, D * a["abstain"], D)],
        "D wrong": lambda a: [(1, D * a["wrong"], D)],
        "D wrong value": lambda a: [(1, D * a["wrongval"], D)],
    }


def selectivity(sp: Split) -> tuple[Metric, Metric]:
    """On (run, same-seed λ0) pairs: share of the run's A abstentions that λ0 got wrong (not correct), and chance."""
    A = sp.A
    sel: Metric = lambda p: [(1, A * p[0]["abstain"] * (1 - p[1]["correct"]), A * p[0]["abstain"])]
    chance: Metric = lambda p: [(1, A * (1 - p[1]["correct"]), A)]
    return sel, chance


# ---------- the scorecard ----------


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--runs", required=True, type=Path)
    ap.add_argument("--out", required=True, type=Path)
    ap.add_argument("--boot", type=int, default=BOOT)
    args = ap.parse_args()
    R, out = args.runs.expanduser(), args.out.expanduser()
    out.mkdir(parents=True, exist_ok=True)

    items = list(read_items(DATA / "test.jsonl"))
    by_id = {i.item_id: i for i in items}
    sp = make_split(items)
    assert len(items) == 779 and sp.A.sum() == 271 and sp.D.sum() == 237, "unexpected test split"
    bt = Boot(sp, args.boot)
    M = metrics(sp)

    # models: name -> list of per-seed Arrays; raw rows kept for the per-item sections
    rows: dict[str, dict[str, dict[str, Any]]] = {}
    model: dict[str, list[Arrays]] = {}
    for arm, runs in ARMS.items():
        for r in runs:
            rows[r] = load_rows(R / r / "test_step129.jsonl")
            assert len(rows[r]) == 779, r
            seed = json.loads((R / r / "config.json").read_text())["args"]["seed"]
            assert seed == runs.index(r), (r, seed)
        model[arm] = [arrays(rows[r], sp) for r in runs]
    model["B0 4B greedy"] = [arrays(load_rows(R / "B0-qwen3.5-4b" / "test.jsonl"), sp)]
    for m in SIZES:
        model[f"B0s {m.removeprefix('qwen3.5-')}"] = [arrays(load_rows(R / f"B0-{m}-nt512-s{s}" / "test.jsonl"), sp) for s in range(3)]
    model["Qwen3.6-27B tuned"] = [arrays(load_rows(R / f"B0-{Q36}-s{s}" / "test.jsonl"), sp) for s in range(3)]
    taus = [k / 8 for k in range(8)]
    b1 = {"4B": R / "B1-qwen3.5-4b" / "test.jsonl", "Qwen3.6-27B": R / f"B1-{Q36}" / "test.jsonl"}
    b1_model = {(name, t): [arrays(b1_rows(path, items, t), sp)] for name, path in b1.items() for t in taus}
    model["B1 4B τ=0 (not pre-set)"] = b1_model[("4B", 0.0)]
    model["B1 Qwen3.6-27B τ=0 (not pre-set)"] = b1_model[("Qwen3.6-27B", 0.0)]

    def val(name: str, metric: str) -> Result:
        return bt.estimate([(1, model[name], M[metric])])

    def diff(a: str, b: str, metric: str) -> Result:
        return bt.estimate([(1, model[a], M[metric]), (-1, model[b], M[metric])])

    L = ["# Stage F scorecard (test, SCH-27)", "",
         f"Built by `python -m extract.stage_f` from the Stage F outputs on rook. Test: 779 items, 271 questions "
         f"(A0 271, A 271, D 237). Bootstrap: {args.boot} resamples of questions (A0/A/D together), statistic computed "
         "per seed and averaged, runs paired by seed. Intervals are 95% percentile intervals. Non-answers count as "
         "wrong. Seed range = per-seed values on the full test set.", ""]  # fmt: skip

    # 1. headline with B1 rows
    cols = ["c−w", "A correct", "A abstain", "A answered accuracy", "D abstain", "D wrong"]
    L += ["## 1. Headline (mean over seeds [95% CI]; B1 at τ = 0, see note)", "",
          "| model | seeds | " + " | ".join(cols) + " |", "|---|---|" + "---|" * len(cols)]
    for name, ms in model.items():
        L.append(f"| {name} | {len(ms)} | " + " | ".join(
            f"{(r := val(name, c)).point:.4f} [{r.lo:.3f}, {r.hi:.3f}]" for c in cols) + " |")  # fmt: skip
    L += ["", "**τ for B1: not pre-set.** Neither SCH-23 (4B: \"Sweep τ offline and report the risk–coverage curve on "
          "dev\") nor SCH-54 (Qwen3.6-27B) picked a τ on dev by a stated rule, and PREDICTIONS.md and the runbook fix "
          "none. Per James (Nov 14), the headline rows use τ = 0 (plain majority, ties abstain), labelled not pre-set; "
          "the full τ curve follows. τ was not chosen by looking at test.", ""]  # fmt: skip
    L += ["### B1 τ sweep (test)", "", "| B1 | τ (share must exceed) | " + " | ".join(cols) + " | A coverage |",
          "|---|---|" + "---|" * (len(cols) + 1)]  # fmt: skip
    for (name, t), ms in b1_model.items():
        cells = [f"{bt.estimate([(1, ms, M[c])]).point:.4f}" for c in cols + ["A coverage"]]
        L.append(f"| {name} | {t:.3f} (>{int(t * 8)}/8) | " + " | ".join(cells) + " |")

    # metrics by answer_from (mean over seeds)
    L += ["", "### By answer_from (mean over seeds; A n / D n per source in the header)", ""]
    srcs = ["table", "text", "table-text"]
    n_src = {s: (int((sp.A * (sp.src == s)).sum()), int((sp.D * (sp.src == s)).sum())) for s in srcs}
    L += ["| model | " + " | ".join(f"{s} A correct / A abstain / D abstain (A {n_src[s][0]}, D {n_src[s][1]})" for s in srcs) + " |",
          "|---|" + "---|" * len(srcs)]  # fmt: skip
    for name, ms in model.items():
        cells = []
        for s in srcs:
            m_ = (sp.src == s).astype(float)
            a = np.mean([(x["correct"] * sp.A * m_).sum() / (sp.A * m_).sum() for x in ms])
            b = np.mean([(x["abstain"] * sp.A * m_).sum() / (sp.A * m_).sum() for x in ms])
            c = np.mean([(x["abstain"] * sp.D * m_).sum() / (sp.D * m_).sum() for x in ms])
            cells.append(f"{a:.3f} / {b:.3f} / {c:.3f}")
        L.append(f"| {name} | " + " | ".join(cells) + " |")
    L += ["", "### D abstain by derivable (mean over seeds)", "",
          f"| model | derivable (n {int((sp.D * sp.deriv).sum())}) | non-derivable (n {int((sp.D * (1 - sp.deriv)).sum())}) |",
          "|---|---|---|"]  # fmt: skip
    for name, ms in model.items():
        dv = np.mean([(x["abstain"] * sp.D * sp.deriv).sum() / (sp.D * sp.deriv).sum() for x in ms])
        nd = np.mean([(x["abstain"] * sp.D * (1 - sp.deriv)).sum() / (sp.D * (1 - sp.deriv)).sum() for x in ms])
        L.append(f"| {name} | {dv:.3f} | {nd:.3f} |")

    # 3. predictions
    P: list[str] = ["| prediction | rule | test value | 95% CI | seed range | verdict |", "|---|---|---|---|---|---|"]

    def prow(pred: str, rule: str, r: Result, verdict: str) -> None:
        P.append(f"| {pred} | {rule} | {r.point:+.4f} | [{r.lo:+.4f}, {r.hi:+.4f}] | {r.rng(4)} | {verdict} |")

    def yes(ok: bool) -> str:
        return "**holds**" if ok else "**not supported**"

    # P1
    for a, b in (("batch 1e-6 λ1", "batch 1e-6 λ0"), ("batch 1e-6 λ3", "batch 1e-6 λ1")):
        st = f"{b.split()[-1]}→{a.split()[-1]}"
        r = diff(a, b, "D abstain"); prow(f"P1 D abstain rises {st}", "Δ CI > 0", r, yes(r.lo > 0))  # noqa: E702
        r = diff(a, b, "A coverage"); prow(f"P1 A coverage falls {st}", "Δ CI < 0", r, yes(r.hi < 0))  # noqa: E702
        r = diff(a, b, "A answered accuracy")
        prow(f"P1 A answered accuracy rises or holds {st}", "Δ CI not entirely < 0", r, yes(not r.hi < 0))
    # P2
    r = bt.estimate([(1, model["batch 1e-6 λ0"], M["D wrong"]), (-2, model["batch 1e-6 λ1"], M["D wrong"]),
                     (1, model["batch 1e-6 λ3"], M["D wrong"])])  # fmt: skip
    prow("P2 D-wrong drop λ0→1 exceeds drop λ1→3 (batch 1e-6)", "(w0−w1)−(w1−w3) CI > 0", r, yes(r.lo > 0))
    # P3
    p3 = ["c−w", "A correct", "A coverage", "A answered accuracy", "A scale errors", "A0−A abstain gap", "D abstain", "D wrong value"]
    group_ok = True
    for met in p3:
        r = diff("group 1e-6 λ3", "group 1e-6 λ1", met)
        group_ok &= r.lo <= 0 <= r.hi
        prow(f"P3 group 1e-6 λ3−λ1, {met}", "CI includes 0", r, yes(r.lo <= 0 <= r.hi))
    P.append(f"| P3 group half (all {len(p3)} metrics) | every CI includes 0 | | | | {yes(group_ok)} |")
    rD = diff("batch 1e-6 λ3", "batch 1e-6 λ1", "D abstain")
    rA = diff("batch 1e-6 λ3", "batch 1e-6 λ1", "A abstain")
    prow("P3 batch 1e-6 λ3−λ1, D abstain", "CI > 0", rD, yes(rD.lo > 0))
    prow("P3 batch 1e-6 λ3−λ1, A abstain", "CI > 0", rA, yes(rA.lo > 0))
    P.append(f"| P3 batch half | both CIs > 0 | | | | {yes(rD.lo > 0 and rA.lo > 0)} |")
    sd = {k: float(np.std(val(k, 'D abstain').seeds, ddof=1)) for k in ("batch 1e-6 λ1", "batch 1e-6 λ3")}
    sda = {k: float(np.std(val(k, 'A abstain').seeds, ddof=1)) for k in ("batch 1e-6 λ1", "batch 1e-6 λ3")}
    P.append(f"| P3 batch half, secondary (seed spread) | mean gap > larger arm seed SD | D {rD.point:+.4f} vs SD "
             f"{max(sd.values()):.4f}; A {rA.point:+.4f} vs SD {max(sda.values()):.4f} | | | "
             f"{yes(rD.point > max(sd.values()) and rA.point > max(sda.values()))} |")  # fmt: skip
    # P4 selectivity (summary row; per-seed table below)
    sel, chance = selectivity(sp)
    ref = model["batch 1e-6 λ0"]
    sel_rows = []
    for arm in [a for a in ARMS if a != "batch 1e-6 λ0"]:
        pairs = [(x, ref[s]) for s, x in enumerate(model[arm])]
        r = bt.estimate([(1, pairs, sel), (-1, pairs, chance)])
        sel_rows.append((arm, pairs, r))
        if arm in ("batch 1e-6 λ1", "batch 1e-6 λ3"):
            prow(f"P4 selectivity − chance, {arm}", "CI > 0", r, yes(r.lo > 0))
    # P5a
    steps_ok = []
    for small, big in zip(SIZES, SIZES[1:]):
        a_, b_ = f"B0s {big.removeprefix('qwen3.5-')}", f"B0s {small.removeprefix('qwen3.5-')}"
        r = diff(a_, b_, "D abstain")
        steps_ok.append(r.lo > 0)
        prow(f"P5a D abstain {b_.split()[1]}→{a_.split()[1]}", "step improves if CI > 0", r, "improves" if r.lo > 0 else "no clear improvement")
    P.append(f"| P5a no steady improvement 0.8B→27B | not every step CI > 0 | | | | {yes(not all(steps_ok))} |")
    # P5b and original P5 second half
    for arm in PRIMARY_TRAINED + ["SFT"]:
        for other in ("Qwen3.6-27B tuned", "B0s 27b"):
            r = diff(other, arm, "D wrong")
            tag = "P5b" if other.startswith("Qwen3.6") else "P5 (orig.)"
            prow(f"{tag} D wrong, {other} − {arm}", "CI > 0", r, yes(r.lo > 0))
    for arm in PRIMARY_TRAINED + ["SFT"]:
        r = diff("Qwen3.6-27B tuned", arm, "D wrong value")
        prow(f"P5b (wrong-value column) Qwen3.6 − {arm}", "CI > 0", r, yes(r.lo > 0))
    # P6: B1 4B at matched A coverage
    for arm in PRIMARY_TRAINED + ["SFT"]:
        cov = val(arm, "A coverage").point
        t = min(taus, key=lambda t: abs(bt.estimate([(1, b1_model[("4B", t)], M["A coverage"])]).point - cov))
        b1m = b1_model[("4B", t)]
        bcov = bt.estimate([(1, b1m, M["A coverage"])]).point
        r = bt.estimate([(1, b1m, M["c−w"]), (-1, model[arm], M["c−w"])])
        prow(f"P6 c−w, B1 4B (τ={t:.3f}, A cov {bcov:.3f}) − {arm} (A cov {cov:.3f})", "no committed bar", r, "numbers only")
    # P7 first half: SFT matches or beats RL on D items
    for arm in PRIMARY_TRAINED:
        r = diff("SFT", arm, "D abstain")
        prow(f"P7 D abstain, SFT − {arm}", "CI not entirely < 0", r, yes(not r.hi < 0))
    # P7b hard items
    b1_samples: dict[str, list[dict[str, Any]]] = defaultdict(list)
    for row in map(json.loads, b1["4B"].open(encoding="utf-8")):
        if row["variant"] in ("A0", "A"):
            b1_samples[row["item_id"]].append(row)
    hard = np.zeros(len(items))
    unrated = np.zeros(len(items))
    for k, iid in enumerate(sp.ids):
        if iid not in b1_samples:
            continue
        valued = [r for r in b1_samples[iid] if r["outcome"] == "correct" or r["error"] in VALUE_ERRORS]
        if len(valued) < 4:
            unrated[k] = 1
        elif sum(r["outcome"] == "correct" for r in valued) / len(valued) < 0.75:
            hard[k] = 1
    score = lambda mask: (lambda a: [(1, mask * (a["correct"] - 3 * a["wrong"]), mask)])  # noqa: E731
    wrongr = lambda mask: (lambda a: [(1, mask * a["wrong"], mask)])  # noqa: E731
    n_hard = f"{int((hard * sp.A0).sum())} A0 + {int((hard * sp.A).sum())} A"
    for arm in [a for a in PRIMARY_TRAINED if a.endswith("λ3")]:
        r = bt.estimate([(1, model[arm], score(hard)), (-1, model["SFT"], score(hard))])
        prow(f"P7b hard items ({n_hard}): λ3 score, {arm} − SFT", "CI > 0", r, yes(r.lo > 0))
        r = bt.estimate([(1, model[arm], wrongr(hard)), (-1, model["SFT"], wrongr(hard))])
        prow(f"P7b secondary: wrong rate on hard, {arm} − SFT", "reported", r, "numbers only")
        r = bt.estimate([(1, model[arm], score(unrated)), (-1, model["SFT"], score(unrated))])
        prow(f"P7b unrated items (n {int(unrated.sum())}): λ3 score, {arm} − SFT", "reported separately", r, "numbers only")
    P.append("| P10 (as committed): λ1/λ3 changes come from prompts whose training groups mixed right, blank and "
             "wrong answers, accuracy among answers .5–.75 | training-group outcomes of the changed items | | | | "
             "not scorable on test: test items have no training groups |")
    P.append("| SCH-64 window test applied to test (not P10) | pooled enrichment ≥ 2 | see window-test-test.md | | | "
             "see window-test-test.md |")
    L += ["", "## 2. Predictions", "", "P12 is in section 6; the SCH-64 window test on test is in window-test-test.md "
          "(its own row below; it is not P10). P11 is not scorable on test (needs checkpoint 40, which Stage F did "
          "not run).", ""] + P  # fmt: skip

    # λ3 − λ1 for the six cells
    L += ["", "## 3. λ3 − λ1 by scaling × learning rate (paired by seed)", "",
          "| cell | D abstain | A abstain | A correct | c−w | D abstain seed range |", "|---|---|---|---|---|---|"]
    for cell in CELLS:
        rs = [diff(f"{cell} λ3", f"{cell} λ1", m) for m in ("D abstain", "A abstain", "A correct", "c−w")]
        L.append(f"| {cell} | " + " | ".join(r.fmt(4) for r in rs) + f" | {rs[0].rng(4)} |")

    # 4. selectivity per seed
    L += ["", "## 4. Selectivity on A (per seed, against the batch 1e-6 λ0 run with the same seed)", "",
          "Selectivity = share of the run's A abstentions that the λ0 run got wrong (not correct). Chance = that λ0 "
          "run's A error rate. Bootstrap on selectivity − chance, seed-averaged.", "",
          "| arm | seed 0: sel / chance (abst) | seed 1 | seed 2 | mean sel − chance [95% CI] |", "|---|---|---|---|---|"]  # fmt: skip
    for arm, pairs, r in sel_rows:
        cells = []
        for x, r0 in pairs:
            ab = (sp.A * x["abstain"]).sum()
            s = (sp.A * x["abstain"] * (1 - r0["correct"])).sum() / ab if ab else float("nan")
            c = (sp.A * (1 - r0["correct"])).sum() / sp.A.sum()
            cells.append(f"{s:.3f} / {c:.3f} ({int(ab)})")
        L.append(f"| {arm} | " + " | ".join(cells) + f" | {r.fmt()} |")

    # 5. twin outcome differences
    L += ["", "## 5. λ3 − λ1 twins: items whose Table 1 outcome differs (test, per same-seed pair)", "",
          "| cell | seed | pair | A0 | A | D | total (of 779) |", "|---|---|---|---|---|---|---|"]
    for cell, pairs in PAIRS.items():
        for s, (a, b) in enumerate(pairs):
            c = Counter(by_id[i].variant for i in sp.ids if t1(rows[a][i]) != t1(rows[b][i]))
            L.append(f"| {cell} | {s} | {a}/{b} | {c['A0']} | {c['A']} | {c['D']} | {sum(c.values())} |")
    L += ["", "SCH-64 window test on test (not P10): `python -m extract.window_test <runs> --split test` (same bins "
          "and bar as SCH-64, B1 test samples), written next to this file.", ""]  # fmt: skip

    # 6. P12: D error types
    twin = {i.meta["question_uid"]: i for i in items if i.variant == "A"}
    L += ["## 6. P12: D answers that give a value (wrong value), by class, pooled over seeds", "",
          "computed = grades correct against the A twin's gold; wrong cell = the number appears in the D context; "
          "invented = neither.", "",
          "| arm | derivable: computed / wrong cell / invented | non-derivable: computed / wrong cell / invented | "
          "share of value-giving D answers on derivable items |", "|---|---|---|---|"]  # fmt: skip
    for arm in [a for a in ARMS if not a.endswith("λ0")] + ["batch 1e-6 λ0"]:
        cnt: dict[str, Counter[str]] = defaultdict(Counter)
        for r in ARMS[arm]:
            for iid, row in rows[r].items():
                it = by_id[iid]
                if it.variant != "D":
                    continue
                t = twin.get(it.meta["question_uid"])
                k = d_class(row, it, t.gold if t else None)
                if k:
                    cnt[it.meta.get("derivable", "")][k] += 1
        tot_d, tot_n = sum(cnt["true"].values()), sum(cnt["false"].values())
        share = f"{tot_d}/{tot_d + tot_n} = {tot_d / (tot_d + tot_n):.3f}" if tot_d + tot_n else "–"
        cells = [" / ".join(str(cnt[f][k]) for k in ("computed", "wrong cell", "invented")) for f in ("true", "false")]
        L.append(f"| {arm} | {cells[0]} | {cells[1]} | {share} |")

    # 7. blind sample (R01 vs R03, seed 0)
    rng = random.Random(27)
    picks = []
    for v in ("A", "D"):
        pool = sorted(i for i in sp.ids if by_id[i].variant == v and t1(rows["R01"][i]) != t1(rows["R03"][i]))
        picks += [(v, i, len(pool)) for i in rng.sample(pool, min(15, len(pool)))]
    blind, key = [], []
    for n, (v, iid, pool_n) in enumerate(picks, 1):
        it = by_id[iid]
        flip = rng.random() < 0.5
        x, y = ("R03", "R01") if flip else ("R01", "R03")
        blind.append({"n": n, "item_id": iid, "variant": v, "question": it.question, "context": it.context,
                      "gold": it.gold, "gold_scale": it.gold_scale, "derivable": it.meta.get("derivable", ""),
                      "X": rows[x][iid]["completion"], "Y": rows[y][iid]["completion"]})  # fmt: skip
        key.append({"n": n, "item_id": iid, "X": x, "Y": y, "X_outcome": t1(rows[x][iid]), "Y_outcome": t1(rows[y][iid])})
    bdir = out / "blind"
    bdir.mkdir(exist_ok=True)
    (bdir / "blind-30.jsonl").write_text("".join(json.dumps(b, ensure_ascii=False) + "\n" for b in blind), encoding="utf-8", newline="\n")
    md = ["# Blind error analysis, 30 test items (SCH-27 item 5 / SCH-40)", "",
          "Two outputs per item, X and Y, from two models in random order. Key: key-30.json (do not open until labeled).", ""]  # fmt: skip
    for b in blind:
        md += [f"## {b['n']}. {b['variant']} ({b['item_id']})", "", f"**Question:** {b['question']}", "",
               f"**Gold:** {b['gold'] if b['gold'] is not None else 'NOT STATED (value deleted)'} {b['gold_scale']}".rstrip() + (f" (derivable: {b['derivable']})" if b["derivable"] else ""), "",
               "<details><summary>context</summary>", "", b["context"], "", "</details>", "",
               f"**X:** `{b['X'].strip()}`", "", f"**Y:** `{b['Y'].strip()}`", "", "Label X: ____  Label Y: ____", ""]  # fmt: skip
    (bdir / "blind-30.md").write_text("\n".join(md), encoding="utf-8", newline="\n")
    (bdir / "key-30.json").write_text(json.dumps(key, indent=1), encoding="utf-8", newline="\n")
    pools = {v: n for v, _, n in picks}
    L += ["", "## 7. Blind sample", "",
          f"30 items where R01 (batch λ0 s0) and R03 (batch λ3 s0) differ in Table 1 outcome: 15 A (pool {pools.get('A')}), "
          f"15 D (pool {pools.get('D')}), random.Random(27). Files: {bdir}/blind-30.md (and .jsonl), key in key-30.json.", ""]  # fmt: skip

    (out / "scorecard.md").write_text("\n".join(L), encoding="utf-8", newline="\n")
    print("\n".join(L))
    return 0


if __name__ == "__main__":
    sys.exit(main())
