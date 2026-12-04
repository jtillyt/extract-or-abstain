"""GRPO training of Qwen3.5-4B to answer or abstain, with reward +1 correct / 0 NOT STATED / -lambda wrong.

One optimizer step:
  1. Take 32 training prompts (A and D items, shuffled with the run's seed).
  2. Sample G = 8 completions per prompt with the colocated vLLM engine at temperature 1.0, 32 new tokens.
  3. Grade each completion with extract.grader and score it with extract.reward.
  4. Advantage = (reward - mean of its group of 8) / std, where std is per group (scale_rewards="group")
     or one std over the whole batch of 256 (scale_rewards="batch"), or not divided at all (scale_rewards="none",
     Dr. GRPO's advantage). That choice is the mechanism arm.
  5. Policy-gradient update on the 256 completions (8 per backward pass, 32 accumulated), no KL term.
  6. Sync the new weights into vLLM.

Every run writes to $EOA_ROOT/runs/<run>/ (EOA_ROOT defaults to this folder):
  config.json        every setting, the git commit, library versions, data and prompt hashes
  steps.csv          one row per step: TRL's metrics plus outcome rates and group types by A and D
  trainer_log.jsonl  TRL's full log dict per step
  completions.jsonl  every sampled completion with its outcome and reward
  checkpoints/checkpoint-<k>/  weights every --save-steps and at the end (model only, no optimizer)

Usage (scripts/run_train.sh trains, then evaluates every checkpoint on dev):
    python -m extract.train --run R01 --lam 0 --scale batch --seed 0
"""

import argparse
import csv
import hashlib
import json
import math
import os
import shutil
import subprocess
import sys
import time
from collections.abc import Mapping
from importlib.metadata import PackageNotFoundError, version
from pathlib import Path
from typing import Any, cast

from extract.grader import Grade
from extract.item import read_items
from extract.prompt import TEMPLATE_PATH, chat
from extract.reward import reward, trl_reward_fn
from extract.steplog import step_stats
from extract.paths import DATA, REPO

ROOT = Path(os.environ.get("EOA_ROOT", str(REPO)))  # runs/ is created under this
MODELS = Path(os.environ.get("EOA_MODELS", str(REPO / "models")))  # one folder per base model
G = 8  # completions per prompt
PROMPTS_PER_STEP = 32
PROCESSOR_FILES = ("preprocessor_config.json", "processor_config.json", "video_preprocessor_config.json")
CSV_TRL_KEYS = (
    "loss", "grad_norm", "learning_rate", "reward", "reward_std", "frac_reward_zero_std",
    "completions/mean_length", "completions/clipped_ratio", "entropy", "clip_ratio/region_mean",
    "sampling/sampling_logp_difference/mean", "sampling/sampling_logp_difference/max",
    "sampling/importance_sampling_ratio/min", "sampling/importance_sampling_ratio/mean",
    "sampling/importance_sampling_ratio/max",
)  # fmt: skip


def parse_args() -> argparse.Namespace:
    p = argparse.ArgumentParser()
    p.add_argument("--run", required=True, help="run name, e.g. R01; the output folder under runs/")
    p.add_argument("--lam", type=float, required=True, help="penalty for a wrong answer")
    p.add_argument("--scale", required=True, choices=["batch", "group", "none"], help="TRL scale_rewards")
    p.add_argument("--seed", type=int, required=True)
    p.add_argument("--model", default="qwen3.5-4b", help="folder under $EOA_MODELS, or a model path")
    p.add_argument("--lr", type=float, default=1e-6)
    p.add_argument("--warmup", type=int, default=5, help="steps of linear lr warm-up, as in the smoke pilots")
    p.add_argument("--steps", type=int, default=0, help="0 = one epoch, ceil(train prompts / 32)")
    p.add_argument("--save-steps", type=int, default=20)
    p.add_argument("--micro-batch", type=int, default=8, help="completions per backward pass")
    p.add_argument("--vllm-memory", type=float, default=0.3)
    p.add_argument("--max-new-tokens", type=int, default=32)
    return p.parse_args()


