"""Builds RedKnights.app: the Mac player of Unity 5.6.6f2 with the converted data of the phone client."""

import io
import os
import plistlib
import re
import struct
import traceback
from multiprocessing import Pool
from pathlib import Path

from . import external, unity_convert
from .common import APK, MANAGED, UPDATER, WORK, BuildError, copy, copy_tree, need, run, say, write

VERSION = "0.10"
UNITY = "5.6.6f2"
BIN = APK / "assets/bin/Data"


class Player:
    """The parts of the Unity editor for the Mac that are needed. unity: path of Unity.app."""

    def __init__(self, unity):
        c = Path(unity)
        c = c if c.name == "Contents" else c / "Contents"
        self.dir = c / "PlaybackEngines/MacStandaloneSupport/Variations/macosx64_nondevelopment_mono"
        self.engine = self.dir / "Data/Managed/UnityEngine.dll"
        self.ui = c / "UnityExtensions/Unity/GUISystem/Standalone/UnityEngine.UI.dll"
        self.net = c / "UnityExtensions/Unity/Networking/Standalone/UnityEngine.Networking.dll"
        for f in (self.dir / "UnityPlayer.app", self.engine, self.ui, self.net):
            if not f.exists():
                raise BuildError(f"not found: {f}\n--unity must be the Unity.app of the Unity {UNITY} editor for the Mac")
        info = plistlib.loads((self.dir / "UnityPlayer.app/Contents/Info.plist").read_bytes())
        if UNITY not in info.get("CFBundleGetInfoString", ""):
            raise BuildError(f"wrong Unity version, {UNITY} is needed: " + info.get("CFBundleGetInfoString", "unknown"))


def skeleton(player, app):
    """Player, engine libraries, settings and icon."""
    c, data = app / "Contents", app / "Contents/Resources/Data"
    inner = player.dir / "UnityPlayer.app/Contents"
    copy_tree(inner, c)
    copy_tree(inner / "Data/Managed/etc", data / "Managed/etc")
    copy(inner / "Resources/unity default resources", data / "Resources/unity default resources")
    for f in (player.engine, player.ui, player.net):
        copy(f, data / "Managed" / f.name)
    info = plistlib.loads((c / "Info.plist").read_bytes())
    info.update(
        CFBundleExecutable="RedKnights",
        CFBundleIdentifier="local.redknights.offline",
        CFBundleName="Red Knights",
        CFBundleShortVersionString=VERSION,
        CFBundleVersion=VERSION,
        CFBundleIconFile="PlayerIcon.icns",
        NSHighResolutionCapable=False,
    )
    write(c / "Info.plist", plistlib.dumps(info))
    os.replace(c / "MacOS/UnityPlayer", c / "MacOS/RedKnights")
    (c / "MacOS/RedKnights").chmod(0o755)
    from PIL import Image

    picture, parts = Image.open(APK / "res/mipmap-xxxhdpi-v4/icon.png").convert("RGBA"), b""
    for kind, n in ((b"ic07", 128), (b"ic08", 256), (b"ic09", 512)):
        f = io.BytesIO()
        picture.resize((n, n), Image.LANCZOS).save(f, "PNG")
        parts += kind + struct.pack(">I", f.tell() + 8) + f.getvalue()
    write(c / "Resources/PlayerIcon.icns", b"icns" + struct.pack(">I", len(parts) + 8) + parts)


def code(managed, app):
    """Patched assemblies and the native Lua library."""
    c = app / "Contents"
    for f in managed.glob("*.dll"):
        copy(f, c / "Resources/Data/Managed" / f.name)
    copy(external.xlua(), c / "Plugins/xlua.bundle/Contents/MacOS/xlua")
    info = {
        "CFBundleExecutable": "xlua",
        "CFBundleIdentifier": "local.xlua",
        "CFBundlePackageType": "BNDL",
        "CFBundleName": "xlua",
    }
    write(c / "Plugins/xlua.bundle/Contents/Info.plist", plistlib.dumps(info))


def settings(b):
    """globalgamemanagers: window instead of full screen, Unity sound on, OpenGL Core."""
    import UnityPy

    f = UnityPy.load(b).file
    f._m_target_platform = unity_convert.MAC
    for o in f.objects.values():
        if o.type.name == "PlayerSettings":
            t = o.read_typetree()
            t.update(
                displayResolutionDialog=0,
                defaultIsFullScreen=False,
                defaultIsNativeResolution=False,
                defaultScreenWidth=1280,
                defaultScreenHeight=720,
                resizableWindow=True,
                runInBackground=True,
                submitAnalytics=False,
                productName="RedKnights",
                companyName="Offline",
                defaultScreenOrientation=3,
            )
            o.save_typetree(t)
        elif o.type.name == "AudioManager":  # switched off in the original because Wwise plays everything
            t = o.read_typetree()
            t["m_DisableAudio"] = False
            o.save_typetree(t)
        elif o.type.name == "BuildSettings":
            t = o.read_typetree()
            t["m_GraphicsAPIs"] = [17]  # OpenGL Core
            o.save_typetree(t)
    return f.save()


