# Changelog

## 1.2.2 (public release, 2026-12-19 — preview options removed; contains the internal builds listed below)

### Removed

- **Preview image packing removed.** The *Preview → TTX* GUI page, the CLI mode `png2preview`
  (and its aliases `preview`, `make2preview`), `PreviewWriter`, `EngineText.PreviewPacked`
  and the related test were deleted. The program no longer offers any preview-image option;
  `preview` is no longer accepted after `-m` and nothing is written to `preview.ttx` /
  `preview_small.ttx` by the converter.

## 1.2.5

### Speed

- **ASTC: content-adaptive search.** Opaque (RGB) blocks now measure their own mean
  absolute deviation and, when they are flat or gently varying, look at fewer refine
  candidates / iterations instead of the full shortlist. Busy blocks and blocks with
  alpha keep the original budget, so the alpha channel quality is unchanged
  (`AstcEncCheck`: photo 29.07 dB, gradient 35.04 dB, alpha 47.94 dB before and after;
  real fixtures within 0.01–0.02 dB).
- **LZHAM: automatic effort by payload size.** The default `--lzham` effort is now
  `auto`: `fast` for payloads up to 8 MiB and `turbo` above that (compression ratio
  drops only ~3 %, encode time roughly halves on large textures). Explicit
  `--lzham fast | normal | turbo` still wins. GUI and CLI share the default; the GUI
  has no LZHAM combo so it now uses `auto`.
- CLI help updated (`--lzham auto`). 

## 1.2.4

### Interface

* **Every part of the desktop tool now speaks both languages.**
  * The engine's per-file notes (decoding, encoding, resizing, power-of-two warning, slot-format
    note, alpha hint) follow the GUI language instead of always being English.
  * The CLI gains `--lang zh|en` (also `--lang=zh`), honours `HORIZON_LANG`, and otherwise follows
    the OS UI language. Its help text, option errors, licence notice, per-file errors and the final
    summary line are all translated.
* **The Android app follows the phone language.** Chinese phones show Chinese, every other
  language English. The layout moved into string resources (`values/` English default,
  `values-zh/` Chinese); every status line, toast, dialog button, log message and the licence
  dialog pick the active language at runtime.

### GPU

* **The desktop GUI now uses OpenCL for ASTC encoding.** Loading OpenCL inside a WinForms process
  crashes some GPU drivers, so the GUI starts `HorizonConverter.Cli.exe --astc-gpu-worker` as a
  hidden helper (found next to the GUI, in the sibling `cli` folder, or via `HORIZON_GPU_WORKER`)
  and streams RGBA / ASTC blocks over stdio. If the helper or an OpenCL device is missing or
  breaks, encoding silently falls back to the CPU.
* The GUI log names the encoder and the device (`ASTC encoder: OpenCL GPU (NVIDIA GeForce RTX 3060
  Laptop GPU)` or `ASTC encoder: CPU (no usable OpenCL GPU)`). `--astc-backend cpu` forces the CPU
  in the CLI; `HORIZON_GUI_GPU=0` disables the GUI helper for troubleshooting.
* Desktop GPU encoding needs the CLI executable beside the GUI; the CLI now also accepts
  `--lang`.

## 1.2.3

### Interface

* **Bilingual desktop interface: Chinese and English, chosen automatically from the Windows
  display language.** Chinese Windows shows Chinese; every other language shows English.
  `--lang zh|en` (or the `HORIZON_LANG` environment variable) overrides the choice.
* Every visible desktop string is localized: navigation, options, hints, buttons, tooltips,
  progress and status lines, toasts, log messages, the About box, the licence dialog, the
  drag-and-drop overlay and the startup error box.
* Per-file engine log lines (format/size summary, power-of-two warning) stay in English.
* Fixed the card header: the Files subtitle no longer overlaps the title, and the two-line
  empty-state hint is no longer clipped.

## 1.2.2 (internal build)

### Interface

* **Flat visual language** (desktop app): one solid near-black surface, a single cyan accent,
  hairline borders and consistent corner radii. The gradient cards, button highlights,
  progress-bar glow and radial backdrop are gone.
* **Fixed the page title colliding with its explanation line.** The two labels are now stacked
  from the measured title height (`LayoutHeader`), so they no longer overlap at any DPI or
  font fallback. The outdated "Any ImageSharp format" hint now names the real input formats.
