# GRPO Hesitation Lab (rl-explorer)

A small teaching app: a toy GRPO simulation showing how the +1 / 0 / −λ reward teaches a policy to
abstain ("ANSWER: NOT STATED") on items it would probably get wrong. It mirrors what our real training
(`src/extract/train.py`, `reward.py`, `advantage.py`, `steplog.py`) does, on 20 A/D question twins
instead of 4,107 prompts and a 4B model. Design: [docs/design.md](docs/design.md).

![screenshot](docs/screenshot.png)

## Run

```
dotnet build rl-explorer/HesitationLab.slnx
dotnet test  rl-explorer/HesitationLab.slnx
dotnet run --project rl-explorer/HesitationLab.App
```

.NET 10, Avalonia 11.3.13 (Fluent, light / dark / follow system), CommunityToolkit.Mvvm, SkiaSharp
(through Avalonia's Skia lease, no charting library), AvaloniaMath 2.1.0 (XamlMath) for the LaTeX formulas.

Projects:

- `HesitationLab.Core`: the simulation (no UI references): rewards, advantages, schedule, policy, step stats,
  plus `GroupFormulas`, which writes the inspector's formulas as LaTeX strings.
- `HesitationLab.App`: the Avalonia app; plots are custom Skia controls.
- `HesitationLab.Tests`: xUnit tests against Core; the formula tests also parse every LaTeX string with
  XamlMath's parser (the one the app's `FormulaBlock` uses).

## What you can do

- Left panel: λ, peak lr, G, K, format-error rate ε, advantage scaling, per-item / shared policy, initial
  policy preset, seed. Step once, run 129 steps (one real epoch), run 2000, stop, reset. Runs go on a
  background task and redraw at most ~30 times per second.
- **Go to step N**: runs at full speed to step N. Ahead of the current step it steps forward; otherwise it
  resets (same seed) and replays. The simulation is fully seeded, so the same seed and settings reach the
  same step N every time, including after a restart (test `Reset_then_n_steps_matches_a_fresh_simulation`).
  If you changed λ, lr, G, K, ε or scaling partway through a run, it replays from step 0 with the current
  settings and says so, since that history can't be reproduced.
- **Resizable layout**: drag the bar between the plots and the right column, the bar between the top and
  bottom rows, and the bar inside the group inspector that splits the samples / reward line / scaling
  callout (top) from the formulas (bottom). Each part of the inspector scrolls on its own.
- **Threshold plot**: one dot per item, x = P (chance an answer is right), y = π(abstain), with the
  break-even t = λ/(1+λ). Answering is worth P − λ(1−P), positive iff P > t, so a trained policy
  approaches a step at t. Click a dot to inspect it.
- **Group inspector**: the selected item's G samples from the last step (outcome shape and colour,
  reward, advantage), the group mean on a reward line, mean / std / divisor. Below that, for every group,
  a box recomputes the same samples' advantages at λ = 1 and λ = 3 (one row per outcome with its sample
  count, plus the change), under the current scaling; Batch recomputes the whole step's std. Its heading
  says which case it is: two rewards under Group scaling (λ cancels; the 4th decimal moves only because of
  the 1e-4 eps), no wrong sample (λ never enters), λ changes the advantages (three outcomes under Group, any
  wrong under None, any step under Batch), or one outcome (all zero).
  Below that, typeset formulas for the group, each as a symbolic line and then the same expression with
  the step's numbers: mean μ, sample std σ, divisor d for the scaling mode, one advantage per outcome, the
  score function at the π the samples were drawn with, the sum S, this group's Δθ_i (or its share of Δw,
  Δb in shared mode), and the reward. Reward values take the outcome colours; μ, σ/d, ε, λ, η and π each
  have one colour that the symbol and its number share, in light and dark themes.
  Screenshots: [dark](docs/formulas-dark.png), [light](docs/formulas-light.png).
- **Zoom**: Ctrl + mouse wheel, Ctrl + = / + / numpad +, Ctrl + − / numpad −, Ctrl + 0 to reset; 50–300 % in
  10 % steps. The whole window is laid out again at the new scale, so plots and formulas stay sharp
  ([150 %](docs/zoom-150.png)).
- **Training curves**: D abstain, A wrong, A abstain (over-abstention), zero-signal share, mean reward.
- **Last step**: steplog.py's per-step stats split by A and D (outcome rates, 1/2/3-outcome groups,
  zero-variance groups, `frac_reward_zero_std`, mean reward).
- **Compare λ = 0 / 1 / 3**: our R01 / R02 / R03 arms as three simulations, same seed and settings,
  stepped together with the main run.
- **Formulas**: the update rule, the C# that implements it and the Python it mirrors.

## Copy as Markdown (group inspector)

The **Copy as Markdown** button beside the item picker copies the selected item's last-step group: a header
(λ, scaling, G, K, lr, π the samples were drawn with), a Samples table (outcome, r, A), the stats line, the
λ = 1 vs λ = 3 table with its heading and explanation, and every formula as its own `####` section with the
symbolic line and the numbers line(s) each in `$$ … $$` (display math, centred). Colours use
`	extcolor{#RRGGBB}{…}` (KaTeX / MathJax) in the light palette. Nothing is copied if the item was not in the
last step.

