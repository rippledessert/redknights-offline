# How it works

## The client

A Unity 5.6.6f2 game with the Mono runtime, so its C# assemblies are regular .NET files. It logs in through a store SDK, asks for a list of
servers, and then sends every action as a request to one address: an HTTP `POST /watermelon` with gzip-compressed JSON.

```
request   {"context": 7, "tr_id": "...", "retry": "n", "commands": [{"cmd": "begin_stage", "stage_key": "Stage_01_01_E", "deck": {...}}]}
answer    {"context": 7, "error_code": 0, "time": ..., "commands": [{"cmd": "begin_stage", "error_code": 0, "random_seed": ..., ...}]}
```

One request can carry several commands. Fights are calculated by the client; the server only hands out a random seed and the possible loot,
and later learns the result. That is why a small server is enough.

The game resources (asset bundles, texts, tables, Lua scripts, sound) are in `assets/CompressUpdater.7z` inside the APK.

## The server: `src/Server`

`RKOffline.dll` is loaded by the game itself. It listens on `127.0.0.1:18610`, so nothing leaves the device.

| File | Contents |
| --- | --- |
| `Boot.cs` | start, HTTP, gzip, log, filling gaps in the English texts |
| `Json.cs` | small JSON reader and writer with numbers as `long` |
| `Game.cs` | save file, account, stages, inventory, table reader |
| `Growth.cs` | pets, skills, summoning, equipment options |
| `Modes.cs` | quests, enhancing, crafting, shops, boxes, tower, cracks |
| `Extras.cs` | collection, costumes, destiny, exploration, fishing, mastery |
| `Raid.cs` | boss raid for one player |
| `Tidy.cs` | runs on the client side: hides removed modes, adds missing buttons, ends stuck lessons |
| `Bot.cs` | autopilot, test builds only |
| `Mac.cs`, `Sound.cs` | Mac version only |

A command is one `case` in the server. An unknown command gets an empty successful answer and a `stub:` line in `offline.log`, so the game
goes on and the gap is visible.

The save is written to a temporary file first and the previous version is kept, so a crash cannot destroy it.

### Tables

The server needs prices, rewards and probabilities. `rk/tables.py` reads them from `masterdata.bundle` of your client and writes a compact
text table, `work/data.tsv`, that is embedded into the DLL. It is generated on every computer and is never part of the repository.

A few online-only values are changed on the way: task counters meant for years of daily play are lowered, and levels above the cap of this
version are cut.

## Patches of the game code: `src/PatchGame`

`Assembly-CSharp.dll` is changed with Mono.Cecil. Every patch is commented in `Program.cs`. The main ones:

1. `LRK.Awake` starts the server before anything else.
2. The server list always comes from the local server, and airplane mode is not treated as an error.
3. Login through the store becomes a local account.
4. The online update check reports "ready", since all resources are in the APK.
5. The socket connection for chat and parties is never opened.
6. The interface language is English.
7. Tutorial gifts reach the inventory. The original client reads this reward but never adds it.
8. The boss raid works for one player (below).

Methods are searched by name, and the patcher stops when it does not find exactly what it expects.

`rk/dex.py` also switches off five methods in `classes.dex`: a push service that crashes on x86, a crash reporter that is restarted for
ever without a network, and a statistics sender.

### The boss raid

The scene of the original raid no longer exists in this client; a later party raid has replaced it. Its scene still contains the stage, the
dragons and most of the interface. The two combat scripts are therefore swapped by name: the scene asks for the party script and gets the
original solo one, with extra fields so that the serialized data still fits. `Raid.cs` provides the list, the health of every part and the
rewards, and the damage is kept between attempts.

## Building the APK: `rk/apk.py`

Only three entries differ from the original: `Assembly-CSharp.dll`, `classes.dex` and the new `RKOffline.dll`. All others are copied as
compressed bytes. The APK gets a version 1 (JAR) signature with your own key, and is then read back and compared with the original.
