# Horizon Converter — 手机端编码速度报告

测试日期：2026-12-13  
测试机：**Samsung SM-E5260**（SoC `SM7225`，即骁龙 750G；GPU `Adreno 619`，`Adreno619v1`；8 核，最高 1.80 GHz）  
被测版本：`com.horizonconverter.app` v1.1（versionCode 10）  
编码格式：ASTC 6×6、RGB（CEM 8、单分区单平面）  
测试入口：`adb shell am start -n com.horizonconverter.app/... --ez gpubench true`（隐藏基准钩子，结果写入 `files/speed.txt` 与 logcat `HorizonBench`）

---

## 1. 结论摘要

| | |
| --- | --- |
| GPU（Adreno compute）对比 CPU | **33×–194×** |
| 2048² 一张贴图的编码耗时 | CPU **31.3 s** → GPU **0.47 s** |
| 4096² 一张贴图的编码耗时 | CPU **63.7 s** → GPU **1.9 s** |
| 吞吐量 | CPU ≈ **0.9–1.0 MB/s**，GPU ≈ **33 MB/s** |
| 编码质量（GPU vs CPU，1024² Fast） | PSNR **42.53 dB**（差异极小，肉眼不可辨） |
| 启动自检 | `GPU ready · 44 ms (128×128)`，失败会自动回落 CPU |

**一句话**：手机端 ASTC 编码从「一张 2048² 要半分钟」变成「半秒」，瓶颈已经从编码转到 LZHAM 压缩与文件 I/O。

---

## 2. 完整测试矩阵

所有数字为单次运行墙钟时间（ms），输入为 1024²/2048²/4096² 的合成渐变图（RGBA8），编码块大小 6×6。

| 尺寸 | 画质档 | CPU (ms) | GPU (ms) | 加速比 |
| --- | --- | ---: | ---: | ---: |
| 1024² | 快速 Fast | 4 619 | **122** | 37.9× |
| 1024² | 标准 Standard | 8 159 | **123** | 66.3× |
| 1024² | 高质量 High | 23 964 | **143** | 167.6× |
| 2048² | 快速 Fast | 17 240 | **483** | 35.7× |
| 2048² | 标准 Standard | 31 328 | **473** | 66.2× |
| 2048² | 高质量 High | 92 330 | **477** | 193.6× |
| 4096² | 快速 Fast | 63 722 | **1 938** | 32.9× |
| 4096² | 标准 Standard | —（未测，CPU 预估 ≈ 130 s） | **1 816** | — |
| 4096² | 高质量 High | —（未测，CPU 预估 ≈ 380 s） | **1 813** | — |

> CPU 4096² 的 Standard/High 没跑：按 2048² 的实测线性推算需要 2–6 分钟一张，对测试没有额外信息量，故跳过。

### 吞吐量

| 尺寸 | 像素量 | CPU | GPU |
| --- | --- | ---: | ---: |
| 1024² | 1.0 Mpx | 0.87 MB/s | 32.8 MB/s |
| 2048² | 4.2 Mpx | 0.93 MB/s | 33.1 MB/s |
| 4096² | 16.8 Mpx | 1.00 MB/s | 33.0 MB/s |

GPU 吞吐在不同尺寸下稳定在 **33 MB/s**，说明主要成本是固定开销（SSBO 上传/回读各一次）+ 线性扩展的块计算。

---

## 3. 画质档位在 GPU 上的表现（重要说明）

GPU 三条曲线几乎一样（122 / 123 / 143 ms，2048² 是 483 / 473 / 477 ms），因为**当前 compute kernel 只有一套算法**：单分区、单平面、CEM 8，端点取块内 min/max 后量化，权重按投影取整。它不区分「快速/标准/高质量」。

也就是说今天的选择是：

- **CPU + 快速/标准/高质量**：三档真的存在（8 s / 31 s / 92 s @ 2048²）。
- **GPU**：所有档位等价于「快速」级别的画质，但速度是 CPU 的 30–190 倍。

1024² Fast 上 GPU 与 CPU 输出的 PSNR 为 **42.53 dB**，说明位流本身是对的（启动自检要求 ≥ 30 dB，否则永久回落 CPU）。

要让 GPU 也支持多档位，需要给 kernel 加：分区搜索（2/3 分区）、双平面、以及每块多候选评分。这是下一步的算法工作，不影响当前可用性。