## Export for Claude chat

Left panel, under "Export for Claude chat": type what you expected and what surprised you, then press
**Copy snapshot (JSON)** (enabled while no run is going). The clipboard gets one JSON object:

- `app`: version string (`LabExport.AppVersion`; bump it when the app's behaviour changes).
- `note`: your line.
- `settings`: λ, scaling, G, K, peak lr, warm-up, lr used at this step, ε, policy mode (with w, b in shared
  mode), initial policy, seed, step, epoch. These are the settings the last step ran with; if you changed a
  slider since, the new values are in `pendingSettings` (they apply from the next step).
- `group`: the selected item. If it was in the last batch: θ and π(abstain) before (what the samples were
  drawn from) and after the update, each sample's outcome, r, A and ∂log π/∂θ, the mean, std (n−1), eps
  1e-4, the divisor actually used and its rule, the batch std, and S = Σ A·∂log π/∂θ (per-item mode:
  θ after − θ before = lr_t/(K·G)·S). Otherwise `inLastBatch: false` and the current θ and π.
- `lastStep`: per A and D the outcome rates, share of 1-, 2- and 3-outcome groups and zero-variance groups;
  overall frac_reward_zero_std, mean reward, batch std. `null` before the first step.
- `policy`: every item's P, θ and π(abstain) now (the threshold plot as numbers).

## Toy ↔ real training

| Toy (this app) | Real training |
|---|---|
| 20 questions → 20 A items + 20 D twins | 2,152 A + 1,955 D train prompts (A/D twins) |
| A item: fixed P in .05–.98 (6 below .5, 14 above) | base 4B gets ~.94 of dev A items right |
| D item: P = 0 (nothing to extract) | D: evidence deleted, gold = NOT STATED |
| Action Answer / Abstain; Answer correct with prob P | sampled completion, graded by `extract.grader` |
| ε: an answer is a non-answer, reward −λ | no ANSWER line / unparseable → −λ (SCH-57) |
| reward +1 / 0 / −λ, λ < 0 throws | `reward.py` `reward()` |
| K prompts per step (default 32), seeded shuffle, reshuffle per epoch | 32 prompts per step, 129 steps = one epoch |
| G samples per prompt (default 8) | `num_generations = 8` |
| `Advantages.Compute`: (r − mean)/div, div = 1, group std + 1e-4, batch std + 1e-4 (n−1 std) | TRL `scale_rewards` none / group / batch; `advantage.py` |
| update θ += lr·(1/(K·G))·Σ A·∂log π | `loss_type="dapo"`, `beta=0`, one gradient step per batch |
| lr warm-up 5 steps then constant | `constant_with_warmup`, `warmup_steps=5` |
| peak lr ~2 (toy scale) | 1e-6 / 3e-6 on the 4B model (not comparable) |
| per-item logit θ_i, or shared θ = w·feature + b | one 4B network; each prompt seen once per epoch |
| "Like our base 4B" preset: A abstain .03, D abstain .71 | Round 1 base dev: D abstain .710 |
| step stats (outcome rates, 1/2/3-outcome groups, zero-var) | `steplog.py` `step_stats()`, `steps.csv` |
| λ = 0 / 1 / 3 compare arms | R01 / R02 / R03 |

## What the toy leaves out

- **Tokens.** A toy completion is one action, so "per-token" and "per-sequence" normalisation coincide;
  the real dapo loss averages over completion tokens of very different lengths.
- **A 4B network.** The policy is one logit per item (or a 2-parameter logistic over a noisy copy of P),
  not a transformer that generalises across prompts in unknown ways. The lr is on a different scale.
- **vLLM importance-sampling correction.** Real samples come from vLLM, whose numerics differ slightly
  from the trainer's; TRL corrects for that. The toy samples exactly from the current policy (ratio 1).
- **Real grading.** Correctness here is a coin flip with probability P; the real grader parses the
  ANSWER line, normalises numbers, scale and sign, and can disagree with a human.
- Also: the Adam optimiser (the toy is plain SGD), gradient clipping, gradient accumulation micro-batches,
  and prompts that differ in anything but P.

## Notes

- Default lr is 2.0 with Group scaling: the spec's convergence test (λ = 1, per-item, Uniform start, all 40
  prompts per step, 2000 steps) needs it. Over 10 seeds the hardest items reached π(abstain) ≥ .965 for
  P < .4 and ≤ .028 for P > .6 (thresholds .9 / .1). At lr 1 the P = .36 item only reaches ~.85.
- lr warm-up follows the spec (lr at step t = peak·t/5). HF's scheduler applies lr 0 on the very first
  optimiser step and logs the post-step value, so the real applied lr lags the logged one by one step.
- The toy's own epoch counter turns over every 40 prompts; "129 steps" is one pass over the real 4,107.
