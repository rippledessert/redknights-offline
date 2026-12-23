# Red Knights Offline

An unofficial preservation project for **Lineage Red Knights** (Lineage RK), the mobile RPG whose servers were shut down. It turns the
original Android client into a **single-player game that needs no server and no network**, and ports that client to the **Mac**.

The original client is kept. A small server written from scratch runs inside the game and answers its requests, so the story, battles,
growth, shops and quests work as they did, and progress is saved on your device.

> **There are no game files here.** This repository contains only code written for this project. You build the playable version yourself
> from your own copy of the original APK, for your own use. Please do not upload the APK, built versions, or data taken from the game,
> neither here nor in issues.

## What works

| Part of the game | Android | Mac |
| --- | --- | --- |
| Login, hero choice, intro, lessons | works | intro works, lessons not checked |
| Story, normal and hard | works (played up to 3-8, all 105 stages pass the tests) | first battle checked |
| Heroes, pets, summoning, training, evolution, skills | works | opens, not checked in full |
| Equipment: enhancing, crafting, composing, options | works | not checked |
| Quests, achievements, shops, boxes, quick clear | works | not checked |
| Tower, time cracks, exploration, fishing | works | not checked |
| Boss raid, rebuilt for one player | works | not checked |
| Collection, costumes, pet destiny, mastery | works | not checked |
| Sound and movies | original engine | own player, volume balance is approximate |

Every request behind these parts is covered by automatic tests. Less tested on a real screen: fighting in a transformation, tower quest
rewards, moving enhancement between items, rerolling options, blessing pets.

**Removed on purpose:** PvP, clans, rankings, trade, chat, events, real-money shop. Their buttons are hidden.

**Language:** English. About 11% of the English texts were never translated by the publisher and appear in Chinese. Translations go to
[`src/Server/en.tsv`](src/Server/en.tsv). Voices and movies are the ones in the Chinese client.

## What you need

1. **The original APK**, version CN 0.7.0, package `com.joygames.tt.alpha`, 831,966,784 bytes. The patches fit this file only:

   ```
   SHA-256  21a1bee3ea54969b0e2468a526dfd43abb050efd4bc59e990390e21ce2721759
   ```

   This project cannot help you find it. The game resources are inside the APK, no separate download is needed.
2. **Python 3.10+** and the **.NET SDK 8+** ([download](https://dotnet.microsoft.com/download)). Any system will do; this
   build script itself was tested on Linux, so please report problems with Windows or macOS.
3. About 4 GB of free disk space (6 GB for the Mac version) and 2 GB of free memory.

For the Mac version also:

4. **Unity 5.6.6f2** (build `6bac21139588`), the editor *for the Mac*, from the
   [Unity download archive](https://unity.com/releases/editor/archive). Only files inside `Unity.app` are used. The editor does not have
   to be started, and no license has to be activated for this build, but Unity's terms apply to you.
5. **Git** and **FFmpeg** with Theora support (`ffmpeg -encoders` must list `libtheora`).

## Build

```
git clone https://github.com/rippledessert/redknights-offline
cd redknights-offline
python -m pip install -r requirements.txt
python build.py check
```

`check` shows what is missing. On some systems the command is `python3`. A virtual environment (`python -m venv .venv`) is a good idea.

### Android

```
python build.py android --apk /path/to/original.apk
```

It takes a minute or two and creates `dist/RedKnights-Offline.apk`. Install it:

```
adb install dist/RedKnights-Offline.apk
```

or copy it to the phone and open it there. Things to know:

* If the original game is installed, uninstall it first: the publisher signed it with another key.
* The first build creates **your own signing key** in `signing/`. Keep a copy and never publish it. A build signed with another key cannot
  be installed over the existing one, and uninstalling deletes the save.
* The client has only 32-bit libraries (`armeabi-v7a` and `x86`). Phones that run 64-bit apps only cannot start it. Development and
  tests used an x86 emulator with Android 7.0 (API 24).
* The first start unpacks about 0.9 GB and needs a few minutes. Airplane mode is fine.

### Mac

```
python build.py mac --apk /path/to/original.apk --unity /path/to/Unity.app
```

It converts every texture, shader and sound, which takes from ten minutes to an hour, and creates `dist/RedKnights.app` (about 1.6 GB).
An interrupted build continues where it stopped. The app can also be built on Linux or Windows and copied to the Mac.

* On Apple silicon the app needs **Rosetta 2**, because the Unity 5 player exists only for Intel. Apple has announced that full Rosetta
  support ends after macOS 27.
* The app is not notarized. If macOS refuses to open it after copying from another computer, run
  `xattr -dr com.apple.quarantine RedKnights.app`.

## Saves

| | Where |
| --- | --- |
| Android | `/sdcard/Android/data/com.joygames.tt.alpha/files/offline-save.json` |
| Mac | `~/Library/Application Support/Offline/RedKnights/offline-save.json` |
| Mac, portable | in a folder named `RedKnights-Data` next to `RedKnights.app`, if you create one |

The save is a readable JSON file, the same on both systems: copy it to move your progress. `offline.log` beside it lists problems and
requests the server does not know.

## Documentation

* [How it works](docs/HOW_IT_WORKS.md): the client, the server, the patches, the boss raid
* [The Mac port](docs/MAC_PORT.md): converting a Unity 5.6 Android game without its source project
* [Testing](docs/TESTING.md): automatic tests, the autopilot, prepared saves
* [Contributing](CONTRIBUTING.md): rules and open tasks

## Legal

Lineage and Lineage Red Knights are trademarks of NCSoft. The game, its name, art, sound, texts and data belong to NCSoft and its partners.
This is a non-commercial fan project. It is not affiliated with, endorsed by or supported by them.

The code in this repository is under the [MIT License](LICENSE). The license covers this code only and gives no rights to the game. Whether
you may modify your copy of the game depends on the law of your country; nothing here is legal advice. Tools used by the build are listed in
[THIRD_PARTY.md](THIRD_PARTY.md).
