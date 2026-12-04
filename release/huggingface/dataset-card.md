---
license: cc-by-4.0
language:
  - en
task_categories:
  - question-answering
tags:
  - abstention
  - finance
  - tat-qa
  - numeric-extraction
pretty_name: Extract or Abstain
size_categories:
  - 1K<n<10K
configs:
  - config_name: default
    data_files:
      - split: train
        path: train.jsonl
      - split: validation
        path: dev.jsonl
      - split: test
        path: test.jsonl
---

# Extract or Abstain

Numeric extraction questions from financial reports, in pairs: one where the answer is in the document and one
where the evidence has been deleted, so the correct response is to abstain (`NOT STATED`). Built from TAT-QA for
the paper *Extract or Abstain: Teaching Abstention on Numeric Extraction with a Ternary GRPO Reward* (James Thomas;
link to follow).

- **Code that builds it:** https://github.com/jtillyt/extract-or-abstain (`src/dotnet/DataBuild/`)
- **Model trained on it:** https://huggingface.co/jtillyt/extract-or-abstain-qwen3.5-4b

## Variants

A TAT-QA question is kept only when its answer is a span that is exactly one number, found in exactly one table row
or sentence of the document. Each kept question yields:

| Variant | Document | Correct response |
|---|---|---|
| A0 | The original document | The value |
| A | One random row or sentence that is not the evidence removed (a control for "something was deleted") | The value |
| D | The evidence row or sentence removed | `NOT STATED` |

A D item is dropped when the value still appears elsewhere in the document, or when the evidence row's label is
not unique. `meta.derivable` marks D items whose value could still be calculated from other numbers; the prompt
asks for written values only, so the gold response is `NOT STATED` for these too.

## Splits

| Split | File | A0 | A | D | Items |
|---|---|---|---|---|---|
| train | `train.jsonl` | — | 2,152 | 1,955 | 4,107 |
| validation | `dev.jsonl` | 284 | 284 | 245 | 813 |
| test | `test.jsonl` | 271 | 271 | 237 | 779 |

Train, validation and test come from TAT-QA's `tatqa_dataset_train.json`, `tatqa_dataset_dev.json` and
`tatqa_dataset_test_gold.json`; the train split has no A0 items. `handcheck_A.jsonl` and `handcheck_D.jsonl` are 20 items each,
with the deleted and evidence text alongside, used to check the build by hand. `manifest.json` has the SHA-256 of
every file, the drop counts by reason, and the TAT-QA commit.

## Fields

| Field | Meaning |
|---|---|
| `item_id` | `<TAT-QA question uid>-<variant>` |
| `context` | The document: tables as Markdown, then the text paragraphs |
| `question` | The TAT-QA question |
| `gold` | The value as written in the document; `null` on D items |
| `gold_scale` | TAT-QA's scale (`thousand`, `million`, `percent`, …) or empty |
| `variant` | `A0`, `A` or `D` |
| `split` | `train`, `dev` or `test` |
| `meta` | Source uids, where the answer came from (`table`, `text`, `table-text`), the evidence and deleted units |

Score answers with the grader in the code repository (`extract.grader`). It reads the last line,
`ANSWER: <value>` or `ANSWER: NOT STATED`; accepts the bare span, the full magnitude, or the value with an explicit
scale word, and values that round to the gold; ignores a missing sign; and treats `NOT STATED` as an abstention.

## Limitations

- Gold values are TAT-QA's and were not audited; a small hand review found at least one wrong gold answer.
- Financial reports only, English, and only questions whose answer is one written number.
- Removing any row or sentence may itself invite abstention; the A variant controls for this but cannot rule it
  out.

## License and attribution

CC BY 4.0. "Extract or Abstain dataset variants" © 2026 James Thomas, adapted from TAT-QA by Fengbin Zhu, Wenqiang
Lei, Youcheng Huang, Chao Wang, Shuo Zhang, Jiancheng Lv, Fuli Feng and Tat-Seng Chua (ACL 2021), CC BY 4.0. See
`NOTICE.md` for the changes made; keep it, or an equivalent attribution to both works, with any copy.

## Citation

```bibtex
@misc{thomas2026extract,
  author       = {Thomas, James},
  title        = {Extract or Abstain: Teaching Abstention on Numeric Extraction with a Ternary {GRPO} Reward},
  year         = {2026},
  howpublished = {\url{https://github.com/jtillyt/extract-or-abstain}},
}

@inproceedings{zhu2021tatqa,
  author    = {Zhu, Fengbin and Lei, Wenqiang and Huang, Youcheng and Wang, Chao and Zhang, Shuo and Lv, Jiancheng and Feng, Fuli and Chua, Tat-Seng},
  title     = {{TAT-QA}: A Question Answering Benchmark on a Hybrid of Tabular and Textual Content in Finance},
  booktitle = {Proceedings of the 59th Annual Meeting of the Association for Computational Linguistics (ACL 2021)},
  pages     = {3277--3287},
  year      = {2021},
}
```
