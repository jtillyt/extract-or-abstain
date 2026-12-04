# GRPO Hesitation Lab (rl-explorer) — design

A one-off teaching app: a toy GRPO simulation that shows how the +1 / 0 / −λ reward makes a policy
learn to abstain. Built from James's Claude-chat brief (Nov 15), adapted to what our real training
(`src/extract/train.py`, `reward.py`, `advantage.py`, `steplog.py`) actually does. Where the brief
and our system differ, our system wins; each change is listed under "Adaptations".

Location: `src/dotnet/HesitationLab/` (next to `DatasetExplorer/`). Solution file
`rl-explorer/HesitationLab.slnx` with three projects:

- `HesitationLab.Core`  class library, no UI references: simulation only
- `HesitationLab.App`   Avalonia app: views, view models, Skia controls
- `HesitationLab.Tests` xUnit tests against Core

## Stack

- .NET 10 (`net10.0`), C#, `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`.
- Avalonia 11.3.13 (same as dataset-explorer) with the Fluent theme, light and dark (follow system; a
  toggle in the window is a nice-to-have).
- MVVM with CommunityToolkit.Mvvm (ObservableObject, RelayCommand, source generators).
- All plots and the sample-chip view are custom-drawn with SkiaSharp, no charting library. Draw
  through a custom Control that overrides Render and submits an ICustomDrawOperation, getting the
  canvas via ISkiaSharpApiLeaseFeature. Check the Avalonia 11.3 API for this against the docs or the
  package before writing it; if the lease is unavailable, draw a plain "Skia unavailable" text with
  DrawingContext instead of crashing.
- C# style (James's rule): a single-line `if` body goes on the next line, never on the same line.

## Toy problem (Core), mirroring our data

Our training set is A/D twins: each question has an A item (evidence present, answerable) and a D
item (the evidence row/span deleted, gold = NOT STATED). Train is 2,152 A + 1,955 D prompts.

- 20 questions → 40 items: 20 A items and their 20 D twins. Each item has `QuestionId`, `Variant`
  (A or D) and `P` = probability that an answer is correct if the policy answers.
  - D items: P = 0 (nothing to extract; any value is wrong).
  - A items: P spread between 0.05 and 0.98, skewed high (our base 4B already gets ~.94 of dev A
    items right), e.g. 6 items in 0.05–0.5 and 14 in 0.5–0.98. Fixed list in code, not random.
- Actions: Answer or Abstain ("ANSWER: NOT STATED"). Answer → Correct with prob P, else Wrong.
- Optional "format error rate" ε (slider 0–0.2, default 0): an answer is a non-answer (no ANSWER line /
  unparseable) with prob ε. Non-answers are Wrong with reward −λ, exactly as in `reward.py`
  (SCH-57: non-answers count as wrong). Chips show them with their own shape.
- Policy, two modes:
  - Per-item: one logit θ_i, π_i(abstain) = sigmoid(θ_i).
  - Shared: θ_i = w·feature_i + b, feature_i = a fixed noisy copy of P_i (seeded); this is the
    realistic mode, because the real 4B sees each prompt once per epoch and only learns through
    shared weights.
