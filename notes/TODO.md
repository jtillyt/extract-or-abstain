# TODO

Items to close before anything is published (see `AGENTS.md`).

- [x] **LICENSE**: code MIT, dataset variants CC BY 4.0, model weights Apache-2.0, paper CC BY 4.0 (2026-12-03);
      see the License section of `README.md`.
- [ ] **CITATION.cff**: add the repository URL and a `preferred-citation` once the paper is posted. Record the
      posting in `release/`.
- [x] **Test outputs**: in `runs/`, from the evidence archive. `scripts/rescore_check.py` re-graded R02/R05/R08
      (batch 1e-6 λ1) and R17/R19/R20 (SFT): every grade and summary matched, and the seed means match
      `runs/stageF-analysis/scorecard.md` (2026-12-03).
- [x] **Training machine**: nothing there is newer than 2026-11-15, the last day of tests (confirmed 2026-12-03).
- [x] **Python on Windows**: GPU packages are Linux-only; the `analysis` group (numpy, matplotlib) installs everywhere,
      so `uv sync` on Windows/macOS gives a CPU-only environment. Re-lock kept all 220 Linux packages at the same
      versions and hashes (2026-12-03).
- [x] **Package install**: `extract-or-abstain` is an installable package (hatchling, `src/python/extract`);
      `uv sync` installs it editable, so no `PYTHONPATH` is needed (2026-12-03).
- [x] **Scripts**: everything in `scripts/` runs on any machine; `scripts/run_eval.sh` covers the test and dev
      evaluation jobs (2026-12-03).
- [x] **Independent presentation**: course, class and school references removed from the repository and its history;
      the paper keeps its author byline (2026-12-03).
- [x] **Run outputs**: `runs/` is not published (decided 2026-12-03); every reported number is in the paper and
      `results/`. It stays on disk and goes only to the LAN copy.
- [ ] **LAN copy** (deferred 2026-12-03): set up the on-prem repository. Plan: add the LAN server as a second remote
      for this repository (same content as GitHub), and create a LAN-only artifacts repository for `runs/`,
      `data/raw/` and `data/processed/` (about 630 MB, no checkpoints). Check that a fresh clone of each matches
      the files on disk. Needs: the LAN server's repository URL.
- [ ] **Manuscript**: moving to LaTeX on Overleaf; `paper/latex/` holds the conversion of the `.docx` (2026-12-03).
      Upload it to Overleaf, check that it compiles and matches the `.docx`, then treat `paper/latex/` as the source.
      Before making the repository public, decide whether the paper source goes public too (double-blind venues).
- [ ] **Release model**: R25 checkpoint-129 (λ3, batch scaling, lr 3e-6, seed 0), chosen by its dev score
      (best of all runs), not its test score (2026-12-03). Back it up on a second drive. The other checkpoints are kept for now; the
      cleanup plan is in `models/LOCAL.md`.
