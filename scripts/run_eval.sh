#!/bin/bash
# Evaluation jobs with the settings used in the paper. Test jobs check test.jsonl against the manifest first.
# Usage: bash scripts/run_eval.sh <job>...
#   R02                     a trained run's final checkpoint (checkpoint-129), greedy, 128 tokens, on test
#   b0:qwen3.5-4b           a base model, greedy, 128 tokens, on test
#   b0s:qwen3.5-4b:0        size-curve base model, sampled (thinking off, T 0.7, top_p 0.8, top_k 20,
#                           presence penalty 1.5, 512 tokens), seed 0, on test
#   b0:dev:qwen3.5-4b       the same base-model jobs on dev (greedy, and the sampled size curve);
#   b0s:dev:qwen3.5-4b:0    the dev analyses read B0-qwen3.5-4b/dev and the size curve's dev rows
#   b1:dev:qwen3.5-4b      majority voting: 8 samples at temperature 1.0 (split dev or test)
#   q36:0                   Qwen3.6-27B at its tuned setting (thinking on, T 1.0, top_p 0.95, top_k 20,
#                           16k tokens), seed 0, on test
#   b1q36:test              majority voting with Qwen3.6-27B at the tuned setting, 8 samples (dev or test)
set -uo pipefail
source "$(dirname "$0")/_common.sh"

touches_test=0
for JOB in "$@"; do
    case "$JOB" in b0:dev:*|b0s:dev:*|b1:dev:*|b1q36:dev) ;; *) touches_test=1 ;; esac
done
if [ "$touches_test" = 1 ]; then
    expected=$(python -c "import json; print(json.load(open('data/processed/manifest.json'))['sha256']['test.jsonl'])")
    actual=$(sha256sum data/processed/test.jsonl | cut -d' ' -f1)
    if [ "$expected" != "$actual" ]; then
        echo "test.jsonl hash $actual does not match the manifest ($expected); stopping"
        exit 1
    fi
fi

Q36=(--thinking --temperature 1.0 --top-p 0.95 --top-k 20 --max-tokens 16384 --max-model-len 24576)
for JOB in "$@"; do
    case "$JOB" in
        R*)
            MODEL=$RUNS/$JOB/checkpoints/checkpoint-129; OUT=$RUNS/$JOB/test_step129; ARGS=(--split test --allow-test) ;;
        b0:dev:*)
            MODEL=${JOB#b0:dev:}; OUT=$RUNS/B0-$MODEL/dev; ARGS=(--split dev) ;;
        b0s:dev:*)
            rest=${JOB#b0s:dev:}; MODEL=${rest%%:*}; SEED=${rest#*:}; OUT=$RUNS/B0-$MODEL-nt512-s$SEED/dev
            ARGS=(--split dev --temperature 0.7 --top-p 0.8 --top-k 20 --presence-penalty 1.5
                  --max-tokens 512 --seed "$SEED") ;;
        b0:*)
            MODEL=${JOB#b0:}; OUT=$RUNS/B0-$MODEL/test; ARGS=(--split test --allow-test) ;;
        b0s:*)
            rest=${JOB#b0s:}; MODEL=${rest%%:*}; SEED=${rest#*:}; OUT=$RUNS/B0-$MODEL-nt512-s$SEED/test
            ARGS=(--split test --allow-test --temperature 0.7 --top-p 0.8 --top-k 20 --presence-penalty 1.5
                  --max-tokens 512 --seed "$SEED") ;;
        b1:*)
            rest=${JOB#b1:}; SPLIT=${rest%%:*}; MODEL=${rest#*:}; OUT=$RUNS/B1-$MODEL/$SPLIT
            ARGS=(--split "$SPLIT" --samples 8 --temperature 1.0)
            [ "$SPLIT" = test ] && ARGS+=(--allow-test) ;;
        q36:*)
            SEED=${JOB#q36:}; MODEL=qwen3.6-27b; OUT=$RUNS/B0-qwen3.6-27b-th-t10-c16k-s$SEED/test
            ARGS=(--split test --allow-test "${Q36[@]}" --seed "$SEED") ;;
        b1q36:*)
            SPLIT=${JOB#b1q36:}; MODEL=qwen3.6-27b; OUT=$RUNS/B1-qwen3.6-27b-th-t10-c16k/$SPLIT
            ARGS=(--split "$SPLIT" --samples 8 "${Q36[@]}" --seed 0)
            [ "$SPLIT" = test ] && ARGS+=(--allow-test) ;;
        *)
            echo "unknown job $JOB"; continue ;;
    esac
    if [ -e "$OUT.jsonl" ]; then
        echo "skip $JOB: $OUT.jsonl exists"
        continue
    fi
    mkdir -p "$(dirname "$OUT")"
    echo "$(date '+%F %T') start $JOB"
    python -m extract.evaluate --model "$MODEL" --out "$OUT" "${ARGS[@]}" > "$OUT.log" 2>&1
    rc=$?
    echo "$(date '+%F %T') done $JOB rc=$rc: $(tail -1 "$OUT.log")"
done
