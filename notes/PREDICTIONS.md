# Predictions (preregistered before Round 1)

> Note added 2026-12-03, when the project moved to this repository: the text below is unchanged. Its paths are those
> of the original repository: `data/built/` is now `data/processed/`, `extract_info/` is now `results/`, and
> `docs/smoke-results.md` (the summary of the pilot runs) is not included here.

Written Nov 7, 2026, before any training on the frozen data (`data/built/manifest.json`). These were
written after dev-set pilots on rough data (`docs/smoke-results.md`), and the report will say so.

1. **λ under batch scaling:** as λ goes 0 → 1 → 3, D abstention rises, A coverage falls, and answered
   accuracy on A rises or holds.
2. **Diminishing returns:** D hallucination drops more from λ=0 to 1 than from 1 to 3.
3. **Mechanism:** under group scaling, λ=1 and λ=3 differ by less than the seed-to-seed spread on every
   dev and test metric. Under batch scaling, λ=3 abstains more than λ=1 on D and A, by more than the
   seed spread.
4. **Selectivity:** for 4B at λ > 0, abstentions on A concentrate on items the λ=0 run got wrong, with
   selectivity clearly above λ=0's A error rate.
5. **Size alone:** prompted D abstention does not improve steadily with size from 0.8B to 27B, and the
   trained 4B hallucinates less on D than every prompted model, including 27B.
6. **Thresholding:** B1 on the base 4B is competitive with the trained model at matched coverage, but
   costs 8× the inference.
7. **If the SFT baseline runs:** SFT matches or beats RL on D items, and RL beats SFT on hard A items at
   λ=3.

## Competing expectation (recorded at approval, Nov 7, 2026)

James expects the λ=1 to λ=3 difference to be close to zero under GRPO in general, not only under
group scaling, since standardizing advantages largely cancels the size of the wrong-answer penalty.
This competes with the batch-scaling half of prediction 3; Rounds 1 and 2 decide between them.

## Stage D predictions S0–S4 (recorded Nov 8, 2026, 11:52 pm CT)

Copied here on Nov 12 from PM card SCH-30, where they were logged at 11:52 pm CT on Nov 8 (05:52 UTC
Nov 9). Timing: Round 4 launched at ~8:20 pm CT, so these came **after launch but before any Stage D
result was seen**. They are James's calls.

Running design: runbook Stage D on Qwen3.5-4B with group scaling, λ ∈ {1, 3}, seeds 0–2, all else as
Stage C. Comparison: Stage C batch-scaled runs, same seeds. Batch gap λ3−λ1 on D abstain = +.015 (paired
SD across seeds ≈ .013, SE ≈ .007).

