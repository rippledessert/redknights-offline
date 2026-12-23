# Testing

## Without the game

```
python build.py test --apk /path/to/original.apk
```

* `tests/Server` starts the server as a normal program and plays through every mode with real requests, on several saves and with a clock
  that can be moved forward.
* `tests/Client` gives the answers of the server to the response classes of the patched game itself. This finds missing fields and wrong
  types. Five of the 484 classes look into tables that only exist in the running game; they are skipped by name in `build.py`.

Logs: `work/server-test.log`, `work/client-test.log`.

## In the game, with the autopilot

A test build plays by itself, faster than normal, and writes what it sees to `offline.log`:

```
python build.py android --apk original.apk --bot bots/campaign.txt --save my-save.json
```

This creates `dist/RedKnights-Offline-test.apk`. It has the same package and key as the normal build and is installed over it. The save given with
`--save` goes to a file of its own (`test-save-*.json`), and the normal save is not touched. `--bot` and `--save` also work for the Mac version,
but only on Android are the taps real touch events.

Scripts have one step per line; `#` starts a comment:

| Step | Meaning |
| --- | --- |
| `speed N` | game speed |
| `wait N` | seconds |
| `scene NAME` | wait for a scene, for example `scLobby` |
| `click CLASS.METHOD [N]` | tap the N-th visible button that calls this method |
| `try CLASS.METHOD [N]` | the same, but carry on if there is no such button |
| `tap X Y` | tap a point of a 1280 x 720 screen |
| `battle CLASS.METHOD` | fight until this button of the result window can be tapped |
| `escape` | close the upper window |
| `campaign N` | win N story stages, with lessons, rewards and growth on the way |
| `shot TEXT` | log a marker and pause, time to take a screenshot |
| `look` | log all visible buttons |
| `state` | log the progress |
| `server levels 1`, `server clock SECONDS`, `server ap N`, `server raidhp SHARE`, `server give ITEM N` | change the server for the test |

Examples are in `bots/`. A rich save for the late modes can be made from any save with the tutorial done:

```
python tools/make_test_save.py offline-save.json test-save.json
```

Useful commands with an emulator or phone:

```
adb install -r dist/RedKnights-Offline-test.apk
adb shell am start -n com.joygames.tt.alpha/com.joygames.mixsdk.JoyUnityContext
adb pull /sdcard/Android/data/com.joygames.tt.alpha/files/offline.log
adb exec-out screencap -p > screen.png
```
