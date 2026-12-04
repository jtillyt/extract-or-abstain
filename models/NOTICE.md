# Model weights: attribution and license

The fine-tuned checkpoints of this project (runs R01–R45, listed in `README.md` next to this file) are licensed
under the Apache License, Version 2.0; the full text is in `LICENSE` next to this file, and at
https://www.apache.org/licenses/LICENSE-2.0. This matches the license of the base model.

Copyright 2026 James Thomas.

**Base model.** Qwen3.5-4B (https://huggingface.co/Qwen/Qwen3.5-4B, revision
`851bf6e806efd8d0a36b00ddf55e13ccb7b8cd0a`) by the Qwen team, Alibaba Cloud, licensed under the Apache License 2.0.

**Modifications.** The base weights were further trained on the Extract or Abstain dataset variants
(`data/processed/`, CC BY 4.0, adapted from TAT-QA): GRPO with a ternary reward (+1 correct, 0 abstain, −λ wrong)
for runs R01–R15 and R21–R45, and supervised fine-tuning on gold labels for runs R16–R20. Each run's settings are in
`runs/<run>/config.json`.

When distributing a checkpoint (e.g. on Hugging Face), include `LICENSE` and this notice with it.
