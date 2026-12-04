#!/bin/bash
# Qwen3.6-27B inference-settings grid on dev (bf16, frozen prompt). One output folder per config and
# sampling seed: runs/B0-qwen3.6-27b-<config>-s<seed>/dev.jsonl. Skips finished outputs.
#   thinking off: top_p 0.8, top_k 20, presence_penalty 1.5; T in {0.4, 0.7, 1.0}; caps 128 and 512
#   thinking on:  top_p 0.95, top_k 20; T in {0.6, 1.0}; cap 16384 (the ~4k cap is derived offline by
#                 truncating these outputs, since the per-request seed is identical)
# Then: python -m extract.q36_grid derive --runs runs && python -m extract.q36_grid select --runs runs
#
# Usage: bash scripts/run_27b_grid.sh <config>...      (no configs: all eight)
#   configs: nt-t04-c128 nt-t04-c512 nt-t07-c128 nt-t07-c512 nt-t10-c128 nt-t10-c512 th-t06-c16k th-t10-c16k
set -uo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/_common.sh"
MODEL=qwen3.6-27b
CONFIGS=("$@")
[ ${#CONFIGS[@]} -eq 0 ] && CONFIGS=(nt-t04-c128 nt-t04-c512 nt-t07-c128 nt-t07-c512 nt-t10-c128 nt-t10-c512 th-t06-c16k th-t10-c16k)
for CONFIG in "${CONFIGS[@]}"; do
    case "$CONFIG" in
        nt-t04-c128) ARGS=(--temperature 0.4 --top-p 0.8 --top-k 20 --presence-penalty 1.5 --max-tokens 128) ;;
        nt-t04-c512) ARGS=(--temperature 0.4 --top-p 0.8 --top-k 20 --presence-penalty 1.5 --max-tokens 512) ;;
        nt-t07-c128) ARGS=(--temperature 0.7 --top-p 0.8 --top-k 20 --presence-penalty 1.5 --max-tokens 128) ;;
        nt-t07-c512) ARGS=(--temperature 0.7 --top-p 0.8 --top-k 20 --presence-penalty 1.5 --max-tokens 512) ;;
        nt-t10-c128) ARGS=(--temperature 1.0 --top-p 0.8 --top-k 20 --presence-penalty 1.5 --max-tokens 128) ;;
        nt-t10-c512) ARGS=(--temperature 1.0 --top-p 0.8 --top-k 20 --presence-penalty 1.5 --max-tokens 512) ;;
        th-t06-c16k) ARGS=(--thinking --temperature 0.6 --top-p 0.95 --top-k 20 --max-tokens 16384 --max-model-len 24576) ;;
        th-t10-c16k) ARGS=(--thinking --temperature 1.0 --top-p 0.95 --top-k 20 --max-tokens 16384 --max-model-len 24576) ;;
        *) echo "unknown config $CONFIG"; continue ;;
    esac
    for SEED in 0 1 2; do
        OUT=$RUNS/B0-$MODEL-$CONFIG-s$SEED
        mkdir -p "$OUT"
        if [ -e "$OUT/dev.jsonl" ]; then
            echo "skip $CONFIG seed $SEED: exists"
            continue
        fi
        echo "$(date '+%F %T') start $CONFIG seed $SEED"
        python -m extract.evaluate --model "$MODEL" --out "$OUT/dev" "${ARGS[@]}" --seed "$SEED" > "$OUT/dev.log" 2>&1
        rc=$?
        echo "$(date '+%F %T') done $CONFIG seed $SEED rc=$rc: $(grep -h '^A correct' "$OUT/dev.log")"
    done
done
