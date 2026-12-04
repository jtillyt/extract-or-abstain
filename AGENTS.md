# AGENTS.md

Guidelines for anyone, human or agent, working in this repository. Read this before adding files.

The project is *Extract or Abstain*: does a ternary reward (+1 correct, 0 abstain, −λ wrong) in GRPO teach a model to
abstain on numeric extraction from financial documents (TAT-QA)? `release/MANIFEST.md` records the original
repository commit this was assembled from, and the checksum of every copied file.

## Layout

| Path | What goes there | In git |
|---|---|---|
| `README.md`, `LICENSE`, `CITATION.cff`, `.gitignore`, `AGENTS.md` | Repository front matter | yes |
| `data/raw/` | Downloaded data, never modified. `SOURCE.md` says where it came from and at which commit | `SOURCE.md` only |
| `data/processed/` | Data built by code from `data/raw/`. `manifest.json` holds the SHA-256 of each split | `manifest.json` only |
| `src/<language>/` | Importable code and its tests, one folder per language (see below) | yes |
| `scripts/` | Entry points: download, train, evaluate, make tables | yes |
| `configs/` | One file per experiment or frozen setting (e.g. `prompt.txt`) | yes |
| `runs/` | One folder per run: outputs, logs, summaries. `runs/INDEX.md` lists each run's dates | **no** |
| `models/` | Base models and checkpoints | **no** |
| `results/` | Tables and figures built by scripts from `runs/` | yes |
| `paper/` | `latex/` is the manuscript source (written on Overleaf; see `paper/latex/README.md`); the `.docx` is the earlier version; `references/` (PDFs not in git), `template/` | yes |
| `release/` | What was posted where, with dates and links (`POSTINGS.md`); the Hugging Face card sources (`huggingface/`); `MANIFEST.md` and `copy-checksums.tsv` for how the repository was assembled | yes |
| `notes/` | Preregistered predictions (`PREDICTIONS.md`) and the pre-publication `TODO.md` | yes |

## Language folders under `src/`

Use these names, and create a folder only when there is code for it:

| Language | Folder |
|---|---|
| C# / .NET | `src/dotnet/` |
| Python | `src/python/` |
| Rust | `src/rust/` |
| C++ | `src/cpp/` |
| C | `src/c/` |

- Full language names, except `cpp` and `c`, the usual short forms (the convention in gRPC, Arrow, protobuf).
- Tests live with their language: `src/python/tests/`, `src/dotnet/<Project>.Tests/`. Test data shared across
  languages lives with one of them and the other links to it (e.g. `src/python/tests/grader_cases.json` is linked
  into `src/dotnet/DataBuild.Tests`).
- No code reads paths relative to its own folder depth except through one helper per language:
  `src/python/extract/paths.py` (`REPO`, `DATA`, `RAW`, `CONFIGS`) and, for the .NET tools, a `RepoPaths` class
  that finds the root by looking for `AGENTS.md`. Never hard-code an absolute path.

## Running things

- Python: `pyproject.toml` and `uv.lock` are at the root; `uv sync` sets up `.venv`. On Linux it installs the GPU
  stack (torch, vLLM, TRL) for training and evaluation; on Windows and macOS it installs a CPU-only environment
  (the `analysis` group: numpy, matplotlib, plus the dev tools), enough for tests, grading, tables, scorecard and plots.
- `uv sync` installs the `extract` package (editable) into `.venv`: run modules with
  `uv run python -m extract.<module>`. Without uv, `pip install -e .` does the same.
- Tests: `uv run pytest` (any platform) and `dotnet test src/dotnet/DataBuild.slnx`.
- Changing dependencies: re-lock with `uv lock` and check that the Linux versions used for the paper did not move
  (every previously locked package keeps its version and hashes).
- Runs and models default to `runs/` and `models/` here; `EOA_ROOT` and `EOA_MODELS` override them.
- On Windows set `PYTHONIOENCODING=utf-8`: the reports print λ and −, which the console code page cannot encode.
- `scripts/rescore_check.py` re-grades saved test outputs and checks them against the saved summaries and
  `runs/stageF-analysis/scorecard.md`. Run it after any change to the grader or metrics; it must print ALL MATCH.

## Rules

- Never edit `data/raw/`. Rebuild `data/processed/` with the code and check it against `manifest.json`.
- Do not start training or evaluation runs without the owner's go-ahead; they cost GPU hours.
- Everything in `scripts/` must run on any machine from the repository root. Machine-specific scripts and local
  paths do not go in git; a location that only matters on one machine goes in a git-ignored `LOCAL.md` (see
  `models/LOCAL.md`).
- The repository presents the research on its own: no course, class or school references in tracked files, and
  internal planning notes and drafts stay out of it. The author byline in the paper is the one exception.
- Do not rename `runs/R01`…`R45`, `B0-*`, `B1-*`: the scoring code finds runs by these names.
- `results/` and the paper's numbers must be reproducible by a script from `runs/`; say which script in the file.
- Nothing is published (repository made public, paper posted, data or weights uploaded) while `notes/TODO.md`
  has an open item outside its Post-release section. Close each item or move it, with the owner's OK, to that
  section.
- Record every public posting (arXiv, OpenReview, a talk, a code release) in `release/` with its date and link.
- Licenses by part: code MIT (`LICENSE`), dataset variants CC BY 4.0 (`data/processed/`), model weights
  Apache-2.0 (`models/`), paper CC BY 4.0 (`paper/`). New code is MIT; anything shipped from `data/processed/` or
  `models/` carries its `LICENSE` and `NOTICE.md`.
- C#: a single-line `if` body goes on the next line, not on the line with the condition.