def serialized(b):
    """A scene or asset file: full conversion when it has shaders or textures, otherwise only the platform number changes."""
    import UnityPy

    f = UnityPy.load(b).file
    if type(f).__name__ != "SerializedFile":
        return None, 0
    if any(o.type.name in ("Shader", "Texture2D", "Cubemap") for o in f.objects.values()):
        n = unity_convert.serialized(f)
        return f.save(), n
    i = b.index(b"\0", 20) + 1
    if struct.unpack_from("<i", b, i)[0] != unity_convert.ANDROID:
        raise ValueError("platform number not found")
    return b[:i] + struct.pack("<i", unity_convert.MAC) + b[i + 4 :], 0


def one(job):
    """kind: bundle or file (possibly in several parts)."""
    kind, parts, dst = job
    try:
        if os.path.exists(dst) and os.path.getsize(dst) and os.path.getmtime(dst) > os.path.getmtime(unity_convert.__file__):
            return 0, None
        if kind == "bundle":
            return unity_convert.convert(parts[0], dst), None
        b, n = b"".join(open(p, "rb").read() for p in parts), 0
        if dst.endswith("globalgamemanagers"):
            b = settings(b)
        elif not dst.endswith((".resource", ".resS")):
            new, n = serialized(b)
            b = b if new is None else new
        write(dst, b)
        return n, None
    except Exception:
        return 0, parts[0] + ": " + traceback.format_exc()[-700:]


def convert(jobs):
    shaders, bad = 0, []
    with Pool(maxtasksperchild=60) as p:
        for k, (n, error) in enumerate(p.imap_unordered(one, jobs, 4), 1):
            shaders += n
            if error:
                bad.append(error)
            if k % 200 == 0:
                say(f"  {k} of {len(jobs)}")
    say(len(jobs), "files,", shaders, "shaders converted")
    if bad:
        raise BuildError(f"{len(bad)} files failed:\n" + "\n".join(bad[:5]))


def data(app):
    """Scenes and built-in assets."""
    out, groups = app / "Contents/Resources/Data", {}
    for p in BIN.rglob("*"):
        q = p.relative_to(BIN).as_posix()
        if (
            not p.is_file()
            or q.startswith("Managed/")
            or q in ("settings.xml", "Resources/unity default resources", "unity default resources")
        ):
            continue
        m = re.match(r"(.*)\.split(\d+)$", q)  # large files are cut into parts of 1 MB on Android
        groups.setdefault(m[1] if m else q, {})[int(m[2]) if m else 0] = str(p)
    say("Converting scenes and assets")
    convert(
        [
            ("file", [v[i] for i in sorted(v)], str(out / ("Resources/" if k == "unity_builtin_extra" else "") / k))
            for k, v in groups.items()
        ]
    )
    for p in (APK / "assets").iterdir():
        if p.is_file():
            copy(p, out / "StreamingAssets" / p.name)
    for name in ("Audio", "Movies"):
        copy_tree(APK / "assets" / name, out / "StreamingAssets" / name)


def movies(app):
    """The old player only shows Ogg Theora."""
    ffmpeg = need("ffmpeg", "Install FFmpeg: https://ffmpeg.org/download.html")
    if "libtheora" not in run(ffmpeg, "-v", "quiet", "-encoders"):
        raise BuildError("this FFmpeg cannot write Theora video (no libtheora); install a full build")
    say("Converting movies")
    for p in sorted((APK / "assets/Movies").glob("*.mp4")):
        dst = app / "Contents/Resources/Data/StreamingAssets/Movies" / (p.stem + ".ogv")
        if dst.exists():
            continue
        dst.parent.mkdir(parents=True, exist_ok=True)
        tmp = WORK / "tmp" / dst.name
        tmp.parent.mkdir(parents=True, exist_ok=True)
        quality = ["-vf", "scale=1280:720", "-c:v", "libtheora", "-q:v", "8", "-c:a", "libvorbis", "-q:a", "5"]
        run(ffmpeg, "-v", "error", "-y", "-i", p, *quality, tmp)
        copy(tmp, dst)
        tmp.unlink()


def bundles(app):
    """Asset bundles are converted, texts, tables and scripts are copied."""
    jobs = []
    for p in UPDATER.rglob("*"):
        if p.is_file():
            dst = app / "Contents/Game/Updates" / p.relative_to(UPDATER)
            with open(p, "rb") as f:
                unity = f.read(7) == b"UnityFS"
            if unity:
                jobs.append(("bundle", [str(p)], str(dst)))
            else:
                copy(p, dst)
    say("Converting asset bundles (the longest step)")
    convert(jobs)