* **Smoother windowed to maximized transition.**
  * The window no longer opts out of DWM transitions, and the blurred DWM backdrop is not
    requested.
  * The backdrop is a single solid fill instead of a gradient bitmap rebuilt on every resize;
    the window is still composed off-screen (`WS_EX_COMPOSITED`) so controls do not flash
    while an edge is dragged.
  * Added a `--screenshot ... --resize WxH` automation hook that walks window sizes and captures
    each, used to verify the layout at 1100x740, 1560x940 and 1260x820, and a `--resize-bench`
    hook that reports the synchronous relayout + repaint cost of a resize step.

## 1.2.1

### Fixes

* **TMB to OBJ exported only about 1% of the triangles of shipped aircraft.** Most patches store
  their triangles as a strip (`strip_index_list`); the exporter read only `index_list` and skipped
  the rest. Strips are now expanded with alternating winding (`n` indices give `n - 2` triangles,
  degenerate stitching triangles dropped). On the stock A350 the OBJ went from 2,650 to 246,663
  triangles across all 296 parts; vertex, normal and UV counts are unchanged.
* The OBJ header, the log and `--info` now report the number of triangles actually written
  (strip degenerates excluded), so they no longer disagree with each other.

## 1.2

Everything below is in addition to 1.1; the 1.1 sections are kept further down.

### New formats and containers

* **Scenery tiles**: the game's `scenery\images\us\*.ttc` tiles (`0x12345672` marker, tmcompress/BC1)
  are readable now and the converter writes the same layout back, so a replaced tile keeps loading.
  The v2 container used by the world basemap and every downloaded mobile tile (`0x12345671`) is
  detected and reported instead of being mis-decoded.
* **TTC payload is tmcompress (LZHAM)** like the shipped tiles instead of zlib.
* **Preview packing** (`png2preview`, GUI *Preview → TTX*): a rendered preview PNG becomes the
  `preview.ttx` (2048², 12 mips) + `preview_small.ttx` (256², 9 mips) pair the livery picker shows,
  byte-compatible with the layout the Aircraft Converter writes.

### GPU encoding

* **Android**: ASTC is encoded on the GPU through a GLES 3.1 compute kernel. Any vendor works
  (Adreno, Mali, Xclipse, ...): the kernel is self-checked against our own decoder at start-up, the
  GPU name comes from `GL_RENDERER`, and a driver that fails the check falls back to the CPU for the
  rest of the process. A badge next to the title shows `GPU 加速` / `CPU 编码`.
  Measured on Adreno 740 (Snapdragon 8 Gen 2): encoder 23–121× faster, whole file 2.3–2.5×
  (LZHAM is the remaining bottleneck). See `docs/speed-report.md`.
* **Desktop**: OpenCL ASTC backend (`--astc-backend auto|cpu|gpu`), same self-check and fallback.
* The desktop build no longer needs GDI+ for PNG input: a managed PNG decoder replaces it, which also
  avoids the GDI+/GPU driver conflict that crashed the process.

### Speed

* **LZHAM effort levels** (`--lzham fast|normal|turbo`, `fast` is the default). Only the match search
  changes, so every level writes a normal LZHAM stream: ASTC 4096² compresses in 1.35 s instead of
  4.5 s (+2% size), DXT5 4096² in 0.75 s instead of 3.1 s (+5% size).
* ETC2 and BC1/BC3 block encoding run in parallel (bit-identical output).
* ASTC standard/high search trimmed (4 / 10 candidate grids): 42% / 33% faster for ≤0.1 dB.

### Interface

* **Target platform** selector (Aerofly FS 4 / Aerofly FS Global) replaces the guessing `auto`
  format entry; each platform only lists the formats it can actually load.
* GUI: per-file status rows with sizes and error tips, timestamped colour-coded log with an
  errors-only filter, whole-window drag & drop with an overlay, keyboard shortcuts, persisted
  settings, About dialog, and only the options the current mode uses.
* Phone: UI back to Chinese, `Horizon 转换器`, per-file rows, log card with copy/clear.

### Licensing

* Source-available under **PolyForm Perimeter 1.0.0** (`LICENSE`) with a first-run notice on desktop,
  phone and CLI (`--accept-terms`). Version 1.0 and earlier stay MIT.

## 1.1 — faster LZHAM, GPU support beyond Adreno

