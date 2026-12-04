#!/bin/bash
# Download the base models at the exact Hugging Face revisions used in the paper, then verify every file
# (size, SHA-256 of each LFS file against the Hub, and every shard named in a safetensors index).
#
# Usage: bash scripts/download_models.sh [local name...]   (no names = every model below)
#   Models go to $EOA_MODELS (default: models/ in this repository). Needs the `hf` CLI (huggingface_hub).
#   The trained models only need qwen3.5-4b; the others are baselines. Rerunnable: finished files are skipped.
set -uo pipefail
source "$(dirname "$0")/_common.sh"
ROOT=$EOA_MODELS
mkdir -p "$ROOT"
LOG=$ROOT/download.log

# repo|revision|local dir under $ROOT
MODELS=(
  "Qwen/Qwen3.5-0.8B|2fc06364715b967f1860aea9cf38778875588b17|qwen3.5-0.8b"
  "Qwen/Qwen3.5-2B|15852e8c16360a2fea060d615a32b45270f8a8fc|qwen3.5-2b"
  "Qwen/Qwen3.5-4B|851bf6e806efd8d0a36b00ddf55e13ccb7b8cd0a|qwen3.5-4b"
  "Qwen/Qwen3.5-9B|c202236235762e1c871ad0ccb60c8ee5ba337b9a|qwen3.5-9b"
  "Qwen/Qwen3.5-27B|fc05daec18b0a78c049392ed2e771dde82bdf654|qwen3.5-27b"
  "Qwen/Qwen3.6-27B|8f33b98937c6031bb49e713dee3e8e185aafd26f|qwen3.6-27b"
)

log() { echo "[$(date -Is)] $*" | tee -a "$LOG"; }

verify() {
  python - "$1" "$2" "$3" <<'EOF'
import hashlib
import json
import sys
from pathlib import Path

from huggingface_hub import HfApi

repo, revision, dest = sys.argv[1], sys.argv[2], Path(sys.argv[3])
info = HfApi().model_info(repo, revision=revision, files_metadata=True)
errors = []

for sibling in info.siblings:
    path = dest / sibling.rfilename
    if not path.is_file():
        errors.append(f"missing {sibling.rfilename}")
        continue
    if sibling.size is not None and path.stat().st_size != sibling.size:
        errors.append(f"size mismatch {sibling.rfilename}")
        continue
    if sibling.lfs is not None:
        digest = hashlib.sha256()
        with path.open("rb") as handle:
            while chunk := handle.read(1 << 24):
                digest.update(chunk)
        if digest.hexdigest() != sibling.lfs.sha256:
            errors.append(f"sha256 mismatch {sibling.rfilename}")

for index in dest.glob("*.index.json"):
    for shard in set(json.loads(index.read_text())["weight_map"].values()):
        if not (dest / shard).is_file():
            errors.append(f"{index.name} names missing shard {shard}")

for error in errors:
    print(f"  {error}")
print(f"{repo}: {len(info.siblings)} files checked, {len(errors)} errors")
sys.exit(1 if errors else 0)
EOF
}

command -v hf >/dev/null || { log "FATAL: the hf CLI is not on PATH (pip install huggingface_hub)"; exit 1; }

failed=0
for entry in "${MODELS[@]}"; do
  IFS='|' read -r repo rev name <<<"$entry"
  if [ "$#" -gt 0 ] && [[ " $* " != *" $name "* ]]; then
    continue
  fi
  dest="$ROOT/$name"
  log "$name: downloading $repo @ ${rev:0:12}"
  if ! hf download "$repo" --revision "$rev" --local-dir "$dest" >>"$LOG" 2>&1; then
    log "$name: download FAILED"
    failed=1
    continue
  fi
  if verify "$repo" "$rev" "$dest" 2>&1 | tee -a "$LOG" && [ "${PIPESTATUS[0]}" -eq 0 ]; then
    log "$name: VERIFIED ($(du -sh "$dest" | cut -f1))"
  else
    log "$name: VERIFY FAILED"
    failed=1
  fi
done
exit "$failed"
