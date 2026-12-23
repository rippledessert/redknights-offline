#!/usr/bin/env python3
"""Builds the offline version of Lineage Red Knights from your own copy of the original Android client.

python build.py check    show what is installed and what is missing
python build.py android  --apk path/to/client.apk
python build.py mac      --apk path/to/client.apk --unity path/to/Unity.app
python build.py test     --apk path/to/client.apk      build the server and run the tests, no game needed
python build.py clean    delete the unpacked game and temporary files (finished builds and your key stay)
"""

import argparse
import shutil
import sys
from pathlib import Path

from rk.common import DIST, KEYS, MANAGED, ROOT, SOURCE_SHA256, TABLES, WORK, BuildError, copy, say

M = "assets/bin/Data/Managed/"


def patched(a, mac=None):
    """Server and patched client. mac: the Mac player of Unity."""
    from rk import dotnet, source, tables

    if sys.version_info < (3, 10):
        raise BuildError("Python 3.10 or newer is needed")
    dotnet.sdk()
    source.extract(a.apk, a.any_version)
    if not TABLES.exists():
        say("Exporting the game tables")
        tables.build()
    say("Compiling the server and patching the client")
    define = ";".join(x for x in ("MAC" if mac else "", "BOT" if a.bot else "") if x)
    server = dotnet.build(
        "src/Server", "server-mac" if mac else "server", RkDefine=define, RkBot=a.bot, RkSave=a.save, RkUnity=mac and mac.engine
    )
    if mac:
        # The Mac patches come on top of the phone patches, so the assembly is patched against the phone server first
        phone = dotnet.build("src/Server", "server", RkDefine="BOT" if a.bot else "", RkBot=a.bot, RkSave=a.save)
    else:
        phone = server
    game = WORK / "bin/Assembly-CSharp.dll"
    say(dotnet.execute(dotnet.build("src/PatchGame", "patch"), MANAGED, phone, game, *(["bot"] if a.bot else [])).splitlines()[0])
    if not mac:
        return server, game
    mix, out = WORK / "tmp/managed", WORK / "bin/managed-mac"
    for d in (mix, out):
        shutil.rmtree(d, ignore_errors=True)
        d.mkdir(parents=True)
    for f in MANAGED.glob("*.dll"):
        copy(f, mix / f.name)
    copy(game, mix / game.name)
    copy(server, mix / server.name)
    say(dotnet.execute(dotnet.build("src/PatchMac", "patch-mac"), mix, server, mac.engine, out).strip())
    for f in mix.glob("*.dll"):
        if not (out / f.name).exists() and not f.name.startswith("UnityEngine"):
            copy(f, out / f.name)
    missing = dotnet.execute(dotnet.build("src/CheckEngine", "check-engine"), out, mac.engine).strip()
    # Generic methods and arrays are written differently in the two libraries but exist in both
    missing = [l for l in missing.splitlines() if not any(x in l for x in ("Instantiate(!!0", "Invoke(", "[0..."))]
    if missing:
        raise BuildError("the Mac engine lacks:\n" + "\n".join(missing))
    return server, out


def tests(server, game):
    from rk import dotnet

    say("Testing the server")
    log = dotnet.execute(dotnet.build("tests/Server", "server-test"), TABLES)
    (WORK / "server-test.log").write_text(log, encoding="utf-8")
    bad = [l for l in log.splitlines() if l.startswith("FAIL")]
    say(sum(l.startswith("PASS") for l in log.splitlines()), "passed,", len(bad), "failed")
    # The replies must also be readable for the game's own classes
    run = WORK / "tmp/client-test"
    shutil.rmtree(run, ignore_errors=True)
    for f in MANAGED.glob("*.dll"):
        copy(f, run / f.name)
    copy(game, run / game.name)
    copy(server, run / server.name)
    log = dotnet.execute(dotnet.build("tests/Client", "client-test"), run, run / game.name, TABLES)
    (WORK / "client-test.log").write_text(log, encoding="utf-8")
    # Outside the engine these five cannot find the game tables they look into; in the game they work
    known = ("begin_stage", "end_stage", "end_crack", "end_raid", "get_raid_list")
    bad += [l for l in log.splitlines() if l.startswith("FAIL") and l.split()[1] not in known]
    if bad:
        raise BuildError("\n".join(bad))
    say("The classes of the game can read the answers")