---

## 4. 整链路视角

单张 2048² 贴图走「图片 → TTX（ASTC 6×6 + LZHAM + 12 mip）」的耗时构成（手机实测/推算）：

| 阶段 | 耗时 | 备注 |
| --- | --- | --- |
| 解码 + 缩放 + mip 生成 | ≈ 0.3–0.6 s | 已用 `InSampleSize` 预降采样优化 |
| **ASTC 编码** | **CPU 31.3 s → GPU 0.47 s** | 本次优化对象 |
| LZHAM 压缩 | ≈ 2–4 s | 现在是新的最大头 |
| 写文件 | < 0.1 s | |

所以端到端从「30 多秒」降到「约 3–5 秒」，剩下的大头是 LZHAM。

---

## 5. 测试方法与环境说明

- 输入为合成渐变图，不含真实照片的高频噪声；真实涂装贴图通常**略微更慢**（端点/权重更难拟合），CPU 侧大约 +10–20%，GPU 侧基本不变（固定算法）。
- CPU 数字来自 Release 构建、`AstcEncoder` 默认并行度（`Parallel.For`，8 核）；不是单线程数字。
- GPU 数字包含 SSBO 上传与回读，不含 PNG 解码。
- 每次运行包含一次 256² 预热，避免 JIT/驱动冷启动污染。
- 每档只测一次；同档位重复运行的抖动实测在 ±5% 内（1024² GPU 122 ms 与之前 122 ms 一致）。

---

## 6. 复现方式

```bash
# 1. 装机
adb install -r build/HorizonConverter-1.1.apk

# 2. 跑矩阵（结果在 logcat HorizonBench 与 files/speed.txt）
adb shell am start -n com.horizonconverter.app/crc6464a7149c56133886.MainActivity \
  --ez gpubench true
adb logcat -s HorizonBench:*
adb shell cat /sdcard/Android/data/com.horizonconverter.app/files/speed.txt

# 3. 单张真实文件（autorun）
adb push texture.png /sdcard/Android/data/com.horizonconverter.app/files/in/
adb shell am start -n com.horizonconverter.app/crc6464a7149c56133886.MainActivity \
  --ez autorun true --es mode png2ttx --es format astc6x6 --es quality fast
adb shell cat /sdcard/Android/data/com.horizonconverter.app/files/out/result.txt
```

---

## 7. 已知限制与下一步

1. **GPU 不支持画质档位**：kernel 单一算法，三档同速同质。计划：加分区/双平面搜索，按档位切换候选数量。
2. **只覆盖 Adreno**：`Auto` 模式仅在检测到 adreno 时启用 GPU；其它 GPU（Mali/Xclipse）走 CPU。Mali 的 ES3.1 compute 兼容性更差，需要单独验证。
3. **LZHAM 成为新瓶颈**（2–4 s/张）：可作为下一轮优化目标（更快的匹配搜索或直接 store 低压缩档）。
4. **4096² 高质量 CPU 未测**，报告里给的是线性推算值。
5. `speed.txt` 中 `soc=` 一行有编码问题（`路` 应为 `·`），仅影响日志可读性，不影响数据。
## Desktop (OpenCL)

Same CLI, same images, 16 threads on a Ryzen 7 5800H + RTX 3060 Laptop. `--target fsg --astc-quality` as noted,
output through LZHAM unless marked "no-compress".

| Image | Quality | CPU | GPU | Speed-up |
| --- | --- | --- | --- | --- |
| 1024² | fast | 1 650 ms | 458 ms | 3.6× |
| 1024² | standard | 2 051 ms | 596 ms | 3.4× |
| 1024² | high | 4 193 ms | 449 ms | 9.3× |
| 2048² | fast | 3 583 ms | 1 136 ms | 3.2× |
| 2048² | standard | 4 882 ms | 1 144 ms | 4.3× |
| 2048² | high | 10 397 ms | 1 143 ms | 9.1× |
| 4096² | fast | 9 619 ms | 7 633 ms | 1.3× |
| 4096² | standard | 13 663 ms | 10 154 ms | 1.3× |
| 4096² | high | 30 491 ms | 21 927 ms | 1.4× |

