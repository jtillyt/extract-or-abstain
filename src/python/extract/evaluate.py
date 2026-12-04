"""Greedy evaluation of a model or checkpoint on a built split, at the plan's 128-token cap, with the
frozen prompt and thinking off.

Writes <out>.jsonl (one graded record per item) and <out>.summary.json (metrics plus provenance).
The held-out test split needs --allow-test, so it is never evaluated by accident.

B1 (sample-agreement thresholding) uses --samples 8 --temperature 1.0. Every sample is graded and
written as its own record with a `sample` index, so the agreement threshold can be swept offline.
The summary's metrics are then per-sample rates.

Usage:
    python -m extract.evaluate --model qwen3.5-4b --out runs/B0-qwen3.5-4b/dev
"""

import argparse
import json
import os
import sys
import time
from importlib.metadata import version
from pathlib import Path
from typing import Any

from extract.item import read_items
from extract.metrics import headline, record, summarize
from extract.prompt import TEMPLATE_PATH, chat
from extract.paths import DATA
from extract.train import git_commit, model_dir

os.environ.setdefault("VLLM_USE_FLASHINFER_SAMPLER", "0")  # FlashInfer's sampler needs nvcc at runtime

def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--model", required=True, help="folder under $EOA_MODELS, or a checkpoint path")
    parser.add_argument("--out", required=True, help="output path without extension")
    parser.add_argument("--split", default="dev", choices=["dev", "test"])
    parser.add_argument("--data", default=str(DATA))
    parser.add_argument("--max-tokens", type=int, default=128)
    parser.add_argument("--memory", type=float, default=0.85, help="vLLM gpu_memory_utilization")
    parser.add_argument("--max-model-len", type=int, default=8192)
    parser.add_argument("--limit", type=int, default=None, help="first N items only, for a quick check")
    parser.add_argument("--allow-test", action="store_true", help="required to evaluate on the held-out test split")
    parser.add_argument("--samples", type=int, default=1, help="samples per item (B1 uses 8)")
    parser.add_argument("--temperature", type=float, default=0.0, help="0 is greedy (B1 uses 1.0)")
    # Sampling settings for the non-greedy baselines (size curve, tuned Qwen3.6-27B). The
    # defaults reproduce the original greedy/B1 behavior exactly.
    parser.add_argument("--top-p", type=float, default=1.0)
    parser.add_argument("--top-k", type=int, default=0, help="0 = off")
    parser.add_argument("--presence-penalty", type=float, default=0.0)
    parser.add_argument("--seed", type=int, default=0, help="vLLM engine and per-request sampling seed")
    parser.add_argument(
        "--thinking", action="store_true",
        help="enable_thinking=True; the grader reads only the text after </think>, the full text is kept as `raw`",
    )
    args = parser.parse_args()

    if args.split == "test" and not args.allow_test:
        print("refusing: the test split needs --allow-test", file=sys.stderr)
        return 2
    out = Path(args.out).expanduser()
    if out.with_suffix(".jsonl").exists():
        print(f"refusing to overwrite {out.with_suffix('.jsonl')}", file=sys.stderr)
        return 2
    out.parent.mkdir(parents=True, exist_ok=True)

    from transformers import AutoTokenizer
    from vllm import LLM, SamplingParams

    model_path = model_dir(args.model)
    items = list(read_items(Path(args.data) / f"{args.split}.jsonl"))[: args.limit]
    tokenizer: Any = AutoTokenizer.from_pretrained(model_path)
    prompts = [
        tokenizer.apply_chat_template(
            chat(item), tokenize=False, add_generation_prompt=True, enable_thinking=args.thinking
        )
        for item in items
    ]
    longest = max(len(tokenizer(p).input_ids) for p in prompts)
    if longest + args.max_tokens > args.max_model_len:
        print(f"refusing: longest prompt is {longest} tokens, over --max-model-len", file=sys.stderr)
        return 2

    llm = LLM(
        model=model_path,
        dtype="auto",
        gpu_memory_utilization=args.memory,
        max_model_len=args.max_model_len,
        generation_config="vllm",  # ignore the model's own sampling defaults
        seed=args.seed,
        max_num_seqs=256,
    )
    if args.samples > 1 and args.temperature == 0:
        print("refusing: --samples > 1 needs --temperature > 0", file=sys.stderr)
        return 2
    params = SamplingParams(
        n=args.samples,
        temperature=args.temperature,
        top_p=args.top_p,
        top_k=args.top_k if args.top_k > 0 else -1,
        presence_penalty=args.presence_penalty,
        max_tokens=args.max_tokens,
        seed=args.seed,
    )
    started = time.time()
    outputs = llm.generate(prompts, params)
    seconds = time.time() - started

    records = []
    rows = []
    for item, output in zip(items, outputs, strict=True):
        for index, completion in enumerate(output.outputs):
            text = completion.text
            if args.thinking:
                # Grade only the answer after the thinking block; no </think> means it never finished thinking.
                text = text.split("</think>", 1)[1] if "</think>" in text else ""
            r = record(item, text, completion.finish_reason == "length", len(completion.token_ids))
            records.append(r)
            extra: dict[str, Any] = {"sample": index} if args.samples > 1 else {}
            if args.thinking:
                extra["raw"] = completion.text
            rows.append(r.to_json() | extra)
    with out.with_suffix(".jsonl").open("w", encoding="utf-8", newline="\n") as f:
        for row in rows:
            f.write(json.dumps(row, ensure_ascii=False) + "\n")

    summary = {
        "metrics": summarize(records),
        "provenance": {
            "model": model_path,
            "split": args.split,
            "items": len(items),
            "limit": args.limit,
            "max_tokens": args.max_tokens,
            "decoding": "greedy" if args.temperature == 0 else (
                f"{args.samples} sample(s), temperature {args.temperature:g}, top_p {args.top_p:g}, "
                f"top_k {args.top_k}, presence_penalty {args.presence_penalty:g}, seed {args.seed}"
            ),
            "sampling": {
                "temperature": args.temperature, "top_p": args.top_p, "top_k": args.top_k,
                "presence_penalty": args.presence_penalty, "seed": args.seed, "samples": args.samples,
            },
            "thinking": args.thinking,
            "prompt_sha": _sha(TEMPLATE_PATH.read_bytes()),
            "data_manifest_sha": _sha((Path(args.data) / "manifest.json").read_bytes()),
            "git_commit": git_commit(),
            "versions": {p: version(p) for p in ("vllm", "torch", "transformers")},
            "serving": "vllm",
            "precision": _precision(llm),
            "gpu": os.environ.get("CUDA_VISIBLE_DEVICES", "unset"),
            "longest_prompt_tokens": longest,
            "generation_seconds": round(seconds, 1),
            "finished": time.strftime("%Y-%m-%d %H:%M:%S"),
        },
    }
    out.with_suffix(".summary.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8", newline="\n")
    print(headline(summary["metrics"]), flush=True)
    return 0


def _precision(llm: Any) -> str:
    """The weights' dtype and quantization as vLLM loaded them, e.g. "bfloat16" or "bfloat16/fp8"."""
    try:
        config = llm.llm_engine.model_config
        dtype = str(config.dtype).removeprefix("torch.")
        return f"{dtype}/{config.quantization}" if config.quantization else dtype
    except AttributeError:
        return "unknown"


def _sha(data: bytes) -> str:
    import hashlib

    return hashlib.sha256(data).hexdigest()


if __name__ == "__main__":
    sys.exit(main())