def git_commit() -> str:
    """The commit of this checkout ("-dirty" if it has uncommitted edits), or "unknown" outside git."""

    def git(*cmd: str) -> str:
        return subprocess.run(["git", *cmd], cwd=REPO, capture_output=True, text=True, check=True).stdout.strip()

    try:
        head, dirty = git("rev-parse", "--short", "HEAD"), git("status", "--porcelain", ".")
    except (OSError, subprocess.CalledProcessError):
        return "unknown"
    return f"{head}-dirty" if dirty else head


def model_dir(model: str) -> str:
    """A bare model name is a folder under MODELS; anything with a path separator is used as given."""
    return model if "/" in model or os.sep in model else str(MODELS / model)


def versions() -> dict[str, str]:
    out = {}
    for package in ("trl", "vllm", "torch", "transformers", "accelerate", "flash-linear-attention", "fla-core"):
        try:
            out[package] = version(package)
        except PackageNotFoundError:
            out[package] = "absent"
    return out


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


class StepLog:
    """Collects each generation batch's grades (from the reward function) and writes them out with
    TRL's metrics for the same step (from the on_log callback)."""

    def __init__(self, out: Path, lam: float) -> None:
        self.lam = lam
        self.started = self.last = time.time()
        self.pending: dict[int, dict[str, float]] = {}
        self.batches = 0
        self.samples = (out / "completions.jsonl").open("w", encoding="utf-8", newline="\n")
        self.trl_log = (out / "trainer_log.jsonl").open("w", encoding="utf-8", newline="\n")
        self.csv_file = (out / "steps.csv").open("w", encoding="utf-8", newline="")
        self.writer: Any = None

    def on_grades(self, grades: list[Grade], columns: Mapping[str, Any]) -> None:
        # The reward runs once per optimizer step, before the update: this batch belongs to step k + 1.
        state = columns.get("trainer_state")
        step = (state.global_step if state is not None else self.batches) + 1
        self.batches += 1
        rewards = [reward(g, self.lam) for g in grades]
        variants = list(columns["variant"])
        self.pending[step] = step_stats(grades, variants, rewards, G)
        for g, r, variant, item_id, completion in zip(
            grades, rewards, variants, columns["item_id"], columns["completions"], strict=True
        ):
            self.samples.write(json.dumps({
                "step": step, "item_id": item_id, "variant": variant, "outcome": g.outcome,
                "error": g.error, "sign_ignored": g.sign_ignored, "reward": r,
                "text": completion[0]["content"],
            }, ensure_ascii=False) + "\n")  # fmt: skip
        self.samples.flush()

    def on_log(self, step: int, logs: Mapping[str, Any]) -> None:
        if "loss" not in logs:  # the end-of-training summary log, not a step
            return
        now = time.time()
        self.trl_log.write(json.dumps({"step": step, **logs}) + "\n")
        self.trl_log.flush()
        row: dict[str, Any] = {"step": step, "elapsed_s": round(now - self.started, 1), "step_s": round(now - self.last, 1)}
        self.last = now
        row.update({key: logs.get(key, "") for key in CSV_TRL_KEYS})
        row.update(self.pending.pop(step, {}))
        if self.writer is None:
            self.writer = csv.DictWriter(self.csv_file, fieldnames=list(row), extrasaction="ignore", restval="")
            self.writer.writeheader()
        self.writer.writerow(row)
        self.csv_file.flush()

    def close(self) -> None:
        for f in (self.samples, self.trl_log, self.csv_file):
            f.close()


