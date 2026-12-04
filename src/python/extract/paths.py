"""Where things live in the repository. The package sits in src/python/extract, three levels below the root."""

from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
DATA = REPO / "data" / "processed"  # train/dev/test.jsonl built by src/dotnet/DataBuild, with manifest.json
RAW = REPO / "data" / "raw"  # TAT-QA as downloaded
CONFIGS = REPO / "configs"
