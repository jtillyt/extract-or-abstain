# Results

Tables, figures and reports built from the run outputs in `runs/`, one folder per stage of the experiment.

| Folder | Contents |
|---|---|
| `round1/` … `round5/`, `stageC/`, `stageD/` | Training rounds: dev curves and training-health figures (`plots/`), and the round reports |
| `b1/` | Majority-voting (B1) risk–coverage sweeps for Qwen3.5-4B and Qwen3.6-27B |
| `dev-analyses/` | Dev-set analyses: selectivity, scaling × learning-rate grid, checkpoint swing, window test |
| `sch59/` | Table 1 over training steps for the seed-0 runs |
| `sft/` | A sample of raw SFT dev outputs |
| `tables/` | Measurement tables on dev |

The test-set scorecard and tables are in `runs/stageF-analysis/` (not in git, because they sit with the test
outputs); `scripts/rescore_check.py` checks them against the saved outputs.

## Rebuilding the figures

`python -m extract.plots <round dir>` reads a round's run logs from `<round dir>/data/<run>/` (`steps.csv`,
`trainer_log.jsonl`, `config.json`, `dev_step<k>.summary.json`, and `B0-<model>/dev.summary.json`) and writes
`<round dir>/plots/`. Those files are all in `runs/<run>/`: copy the runs of a round into a `data/` folder to rebuild
its figures.

| File | Shows |
|---|---|
| `dev_curves.png` / `.csv` | Dev metrics for each checkpoint, with step 0 as the base model. A correct, A abstain, A accuracy when answering, and D abstain overall, on non-derivable items and on derivable items. |
| `train_outcomes.png` | Outcome rates of the training samples (temperature 1.0) at each step, for A and D. |
| `train_reward_loss.png` | Mean reward, reward std, loss and grad norm. With β=0 and the DAPO loss, the loss sits near zero and does not measure convergence. |
| `group_types.png` | Fraction of groups with 1, 2 or 3 distinct outcomes. A group with one outcome contributes no gradient. |
| `train_health.png` | Entropy, completion length, how often the 32-token cap was hit, the log-prob gap between vLLM and the trainer, the importance-sampling ratio, and seconds per step. |
| `baselines_dev.png` | B0 baselines across model sizes. |
