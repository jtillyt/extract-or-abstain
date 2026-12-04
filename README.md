# Extract or Abstain

[![DOI](https://zenodo.org/badge/DOI/10.5281/zenodo.24816645.svg)](https://doi.org/10.5281/zenodo.24816645)

Does a ternary reward (+1 correct, 0 abstain, −λ wrong) in GRPO teach a model to abstain when the answer is not in
the document? Repository layout, language folders and working rules are in `AGENTS.md`.

- **Paper:** *Extract or Abstain: Teaching Abstention on Numeric Extraction with a Ternary GRPO Reward*, James
  Thomas. Preprint v0.9: [PDF](https://github.com/jtillyt/extract-or-abstain/releases/tag/v0.9-preprint),
  archived on Zenodo with the code as [10.5281/zenodo.24816647](https://doi.org/10.5281/zenodo.24816647)
  (all versions: [10.5281/zenodo.24816645](https://doi.org/10.5281/zenodo.24816645)); arXiv link to follow.
  LaTeX source in `paper/latex/`
- **Model:** [jtillyt/extract-or-abstain-qwen3.5-4b](https://huggingface.co/jtillyt/extract-or-abstain-qwen3.5-4b)
  (R25, checkpoint 129)
- **Data:** [jtillyt/extract-or-abstain](https://huggingface.co/datasets/jtillyt/extract-or-abstain)
  (A0 / A / D variants of TAT-QA)

Code for building the data set, training Qwen3.5-4B with GRPO (and the SFT baseline), evaluating models,
and scoring the outputs into the paper's tables.

## Layout

| Path | What it is |
|---|---|
| `src/dotnet/DataBuild/` | Builds the A0 / A / D variants from TAT-QA (C#, .NET 10), with a C# port of the grader for the leak check |
| `src/python/extract/grader.py` | Grades an output's last line, `ANSWER: <value>` or `ANSWER: NOT STATED` |
| `src/python/extract/reward.py` | The ternary reward: +1 correct, 0 NOT STATED, −λ otherwise |
| `src/python/extract/prompt.py`, `configs/prompt.txt` | The frozen prompt |
| `src/python/extract/train.py` | GRPO training (TRL, colocated vLLM) |
| `src/python/extract/sft.py` | SFT baseline on gold labels |
| `src/python/extract/evaluate.py` | Evaluation with vLLM (greedy, sampled, or 8 samples for majority voting) |
| `src/python/extract/b1.py` | Majority voting (B1) over the 8 samples |
| `src/python/extract/tables.py`, `src/python/extract/scorecard.py` | Measurement tables and the test scorecard (bootstrap clustered by question) |
| `src/python/extract/dev_analyses.py`, `src/python/extract/window_test.py` | Selectivity, D error classes, window test (used by the scorecard) |
| `src/python/extract/sft_select.py`, `src/python/extract/q36_grid.py` | Dev selection: the SFT learning rate and the tuned Qwen3.6-27B settings |
| `src/python/extract/swing.py` | Checkpoint-to-checkpoint swing on dev (training stability) |
| `src/python/extract/selfcheck.py` | Checks the built data (schema, leaks) |
| `scripts/` | Model download, training, and evaluation scripts |
| `src/python/tests/` | Unit tests; `src/python/tests/grader_cases.json` is shared by the Python and C# graders |

## 1. Data

Run every command from the repository root. `uv sync` installs the `extract` package into `.venv`, so
`uv run python -m extract.<module>` works without further setup.


TAT-QA is not included. Clone [TAT-QA](https://github.com/NExTplusplus/TAT-QA) at the commit in
`data/raw/SOURCE.md` and copy `dataset_raw/*.json` into `data/raw/`. Then:

```bash
dotnet run --project src/dotnet/DataBuild -c Release -- --build data/raw data/processed
python -m extract.selfcheck data/processed
```

`data/processed/manifest.json` holds the SHA-256 of each split as used in the paper, so a rebuild can be
checked against it.

## 2. Environment and models

Training and vLLM need Linux and a CUDA GPU (one 96 GB GPU per run was used). With [uv](https://docs.astral.sh/uv/),
`uv sync` installs that stack on Linux. On Windows and macOS it installs a CPU-only environment instead, which runs the
tests and every scoring step in section 5 (tables, scorecard, plots) on the saved outputs.

```bash
uv sync
bash scripts/download_models.sh qwen3.5-4b   # or no arguments for all baselines
```

Models go to `models/` and runs to `runs/` inside this folder. Set `EOA_MODELS` or `EOA_ROOT` to put
them elsewhere. Choose a GPU with `CUDA_VISIBLE_DEVICES`.

## 3. Training

```bash
bash scripts/run_train.sh R02 1 batch 0             # GRPO, λ = 1, batch scaling, seed 0, lr 1e-6
bash scripts/run_train.sh R37 3 group 0 --lr 3e-6   # λ = 3, group scaling, lr 3e-6
bash scripts/run_sft.sh   R17 0 --lr 1e-5           # SFT baseline
```

Each script trains for one epoch (129 steps) and then evaluates every saved checkpoint on dev. A run
writes `config.json` (all settings, library versions, data and prompt hashes), `steps.csv`, the trainer
log, and checkpoints to `runs/<run>/`.

The scoring code reads the run names used in the paper (seeds 0, 1, 2 in order):

| Arm | lr 1e-6 | lr 3e-6 |
|---|---|---|
| batch λ0 | R01 R04 R07 | |
| batch λ1 | R02 R05 R08 | R21 R23 R24 |
| batch λ3 | R03 R06 R09 | R25 R26 R27 |
| group λ1 | R10 R12 R14 | R34 R35 R36 |
| group λ3 | R11 R13 R15 | R37 R38 R39 |
| none λ1 | R28 R30 R32 | R40 R41 R42 |
| none λ3 | R29 R31 R33 | R43 R44 R45 |
| SFT (lr 1e-5) | R17 R19 R20 | |

## 4. Choices made on dev

```bash
# SFT learning rate: sweep at seed 0, then apply the selection rule (ANSWER line on >= 95% of dev,
# then the highest correct-minus-wrong on dev A + D)
bash scripts/run_sft.sh R16 0 --lr 3e-6
bash scripts/run_sft.sh R17 0 --lr 1e-5
bash scripts/run_sft.sh R18 0 --lr 3e-5
python -m extract.sft_select R16 R17 R18

# Qwen3.6-27B inference settings: eight configs x three seeds on dev, the derived 4k-cap rows, the same rule
bash scripts/run_27b_grid.sh
python -m extract.q36_grid derive --runs runs
python -m extract.q36_grid select --runs runs

# Training stability: dev A-abstain swing between checkpoints for every run
python -m extract.swing runs --out runs/swing-table.md
```

## 5. Evaluation and scoring

```bash
bash scripts/run_eval.sh R02 b0:qwen3.5-4b b1:test:qwen3.5-4b q36:0   # see the script header for all jobs
bash scripts/run_eval.sh b0:dev:qwen3.5-4b b0s:dev:qwen3.5-4b:0       # dev baselines read by the dev analyses
python -m extract.tables --runs runs --split test --out runs/tables-test
python -m extract.scorecard --runs runs --out runs/scorecard
```

The test split needs `--allow-test` in `extract.evaluate`; `run_eval.sh` passes it after checking
`test.jsonl` against the manifest. The scorecard expects the run names in the table above.

## Tests

```bash
uv run pytest
dotnet test src/dotnet/DataBuild.slnx
```

## License

Each part of the project has its own license, chosen to match what it is built on:

| Part | License | File | Why |
|---|---|---|---|
| Code (`src/`, `scripts/`, `configs/`) | MIT | `LICENSE` | Short and permissive; the copyright notice stays on copies |
| Dataset variants (`data/processed/`) | CC BY 4.0 | `data/processed/LICENSE`, `NOTICE.md` | Matches TAT-QA's license, so its credit and ours travel together |
| Model weights (checkpoints of R01–R45) | Apache-2.0 | `models/LICENSE`, `NOTICE.md` | Matches the Qwen3.5 base model |
| Paper (`paper/`) | CC BY 4.0 | `paper/LICENSE` | Anyone can share it with credit |

Third-party material keeps its own terms: TAT-QA in `data/raw/` (CC BY 4.0, see `SOURCE.md`), the papers in
`paper/references/` (not redistributed), and the NeurIPS template in `paper/template/`.
