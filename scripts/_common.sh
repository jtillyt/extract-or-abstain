# Shared setup for the run scripts. Paths can be overridden with EOA_ROOT (where runs/ goes) and
# EOA_MODELS (one folder per base model); both default to folders inside this repository.
# Pick the GPU the usual way, e.g. `CUDA_VISIBLE_DEVICES=0 bash scripts/run_train.sh ...`.
REPO=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
export EOA_ROOT=${EOA_ROOT:-$REPO}
export EOA_MODELS=${EOA_MODELS:-$REPO/models}
export VLLM_USE_FLASHINFER_SAMPLER=0  # FlashInfer's sampler needs nvcc at runtime
RUNS=$EOA_ROOT/runs
cd "$REPO" || exit 1
[ -f .venv/bin/activate ] && source .venv/bin/activate

# Evaluate every checkpoint of runs/<run> on dev (greedy, 128 tokens) into runs/<run>/dev_step<k>.
# EVAL_LIMIT=N evaluates only the first N dev items (quick checks).
eval_checkpoints() {
    local run=$1 out=$RUNS/$1 checkpoint step rc
    for checkpoint in $(ls -d "$out"/checkpoints/checkpoint-* | sort -V); do
        step=${checkpoint##*-}
        python -m extract.evaluate --model "$checkpoint" --out "$out/dev_step$step" \
            ${EVAL_LIMIT:+--limit $EVAL_LIMIT} > "$out/dev_step$step.log" 2>&1
        rc=$?
        echo "[$(date -Is)] $run dev step $step exit=$rc: $(grep -h '^A correct' "$out/dev_step$step.log")"
    done
}
