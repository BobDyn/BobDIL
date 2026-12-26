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

# Unity resolves script references by the GUID in the adjacent metadata file.
tracked = set(paths)
guids = {}
for name in sorted(tracked):
    if not name.startswith("Assets/"):
        continue
    if name.endswith(".cs") and name + ".meta" not in tracked:
        raise SystemExit(f"Missing Unity metadata for {name}")
    if not name.endswith(".meta"):
        continue
    if name.endswith(".cs.meta") and name[:-5] not in tracked:
        raise SystemExit(f"Orphaned script metadata in {name}")
    guid = re.search(r"^guid: ([0-9a-f]{32})$", (root / name).read_text(), re.M)
    if not guid:
        raise SystemExit(f"Invalid Unity GUID in {name}")
    key = guid.group(1)
    if key in guids:
        raise SystemExit(f"Duplicate Unity GUID in {name} and {guids[key]}")
    guids[key] = name
