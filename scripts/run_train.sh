#!/bin/bash
# GRPO: train one run, then evaluate every checkpoint on dev.
# Usage: bash scripts/run_train.sh <run> <lambda> <batch|group|none> <seed> [extract.train args, e.g. --lr 3e-6]
# Example (the main λ=1 arm, seed 0): bash scripts/run_train.sh R02 1 batch 0
set -uo pipefail
source "$(dirname "$0")/_common.sh"
RUN=$1; LAM=$2; SCALE=$3; SEED=$4; shift 4

echo "[$(date -Is)] $RUN: lambda $LAM, scale $SCALE, seed $SEED"
python -m extract.train --run "$RUN" --lam "$LAM" --scale "$SCALE" --seed "$SEED" "$@"
rc=$?
echo "[$(date -Is)] $RUN train exit=$rc"
[ "$rc" -ne 0 ] && exit "$rc"
eval_checkpoints "$RUN"