def android(a):
    from rk import apk, dex
    from rk.common import APK

    server, game = patched(a)
    if not a.skip_tests:
        tests(server, game)
    new = {
        M + "Assembly-CSharp.dll": game.read_bytes(),
        M + "RKOffline.dll": server.read_bytes(),
        "classes.dex": dex.patch(APK / "classes.dex"),
    }
    out = DIST / ("RedKnights-Offline-test.apk" if a.bot else "RedKnights-Offline.apk")
    apk.build(a.apk, new, out)
    apk.verify(a.apk, out, new)
    say("Ready:", out)


def mac(a):
    from rk import mac_app, wwise

    if not a.unity:
        raise BuildError("--unity path/to/Unity.app (editor 5.6.6f2 for the Mac) is needed")
    player = mac_app.Player(a.unity)
    _, managed = patched(a, player)
    app = DIST / "RedKnights.app"
    mac_app.skeleton(player, app)
    mac_app.code(managed, app)
    if not a.code_only:
        mac_app.data(app)
        mac_app.bundles(app)
        mac_app.movies(app)
        wwise.build(app / "Contents/Game/Sound")
    say("Ready:", app)


def test(a):
    tests(*patched(a))


def check(a):
    import importlib.util

    for name in ("dotnet", "git", "ffmpeg"):
        say(f"{name:12}", shutil.which(name) or "MISSING" + ("" if name == "dotnet" else " (needed for the Mac version only)"))
    for name in ("UnityPy", "py7zr", "androguard", "cryptography", "lz4", "etcpak", "texture2ddecoder", "PIL", "ziglang"):
        say(f"{name:12}", "ok" if importlib.util.find_spec(name) else "MISSING: python -m pip install -r requirements.txt")
    say(f"{'free space':12}", f"{shutil.disk_usage(ROOT).free / 1e9:.0f} GB (Android needs about 4, the Mac version 6)")
    say(f"{'signing key':12}", "exists" if (KEYS / "key.pem").exists() else "will be created")


def clean(a):
    shutil.rmtree(WORK, ignore_errors=True)
    say("Deleted", WORK)


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("command", choices=["check", "android", "mac", "test", "clean"])
    p.add_argument("--apk", type=Path, help="original client CN 0.7.0, SHA-256 " + SOURCE_SHA256)
    p.add_argument("--unity", type=Path, help="Unity.app of the editor 5.6.6f2 for the Mac")
    p.add_argument("--any-version", action="store_true", help="do not check the APK (the patches will most likely not fit)")
    p.add_argument("--skip-tests", action="store_true")
    p.add_argument("--code-only", action="store_true", help="mac: only replace the code of an existing RedKnights.app")
    p.add_argument("--bot", type=Path, help="test build: script for the autopilot, see docs/TESTING.md")
    p.add_argument("--save", type=Path, help="test build: prepared save, see docs/TESTING.md")
    a = p.parse_args()
    for k in ("apk", "bot", "save", "unity"):
        v = getattr(a, k)
        if v:
            setattr(a, k, v.expanduser().resolve())
            if not getattr(a, k).exists():
                raise BuildError(f"not found: {v}")
    if a.command in ("android", "mac", "test") and not a.apk:
        raise BuildError("--apk path/to/client.apk is needed")
    globals()[a.command](a)


if __name__ == "__main__":
    try:
        main()
    except BuildError as e:
        sys.exit(f"\nStopped: {e}")
