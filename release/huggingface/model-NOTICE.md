# Model weights: attribution and license

These weights (Extract or Abstain, run R25, checkpoint 129) are licensed under the Apache License, Version 2.0;
the full text is in `LICENSE` next to this file, and at https://www.apache.org/licenses/LICENSE-2.0. This matches
the license of the base model.

Copyright 2026 James Thomas.

**Base model.** Qwen3.5-4B (https://huggingface.co/Qwen/Qwen3.5-4B, revision
`851bf6e806efd8d0a36b00ddf55e13ccb7b8cd0a`) by the Qwen team, Alibaba Cloud, licensed under the Apache License 2.0.

**Modifications.** The base weights were further trained with GRPO under a ternary reward (+1 correct, 0 abstain,
−3 wrong) on the train split of the Extract or Abstain dataset (https://huggingface.co/datasets/jtillyt/extract-or-abstain,
CC BY 4.0, adapted from TAT-QA). The training code and settings are at https://github.com/jtillyt/extract-or-abstain.

When redistributing these weights, include `LICENSE` and this notice with them.