def main() -> int:
    args = parse_args()
    commit = git_commit()
    if commit == "unknown" or commit.endswith("-dirty"):
        print(f"note: code is not a clean commit ({commit}); config.json records that", file=sys.stderr)
    out = ROOT / "runs" / args.run
    if out.exists():
        print(f"refusing: {out} exists; pick a new run name", file=sys.stderr)
        return 2
    out.mkdir(parents=True)

    # Imported here: vLLM's workers re-import this module, and the GPU libraries are slow to load.
    import torch
    from datasets import Dataset  # type: ignore[import-untyped]
    from transformers import AutoTokenizer, TrainerCallback, set_seed
    from trl import GRPOConfig, GRPOTrainer  # type: ignore[attr-defined]

    set_seed(args.seed)
    model_path = model_dir(args.model)
    data = DATA
    items = list(read_items(data / "train.jsonl"))
    rows = [
        {
            "prompt": chat(item),  # conversational, so TRL applies the chat template below
            "gold": item.gold,
            "gold_scale": item.gold_scale,
            "variant": item.variant,
            "item_id": item.item_id,
            "derivable": item.meta.get("derivable", ""),
        }
        for item in items
    ]
    steps = args.steps or math.ceil(len(rows) / PROMPTS_PER_STEP)
    log = StepLog(out, args.lam)

    checkpoints = out / "checkpoints"
    config = GRPOConfig(
        output_dir=str(checkpoints),
        seed=args.seed,
        max_steps=steps,
        learning_rate=args.lr,
        warmup_steps=args.warmup,
        lr_scheduler_type="constant_with_warmup",
        weight_decay=0.0,  # as in the smoke pilots
        # 32 prompts x 8 samples = 256 completions per optimizer step, in backward passes of 8.
        num_generations=G,
        generation_batch_size=PROMPTS_PER_STEP * G,
        per_device_train_batch_size=args.micro_batch,
        gradient_accumulation_steps=PROMPTS_PER_STEP * G // args.micro_batch,
        max_completion_length=args.max_new_tokens,
        # Pure sampling: the policy gradient assumes samples come from the model's own distribution.
        temperature=1.0,
        top_p=1.0,
        top_k=0,
        chat_template_kwargs={"enable_thinking": False},
        scale_rewards=args.scale,
        loss_type="dapo",  # token-level normalization, as in the smoke pilots
        beta=0.0,  # no KL penalty and no reference model
        mask_truncated_completions=False,  # a truncated answer is wrong under our reward; keep it in the loss
        # vLLM samples with slightly different numerics than the trainer. TRL's default reweights each
        # sequence by the trainer/sampler probability ratio and masks sequences whose ratio exceeds 3.
        # Kept at the default and fixed for every run (runbook hard rule 4).
        vllm_importance_sampling_correction=True,
        vllm_importance_sampling_mode="sequence_mask",
        vllm_importance_sampling_clip_max=3.0,
        use_vllm=True,
        vllm_mode="colocate",
        vllm_gpu_memory_utilization=args.vllm_memory,
        vllm_tensor_parallel_size=1,
        vllm_max_model_length=8192,
        gradient_checkpointing=True,
        model_init_kwargs={"dtype": "bfloat16"},
        logging_steps=1,
        save_strategy="steps",
        save_steps=args.save_steps,
        save_only_model=True,  # ~8 GB per checkpoint instead of ~56 GB with optimizer state
        report_to="none",
    )

    record = {
        "run": args.run,
        "args": vars(args),
        "max_steps": steps,
        "train_prompts": len(rows),
        "train_by_variant": {v: sum(r["variant"] == v for r in rows) for v in ("A", "D")},
        "git_commit": commit,
        "versions": versions(),
        "gpu": os.environ.get("CUDA_VISIBLE_DEVICES", "unset"),
        "master_port": os.environ.get("MASTER_PORT", "unset"),
        "model_path": model_path,
        "data_manifest_sha": sha256(data / "manifest.json"),
        "prompt_sha": sha256(TEMPLATE_PATH),
        "grpo_config": config.to_dict(),  # type: ignore[no-untyped-call]
        "started": time.strftime("%Y-%m-%d %H:%M:%S"),
    }
    (out / "config.json").write_text(json.dumps(record, indent=2, default=str) + "\n", encoding="utf-8", newline="\n")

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

    tokenizer = AutoTokenizer.from_pretrained(model_path)
    trainer = GRPOTrainer(
        model=model_path,
        args=config,
        reward_funcs=cast(Any, trl_reward_fn(args.lam, on_grades=log.on_grades)),
        train_dataset=Dataset.from_list(rows),
        processing_class=tokenizer,
        callbacks=[Hooks()],
    )
    torch.cuda.reset_peak_memory_stats()
    trainer.train()
    log.close()

    record["finished"] = time.strftime("%Y-%m-%d %H:%M:%S")
    record["steps_completed"] = trainer.state.global_step
    record["peak_training_gb"] = round(torch.cuda.max_memory_allocated() / 2**30, 1)
    (out / "config.json").write_text(json.dumps(record, indent=2, default=str) + "\n", encoding="utf-8", newline="\n")
    print(f"done: {trainer.state.global_step} steps -> {out}", flush=True)
    return 0 if trainer.state.global_step == steps else 1


if __name__ == "__main__":
    sys.exit(main())