* LZHAM has effort levels now: `fast` (default for texture payloads), `normal` (the previous
  reference-quality search) and `turbo`. Only the match search changes, so every level still writes
  a normal LZHAM stream the game can inflate.
  Measured on a 4096² payload: ASTC 4.5 s → 1.35 s (3.3×) for +2% size; DXT5 16 MB 3.1 s → 0.75 s
  (4.1×) for +5% size.
* CLI: `--lzham fast|normal|turbo` (default `fast`); the option only affects newly written files.
* Android GPU path is vendor neutral: the GLES 3.1 compute kernel runs on any driver (Adreno, Mali,
  Xclipse, PowerVR, desktop GLES) and the GPU name is read from `GL_RENDERER`. A driver that
  mis-compiles the kernel fails the start-up self-check once and the process falls back to the CPU.
  `AdrenoAstcEncoder` is now `GlesAstcEncoder`, and `AstcGpuEncoder.ShouldTryGpu` no longer requires
  an Adreno GPU.

## 1.1 — desktop GPU encoding

* OpenCL ASTC backend (`src/AeroflyConv.Gpu`): one block per work-item, same bit packing as the CPU
  encoder, self-checked against the managed decoder with an automatic CPU fallback.
* CLI: `--astc-backend auto|cpu|gpu` (auto probes at startup and reports the chosen backend).
* Managed PNG decoder (`AeroflyConv.Core.Media.PngReader`) so image input no longer needs GDI+; on
  Windows a GPU driver and GDI+ cannot always coexist in one process.
* Measured: 1024²/2048² ASTC 3–9× faster end to end, pure encoding 12–14×; 4096² still CPU-bound.
## 1.1 — preview packing

- `png2preview` (GUI: **Preview → TTX**) packs the render the Aircraft Converter produces into the
  `preview.ttx` (2048², 12 mips) and `preview_small.ttx` (256², 9 mips) pair the livery picker
  shows. The layout was reverse-engineered field by field from `aircraft\a319\preview.ttx`:
  16-byte magic, TM header, `type_rgba_s3tc_dxt5` inner tree, DXT5 mip chain, tmcompress(LZHAM)
  block, and the 36/40-byte integer leaves the game's reader expects.
- New test `preview container matches the converter layout` checks the magic, header length,
  outer/inner container types and that the LZHAM block inflates to the recorded length.

### Shipped scenery tiles are readable

