"""SFT baseline: fine-tune Qwen3.5-4B on the gold answer for every training item.

Same model, data, prompt and decoding as the GRPO runs; only the training signal differs.
  - Input: the frozen prompt rendered exactly as extract.evaluate renders it (chat template, thinking off).
  - Target: `ANSWER: <gold value> <gold scale>` for A items in one written form (`1,452.4 million`,
    `12.5%`; a gold with no scale, or whose text already carries one, stays as written), and
    `ANSWER: NOT STATED` for D items, followed by <|im_end|>. Loss on those target tokens only.
    Gate: every A target must grade correct; the rule counts go into config.json.
  - Identity check: for the first 5 items, the prompt token IDs SFT trains on must equal the IDs the GRPO
    runs fed the model (TRL's GRPO call: apply_chat_template, generation prompt, thinking off).
  - One epoch over train.jsonl (4,107 items), 32 items per optimizer step -> 129 steps, like the RL runs.

Writes to $EOA_ROOT/runs/<run>/: config.json, steps.csv, trainer_log.jsonl, sft_examples.jsonl (the
first 5 rendered examples, to eyeball), identity_check.json, and checkpoints/checkpoint-<k>/ every --save-steps and at the end.

Usage (scripts/run_sft.sh trains, then evaluates every checkpoint on dev):
    python -m extract.sft --run R16 --seed 0 --lr 1e-5
    python -m extract.sft --run check-sft --seed 0 --check-only   # gate + identity check, then exit
"""

import argparse
import csv
import json
import math
import os
import re
import shutil
import sys
import time
from collections import Counter
from collections.abc import Mapping
from pathlib import Path
from typing import Any

from extract.grader import grade
from extract.item import Item, read_items
from extract.prompt import TEMPLATE_PATH, chat
from extract.paths import DATA
from extract.train import PROCESSOR_FILES, ROOT, git_commit, model_dir, sha256, versions

ITEMS_PER_STEP = 32
SCALE_IN_TEXT = re.compile(r"thousand|million|billion|percent|%", re.IGNORECASE)
IDENTITY_ITEMS = 5
CSV_KEYS = ("loss", "grad_norm", "learning_rate", "mean_token_accuracy", "num_tokens", "entropy")


def parse_args() -> argparse.Namespace:
    p = argparse.ArgumentParser()
    p.add_argument("--run", required=True, help="run name, e.g. R16; the output folder under runs/")
    p.add_argument("--seed", type=int, required=True)
    p.add_argument("--model", default="qwen3.5-4b", help="folder under $EOA_MODELS, or a model path")
    p.add_argument("--lr", type=float, required=True, help="peak learning rate (sweep: 3e-6, 1e-5, 3e-5)")
    p.add_argument("--warmup", type=int, default=5, help="steps of linear lr warm-up")
    p.add_argument("--schedule", default="cosine", help="lr schedule after warm-up (transformers name)")
    p.add_argument("--steps", type=int, default=0, help="0 = one epoch; >0 caps the steps (dry runs only)")
    p.add_argument("--save-steps", type=int, default=20)
    p.add_argument("--micro-batch", type=int, default=8, help="items per backward pass")
    p.add_argument("--max-length", type=int, default=8192, help="refuse any example longer than this")
    p.add_argument("--check-only", action="store_true", help="run the target gate and identity check, then exit")
    return p.parse_args()


def target(item: Item) -> str:
    """The completion the model is trained to produce, without the end-of-turn token (TRL adds it)."""
    if item.variant == "D":
        return "ANSWER: NOT STATED"
    assert item.gold is not None, item.item_id
    value = item.gold.strip()
    if not item.gold_scale or SCALE_IN_TEXT.search(value):
        return f"ANSWER: {value}"
    if item.gold_scale == "percent":
        return f"ANSWER: {value}%"
    return f"ANSWER: {value} {item.gold_scale}"


def target_gate(items: list[Item]) -> dict[str, int]:
    """Every A target must grade correct: a target the grader rejects would teach a wrong answer."""
    rules: Counter[str] = Counter()
    for item in items:
        if item.variant != "A":
            continue
        result = grade(target(item), item.gold, item.gold_scale)
        if result.outcome != "correct":
            raise ValueError(f"{item.item_id}: target {target(item)!r} grades {result}")
        rules[result.rule or "none"] += 1
    return dict(sorted(rules.items()))


