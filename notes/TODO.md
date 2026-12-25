# TODO

Items to close before anything is published (see `AGENTS.md`).

- [x] **LICENSE**: code MIT, dataset variants CC BY 4.0, model weights Apache-2.0, paper CC BY 4.0 (2026-12-03);
      see the License section of `README.md`.
- [x] **CITATION.cff**: repository URL `https://github.com/jtillyt/extract-or-abstain` added (2026-12-03). The
      research is published under the author's own name: GitHub, arXiv and LinkedIn user `jtillyt`, website
      `https://jamesthomas.dev`, contact email `jt@jamesthomas.dev` (paper, commits from 2026-12-03 on).
      `preferred-citation` waits for the arXiv ID (checklist step 10).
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
- [x] **Manuscript**: `paper/latex/` is the source, edited on Overleaf. It compiles there and the owner checked it
      against the `.docx`; the Overleaf download matched the repository exactly (2026-12-03). The source stays
      public in the repository (decided 2026-12-03; arXiv publishes it anyway, and the paper is not anonymous).
- [x] **Release model**: R25 checkpoint-129 (λ3, batch scaling, lr 3e-6, seed 0), chosen by its dev score
      (best of all runs), not its test score (2026-12-03). Uploaded to Hugging Face; the weights there match the
      local SHA-256. The second-drive backup moved to Post-release (owner's OK, 2026-12-04).

## Release checklist (in order)

Record each posting in `release/` with its date and link.

1. [x] Close the open items above (2026-12-04).
2. [x] Reserve the URLs, private (2026-12-03): GitHub `jtillyt/extract-or-abstain`; Hugging Face model
       `jtillyt/extract-or-abstain-qwen3.5-4b` and dataset `jtillyt/extract-or-abstain`.
3. [x] Links to code, model and data (2026-12-03): in the paper (after the abstract), `README.md`, `CITATION.cff`
       (`repository-code`) and the Hugging Face cards (sources in `release/huggingface/`).
4. [x] Push to GitHub and test a fresh clone (`uv sync`, tests). Upload R25 (extracted safetensors, config, tokenizer,
       model card, `models/LICENSE`, `models/NOTICE.md`) and the dataset (`data/processed/`, card, `NOTICE.md`);
       check that both download and load. Done 2026-12-03: fresh clone on Windows passed 154 Python and 87
       DataBuild tests; dataset loads with `datasets` (splits and counts match `manifest.json`); model weights and
       tokenizer match the local SHA-256, config and tokenizer load from the Hub. Left: a generation test of the
       uploaded model on a GPU machine (optional, owner's call).
5. [x] Make the GitHub repository and both Hugging Face repositories public, so the links in the paper work
       (2026-12-04; checked logged out, recorded in `release/POSTINGS.md`).
6. [x] Zenodo: sign in with GitHub and switch on archiving for `jtillyt/extract-or-abstain` *before* step 7;
       Zenodo archives each GitHub release made after that and gives it a DOI (one DOI per version plus one
       for all versions).
7. [x] GitHub release `v0.9-preprint` with the compiled PDF attached (the Overleaf build). Copy the PDF into
       `release/` and record the release link and the Zenodo DOI there. Add the DOI to `README.md` and
       `CITATION.cff`. Done 2026-12-04: DOI 10.5281/zenodo.24816647 (all versions 10.5281/zenodo.24816645);
       the archived snapshot holds the same PDF (checked by SHA-256).
8. [ ] Start the arXiv submission (primary cs.CL, cross-lists cs.AI and cs.LG; the owner's choice, 2026-12-24)
       to get an endorsement code. Email the code to the
       endorser with the release link. arXiv no longer endorses new authors by institutional email alone
       (policy of 2026-01-21), so a personal endorsement from an established author in the category is needed;
       arXiv checks the endorser's eligibility when they use the code.
9. [ ] After the endorsement, upload `release/arxiv/extract-or-abstain-arxiv-source.zip` to arXiv (the source of
       `release/Extract_or_Abstain-v1.0-arxiv.pdf`: v0.9 with one sentence reworded).
10. [ ] With the arXiv ID: add it to `README.md`, the Hugging Face cards and `preferred-citation` in `CITATION.cff`;
        tag `v1.0` on GitHub (Zenodo archives it as a new version). Record the posting in `release/`.

## Post-release

Moved here with the owner's OK (2026-12-03); these do not block the release.

- [ ] **R25 backup** (deferred 2026-12-04): copy `checkpoint-129.tar` and its `SHA256SUMS` (location in
      `models/LOCAL.md`) to a second drive and run `sha256sum -c SHA256SUMS` there. Meanwhile copies exist on
      Hugging Face (hash-checked) and probably on the training machine. Must be done before the checkpoint
      cleanup in `models/LOCAL.md`, and before the training machine is wiped.
- [ ] **Venue** (2026-12-04): submit to a peer-reviewed venue (a conference or workshop on OpenReview, or TMLR).
      The OpenReview account is ready. Most are double-blind: make an anonymized copy in the venue's style (no
      name, no links to `jtillyt` repositories), separate from the arXiv version. Check the venue's policy on
      papers already on arXiv.
- [ ] **Project page** (after arXiv, 2026-12-04): a static page at a fixed path under `https://jamesthomas.dev`
      (not a separate domain). Ideas: a λ slider showing the answer threshold λ/(1+λ), and a trade-off explorer
      built from `results/`. An example browser would need a curated subset of model outputs to be published
      (`runs/` stays private; outputs derive from TAT-QA, so CC BY 4.0 with attribution). Never contradict the
      paper; label any analysis that is not in it, and say which paper version the page matches.
- [ ] **LAN copy** (deferred 2026-12-03): set up the on-prem repository. Plan: add the LAN server as a second remote
      for this repository (same content as GitHub), and create a LAN-only artifacts repository for `runs/`,
      `data/raw/` and `data/processed/` (about 630 MB, no checkpoints). Check that a fresh clone of each matches
      the files on disk. Needs: the LAN server's repository URL.
