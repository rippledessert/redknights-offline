"""Folders of the project and small helpers shared by all build steps."""

import hashlib
import os
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
WORK = Path(os.environ.get("RK_WORK", ROOT / "work"))  # everything taken or derived from the game; never commit it
DIST = Path(os.environ.get("RK_DIST", ROOT / "dist"))  # finished builds; never publish them
KEYS = Path(os.environ.get("RK_KEYS", ROOT / "signing"))  # your personal APK key; never commit it

APK = WORK / "apk"  # selected files of the original APK
UPDATER = WORK / "updater"  # contents of assets/CompressUpdater.7z: bundles, texts, scripts, sound
MANAGED = APK / "assets/bin/Data/Managed"
TABLES = WORK / "data.tsv"
TOOLS = WORK / "tools"

# The only client these patches are written for
SOURCE_SIZE = 831966784
SOURCE_SHA256 = "21a1bee3ea54969b0e2468a526dfd43abb050efd4bc59e990390e21ce2721759"


class BuildError(Exception):
    """A problem the user can solve; shown without a stack trace."""


def say(*a):
    print(*a, flush=True)


def need(program, hint):
    found = shutil.which(program)
    if not found:
        raise BuildError(f"'{program}' was not found. {hint}")
    return found


def run(*cmd, cwd=None):
    """Runs a program and returns its output; on failure shows the last lines of it."""
    r = subprocess.run(
        [str(c) for c in cmd],
        cwd=cwd,
        text=True,
        encoding="utf-8",
        errors="replace",
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
    )
    if r.returncode:
        raise BuildError("command failed: " + " ".join(map(str, cmd)) + "\n" + "\n".join(r.stdout.strip().splitlines()[-25:]))
    return r.stdout


def write(path, data):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(data)


def copy(src, dst):
    dst = Path(dst)
    dst.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(src, dst)


def copy_tree(src, dst):
    src = Path(src)
    if not src.is_dir():
        raise BuildError(f"folder not found: {src}")
    for p in src.rglob("*"):
        if p.is_file() and not p.name.startswith("._"):
            copy(p, Path(dst) / p.relative_to(src))


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        while block := f.read(1 << 22):
            h.update(block)
    return h.hexdigest()
