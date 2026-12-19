<p align="right"><b>English</b> | <a href="README.zh-CN.md">&#31616;&#20307;&#20013;&#25991;</a></p>

# Horizon Converter

A fast, self-contained converter for Aerofly FS file formats — textures, sounds, scenery containers, text dumps and 3D models — written in C# / .NET 10, for **Windows desktop** and **Android**.

It is a from-scratch reimplementation of [AeroflyFS-Native-Converter](https://github.com/RishiK-06/AeroflyFS-Native-Converter) (Python), roughly **39× faster** on batch texture work, with no Python, no `wasmtime`, and no native dependencies at runtime.

---

## What it does

| You have | You get | Notes |
| --- | --- | --- |
| `.ttx` texture | `.png` | DXT1/3/5, BC5 normal maps, ETC1/2, ASTC (mobile), RGBA, R8 |
| PNG / JPG / BMP / GIF | `.ttx` | DXT1, DXT5, ETC2, R8, RGBA lossless, ASTC 4x4/5x5/6x6/8x8 |
| `.ttx` | `.ttx` | re-encode on the fly (format / size / compression) |
| `.tsb` sound pack | `.wav` | one WAV per chunk |
| WAV / MP3 / OGG | `.tsb` | PCM sound pack |
| WAV / MP3 / OGG | `.wav` | normalised to PCM |
| `.toc` `.tsc` `.wad` `.tmb` `.tsl` | `.txt` | readable text dump |
| `.ttc` scenery texture | `.png` | level-0 image |
| PNG / JPG / BMP | `.ttc` | with full mip chain |
| `.tmb` 3D model | `.obj` + `.mtl` + PNG textures | **every part keeps its name**, textures matched automatically |
| `.zip` / `.tme` | each other | package unpack / repack |

`.ttx` files are read in every container flavour found in the wild: plain, `tmcompress`-compressed (LZHAM) and the XOR-obfuscated variant used by user-folder liveries.

## Why it is fast

| Stage | Original (Python) | Horizon Converter |
| --- | --- | --- |
| LZHAM | `wasmtime` + `pylzham` | pure C# port: **99 MB/s decode, 5–22 MB/s encode** (effort dependent), 5.5–8.6× ratio (official 9.15×) |
| Texture decode | `texture2ddecoder` + per-pixel Python | managed SIMD BC1/2/3/4/5, ETC1/2, ASTC |
| Texture encode | per-block Python | SIMD block encoders (BC1 40.9 dB vs 38.0 dB naive) |
| PNG writing | Pillow | own encoder, per-row adaptive filters + .NET zlib |
| Batching | single thread | `Parallel.ForEach`, all cores |
| Runtime | Python 3 + 6 native packages | one self-contained executable |

Measured on the same 24 real game textures (66.4 MB, 4096² / 2048² mixed):

| Scenario | Python | C# 1 thread | C# 8 threads |
| --- | --- | --- | --- |
| TTX → PNG, 24 files | 183.2 s | 14.6 s (12.5×) | **4.7 s (39×)** |
| one 4096² DXT1 TTX → PNG | 12–16 s | ≈ 1.0 s | — |
| PNG → TTX, 1024² DXT1 with mips + LZHAM | 11.1 s | 0.64 s (17×) | — |

## Download and run

Grab a build from the releases page:

- `HorizonConverter-<version>-win-gui.exe` — double-click, nothing to install.
- `HorizonConverter-<version>-win-cli.exe` — command line.
- `HorizonConverter-<version>.apk` — Android 7.0+ (arm64), same converter core as the desktop build.

Both executables are single files with the .NET runtime embedded (~37 MB / ~50 MB). If Windows shows *"Windows protected your PC"*, this build has no commercial certificate — choose **More info → Run anyway**, and compare the file against `SHA256SUMS.txt` if you want certainty.

## Desktop GUI

![Horizon Converter GUI](docs/screenshot.png)

Fourteen modes in the sidebar; drag & drop files or whole folders. Pick the platform once — **Aerofly FS 4** or **Aerofly FS Global** — and the format list only offers what that build ships (DXT5 / DXT1 / RGBA / R8, or ASTC / ETC2 / RGBA), so there is no guessing “auto” entry any more. Options follow the selected mode (texture size, ASTC quality, Y-up, Substance-friendly textures…). Output defaults to the source folder; when that is read-only it falls back to `Documents\HorizonConverter-out`, `%LOCALAPPDATA%`, temp, or next to the exe.

Keyboard: `Ctrl+O` add files, `Ctrl+Enter` convert, `Del` clear, `Ctrl+Shift+O` open the output folder.

**Language.** The GUI, the CLI and the Android app follow the system language: a Chinese display language gives Chinese, everything else English. Override in the GUI or CLI with `--lang zh|en` (or the `HORIZON_LANG` environment variable).

**ASTC on the desktop.** The GUI runs the OpenCL ASTC encoder in a hidden console helper: `HorizonConverter.Cli.exe` in the same folder, in the sibling `cli` folder, or set `HORIZON_GPU_WORKER` to its path. Some GPU drivers crash when OpenCL is loaded into a WinForms process, hence the separate process. When the helper or an OpenCL device is missing, encoding falls back to the CPU by itself; the log names the encoder in use (`ASTC encoder: ...`).

## Command line

```
HorizonConverter <file-or-folder> [-m mode] [-f format] [-o out]
                 [-d outdir] [--size N] [--astc-quality fast|standard|high]
                 [--flip|--no-flip] [--no-compress] [--jobs N] [--info]
                 [--lang zh|en] [--astc-backend auto|cpu|gpu] [--accept-terms]
```

Common modes: `ttx2png`, `png2ttx` (alias `image2ttx`), `ttx2ttx`, `png2preview`, `tsb2wav`, `audio2tsb`, `audio2wav`, `tm2txt`, `ttc2png`, `png2ttc` (alias `image2ttc`), `tmb2obj`. Run `HorizonConverter --help` for everything, including the `zip2tme` / `tme2zip` package modes.

```bat
:: a whole folder of textures -> PNG, 8 threads, mirrored output tree
HorizonConverter "E:\Aerofly FS 4\aircraft\a350_1000" -m ttx2png -d out -j 8

:: livery PNG -> DXT5 with a full mip chain, LZHAM-compressed
HorizonConverter livery.png -m image2ttx -f dxt5

:: mobile texture: ASTC 6x6, high quality
HorizonConverter livery.png -m image2ttx -f astc6x6 --astc-quality high

:: 3D model with named parts and textures
HorizonConverter a350_1000.tmb -m tmb2obj
```

`--info` reports what a file contains without converting anything (texture format, mip count, model part count…). `--lang zh` switches the help, errors and per-file log lines to Chinese; `--lang en` forces English; without it the CLI uses `HORIZON_LANG` and then the OS UI language.

## 3D model export (TMB → OBJ)

```
a350_1000.obj              geometry, one `o`/`g` per part, `usemtl` per surface
a350_1000.mtl              material library (map_Kd / map_Bump / map_Ks / map_Ke / map_d)
a350_1000-parts.csv        part name, material, triangle count, texture list
a350_1000-textures.csv     which file every texture came from, and how it matched
a350_1000_textures/        every referenced texture converted to PNG
```

- **Part names are preserved** (`WingL`, `StabilizerVertical`, `StrobeRear`, `Spoiler6R`, `MainGearBrakeHose5Lb`…); duplicates get a `_2` suffix.
- Textures are matched by name against the model folder and then its parents. When several liveries sit side by side (`base/`, `qatar/`, `sa_air_china/`…), the folder covering the most referenced names wins, so one model never mixes two liveries. Force one with `--livery qatar`.
- Extra flags: `--y-up` (Blender / glTF coordinates), `--no-uv-flip`, `--no-textures`, `--sp`.
- Source data is Z-up with X as the longitudinal axis, which is what OBJ consumers expect here; `--y-up` converts to Y-up.

**For Substance Painter**, use `--sp`: textures are written flat next to the OBJ and named after the material — `ext05_basecolor.png`, `ext05_normal.png`, `ext05_specular.png`… which is what SP expects when you drag a texture set in.

### Model import (OBJ / glTF → TMB)

`HorizonConverter model.obj -m obj2tmb`
`HorizonConverter model.gltf -m obj2tmb`
`HorizonConverter model.glb  -m obj2tmb`

glTF 2.0 (`.gltf` + `.bin`, or a single-file `.glb`) is read with its node hierarchy, so every node
that carries a mesh becomes one part with the node name. Embedded textures (GLB buffer views or
`data:` URIs) are decoded in memory, external ones are read from disk. The glTF Y-up orientation is
rotated into the Z-up layout Aerofly uses; PBR maps are mapped onto Aerofly channels
(`baseColor` → diffuse, `normal` → normal, `metallicRoughness` → specular,
`occlusion` → ambient, `emissive` → illumination).

* Every `o` / `g` group becomes one TMB part; the object name is kept (only `A-Z a-z 0-9 _ - .`
  survive, duplicates get a `_2` suffix, and the parts report lists them all).
* Materials become TMB materials with `shader_hint "standard exterior"` - the value the game
  ships. `--shader-hint` overrides it (for example `glass exterior`).
* Textures referenced by the MTL (`map_Kd`, `map_Ka`, `map_Ks`, `map_Bump`) are converted to TTX
  **next to the `.tmb`**, which is how every aircraft ships; an existing file is overwritten and
  the log says so. `--texture-subdir` puts them into `<name>_textures/` instead.
* OBJ sources are treated as Y-up (Blender / Max / Maya) and rotated to Aerofly's Z-up;
  `--obj-keep-axis` keeps them as-is (use it for OBJ written by `tmb2obj`).
* UVs are flipped (`v = 1 - v`) and the winding is reversed, which is what Aerofly expects;
  `--no-import-flip` disables both.
* The writer verifies itself: it reads the file back and fails if any part disappeared
  (`round-trip check failed`). The summary prints the part/triangle/material/texture counts.

Round-trip check used during development: A350-1000 (296 parts, 246,663 triangles) → OBJ → TMB
keeps the part names and their order, and the bounding box is bit-identical.

Known limits: OBJ and glTF 2.0 only (no FBX/DAE), one shader hint for the whole model, and no
animations (static scenery and static aircraft parts only). glTF triangle strips / fans, sparse
accessors and morph targets are skipped; metallic/roughness and `alphaMode` are not turned into
material uniforms. Part tags are not writable: every shipped model stores an empty 8-byte tag and
any text would change that payload layout, so the writer rejects non-empty tags. `--no-collision`
skips the hull. Duplicate part names are kept and reported as warnings, since shipped models
contain duplicates too.

## Android app

- Package `com.horizonconverter.app`, label **Horizon 转换器**, identical converter core.
- The phone UI is in Chinese (the desktop build is in English); both share the same strings and formats.
- All modes: TTX→PNG, Image→TTX, TTX→TTX, Preview→TTX, TMB→OBJ, OBJ→TMB, TSB→WAV, Audio→TSB, Audio→WAV, TTC→PNG, Image→TTC, TM→TXT, ZIP→TME, TME→ZIP.
- Files come in through the system picker (SAF); results land in `Download/AeroflyConv` (changeable). Model exports are packed as a zip.
- Fully offline, no network permission. Android 11+ blocks other apps from `Android/data/<package>`, so copy game assets in with a file manager or over USB.

Scripted testing hook:

```bat
adb push livery.png /sdcard/Android/data/com.horizonconverter.app/files/in/
adb shell am start -n com.horizonconverter.app/crc6464a7149c56133886.MainActivity ^
  --ez autorun true --es mode png2ttx --es format astc6x6 --es quality fast
adb pull /sdcard/Android/data/com.horizonconverter.app/files/out/result.txt
```

## Build from source

Requirements: .NET 10 SDK, Windows 10/11 (the desktop image decoder uses GDI+). For the APK: `dotnet workload install android`, a JDK 17+, and the Android SDK.

```powershell
dotnet build AeroflyConv.slnx -c Release

dotnet publish src/AeroflyConv.Cli/AeroflyConv.Cli.csproj -c Release -r win-x64 `
  --self-contained true /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true `
  /p:EnableCompressionInSingleFile=true /p:DebugType=none -o out/cli
dotnet publish src/AeroflyConv.Gui/AeroflyConv.Gui.csproj -c Release -r win-x64 `
  --self-contained true /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true `
  /p:EnableCompressionInSingleFile=true /p:DebugType=none -o out/gui

dotnet build src/AeroflyConv.Android/AeroflyConv.Android.csproj -c Release
```

`tools/release.ps1` does build + sign + checksums in one go, and `.github/workflows/release.yml` publishes a GitHub release from a tag. See [RELEASING.md](RELEASING.md).

## Verification

The repo ships self-check tools that compare against independent implementations rather than trusting our own code:

| Tool | Checks |
| --- | --- |
| `tools/LzhamCheck` | decode / encode against the official LZHAM C++ build |
| `tools/AstcCheck` | ASTC decode against `texture2ddecoder` fixtures |
| `tools/AstcEncCheck` | ASTC encode, plus on-device GPU validation |
| `tools/Verify` | end-to-end hashes: TTX→PNG, TSB→WAV, TM→TXT, TTC, round trips |

`tests/vectors` (real game files) is intentionally **not** in the repo. Point the tools at your own Aerofly FS 4 installation to run them.

## Known limitations

- **No FLAC input** since 1.0 (the decoder library had no license). Convert to WAV/MP3/OGG first.
- Image input is decoded by the host: GDI+ on Windows (PNG/JPG/BMP/GIF), `BitmapFactory` on Android. PSD/TIFF/WebP/TGA/HDR are **not** read.
- ASTC encoding is single-partition, single-plane: good quality (≈42 dB at 6x6 on a diffuse livery) but not `astcenc -thorough`. The standard tier spends about 3.4 s on a 2048² texture with 12 mips, the high tier about 8 s.
- Shipped scenery tiles (`map_*.ttc`) come in two containers: `0x12345672` (PC `images\us\`, tmcompress/BC1) is read and written; `0x12345671` (world basemap and every downloaded mobile tile, a v2 container with a 77-byte header) is not decoded yet.
- `.afsenc` (encrypted livery packages) is deliberately unsupported.
- OBJ export writes geometry, UVs and materials; it does not bake lighting or emit glTF (yet).

## License

Source-available under the [PolyForm Perimeter License 1.0.0](LICENSE): read, use, modify and
share it for any purpose except providing a product that competes with it. The [usage
notice](EULA.md) covers the name, third-party components and the file-rights reminder.
Releases up to and including 1.0 were published under MIT and remain available under those terms.
1.1 and the first 1.2 builds shipped under an All Rights Reserved licence; from the switch
onward, 1.2 and later are published under PolyForm Perimeter 1.0.0.

The desktop app asks you to accept the agreement on first launch, the phone app shows the same
dialog, and the CLI needs `--accept-terms` (or `HORIZON_ACCEPT_TERMS=1`) before it converts
anything:

```powershell
HorizonConverter livery.png -m png2ttx --target fs4 --accept-terms
```

Third-party components are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md); their
licenses apply to those components only.

The file formats were reverse-engineered from the game and cross-checked against **Rishi K**'s
[AeroflyFS-Native-Converter](https://github.com/RishiK-06/AeroflyFS-Native-Converter) (reference
only, no code taken). LZHAM is by Rich Geldreich (public domain); ASTC follows **ARM astc-encoder**
(Apache-2.0).

This project ships no Aerofly game assets and is not affiliated with IPACS.
