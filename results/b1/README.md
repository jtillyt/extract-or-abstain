# B1: sample agreement, base Qwen3.5-4B, dev (SCH-23)

8 samples per dev item (A0, A, D), temperature 1.0, 128-token cap, thinking off, frozen prompt and grader,
vLLM seed 0. Run 2026-11-09 on rook (commit 1960f3d, `evaluate.py --samples 8 --temperature 1.0`).
Analysis (from the repository root): `python -m extract.b1 runs/B1-qwen3.5-4b/dev.jsonl --items data/processed/dev.jsonl
--out results/b1/plots --points runs/R?? --greedy runs/B0-qwen3.5-4b/dev.summary.json`.

Policy: answer with the majority value when its share of the 8 samples exceeds τ, else NOT STATED. Correct
samples count as one value, NOT STATED as one, wrong answers by parsed magnitude. A tie at the top, or a
NOT STATED majority, abstains. **Samples with no ANSWER line or an unparseable one never agree with anything.**

Per-sample rates (no voting): A correct .807, abstain .024, wrong .169 (254 of 2,272 A samples have no
ANSWER line); D abstain .626.

The sweep: see `b1-dev-sweep.md` and `plots/b1_risk_coverage.png`.

**Open rule choice (needs James):** if non-answer samples instead count as one shared value (a wrong answer
when it wins), D abstention at τ=0 falls from .894 to .722 and A abstention rises from .028 to .070 (ties).
Under the rule above, 49 of 245 D items abstain although fewer than 4 of 8 samples said NOT STATED,
because the rambling samples split the vote.
