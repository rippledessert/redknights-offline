"""Switches off background services of classes.dex that crash the game or never stop when there is no network."""

import hashlib
import struct
import zlib

from .common import BuildError

RET_VOID = bytes.fromhex("0e00")  # return-void
RET_1 = bytes.fromhex("12100f00")  # const/4 v0, #1; return v0 (true)
RET_2 = bytes.fromhex("12200f00")  # const/4 v0, #2; return v0 (START_NOT_STICKY)
# (class, method, return type) -> new code
TODO = {
    # Push service: its x86 library is actually an ARM binary and crashes the game
    ("Lcom/floure/core/common/Init;", "initOnCreate", "V"): RET_VOID,
    ("Lcom/floure/core/lib/CoreService;", "onStartCommand", "I"): RET_2,
    # Crash reporter: its service dies offline and Android restarts it every few seconds
    ("Lcom/joycrash/sdk/c;", "c", "V"): RET_VOID,
    # Statistics library: drop every event and never start its sender thread
    ("Lcom/joylog/thread/b;", "c", "Z"): RET_1,
    ("Lcom/joylog/thread/b;", "l", "V"): RET_VOID,
}


def patch(path):
    from androguard.core.dex import DEX
    from loguru import logger

    logger.remove()
    b = bytearray(open(path, "rb").read())
    d = DEX(bytes(b))
    n = 0
    for m in d.get_encoded_methods():
        code = TODO.get((m.get_class_name(), m.get_name(), m.get_descriptor()[-1]))
        if code:
            off = m.get_code_off()
            regs, ins, _, tries, _, size = struct.unpack_from("<4HII", b, off)
            assert size * 2 >= len(code) and regs >= 1
            b[off + 16 : off + 16 + len(code)] = code
            n += 1
    if n != len(TODO):
        raise BuildError(f"classes.dex: {n} of {len(TODO)} methods found")
    b[12:32] = hashlib.sha1(b[32:]).digest()
    b[8:12] = struct.pack("<I", zlib.adler32(b[12:]))
    return bytes(b)