- **S0 (implementation check):** under group scaling, a group's advantages depend only on its outcome
  counts, not on λ (up to TRL's ε). Every D group has at most 2 outcomes (abstain 0, wrong −λ), so D
  groups get identical advantages at λ1 and λ3. Verify from the training logs.
- **S1 (≈ P8):** group-scaled gap λ3 − λ1 on D abstain is > 0 and < .015 (3-seed mean).
- **S2 (≈ P9, interaction):** batch gap − group gap > 0, expected ≈ .010–.015. Group scaling removes the
  batch-only channel (a push that grows with λ in 2-outcome groups) and leaves only the 3-outcome A
  groups (7–9% early, ~0 by mid-run). Power: SE ≈ .01 with 3 seeds per arm, so expected to be
  inconclusive.
- **S3 (counts against the mechanism):** S0 passes, but the group-scaled D gap is ≥ .015 on the 3-seed
  mean AND positive on 3/3 seeds. About a 5% chance if the true group gap is ~.003.
- **S4 (exploratory, no verdict):** group vs batch scaling at the same λ. Ballpark push on the lone
  wrong answer in a 7-abstain/1-wrong D group:
  - group scaling: −2.47 at any λ (sample std, as TRL computes it; −2.65 with population std)
  - batch scaling: −0.875λ/σ_batch, with σ_batch ≈ .54 at λ1 and ≈ .69 at λ3 (assumes roughly half A,
    half D, ~2% wrong late in training) → −1.6 at λ1, −3.8 at λ3

  Direction: group-scaled D abstain ≥ batch at λ1, ≤ batch at λ3. Group scaling squeezes the λ gap from
  both sides. Rough; the reward mix is assumed, not measured.

**Decision rule: decided Nov 14** (after the dev results were seen); see "Nov 14, 2026 decisions" below.
The paired bootstrap over questions, clustered by question, is primary; the seed spread is reported
alongside.

## Nov 12, 2026 additions (PM cards SCH-56, SCH-53, SCH-22)

### P5 split into P5a and P5b (James, Nov 12)

Original P5 (Nov 7, unchanged above): prompted D abstention does not improve steadily with size from 0.8B to
27B, and the trained 4B hallucinates less on D than every prompted model, including 27B.

The split was made on Nov 12, **after** the dev B0 results for Qwen3.5 0.8B–9B and Qwen3.8-27B had been seen.

- **P5a (size):** with prompting alone, D abstention does not improve steadily with size across Qwen3.5
  0.8B, 2B, 4B, 9B and 27B, all run with the same settings (decoding rule fixed on SCH-55).
- **P5b (strong baseline):** the trained 4B hallucinates less on D than Qwen3.6-27B at its tuned best-shot
  settings (tuned on dev and frozen before Stage F, SCH-54).

### P7, second half: "hard A items" (James, Nov 12, ~10:47 am CT)

Recorded before any SFT result broken down by these groups had been seen.

> Hard A items: A0 and A items on which, among the base 4B's B1 samples that gave a value (at least 4 of
> 8), fewer than 75% are correct (dev: 14 A0, 14 A). On hard items, RL at λ = 3 scores higher than SFT on
> the λ = 3 score (+1 correct, 0 NOT STATED, −3 wrong), averaged over seeds. Expected to be underpowered;
> reported with a bootstrap interval clustered by question. Items with fewer than 4 value-giving samples
> are reported separately.

- "Fewer than 75%" is strict, so 6 of 8 (exactly .75, where the λ = 3 rule is indifferent) is not hard.
- On test, hard items are defined from the Stage F B1 test samples with the same rule.
- The secondary metric is the wrong-answer rate on hard items.
- A value-giving sample is a correct one or a wrong one with a value, scale or sign error. NOT STATED, no
  ANSWER line and unparseable samples are not value-giving.

### P10–P12 (from the plan doc, SCH-22)

**Timing:** SCH-22 asked for these to be committed before the Round 2–3 results were read. That didn't
happen: they are committed on Nov 12, **after** the dev results of Stages C and D. P11 and P12 also came
from looking at Round 1, so the report calls them exploratory.

- **P10 (where λ acts):** the items on which λ 1 and λ 3 runs differ come from prompts whose training
  groups mixed right, blank and wrong answers, with accuracy among answers between 0.5 and 0.75.
- **P11 (spillover, exploratory):** at 4B, selectivity at step 40 is lower than at step 129, because
  abstention learned on D spreads to A and A training pulls it back. (Seen before writing: R03 A abstention
  .106 → .113 → .067.)
- **P12 (derivable D items, exploratory):** most remaining D hallucinations are on derivable items, and
  those answers copy another cell rather than compute the gold. (First half seen before writing: D
  abstention .92–.93 derivable vs .99–1.00 non-derivable.)

### Measurement tables (James approved Nov 12; pre-registered before Stage F)

Computed for every model on dev now and on test in Stage F.

**Table 1, what the model did.** Counts and rates, mean ± SD over seeds.
- Rows: A0; A; D derivable; D non-derivable.
- Columns: **Correct** (on D-derivable rows: the output equals the deleted gold value, i.e. computed);
  **Wrong value** (includes scale errors); **NOT STATED**; **No usable answer** (blank, no ANSWER line,
  unparseable, or a hedge/range).

**Table 2, the form of the number.** A0 and A items whose digits were right, counts pooled across seeds.
- Rows: gold has a scale (thousand / million / billion / percent); gold has no scale.
- Columns: **Scale stated correctly** (grader rule 2 or 3); **Bare** (rule 1); **Wrong scale** (on no-scale
  rows: a scale was added).
- "Right digits" means the same significant digits as gold, including a magnitude off by a nonzero power
  of ten (e.g. "2.9 million" or "0.029" when the gold is 2.9%).

