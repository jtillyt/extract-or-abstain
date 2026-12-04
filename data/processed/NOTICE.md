# Dataset variants: attribution and license

The files in this folder (`train.jsonl`, `dev.jsonl`, `test.jsonl`, `handcheck_A.jsonl`, `handcheck_D.jsonl`,
`manifest.json`) are licensed under the Creative Commons Attribution 4.0 International License (CC BY 4.0); the full
text is in `LICENSE` next to this file, and at https://creativecommons.org/licenses/by/4.0/.

**Attribution.** "Extract or Abstain dataset variants" © 2026 James Thomas, CC BY 4.0. Adapted from TAT-QA by
Fengbin Zhu, Wenqiang Lei, Youcheng Huang, Chao Wang, Shuo Zhang, Jiancheng Lv, Fuli Feng and Tat-Seng Chua,
"TAT-QA: A Question Answering Benchmark on a Hybrid of Tabular and Textual Content in Finance" (ACL 2021),
https://github.com/NExTplusplus/TAT-QA, commit `870accc41953dcde885aabeb963d94aabdc0fbc3`, licensed CC BY 4.0.

**Changes made to TAT-QA.** Built by `src/dotnet/DataBuild` from the unmodified files in `data/raw/`: questions are
kept only when the answer is a span that is exactly one number found in exactly one table row or sentence. Each
kept question yields an A0 item (the original context), an A item (one random non-evidence row or sentence
removed, as a control), and, unless a leak check drops it, a D item (the evidence row or sentence removed), whose
correct response is to abstain. The exact rules are in the builder's code (`src/dotnet/DataBuild/`); drop counts and per-split
SHA-256 are in `manifest.json`.

Keep this notice, or an equivalent attribution to both works, with any copy or adaptation.
