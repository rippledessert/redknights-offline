"""Takes what the build needs out of the user's own copy of the original APK. The APK itself is only read."""

import re
import zipfile

from .common import APK, SOURCE_SHA256, SOURCE_SIZE, UPDATER, BuildError, say, sha256, write

WANTED = re.compile(r"^(assets/.*|classes\.dex|AndroidManifest\.xml|res/mipmap-xxxhdpi-v4/icon\.png)$")
ARCHIVE = "assets/CompressUpdater.7z"


def extract(apk, any_version=False):
    done = APK / ".done"
    if done.exists():
        return
    say("Checking", apk)
    if (apk.stat().st_size != SOURCE_SIZE or sha256(apk) != SOURCE_SHA256) and not any_version:
        raise BuildError(
            "this is not the supported client (CN 0.7.0, SHA-256 " + SOURCE_SHA256 + ").\n"
            "The patches look for exact methods of that version. Use --any-version to try anyway."
        )
    say("Unpacking the APK")
    with zipfile.ZipFile(apk) as z:
        for i in z.infolist():
            if WANTED.match(i.filename) and not i.is_dir():
                write(APK / i.filename, z.read(i))
    say("Unpacking the game resources (about half a minute, 0.9 GB)")
    import py7zr

    # Needs about 1 GB of memory; a broken download shows up here as a CRC error
    with py7zr.SevenZipFile(APK / ARCHIVE) as z:
        z.extractall(UPDATER)
    (APK / ARCHIVE).unlink()
    done.write_text("ok")
