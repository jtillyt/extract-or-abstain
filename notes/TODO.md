# TODO

Items to close before anything is published (see `AGENTS.md`).

- [x] **LICENSE**: code MIT, dataset variants CC BY 4.0, model weights Apache-2.0, paper CC BY 4.0 (2026-12-03);
      see the License section of `README.md`.
- [x] **CITATION.cff**: repository URL `https://github.com/jtillyt/extract-or-abstain` added (2026-12-03). The
      research is published under the author's own name: GitHub, arXiv and LinkedIn user `jtillyt`, website
      `https://jamesthomas.dev`, contact email `jt@jamesthomas.dev` (paper, commits from 2026-12-03 on).
      `preferred-citation` waits for the arXiv ID (checklist step 7).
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
- [ ] **Manuscript**: moving to LaTeX on Overleaf; `paper/latex/` holds the conversion of the `.docx` (2026-12-03).
      Upload it to Overleaf, check that it compiles and matches the `.docx`, then treat `paper/latex/` as the source.
      Before making the repository public, decide whether the paper source goes public too (double-blind venues).
- [ ] **Release model**: R25 checkpoint-129 (λ3, batch scaling, lr 3e-6, seed 0), chosen by its dev score
      (best of all runs), not its test score (2026-12-03). Back it up on a second drive. The other checkpoints are kept for now; the
      cleanup plan is in `models/LOCAL.md`.

## Release checklist (in order)

Record each posting in `release/` with its date and link.

1. [ ] Close the open items above.
2. [ ] Reserve the URLs, private: GitHub `jtillyt/extract-or-abstain`, Hugging Face model (R25) and dataset
       (A0/A/D variants) under the Hugging Face user `jtillyt` (create it if needed; if the name is taken, update
       this line and use the same name everywhere).
3. [ ] Add a "Code, model and data" line with those links to the paper; add them to `README.md`,
       `CITATION.cff` (`repository-code`) and the Hugging Face model and dataset cards.
4. [ ] Push to GitHub and test a fresh clone (`uv sync`, tests). Upload R25 (extracted safetensors, config, tokenizer,
       model card, `models/LICENSE`, `models/NOTICE.md`) and the dataset (`data/processed/`, card, `NOTICE.md`);
       check that both download and load.
5. [ ] Make GitHub and Hugging Face public; post the paper on OpenReview (check the venue makes it publicly
       visible) and send the link to the endorser.
6. [ ] After the endorsement, submit the same PDF to arXiv.
7. [ ] With the arXiv ID: add it to `README.md`, the Hugging Face cards and `preferred-citation` in `CITATION.cff`;
       tag `v1.0` on GitHub.

## Post-release

Moved here with the owner's OK (2026-12-03); these do not block the release.

- [ ] **LAN copy** (deferred 2026-12-03): set up the on-prem repository. Plan: add the LAN server as a second remote
      for this repository (same content as GitHub), and create a LAN-only artifacts repository for `runs/`,
      `data/raw/` and `data/processed/` (about 630 MB, no checkpoints). Check that a fresh clone of each matches
      the files on disk. Needs: the LAN server's repository URL.
