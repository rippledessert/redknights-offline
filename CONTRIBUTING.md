# Contributing

## Rules

* **No game files.** No APK, asset bundles, decompiled source, extracted tables, texts, pictures, sounds or recordings, in commits or in
  issues. Describe a problem in words, name the screen, and quote the relevant lines of `offline.log`.
* No signing keys, and no links to downloads of the game.
* The server is written from observed requests and from the shape of the classes that read the answers. Do not paste decompiled code.
* Code comments are in English. `src/Server` must stay C# 7.3 without newer library features: it runs on the old Mono of Unity 5.6.
* Run `python build.py test --apk ...` before sending a change. C# is formatted with `clang-format`, Python with `black -l 130`.

## Open tasks

* **Texts:** the missing English lines (`src/Server/en.tsv`), and other languages. The localization tables have the columns
  `KEY, Korean, English, Japanese, ChineseTraditional, ChineseSimplified`; `Boot.Csv` replaces the English one at load time.
* **Mac:** play through the raid, tower, cracks, fishing, exploration, lessons and the movies at the end of chapters; compare the loudness
  of sounds with the phone.
* **Linux and Windows:** the Mac pipeline should fit with another player of the same Unity version. The shaders are already OpenGL Core.
* **Balance:** some task counters of the online game were lowered (`MSL` in `rk/tables.py`). Later chapters need real play.
* **Other client versions:** the patches look for methods by name and stop with an error when something is not found.