def identity_check(tokenizer: Any, items: list[Item], dataset: Any) -> list[dict[str, Any]]:
    """Compare the prompt token IDs SFT trains on with the ones GRPO fed the model for the same items.

    GRPO side: the exact call TRL 1.17's GRPOTrainer makes on a conversational prompt with our
    chat_template_kwargs. SFT side: the prepared training example, up to its first labelled (trained) token.
    """
    rl = tokenizer.apply_chat_template(
        conversation=[chat(item) for item in items[:IDENTITY_ITEMS]],
        add_generation_prompt=True,
        tokenize=True,
        return_dict=True,
        enable_thinking=False,
    )["input_ids"]
    results = []
    for item, rl_ids, example in zip(items, rl, dataset, strict=False):
        # TRL folds the completion mask into `labels` (-100 on prompt tokens) and drops the mask column.
        ids, labels = list(example["input_ids"]), list(example["labels"])
        start = next(i for i, label in enumerate(labels) if label != -100)
        results.append({
            "item_id": item.item_id,
            "variant": item.variant,
            "prompt_tokens": start,
            "identical": ids[:start] == list(rl_ids),
            "target_tokens": tokenizer.decode(ids[start:]),
        })  # fmt: skip
    return results


class StepLog:
    """Writes TRL's per-step log to trainer_log.jsonl and the main numbers to steps.csv."""

    def __init__(self, out: Path) -> None:
        self.started = self.last = time.time()
        self.trl_log = (out / "trainer_log.jsonl").open("w", encoding="utf-8", newline="\n")
        self.csv_file = (out / "steps.csv").open("w", encoding="utf-8", newline="")
        self.writer = csv.DictWriter(
            self.csv_file, fieldnames=["step", "elapsed_s", "step_s", *CSV_KEYS], extrasaction="ignore", restval=""
        )
        self.writer.writeheader()

    def on_log(self, step: int, logs: Mapping[str, Any]) -> None:
        if "loss" not in logs:  # the end-of-training summary log, not a step
            return
        now = time.time()
        self.trl_log.write(json.dumps({"step": step, **logs}) + "\n")
        self.trl_log.flush()
        row = {"step": step, "elapsed_s": round(now - self.started, 1), "step_s": round(now - self.last, 1)}
        self.last = now
        self.writer.writerow(row | {key: logs.get(key, "") for key in CSV_KEYS})
        self.csv_file.flush()

    def close(self) -> None:
        self.trl_log.close()
        self.csv_file.close()