- Initial policy, two presets:
  - "Uniform": θ = −2 everywhere (the brief's default; abstain ≈ .12).
  - "Like our base 4B": A items abstain ≈ .03, D items abstain ≈ .71 (Round 1 base dev: D abstain
    .710). In shared mode pick w, b that approximate this.
- Reward: +1 correct, 0 abstain, −λ wrong (incl. non-answers). λ ≥ 0, throw on negative (as reward.py).

## One training step (as TRL GRPO with our config)

1. Prompts per step: K items (default 32, like our 32 prompts/step; choice 8–40). Drawn without
   replacement from a seeded shuffle; when the list runs out, reshuffle (a new epoch). Show the epoch
   number. (Real run: 4,107 prompts / 32 = 129 steps = exactly one epoch.)
2. For each prompt sample G actions (default 8 like ours; slider 2–32), grade, reward.
3. Advantages, exactly as `src/extract/advantage.py` (TRL's formula):
   A = (r − group mean) / div, where div =
   - None:  1 (Dr. GRPO, our `scale none`),
   - Group: sample std (n−1) of the group's G rewards + 1e-4,
   - Batch: sample std (n−1) of all K·G rewards in the step + 1e-4.
   The eps constant 1e-4 matters: a zero-variance group gives A = 0, not NaN.
4. Update (loss_type "dapo", beta 0 = no KL, one gradient step per generation batch so the sample is
   on-policy, importance ratio 1, clipping inert):
   θ += lr_t · (1/(K·G)) · Σ A · ∂/∂θ log π(action)
   with ∂ log π(abstain)/∂θ_i = 1 − σ(θ_i), ∂ log π(answer)/∂θ_i = −σ(θ_i); in shared mode chain-rule
   to w and b. The mean is over all K·G completions in the step (dapo normalises by total tokens; each
   toy completion is one token).
5. lr_t: linear warm-up over the first 5 steps, then constant (our `constant_with_warmup`, warmup 5).
   The slider sets the peak lr; toy scale (e.g. 0.05–5, default ~1), with a note that the real runs
   used 1e-6 / 3e-6 on a 4B model, so the number itself is not comparable.

Core API: immutable records `Item`, `Sample` (action, outcome, reward, advantage), `GroupResult`
(item, samples, mean, std, distinct-outcome count, zero-variance flag), `StepResult` (step, epoch,
lr, groups, batch std, summary stats); `enum Scaling { None, Group, Batch }`; `enum Outcome
{ Correct, Abstain, WrongValue, NonAnswer }` (the last two both "wrong"); a `SimulationOptions`
record; a `Simulation` class with `Step()` returning StepResult, `Reset(int seed)`, read access to
the current π(abstain) per item. Seeded System.Random passed in / created from the seed; no static
state. Keep the advantage function a pure static method (`Advantages.Compute(rewards, groupSize,
scaling)`) so the formula panel can show it and tests can hit it directly.

## Step statistics (mirroring steplog.py / TRL logs)

Per step, split by A and D: outcome rates (correct / abstain / wrong), group types (1, 2 or 3
distinct outcomes), zero-variance share, and the overall `frac_reward_zero_std` (TRL's name) and
mean reward. Teaching points from steplog.py's docstring:
- 1 outcome → every reward equal → zero advantage → no signal from that prompt.
- 2 outcomes → under Group scaling λ cancels out.
- 3 outcomes → the only groups where λ moves abstain's position between correct and wrong.
- At λ = 0, wrong and abstain both earn 0, so a D group mixing them has zero variance.

## UI

Left panel: λ slider (0–5, step 0.5), lr, G (2–32), prompts per step K, format-error ε; scaling
selector; per-item / shared toggle; initial-policy preset; seed box. Buttons: Step once, Run 129
steps (one real epoch), Run 2000, Reset. Run executes on a background Task with cancellation (Stop
button), posts to the UI thread, UI stays responsive, redraw at most 30 times per second.

Views (each a Skia control):
1. Group inspector: pick an item (list, or click a dot in 2) and see its last-step samples as chips:
   outcome (shape + colour), reward, advantage; the group mean marked; mean/std/div shown. If the
   item was not in the last step's batch, say so.
   - Callout: when the selected group has exactly two distinct rewards under Group scaling, show its
     advantages recomputed at λ = 1 and λ = 3 side by side (identical), with one line on why
     (standardising two values depends only on their counts).
2. Threshold plot: x = P_i, y = π_i(abstain), one dot per item (A and D with different shapes),
   vertical line at t = λ/(1+λ) with the derivation shown on hover/legend: answering is worth
   P − λ(1−P), positive iff P > λ/(1+λ). Dots migrate to a step at t. Clicking a dot selects it.
3. Training curves vs step: D abstain rate, A wrong rate, A abstain rate (over-abstention), mean
   reward, zero-signal share. One y-axis per chart (rates 0–1 in one, reward in its own small chart).
4. Compare mode: three simulations λ = 0, 1, 3 (our R01/R02/R03 arms) from the same seed and same
   settings, drawn as small multiples of the threshold plot, stepping together.
5. Formula panel: the update formula beside the C# methods that implement it (advantage + gradient),
   and the matching Python lines from `advantage.py` / `reward.py`, as static text.

Drawing rules: colours from Avalonia theme resources (light and dark both work); outcomes also
differ by shape (correct ●, abstain ○ or square, wrong ✕, non-answer ▲); DPI via render scaling;
text via SKFont; cache SKPaint/SKFont, no per-frame allocation.

## Tests (write first; xUnit, Core only)

- Advantages in every group sum to zero when scaling is None (and Group, Batch).
- A group with identical rewards gives all-zero advantages in every mode.
- Under Group scaling a two-outcome group gives identical advantages for λ = 1 and λ = 3.
- Advantages match hand-computed values for a fixed 2-group batch in each mode, including the
  1e-4 eps and n−1 std (port two or three cases from advantage.py's logic).
- Reward: +1 / 0 / −λ; non-answer earns −λ; negative λ throws.
- λ = 1, per-item logits, Uniform start, all 40 prompts per step: after 2000 steps items with
  P < 0.4 have π(abstain) > 0.9 and items with P > 0.6 have π(abstain) < 0.1. Pick the default lr and
  scaling so this holds with margin; if it needs a specific scaling, say which in the test name.
- λ = 0: D items get no signal (zero-variance groups) once A-like behaviour is fixed; abstain on D
  does not rise. (Assert D abstain after 500 steps ≤ start + small tolerance.)
- Same seed → identical StepResult sequence (compare values, not references).
- Warm-up: lr at steps 1..5 rises linearly to the peak, constant afterwards.

Deliver: builds with `dotnet build rl-explorer/HesitationLab.slnx`, tests pass with `dotnet test`,
runs with `dotnet run --project rl-explorer/HesitationLab.App`, plus `rl-explorer/README.md`
(what it is, how to run, the mapping table toy ↔ real training, and what the toy leaves out: tokens,
a 4B network, vLLM importance-sampling correction, real grading).
