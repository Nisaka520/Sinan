"""Check published Sinan assets against reviewed hashes and list signing subjects.

Archives are read only in memory. No release code is imported or executed.
"""
import hashlib
import io
import re
import sys
import urllib.request
import zipfile
from pathlib import Path

SOURCE = "https://github.com/Nisaka520/Sinan/releases/download/"
MANIFEST = Path(__file__).resolve().parents[1] / "docs" / "release-sha256.txt"
LIMIT = 128 * 1024 * 1024


def fetch(key):
    with urllib.request.urlopen(SOURCE + key, timeout=90) as response:
        return response.read(LIMIT + 1)


def collect(groups, path, data, depth=0):
    ext = Path(path).suffix.lower()
    if depth == 0:
        group = "releases"
    elif ext in (".zip", ".html"):
        group = "packages"
    elif ext in (".exe", ".ps1", ".py", ".sh", ".service", ".timer", ".dll"):
        group = "programs"
    else:
        return
    digest = hashlib.sha256(data).hexdigest()
    # Identical copies of a file across releases share a signature.
    groups[group].setdefault(digest, path)
    if ext != ".zip":
        return
    if depth >= 3:
        raise ValueError("Unexpected archive depth")
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        if sum(item.file_size for item in archive.infolist()) > LIMIT:
            raise ValueError("Oversized archive")
        for item in archive.infolist():
            if not item.is_dir():
                collect(groups, path + "/" + item.filename, archive.read(item), depth + 1)


def prepare(output, download=fetch):
    groups = {name: {} for name in ("releases", "packages", "programs")}
    seen = set()
    for line in MANIFEST.read_text(encoding="utf-8").splitlines():
        match = re.fullmatch(r"([0-9a-f]{64})  (v\d+\.\d+\.\d+/[\w.-]+)", line)
        if not match or match[2] in seen:
            raise ValueError("Invalid or duplicate manifest entry")
        key = match[2]
        seen.add(key)
        data = download(key)
        if len(data) > LIMIT or hashlib.sha256(data).hexdigest() != match[1]:
            raise ValueError("Release digest mismatch for " + key)
        collect(groups, key, data)
    output.mkdir(exist_ok=True)
    for name, entries in groups.items():
        if not 0 < len(entries) <= 1024:
            raise ValueError("Unexpected number of subjects")
        lines = []
        for digest, path in entries.items():
            if not re.fullmatch(r"[\w./-]+", path) or ".." in path.split("/"):
                raise ValueError("Unsafe subject name")
            lines.append(f"{digest}  {path}\n")
        (output / (name + ".txt")).write_bytes("".join(lines).encode())
        print(name, len(entries))
    print("Verified", len(seen), "release assets")


if __name__ == "__main__":
    prepare(Path(sys.argv[1]))