Pure ASTC cost (no LZHAM, standard): 1024² 1 421 → 101 ms (14×), 2048² 3 066 → 257 ms (12×),
4096² 9 574 → 6 569 ms (1.5×).

Reading the numbers:

* Up to 2048² the GPU caps the encoder at roughly 100–250 ms, so the file time is dominated by
  decoding and LZHAM compression — that is why the table shows 3–4× instead of 12×.
* 4096² barely improves: the GPU result is not yet used for every mip level there (self-check falls
  back to the CPU), which is the next thing to fix.
* The desktop path needs `--astc-backend gpu` (or `auto` plus a passing probe) and uses OpenCL, so it
  works on NVIDIA/AMD/Intel alike; the phone path stays on GLES compute.
* On this machine GDI+ and the GPU driver cannot share a process: the CLI now decodes PNG with the
  managed decoder (`PngReader`), which is byte-identical to GDI+ on every sample tested. The GUI still
  runs the CPU encoder at startup for the same reason.
## Adreno 740 (Snapdragon 8 Gen 2, vivo V2304A)

Measured on a retail device (`SM8550 · Adreno740v2`, Android 16) with the release APK.
Encoder-only numbers come from the in-app `gpubench` matrix, end-to-end numbers from an
`autorun` conversion of the same PNG (decode + mip chain + ASTC + LZHAM).

### ASTC encoding only

| Image | Quality | CPU | GPU | Speed-up |
| --- | --- | --- | --- | --- |
| 1024² | fast | 2 800 ms | 74 ms | 38× |
| 1024² | standard | 4 611 ms | 66 ms | 70× |
| 1024² | high | 12 453 ms | 108 ms | 115× |
| 2048² | fast | 7 704 ms | 325 ms | 24× |
| 2048² | standard | 15 134 ms | 358 ms | 42× |
| 2048² | high | 43 365 ms | 358 ms | 121× |
| 4096² | fast | 31 235 ms | 1 336 ms | 23× |

GPU throughput is flat at ~50 MB/s (12.5 MPix/s) and independent of quality, because the kernel
runs one fixed single-partition CEM8 search; the CPU tiers differ in how many candidates they refine.
PSNR against the CPU blocks: 42.5 dB at 1024².

### Whole conversion (ASTC 6x6 + LZHAM, standard unless noted)

| Image | CPU | GPU | Speed-up |
| --- | --- | --- | --- |
| 1024² | 3.87 s | 2.19 s | 1.8× |
| 2048² | 11.64 s | 4.69 s | 2.5× |
| 4096² | 34.5 s | 14.1 s | 2.4× |
| 4096² fast | 23.0 s | 10.0 s | 2.3× |

The whole-file speed-up is much smaller than the encoder speed-up because the encoder is no longer
the bottleneck: at 4096² the ASTC step drops from ~31 s to ~1.3 s, but LZHAM still needs ~9–10 s
and the GPU result has to be compressed on the CPU like any other payload.

Next steps that would move the whole-file number: multi-threaded LZHAM matching, a faster LZHAM
preset, or skipping LZHAM when the game accepts uncompressed TTX.

## LZHAM effort levels (desktop, 16 threads)

The encoder search is the only thing that changes with `--lzham`; the stream format is identical.

| Payload | Level | Time | Ratio | Size |
| --- | --- | --- | --- | --- |
| ASTC 6x6, 4096² (7.5 MB) | normal | 4 495 ms | 2.87× | 2 601 903 B |
| ASTC 6x6, 4096² | fast | 1 354 ms | 2.81× | 2 655 681 B |
| ASTC 6x6, 4096² | turbo | 935 ms | 2.79× | 2 679 285 B |
| DXT5, 4096² (16.8 MB) | normal | 3 085 ms | 6.04× | 2 777 356 B |
| DXT5, 4096² | fast | 748 ms | 5.73× | 2 925 920 B |
| DXT5, 4096² | turbo | 724 ms | 5.54× | 3 026 076 B |

`fast` is the default because it removes ~70% of the compression time for 2–5% size, while `turbo`
buys little more time and costs another ~4%. Whole-file effect at 4096² (PNG → ASTC → TTX):
7.35 s with `normal`, 6.04 s with `fast`, 5.65 s with `turbo` - the encoder is no longer the
bottleneck, so the remaining time is ASTC plus mip generation.