* A `.ttc` scenery tile carries a container marker where converter-made files carry a format id.
  `0x12345672` (PC `images\us\`, tmcompress/BC1) is now accepted and decoded - that is 10,485 tiles
  of the 15,297 shipped on PC, and `ttc2png` on them matches the game's own header field for field.
* Files written by this tool with the tmcompress payload now use the same layout the game ships:
  tag `0x12345672`, `extra` 0 and both preview words 0 (DXT1 only; ETC2 keeps its real format id).
* `0x12345671` (v2 container, magic `0x00134273`, 77-byte header - world basemap and every downloaded
  mobile tile) is still undecoded, but now fails with a message that says exactly that instead of a
  generic "unsupported".
* CLI: `image2ttx` / `image2ttc` are accepted as aliases, and an unknown `-m` prints one line plus a
  hint and exits 2 instead of throwing.
* New test: `shipped scenery tiles are readable` checks the tag, the zeroed extra/preview words, the
  dxt1 round trip and the v2 rejection message.
* Docs: `README.md` no longer claims `0x1234567x` is unreadable, the mode names are correct, and
  `docs/formats.md` no longer says ASTC encoding is unsupported (it has been for a while) or that the
  mobile build moved to ASTC wholesale.

### Proprietary licence and a first-run agreement

* The project is no longer open source. `LICENSE` is now an All Rights Reserved notice and
  `EULA.md` is the agreement itself; releases up to and including 1.0 stay under MIT.
* The desktop app asks once per revision (stored in `ui.json` as `TermsVersion`), the phone app
  shows the same text in Chinese on first launch, and the CLI refuses to convert until
  `--accept-terms` or `HORIZON_ACCEPT_TERMS=1` is given (exit code 3, one-line notice).
* The about box links to the agreement; `THIRD-PARTY-NOTICES.md` now states that the listed
  licences cover those components only (LZHAM, astc-encoder, NLayer, NVorbis, .NET).
* Android versionCode 9: the phone UI is back to Chinese (mode names, buttons, options, log and
  toasts), and the launcher label is Horizon 转换器 again.

### TTC payload is now tmcompress (LZHAM)

* Scenery .ttc files are written with the same tmcompress container the game ships instead of a
  zlib body. Every shipped tile and the reference sample use it, and a zlib body only round-tripped
  through our own reader.
* The ETC2 block stream was verified against an independent decoder (texture2ddecoder): decoding our
  blocks gives 49.98 dB against the source, so the blocks were never the problem.
* New test: `etc2 ttc uses the tmcompress payload` checks the payload marker, the format id and a
  30 dB round trip.

### Explicit target platform (no more auto)

* The format picker no longer hides a `dxt_auto` entry that guesses between DXT1 and DXT5 from the
  alpha channel. Pick the platform once - **Aerofly FS 4** or **Aerofly FS Global** - and the format
  list only offers what that build ships: FS4 gets DXT5 / DXT1 / lossless RGBA / R8, FSG gets
  ASTC 6x6 / ASTC 5x5 / ETC2 / ETC2 RGBA / lossless RGBA. TTC follows the same rule
  (DXT1/DXT5 vs ETC2/R8). Switching the target keeps the current format when both sides have it.
* The ASTC quality tier now sits next to Output and only appears when an ASTC format is selected.
* CLI: `--target fs4|fsg` sets the default texture format (DXT5 / ASTC 6x6) and TTC format
  (DXT1 / ETC2); an explicit `-f`/`--ttc-format` still wins.
* Android: the format row no longer starts with "Auto" - the eight entries are the real formats,
  defaulting to ASTC 6x6 for the mobile build. versionCode 5.
### Faster texture encoding

* ETC2 and BC1/BC3 blocks are now encoded one block row at a time in parallel, the same way ASTC
  already was. The output is bit-identical to the serial path (verified by decoding both and comparing
  the PNGs). Measured on a 2048x2048 source: ETC2 6.29 s -> 1.94 s, DXT1 0.41 s -> 0.32 s; at 4096
  ETC2 goes from 22.7 s to 5.5 s.
* Fixed the last build warning (`CS8601` in `tools/AstcEncCheck`).
* ASTC: the standard tier now refines four weight-grid candidates instead of eight, and the high tier
  ten instead of all sixteen. Measured on a 2048x2048 texture with 12 mips: standard 5.8 s -> 3.4 s
  (-42%), high 12.5 s -> 8.0 s (-33%); at 4096 standard 17.7 s -> 11.8 s. On photographic content the
  standard tier loses at most 0.11 dB PSNR (synthetic edges lose up to 0.45 dB, alpha weights up to
  0.7 dB); every block still decodes identically through the reference decoder.

### GUI polish

* New queue rows: a status glyph per file (queued, running, done, failed, skipped), the file size on
  the right, an error tooltip on failed rows and a right-click menu with "Open containing folder",
  "Copy path" and "Remove from list".
* The log now has timestamps, level colours (info / warning / failure), wrapping, an "Errors only"
  filter and double-click-to-copy.
* The status line shows `n / N · elapsed · ~ETA left` while converting and `2 / 3 converted · 1 skipped`
  afterwards; the window title carries the percentage and the taskbar shows progress.
* Failures are summarised at the end of the log with one line per failed file and its reason.
* Drag and drop works anywhere in the window, with a dashed overlay while a drop is pending, and a
  toast reports how many files were added or skipped.
* Keyboard shortcuts: Ctrl+O add files, Ctrl+Enter convert, Ctrl+Shift+O open output folder,
  Ctrl+L clear log, F1 about, Esc cancel.
* Window position, size, output folder and the option selections persist in
  `%LOCALAPPDATA%\HorizonConverter\ui.json` (falling back to `%APPDATA%` and then `%TEMP%` when the
  preferred folder is blocked). The brand in the sidebar opens an About dialog with the version,
  runtime and a "Open settings folder" link.
* Options irrelevant to the current mode are hidden instead of greyed out, labels share one
  right-aligned column, and the empty queue collapses to a single hint row so the log gets the room.

### Fixed after third review

* Collision hulls now write a triangle list that follows the patch indices (`vertex -> hull id`
  map first, then `patch.Indices`), and the builder asserts the index count equals the sum of the
  patch index counts and is a multiple of three. Previously it emitted one index per vertex, which
  the engine would read as a corrupt hull.
* `--no-compress` models can be read back: plain containers keep an 8-byte magic that
  `TmTree.ParseBytes` now skips, so `--info` and the round-trip check work for both container
  flavours.
* Added `tests/AeroflyConv.Tests` (a quad hull shape check plus an A350 hull-vs-geometry check),
  wired into CI with `--skip-slow`.
* Collision bounds failures report the worst deviation in metres; Windows-only image decoding is
  guarded with `OperatingSystem.IsWindows()` so the build is warning-free again.

### Fixed after second review

* OBJ collision hulls are built from the written vertex buffers, so they follow the Y-up to Z-up
  rotation; a 1e-4 bounds check fails fast if hull and geometry ever drift apart again.
* Part tags are rejected when non-empty (the writer would emit a 16-byte payload where every
  shipped model has 8); `--tag` is gone.
* Missing glTF images warn and are no longer cached, so another material referencing the same
  image does not get a texture reference to a `.ttx` that will never exist.
* glTF image URIs are unescaped before being turned into a path (`%20` etc.).
* The read-back check compares parts by index and face count instead of by name, which no longer
  reports false failures for sanitised duplicate names.
* Duplicate part names and empty collision hulls are warnings, matching the shipped data.
* `tools/TmbCrossCheck` writes the same geometry with the xp2af4 reference writer and reads it
  back, so writer drift shows up without launching the game.

### Fixed after review

* glTF integer accessors honour `normalized` (Blender "compressed" exports no longer produce
  garbage normals/UVs).
* External glTF image URIs resolve against the model folder instead of the working directory.
* Emissive maps go to the `illumination` channel (was `light`, which no shipped model uses).
* OBJ is treated as Y-up and rotated to Z-up (`--obj-keep-axis` for OBJ written by tmb2obj).
* Textures are written next to the `.tmb` by default (`--texture-subdir` for the old layout),
  matching every shipped aircraft; overwrites are reported.

* The TMB writer now uses each patch's own `vertex_attrib_size` / `vertex_attrib_offset`
  (the static default silently ignored them) and validates that they add up to `vf_size`.
* Part tags longer than the 8-byte slot shipped models use are rejected instead of written;
  `--tag` and `--no-collision` added.
* glTF import falls back to `TEXCOORD_1` when `TEXCOORD_0` is absent.

## [1.1] - 2026-11-28

### Added

* **OBJ / glTF → TMB model import** (`-m obj2tmb`, `--tmb-format`, `--shader-hint`,
  `--no-import-flip`): one part per OBJ object with the name preserved, materials written with
  `shader_hint "standard exterior"`, textures converted to TTX in `<name>_textures/`, UV flip and
  winding reversal applied, and a read-back check that fails if parts go missing.
  Desktop GUI: 3D → OBJ → TMB.
* **glTF 2.0 / GLB input**: node hierarchy flattened into parts (names preserved), embedded and
  external textures, Y-up rotated to Z-up, PBR maps mapped to Aerofly channels.
* Verified by exporting the A350-1000 model to OBJ and importing it back: same 296 part names in
  the same order, identical bounding box, 246,663 triangles - and again through Blender's glTF
  exporter (296 parts, identical names, identical bounding box).

### Removed

* The experimental livery preview renderer was dropped before release; it is not part of 1.1.

# 更新日志 / Changelog

`AeroflyConv` ── `RishiK-06/AeroflyFS-Native-Converter` 的 C# 重写版。
版本号对应 `src/AeroflyConv.Core/ProductInfo.cs` 里的 `Version` 常量。

---

## [1.22] - 2026-11-15

### 新增

- **手机端输入格式放宽**：「PNG → TTX」改名「图片 → TTX」，直接支持 JPG / JPEG / BMP / GIF / TGA / WebP /
  **PSD** / TIFF / HDR / PBM / QOI，格式按文件内容识别；选择器不再按 MIME 过滤，任何文件都能选进来。
- **新增「音频 → TSB」**：MP3 / FLAC / OGG / WAV 直接打包成 Aerofly 音效包（`AudioDecoder` → WAV → `TsbFile`）。
  `WAV → TSB` 并入该模式。
- **新增「TTX → TTX」**：手机端解码后按新格式重编码，支持 DXT1 / DXT5 / ETC2 / R8 / RGBA 无损 / ASTC，
  可改尺寸并保留 mip 链与 LZHAM 压缩；同名输入不覆盖原文件（写成 `*.converted.ttx`）。
  实测 2048² ASTC 6x6 → DXT5 只用 **5 s**，输出 404,000 B（LZHAM 13.8×）。
- **新增「RGBA 无损」输出**：`type_rgba`（32 位、不经块压缩）。2048² PNG 加 LZHAM 为 **1.65 s / 934,616 B**，
  关闭垂直翻转时回读与源图**逐像素一致**；容器不压缩时 0.43 s / 22,369,992 B（对照 2048² → DXT1 为 1.34 s / 324,992 B）。
- 桌面 CLI 同步新增 `-m audio2tsb`、`-m ttx2ttx`，并支持上述新图片格式。

### 变更

- **模式栏去重**：`PNG → TTX` 并入「图片 → TTX」，`WAV → TSB` 并入「音频 → TSB」；
  Public 版只保留 **图片 → TTX / 音频 → TSB / TTX → TTX** 三个模式。
- 与当前模式不匹配的文件不再报错中断，日志显示「跳过 …」。

### 版本

- 版本号统一到 **1.22**：Alpha `versionCode 12`、Public `versionCode 9`、桌面 1.22（桌面命名不区分 Alpha / Public）。

### 验证

- 手机端 1024² 三个图片（PNG / JPG / BMP）→ TTX：4.7 s，输出 `type_rgba` mips=11。
- 音频 → TSB：回读采样与源 WAV 完全一致。

---

## [1.21.6] - 2026-11-14

### 修复

- **ASTC 贴图在游戏里出现黑块 / 棋盘噪声**（机库里模型整体发黑）。
  原因：ASTC 的 16 字节块头有严格位布局（11 位 `block_mode`、分区数、4 位 CEM、从第 17 位开始的 ISE 端点、
  写在块尾的权重），旧编码器用的是自家简化布局，自研解码器用同一套布局去解，所以「回转 PSNR 42 dB、
  看着完全正常」，交给 GPU 就全乱——软件解码器宽容，硬件不宽容。
  已按 ARM 官方 astcenc 的 `symbolic_to_physical` / `decode_block_mode_2d` 重写
  `src/AeroflyConv.Core/Codecs/AstcEncoder.cs`（公开 API 不变）：枚举全部 2048 个 block mode 选最优、
  端点用 `encode_ise` 纯比特编码、权重按 astcenc 方式从块尾写入、常量块改用规范的 void-extent 形式。
- **选 ASTC 格式时闪退**：`SetFormatVisibility` 用定长数组索引格式药丸，选中 ASTC（索引 5/6）越界抛
  `IndexOutOfRangeException`；已改为越界即视为可用。

### 验证

- 真机 Adreno 740 用 `glCompressedTexImage2D` 上传、`glReadPixels` 取回，与软件解码逐像素比对：
  4x4 67.44 dB、5x5 67.16 dB、6x6 68.56 dB、8x8 68.81 dB，最差差值 1，**坏块 0**。
- 顺带修了验证工具两个漏洞：GPU 对照 Activity 之前把贴图拉伸铺满屏幕再读一个角落（读数本身就错），
  改为 1:1 视口；`tools/AstcEncCheck` 在 Python 交叉校验不可用时不再打印「通过」。
- 实测：手机端 512×512 ASTC 6x6 十级 mip → `type_rgb_astc_6x6` 62,392 B（LZHAM 158,808 → 62,392，2.5×）；
  桌面 2048² ASTC 6x6 约 7.2 s / 41.99 dB，5x5 约 7.1 s / 47.21 dB。

### 打包

- 桌面 CLI/GUI 用带版本元数据的发布配置重新打包（`afc86a5`），桌面产品名去掉「Alpha」后缀。

---

## [1.21.5] - 2026-11-08

### 变更

- **手机界面回退到 1.2 的样式**：撤掉 1.21.3 的玻璃拟态与 1.21.4 的流动极光背景，恢复深海军蓝底 + 青色强调色 ——
  底色 `#0B0E14`、卡片 `#151A22`（18dp 圆角、1dp 描边）、强调色 `#00B8FF`。
  1.21.3 / 1.21.4 的问题是整体偏灰、开关的开/关状态看不出来。
- 开关状态改为明显可见；修复药丸选择器的滚动问题。
- 界面上显示的版本号改为读取 `ProductInfo`，不再硬编码。

---

## [1.21.4] - 2026-11-08

### 新增

- 手机端动态极光背景：缓慢流动的彩色光团、扫过的光束、两个漂移光点、暗角；色相每 48 秒转一圈
  （青蓝 → 紫 → 品红 → 琥珀 → 翠绿）。

### 修复

- `AuroraView` 改为在代码里创建，不再依赖布局 XML；绘制加保护；补充崩溃日志；并重新打包 APK。

> 注：闪退修复后重打的 APK 与首版同名同版本号，但体积不同（首版 12,126,634 B，修复版 12,130,730 B），
> 安装时请以 `dist\v1.21.4\android\` 下的最终文件为准。

---

## [1.21.3] - 2026-11-08

### 变更

- 手机端界面改版：改用 iOS「流体玻璃」设计语言 —— 三张卡片布局、分段式模式切换、可折叠日志，
  功能一个没减。

> 本版配色偏灰、开关状态不易辨识，已在 1.21.5 撤回到 1.2 的扁平风格。

---

## [1.21.2] - 2026-11-08

### 新增

- **ASTC 编码质量档位**：`--astc-quality fast|standard|high`，手机 App 里合成一行「编码质量」，默认标准、选择会被记住。

  | 档位 | 2048² 耗时 | 输出体积 | PSNR | 说明 |
  |---|---|---|---|---|
  | `fast` | 2.5 s | 494.9 KB | 41.66 dB | 只精修 3 个配置、1 轮迭代 |
  | `standard` | 5.6 s | 495.7 KB | 41.95 dB | 默认档，与 1.21.1 输出字节一致 |
  | `high` | 12.0 s | 495.9 KB | 41.99 dB | 精修 16 个配置、权重窗口 ±3 |

  小图固定开销占比大，差距更小：512² 快速 1.0 / 标准 1.8 / 高质量 2.1 s；1024² 为 1.6 / 2.6 / 4.9 s。

### 变更

- 版本号 1.21.2；Alpha versionCode 7、Public versionCode 4，两个 App 仍可共存（图标 `α` 与 `P` 小徽章）。

### 已知问题

- 本版手机端只做了编译验证，发布时测试机未连接，质量档位未在真机上跑过；桌面 CLI 三档数值为实测。
- 桌面 GUI 只跟随版本号，质量档位在 GUI 里暂不可选，需用 CLI。

---

## [1.21.1] - 2026-11-08

### 变更

- **ASTC 编码器提速 5 倍**：2048² 从 31.3 s 降到 **6.0 s**，做法是块搜索改 `Parallel.For` 全核并行、砍掉多余的分区试探。
- 版本号 1.21.1；桌面 exe 重新发布（cli 36.75 MB / gui 50.23 MB，与发布说明中的体积一致）。
- README 补上 1024² / 512² 的 ASTC 计时。

---

## [1.21] - 2026-11-08

### 修复

- **LZHAM 压缩此前形同虚设**：旧版写进 `.ttx` 的 LZHAM 流是「合法但不压缩」的 raw block，
  文件体积≈未压缩。本版换成真正的 LZ 编码器（匹配查找 + 自适应算术编码 + Huffman 前缀表 +
  raw 回退）。

  | 数据 | 1.2 | 1.21 | 官方 C++ 参考 |
  |---|---|---|---|
  | 2048² DXT1 payload（2,796,528 B） | 2,796,592 B（无压缩） | **324,706 B（8.61×）** | 305,629 B（9.15×） |

  - 产出流与游戏原文件格式一致（`6E CD` 头，dict 21 / rate 20），游戏可直接读取；
  - 用官方 C++ `lzham_codec`、本项目 C# 解码器、社区 `tmcompress.wasm` 三套解码器交叉验证，
    解出的 payload 逐字节相同；
  - 随机/不可压数据自动回退 raw block，不会膨胀；
  - 压缩与非压缩两版转回 PNG 后像素完全一致（SHA256 相同）。
  - 速度：解码 99 MB/s，编码 5–7 MB/s。

### 新增

- **ASTC 编码器（纯托管 C#）**：`PNG → TTX` 可写出手游读取的 ASTC 贴图。
  - 支持 4×4 / 5×5 / 6×6 / 8×8 块；
  - 与官方解码器 `texture2ddecoder` 交叉验证：所有块逐字节一致、无非法块；
  - 画质 41–51 dB（2048² fuselage 41.99 dB）；
  - 速度：2048² 约 30 s（单分区搜索的代价，明显慢于 DXT1；1.21.1 起已优化到 6 s，见上）。
- **Public 版手机 App**：与 Alpha 版可共存。
  - Alpha `com.aeroflyconv.app`：全部 8 种模式；
  - Public `com.aeroflyconv.converter`：只保留 PNG→TTX、WAV→TSB。
- 命令行 `--version`，桌面 GUI 标题栏与 exe 版本信息统一为 `Aerofly Converter 1.21`。
- 逐文件处理状态输出、新图标。

### 变更

- 桌面与手机版本号统一为 **1.21**。
- 桌面 exe 用本地证书 `CN=AeroflyConv Local Publishing` 签名，配合仓库内
  `签名-去除安全提示.cmd` 可消掉首次运行的 SmartScreen 提示。

### 已知问题

- ASTC 编码慢（2048² 约 30 s，比 DXT1 慢两个数量级），必要时可只对手机版贴图启用。*（1.21.1 起 6 s，1.21.2 起可选档位）*
- `tests/vectors` 参考向量清单尚未重建，`tools/Verify` 暂时跑不起来。

---

## [1.2] - 2026-11-01

### 新增

- **Android 应用**（.NET for Android）：可在手机上直接转换 TTX / TSB / TM 等格式。
- 纯 C# ASTC LDR 解码器，手机贴图支持已在真机验证。
- 中文界面、格式与尺寸选项、自定义输出文件夹、转换完「打开 / 分享」。
- ETC2 编码启用，并修正了只读 slot 格式的写入问题。
- 新增 `docs/formats.md`（格式说明）。

---

## [1.1] - 2026-10-31

### 新增

- 输出目录支持（GUI 的 Output 选择器、CLI 的 `-d/--outdir`），无写权限时自动回退。
- 按扩展名自动选择转换模式。
- 贴图默认翻转（Aerofly 自下而上存储）；补充 alpha 透明度说明；支持用户目录里
  XOR 混淆的涂装 TTX。
- 显式指定输出贴图尺寸（GUI 的 Size 选择器、CLI 的 `--size`），在 slot 自适应之上再做缩放。
- `PNG → TTX`：沿用原贴图的尺寸与格式，强制 2 的幂，逐文件翻转默认开启，警告回传 GUI 日志。
- 自签名代码签名（`tools/sign-app.ps1` + 一键 `.cmd`），并接入 `build.ps1`。
- Linux arm64（Termux / Android）CLI 构建与打包说明。

### 修复

- GUI 不再依赖可写的 `%TEMP%`（WinForms 激活上下文清单），并加入致命错误对话框与日志。
- 检测并警告 Nahimic / A-Volute 注入导致的 `0xC0000005` 崩溃，附排查脚本。

---

## [1.0] - 2026-10-31

### 新增

- 首个版本：`RishiK-06/AeroflyFS-Native-Converter` 的 C# 重写。
  - 纯托管 C# 的 LZHAM 编解码，不再依赖 `wasmtime` / `pylzham`；
  - 托管 SIMD 的 BC1/BC2/BC3/BC4/BC5/ETC1/ETC2 纹理解码；
  - SIMD 块编码器（BC1 画质 40.9 dB，原版朴素实现 38.0 dB）；
  - 自写 PNG 编码器（逐行自适应滤波 + .NET zlib），比 Pillow 快 4–5 倍；
  - `Parallel.ForEach` 并行批处理，默认线程数 = CPU 线程数；
  - 单文件自包含发布，目标机器无需安装 .NET。

### 性能（首批实测，24 个真实 `.ttx`，66.4 MB）

| 场景 | Python 原版 | C# 单线程 | C# 8 线程 |
|---|---|---|---|
| TTX → PNG（24 个文件） | 183.2 s | 14.6 s（12.5×） | 4.7 s（39×） |
| 单个 4096² DXT1 TTX → PNG | 12–16 s | ≈1.0 s | — |
| PNG → TTX（1024² DXT1，含 mip 链 + LZHAM） | 11.1 s | 0.37 s（30×） | — |