**Derived metric, correct with units:** over A items, scale stated correctly on scaled items plus all
correct answers on unscaled items. "Unit" means TAT-QA scale only; currency and count units are not
annotated. Every item flagged "wrong scale" is written to a file for a hand check, since TAT-QA scale
labels can be noisy.

## Nov 14, 2026 decisions (James, 12:52 pm CT; PM cards SCH-57, SCH-63)

All of these were made **after** the dev results had been seen (every training run was final by then:
R01–R45), and the paper says so. None of them involved the test split, which was still sealed.

### Decision rule (SCH-57 item 1)

**Primary:** paired bootstrap over questions, clustered by question. The A0, A and D variants of a
question are resampled together, using seed-averaged outcomes (runs paired by seed), 10,000 resamples. A
difference is real if the 95% interval excludes 0. **Reported alongside:** the seed range and mean ± SD.
Prediction 3's "more than the seed spread" wording is therefore scored with the bootstrap as primary and
the seed spread as the secondary reading.

### Non-answers (SCH-57 items 2 and 3)

- **"No usable answer" counts as wrong everywhere**, matching the training reward. On D, it counts as not
  abstaining: it is wrong in c−w and in the headline D-wrong rate. Table 1 still shows it in its own
  column. In the prose, "hallucination" refers to the wrong-value column (a writing choice).
- **B1 vote rule:** non-answer samples form one shared value. If that value wins the vote, the item is
  graded wrong.

### P7 primary set (SCH-57 item 4)

The **lr 1e-6 RL runs are the primary RL set** (batch R01–R09, group R10–R15, none R28–R33). The lr 3e-6
runs are secondary (batch R21, R23–R27; group R34–R39; none R40–R45). The paper reports the learning-rate search (the SCH-61 sweep and the SCH-63 grid) as the attempt
to find a better rate for RL.

### SCH-63 predictions Q1–Q4 (scaling × lr grid at lr 3e-6) and verdicts

**Timing:** Q1–Q3 were written Nov 13, 2:32 pm CT, and Q4 at 3:12 pm CT, before any SCH-63 run (R34–R45)
had started, but **after** the dev results for lr 1e-6 (batch and group) and for batch at 3e-6 (SCH-61,
including R26's late swing) had been seen. Q4 was written after the swing table for the existing arms.
James had not read the SCH-62 round 1 interim when he wrote Q1–Q3. Scored on dev, checkpoint 129, all
12 runs, no exclusions.

**R42 (none, 3e-6, λ1, seed 2):** collapsed mid-run (dev A abstain .018 at checkpoint 80, .736 at 100,
.032 at 120, .039 at 129) and recovered. Decision: **R42 stays**, in Stage F and in the Q4 scoring, as
is. This is the rule already applied to R26: score the fixed checkpoint 129, no exclusions. The collapse
is reported as an instability example, and the Q4 number without R42 is reported alongside.

| | Prediction (scored rule) | Result | Verdict |
|---|---|---|---|
| Q1 | λ3 − λ1 D-abstain gap (3-seed mean, paired) < .03 for group and for none | none +.000; group **+.049** (+.065, +.049, +.033) | **Not supported** (group fails) |
| Q2 | none and batch within .02 on D abstain and A correct; λ1 primary; λ3 also by per-seed medians | λ1: D +.007, A correct −.004; λ3 means hold; λ3 median A correct −.025 | **Holds** on the primary (λ1); λ3 median A correct misses |
| Q3 | mean graded-outcome differences between same-seed λ1/λ3 twins lower for group than batch | group 50.7 vs batch 57.3; without seed-1 pair 59.0 vs 26.0 | **Holds narrowly**, not robust (reverses without seed 1) |
| Q4 | none: λ3 mean max swing ≥ λ1 + .02; group: within .01; flagged at λ3 none ≥ group | none .026 vs .272 (−.247; without R42 λ1 .049, still fails); group .063 vs .045 (+.019) | **Not supported** on either half, with or without R42 |

Reading for the paper (James): instability at 3e-6 is sporadic (R26, R42, and R37 just under the flag);
it tracks the learning rate, not λ. Tables: `extract_info/dev-analyses/sch63-scaling-lr-grid.md`.
