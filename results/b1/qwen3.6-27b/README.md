# B1: sample agreement, Qwen3.6-27B, dev (SCH-54)

8 samples per dev item (A0, A, D) at the frozen SCH-54 config: thinking on, T 1.0, top_p 0.95, top_k 20,
presence_penalty 0, 16,384-token cap, bf16, vLLM seed 0, frozen prompt and grader, graded on the text after
`</think>`. Run 2026-11-12 13:08–15:17 on rook GPU 0 (commit e350241, 7,632 s of generation = 2.1 GPU-h).
Analysis:
`python -m extract.b1 runs/B1-qwen3.6-27b-th-t10-c16k/dev.jsonl --items data/processed/dev.jsonl
--out results/b1/qwen3.6-27b --greedy runs/B0-qwen3.6-27b-th-t10-c16k-s0/dev.summary.json
--label "Qwen3.6-27B (thinking, T 1.0)" --greedy-label "Qwen3.6-27B one sample, seed 0 (B0)" --points runs/R01 … R15`.

Same voting policy as the 4B B1 (`../README.md`): majority value when its share of the 8 samples exceeds τ,
else NOT STATED; samples with no ANSWER line or an unparseable one never agree with anything.

Per-sample rates (no voting): A correct .943, abstain .007, wrong .050; A0 correct .935; D abstain .905
(derivable .886, non-derivable .946). 25 of 6,504 samples have no ANSWER line; no sample hit the cap.
Mean output length about 1,200 tokens.

The sweep: `sweep.md` and `b1_risk_coverage.png`. At τ=0: A correct .961, coverage .986, answered accuracy
.975, D abstain .922. Raising τ trades A coverage for D abstention along a shallow curve (τ=.875: A correct
.877, D abstain .959). The trained 4B λ>0 runs sit on this curve for D abstention at the same coverage, and
.005–.015 below it in A answered accuracy.

The open SCH-57 rule barely matters here: if non-answer samples count as one shared value, τ=0 gives A
correct .940, coverage .975, D abstain .918 (vs .961 / .986 / .922), since few samples lack an answer.
