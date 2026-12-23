"""Open-source helpers for the Mac build that are downloaded as source code: xLua, ww2ogg, wwiser."""

import os
import re
import shutil
import sys

from .common import TOOLS, need, run, say, write

REPOS = {
    # The game checks the version of the native library: it wants 104, so this is the last commit before 105
    "xLua": ("https://github.com/Tencent/xLua", "0fc11027673fac8526217ff438b2c6eaf185cb57"),
    "ww2ogg": ("https://github.com/hcs64/ww2ogg", "14ed9b0dd62e815a38702b5f03c57006cbe2501b"),
    "wwiser": ("https://github.com/bnnm/wwiser", "94580dd3de3280933d69c435e96d4e2c3b443207"),
}


def repo(name):
    url, commit = REPOS[name]
    d = TOOLS / name
    if not (d / ".git").exists():
        git = need("git", "Install Git: https://git-scm.com")
        say("Downloading", url)
        tmp = TOOLS / (name + ".part")
        shutil.rmtree(tmp, ignore_errors=True)
        run(git, "init", "-q", tmp)
        run(git, "-C", tmp, "fetch", "-q", "--depth", "1", url, commit)
        run(git, "-C", tmp, "checkout", "-q", "FETCH_HEAD")
        tmp.rename(d)
    return d


def zig(*args, cwd=None):
    """The Zig compiler comes as a Python package and builds C and C++ for any system on any system."""
    run(sys.executable, "-m", "ziglang", *args, cwd=cwd)


def xlua():
    """The native half of the Lua bridge, as an Intel Mac library."""
    out = TOOLS / "xlua"
    if out.exists():
        return out
    b = repo("xLua") / "build"
    lua = b / "lua-5.3.5/src"
    conf = TOOLS / "xlua-include"
    # What the CMake script of xLua would do: fill in the length of source names in the Lua settings
    text = (lua / "luaconf.h.in").read_text(encoding="utf-8")
    write(conf / "luaconf.h", re.sub(r"#cmakedefine LUA_IDSIZE.*", "#define LUA_IDSIZE 120", text).encode())
    files = sorted(p for p in lua.glob("*.c") if p.name not in ("lua.c", "luac.c")) + [
        b / n for n in ("i64lib.c", "perflib.c", "xlua.c")
    ]
    files += sorted(p for p in (b / "luasocket").glob("*.c") if p.name not in ("wsocket.c", "serial.c", "unix.c"))
    say("Compiling xLua for the Mac")
    flags = ["-O2", "-DLUA_USE_MACOSX", "-DLUA_COMPAT_APIINTCASTS", "-I", conf, "-I", lua, "-I", b, "-I", b / "luasocket"]
    zig("cc", "-target", "x86_64-macos", "-shared", "-w", *flags, "-o", out, *files)
    return out


def ww2ogg():
    exe = TOOLS / ("ww2ogg-bin.exe" if os.name == "nt" else "ww2ogg-bin")
    d = repo("ww2ogg")
    if not exe.exists():
        say("Compiling ww2ogg")
        src = [d / "src" / n for n in ("ww2ogg.cpp", "wwriff.cpp", "codebook.cpp", "crc.c")]
        zig("c++", "-O2", "-I", d / "src", "-o", exe, *src)
    return exe, d / "packed_codebooks_aoTuV_603.bin"


def wwiser():
    return repo("wwiser") / "wwiser.py"