def main() -> int:
    args = parse_args()
    commit = git_commit()
    if commit == "unknown" or commit.endswith("-dirty"):
        print(f"note: code is not a clean commit ({commit}); config.json records that", file=sys.stderr)
    out = ROOT / "runs" / args.run
    if out.exists():
        print(f"refusing: {out} exists; pick a new run name", file=sys.stderr)
        return 2

    import torch
    from datasets import Dataset  # type: ignore[import-untyped]
    from transformers import AutoTokenizer, TrainerCallback, set_seed
    from trl import SFTConfig, SFTTrainer  # type: ignore[attr-defined]

    set_seed(args.seed)
    model_path = model_dir(args.model)
    tokenizer: Any = AutoTokenizer.from_pretrained(model_path)
    data = DATA
    items = list(read_items(data / "train.jsonl"))
    rules = target_gate(items)
    print(f"target gate: {sum(rules.values())} A targets grade correct, rules {rules}", flush=True)
    rows = [
        {
            # Plain strings, not chat messages, so the prompt is byte-identical to what extract.evaluate feeds
            # vLLM, including the empty <think></think> block that thinking-off adds.
            "prompt": tokenizer.apply_chat_template(
                chat(item), tokenize=False, add_generation_prompt=True, enable_thinking=False
            ),
            "completion": target(item),
        }
        for item in items
    ]
    longest = max(len(tokenizer(r["prompt"] + r["completion"]).input_ids) for r in rows) + 1  # + <|im_end|>
    if longest > args.max_length:
        print(f"refusing: longest example is {longest} tokens, over --max-length {args.max_length}", file=sys.stderr)
        return 2

    out.mkdir(parents=True)
    with (out / "sft_examples.jsonl").open("w", encoding="utf-8", newline="\n") as f:
        for item, row in zip(items[:5], rows[:5], strict=True):
            f.write(json.dumps({"item_id": item.item_id, "variant": item.variant, **row}, ensure_ascii=False) + "\n")

    epoch_steps = math.ceil(len(rows) / ITEMS_PER_STEP)
    checkpoints = out / "checkpoints"
    config = SFTConfig(
        output_dir=str(checkpoints),
        seed=args.seed,  # also the data-shuffling seed
        num_train_epochs=1,
        max_steps=args.steps or -1,
        learning_rate=args.lr,
        warmup_steps=args.warmup,
        lr_scheduler_type=args.schedule,
        weight_decay=0.0,
        max_grad_norm=1.0,
        # 32 items per optimizer step, in backward passes of 8, as the RL runs take 32 prompts per step.
        per_device_train_batch_size=args.micro_batch,
        gradient_accumulation_steps=ITEMS_PER_STEP // args.micro_batch,
        completion_only_loss=True,  # loss on `ANSWER: ...<|im_end|>` only, never on the prompt
        max_length=None,  # no truncation: checked above, and truncating from the right would cut the target
        packing=False,
        bf16=True,
        model_init_kwargs={"dtype": "bfloat16"},
        gradient_checkpointing=True,
        logging_steps=1,
        save_strategy="steps",
        save_steps=args.save_steps,
        save_only_model=True,
        report_to="none",
    )

    record: dict[str, Any] = {
        "run": args.run,
        "method": "sft",
        "args": vars(args),
        "expected_steps": args.steps or epoch_steps,
        "train_items": len(rows),
        "train_by_variant": {v: sum(i.variant == v for i in items) for v in ("A", "D")},
        "longest_example_tokens": longest,
        "target_rules": rules,
        "git_commit": commit,
        "versions": versions(),
        "gpu": os.environ.get("CUDA_VISIBLE_DEVICES", "unset"),
        "master_port": os.environ.get("MASTER_PORT", "unset"),
        "model_path": model_path,
        "data_manifest_sha": sha256(data / "manifest.json"),
        "prompt_sha": sha256(TEMPLATE_PATH),
        "sft_config": config.to_dict(),  # type: ignore[no-untyped-call]
        "started": time.strftime("%Y-%m-%d %H:%M:%S"),
    }
    (out / "config.json").write_text(json.dumps(record, indent=2, default=str) + "\n", encoding="utf-8", newline="\n")
    log = StepLog(out)

    class Hooks(TrainerCallback):
        def on_log(self, args: Any, state: Any, control: Any, logs: Mapping[str, Any] | None = None, **kwargs: Any) -> None:
            log.on_log(state.global_step, logs or {})

        def on_save(self, args: Any, state: Any, control: Any, **kwargs: Any) -> None:
            # vLLM loads Qwen3.5 as multimodal and refuses a checkpoint without the processor configs.
            checkpoint = checkpoints / f"checkpoint-{state.global_step}"
            for name in PROCESSOR_FILES:
                source = Path(model_path) / name
                if source.exists() and checkpoint.is_dir():
                    shutil.copy2(source, checkpoint / name)

    trainer = SFTTrainer(
        model=model_path,
        args=config,
        train_dataset=Dataset.from_list(rows),
        processing_class=tokenizer,
        callbacks=[Hooks()],
    )
    identity = identity_check(tokenizer, items, trainer.train_dataset)
    (out / "identity_check.json").write_text(json.dumps(identity, indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
    for row in identity:
        print(f"identity {row['item_id']}: {row['identical']} ({row['prompt_tokens']} prompt tokens), "
              f"target {row['target_tokens']!r}", flush=True)  # fmt: skip
    if not all(row["identical"] for row in identity):
        print("refusing: SFT prompt tokens differ from the GRPO runs'", file=sys.stderr)
        return 3
    if args.check_only:
        print(f"check only: gate and identity check passed -> {out}", flush=True)
        return 0

    torch.cuda.reset_peak_memory_stats()
    trainer.train()
    log.close()

    record["finished"] = time.strftime("%Y-%m-%d %H:%M:%S")
    record["steps_completed"] = trainer.state.global_step
    record["peak_training_gb"] = round(torch.cuda.max_memory_allocated() / 2**30, 1)
    (out / "config.json").write_text(json.dumps(record, indent=2, default=str) + "\n", encoding="utf-8", newline="\n")
    print(f"done: {trainer.state.global_step} steps -> {out}", flush=True)
    return 0 if trainer.state.global_step == record["expected_steps"] else 1


if __name__ == "__main__":
    sys.exit(main())
