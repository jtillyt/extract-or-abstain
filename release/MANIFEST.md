# Copy manifest

On 2026-12-03 this repository was assembled by copying files from two read-only sources. Every file was hashed
at the source and again after copying; all hashes matched. `copy-checksums.tsv` lists every copied file that is
still here, with its SHA-256 as copied (later commits changed some code and docs; files under `runs/` and `data/`
are on disk but not in git).

## Sources

| Source | Version | Files still here |
|---|---|---|
| Original project repository | git commit `40750e4bd00a94cf9f46c7f8e2bc8d5590f56798` (2026-11-29) | 1039 |
| Evidence archive copied off the training machine on 2026-11-15 | its own `SHA256SUMS` (computed on the training machine); every file matched | 1219 |
| Checkpoints | kept outside the repository; hashes in `models/README.md` | 0 |

## Data files

`data/processed/{train,dev,test}.jsonl` also match the SHA-256 in `data/processed/manifest.json`, and
`manifest.json` and `configs/prompt.txt` match the `data_manifest_sha` and `prompt_sha` every run recorded.

| File | Bytes | SHA-256 |
|---|---|---|
| `data/processed/dev.jsonl` | 1850972 | `d488e0e3d76992793a92ca69226be5573a2d00f43fbde575a7b0778ef87128c7` |
| `data/processed/handcheck_A.jsonl` | 52708 | `c3ce73d97044f7f972d2f21c4d9ebeae84657f71431f824c3728a58622558160` |
| `data/processed/handcheck_D.jsonl` | 43512 | `4aecd70fe8a63ef17e341f5f59db38f8f92dc038bc3131a2196e086c092ccb99` |
| `data/processed/manifest.json` | 4102 | `400518b4faeb801bd5fd2a7cb6e78a29e2d04217168c7e6b0a4cea3231c54030` |
| `data/processed/test.jsonl` | 1566077 | `e80c154c839f7a8f08bb8dd1f31ca4603c2be9591fc32a094e35066b2e62539f` |
| `data/processed/train.jsonl` | 8628727 | `b99ac9855ac127306d5df0c456f20679efa5e30a386ceec237afbedc94498e5f` |
| `data/raw/SOURCE.md` | 303 | `4107a2e522433a970c422709859756a3741d1a93481e7df4940f74235ef3056e` |
| `data/raw/tatqa_dataset_dev.json` | 1687079 | `6c3660345bf155b44bb3b55e63a4355716521028f291263d47c66667335f0144` |
| `data/raw/tatqa_dataset_test.json` | 1179763 | `e87b1fe88957e3a15befad4ea86245c07e065f9fe7e91f65828be57e2abdcfdb` |
| `data/raw/tatqa_dataset_test_gold.json` | 2249916 | `c834dc788c5a61f59b3e95e01ad5a18666c057c7e4e9e5222a11b48ea293f76f` |
| `data/raw/tatqa_dataset_train.json` | 13237810 | `0a74f2605dbdec7c7af53e0a5ceef018594e649bcc7bc2ba59918e70812e4058` |

## What was not copied

Virtual environments, caches, build output, editor and agent state, earlier copies of files that were later
revised, a stale first data build, and internal planning notes and drafts.
