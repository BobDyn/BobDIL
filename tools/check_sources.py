"""Keep build products, locally saved vehicles and private references outside source control."""
from pathlib import Path
import re
import subprocess

root = Path(__file__).resolve().parents[1]
private = re.compile(rb"(?:[a-z0-9-]+[.]slack[.]com/|/(?:home|Users)/[^/]+/|[A-Z]:\\Users\\)", re.I)
paths = subprocess.check_output(["git", "ls-files", "-z"], cwd=root).decode().split("\0")
for name in filter(None, paths):
    path = root / name
    if path.suffix.lower() in {".so", ".dll", ".fmu", ".npz", ".bin", ".dylib"}:
        raise SystemExit(f"Generated binary in {name}")
    if private.search(path.read_bytes()):
        raise SystemExit(f"Local or private reference in {name}")
