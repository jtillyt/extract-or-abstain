# Manuscript source (LaTeX)

`main.tex` and `refs.bib` are the manuscript, written on Overleaf. Converted on 2026-12-03 from
`../Extract_or_Abstain-James_Thomas-v2.docx`: the text and table captions are unchanged; citations are `\citep` /
`\citet` against `refs.bib`, and section, table and equation numbers are `\label` / `\ref`.

- **Overleaf:** upload this folder (New Project → Upload Project, as a zip), compiler pdfLaTeX. It uses only
  standard packages (natbib, booktabs, tabularx, amsmath, hyperref, microtype).
- **Back to the repository:** download the project as a zip from Overleaf (or use Overleaf's Git sync if your plan
  has it) and replace the files here. Commit at milestones, e.g. each arXiv version.
- **Venue style:** the layout is a generic preprint (`article`, 11 pt, 1 in margins). For a venue, replace the
  `geometry` line and the title block with the venue's style file and its author macros.
- **Build output** (`.aux`, `.bbl`, `.log`, `.pdf`, …) is not committed. The PDF that was posted goes in `release/`.
- **Tables** were typed from the analysis outputs; their sources are `runs/stageF-analysis/` (test) and `results/`.
