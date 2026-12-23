# The Mac port

There is no source project. The Mac app is the official Unity 5.6.6f2 player for the Mac with the data of the Android build, converted file
by file. The same approach should fit other Unity 5 games with the Mono runtime.

## Data: `rk/unity_convert.py`, `rk/mac_app.py`

| Part | Change |
| --- | --- |
| Build target in every serialized file | 13 (Android) to 2 (Mac) |
| Graphics API in `BuildSettings` | 17, OpenGL Core |
| Shaders | the GLES3 variant becomes the OpenGL Core one: platform 9 to 15, program type 4 to 6, and the text of the program is adapted |
| Textures | ETC1 and ETC2 become DXT1 and DXT5. The Mac player decodes ETC slowly and partly wrongly |
| Split files (`*.split0` ...) | joined |
| `PlayerSettings`, `AudioManager` | window of 1280 x 720, Unity sound switched on |

Notes on shaders:

* GLSL ES 3.00 is close enough to desktop GLSL 1.50. The header changes, precision words are removed, mobile extensions are dropped.
* The compiled programs are LZ4 blocks. Each entry has a header with keywords and the GLSL text, followed by the bindings, which stay as
  they are.
* 986 programs were checked with `glslangValidator`; the four that fail are for Android video textures and are never used.

A trap: the texture decoder returns BGRA, while the DXT encoder expects RGBA.

## Code: `src/PatchMac`

* Every method that uses Java (`AndroidJavaClass` and so on) and every native function except Lua returns a neutral value. `Wwise`
  functions return success.
* `Handheld` and its types exist only in phone players, so `RKOffline.dll` defines them.
* Paths lead to the app (resources) and to the save folder (everything writable).
* Bundles are read from the app directly. The engine's own cache would keep a second, possibly outdated, copy.
* The number format is fixed to the invariant culture. With a Russian or German system, "0.5" could not be read.
* `src/CheckEngine` compares the finished assemblies with the Mac engine and lists every missing type or method. The build stops if there
  are any.

## Lua

The game contains a native xLua library, which has no Mac version in the APK. `rk/external.py` compiles it from the sources of xLua. The game
asks the library for its version and accepts only 104, so the last commit before 105 is used, with the Lua settings of the original.

## Sound: `rk/wwise.py`, `rk/wwise_table.py`, `src/Server/Sound.cs`

The game uses Wwise, whose Mac library is not available here. So:

1. The `.pck` and `.bnk` files are unpacked, and `ww2ogg` turns the sounds into regular Ogg Vorbis files without loss.
2. `wwiser` describes the banks as XML, and `wwise_table.py` reduces that to events, actions, containers, volumes and music segments.
3. `Sound.cs` plays them through Unity. The patcher redirects `AkSoundEngine.PostEvent`, `SetState`, `SetSwitch`, `StopAll` and others.

Not reproduced: effects, distance attenuation, ducking, random variation of pitch and volume, and most parameters except the volume
sliders.

## Movies

This player shows only Ogg Theora (`MovieTexture`), so the four movies are encoded again. A click or key skips them.

## Commands for testing

If the save folder is next to the app (`RedKnights-Data`), a file named `cmd.txt` in it is read and deleted by the game. Commands, one per
line, with coordinates of a 1280 x 720 screen: `tap X Y`, `drag X Y X2 Y2`, `wait N`, `until SCENE`, `shot`, `scene`, `sound`, `speed N`,
`quit`. Results are in `game.log`.
