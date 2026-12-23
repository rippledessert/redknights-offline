"""Sound of the Mac version: takes the sounds and the event structure out of the Wwise packages of the game."""

import collections
import os
import shutil
import struct
import subprocess
import sys
from multiprocessing import Pool

from . import external, wwise_table
from .common import UPDATER, WORK, BuildError, copy, need, run, say

AUDIO = UPDATER / "Audio/Android"


def package(b):
    """Contents of a .pck file (AKPK): kind, id, offset, size."""
    assert b[:4] == b"AKPK"
    header, version, *sizes = struct.unpack_from("<6I", b, 4)
    # Without external sounds the fourth size is absent and the language names start four bytes earlier
    ext = sizes[3] if header > 24 + sum(sizes[:3]) - 4 else 0
    out, q = [], 28 + sizes[0]
    for kind, size in (("bank", sizes[1]), ("wem", sizes[2]), ("ext", ext)):
        if size:
            n = struct.unpack_from("<I", b, q)[0]
            wide = n and (size - 4) // n == 24  # external sounds have 64-bit ids
            for i in range(n):
                f = struct.unpack_from("<6I", b, q + 4 + 24 * i) if wide else struct.unpack_from("<5I", b, q + 4 + 20 * i)
                block, length, start = f[-4], f[-3], f[-2]
                out.append((kind, f[0], start * block if block else start, length))
        q += size
    return out


def bank_sounds(b):
    """Sounds stored inside a bank."""
    q, index = 0, []
    while q < len(b):
        tag, n = b[q : q + 4], struct.unpack_from("<I", b, q + 4)[0]
        if tag == b"DIDX":
            index = [struct.unpack_from("<3I", b, q + 8 + 12 * k) for k in range(n // 12)]
        elif tag == b"DATA":
            for i, start, length in index:
                yield i, b[q + 8 + start : q + 8 + start + length]
        q += 8 + n


def collect():
    banks, sounds = {}, {}

    def add(i, data):  # streamed sounds also have a short beginning in the bank: keep the longest version
        if len(data) > len(sounds.get(i, b"")):
            sounds[i] = data

    for p in sorted(AUDIO.rglob("*.bnk")):
        banks[p.stem] = p.read_bytes()
    for p in sorted(AUDIO.glob("*.pck")):
        b = p.read_bytes()
        for kind, i, start, length in package(b):
            if kind == "bank":
                banks[f"{p.stem}_{i}"] = b[start : start + length]
            else:
                add(i, b[start : start + length])
    for b in banks.values():
        for i, data in bank_sounds(b):
            add(i, data)
    return banks, sounds


def convert(job):
    """wem -> ogg: ww2ogg rebuilds the Vorbis stream, ffmpeg repairs the time marks without encoding again."""
    exe, codebooks, ffmpeg, tmp, out, i, data = job
    dst = os.path.join(out, f"{i}.ogg")
    if os.path.exists(dst) and os.path.getsize(dst):
        return "ready"
    f = os.path.join(tmp, f"{i}.wem")
    codec, channels, rate = struct.unpack_from("<2HI", data, 20)
    to_ogg = [ffmpeg, "-v", "error", "-y"]
    if codec == 0xFFFE:  # a few short sounds are plain 16-bit samples
        start = data.index(b"data", 12) + 8
        data = data[start : start + struct.unpack_from("<I", data, start - 4)[0]]
        raw = ["-f", "s16le", "-ar", str(rate), "-ac", str(channels), "-i", f]
        steps = [[*to_ogg, *raw, "-c:a", "libvorbis", "-q:a", "5", "-f", "ogg", f + ".new"]]
    else:
        steps = [
            [exe, f, "--pcb", codebooks, "-o", f + ".ogg"],
            [*to_ogg, "-i", f + ".ogg", "-c", "copy", "-f", "ogg", f + ".new"],
        ]
    with open(f, "wb") as h:
        h.write(data)
    try:
        for cmd in steps:
            r = subprocess.run(cmd, capture_output=True, text=True, errors="replace")
            if r.returncode or not os.path.exists(cmd[-1]):
                return "failed: " + (r.stdout + r.stderr).strip()[-120:]
        shutil.move(f + ".new", dst)
        return "converted"
    finally:
        for x in (f, f + ".ogg", f + ".new"):
            if os.path.exists(x):
                os.unlink(x)


def build(out):
    ffmpeg = need("ffmpeg", "Install FFmpeg: https://ffmpeg.org/download.html")
    banks, sounds = collect()
    say(len(banks), "banks,", len(sounds), "sounds")
    out.mkdir(parents=True, exist_ok=True)
    tmp = WORK / "tmp/sound"
    tmp.mkdir(parents=True, exist_ok=True)
    exe, codebooks = external.ww2ogg()
    jobs = [(str(exe), str(codebooks), ffmpeg, str(tmp), str(out), i, d) for i, d in sounds.items()]
    with Pool() as p:
        c = collections.Counter(p.imap_unordered(convert, jobs, 8))
    say(", ".join(f"{n} {k}" for k, n in c.most_common(6)))
    if any(k.startswith("failed") for k in c):
        raise BuildError("some sounds could not be converted")
    d = WORK / "tmp/banks"
    shutil.rmtree(d, ignore_errors=True)
    d.mkdir(parents=True)
    # The packages repeat these banks and add three outdated ones, so the bank files alone are complete
    for p in AUDIO.rglob("*.bnk"):
        copy(p, d / p.name)
    say("Reading the bank structure")
    run(sys.executable, external.wwiser(), "-d", "xml", "-dn", d / "banks", *sorted(d.glob("*.bnk")))
    rows = wwise_table.table(d / "banks.xml")
    (out / "sound.tsv").write_text("\n".join(rows) + "\n", encoding="utf-8", newline="\n")
    say(len(rows), "sound objects")
