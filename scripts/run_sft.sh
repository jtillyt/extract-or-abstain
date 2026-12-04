#!/bin/bash
# SFT baseline: train one run, then evaluate every checkpoint on dev.
# Usage: bash scripts/run_sft.sh <run> <seed> --lr <lr> [extract.sft args]
# Example (the selected learning rate): bash scripts/run_sft.sh R17 0 --lr 1e-5
set -uo pipefail
source "$(dirname "$0")/_common.sh"
RUN=$1; SEED=$2; shift 2

echo "[$(date -Is)] $RUN: SFT, seed $SEED"
python -m extract.sft --run "$RUN" --seed "$SEED" "$@"
rc=$?
echo "[$(date -Is)] $RUN train exit=$rc"
[ "$rc" -ne 0 ] && exit "$rc"
eval_checkpoints "$RUN"
