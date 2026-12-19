using System.Globalization;

namespace AeroflyConv.Cli;

/// <summary>Wording of the command line front end: English by default, Simplified Chinese on request.</summary>
internal static class CliText
{
    public static bool Zh { get; set; }

    private static string T(string en, string zh) => Zh ? zh : en;

    /// <summary>--lang zh|en wins, then HORIZON_LANG, then the OS UI culture.</summary>
    public static bool ResolveChinese(string? requested)
    {
        string? value = requested ?? Environment.GetEnvironmentVariable("HORIZON_LANG");
        if (!string.IsNullOrWhiteSpace(value))
            return value.Trim().ToLowerInvariant().StartsWith("zh", StringComparison.Ordinal);
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh" ||
               CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
    }

    public static string VersionTagline => T(
        "Aerofly FS / scenery toolkit in pure C#: textures, sound, models",
        "纯 C# 的 Aerofly FS / 地景工具箱：贴图、音效、3D 模型");

    public static string HelpForModes => T(
        "Run 'HorizonConverter --help' for the list of modes.",
        "运行 'HorizonConverter --help' 查看模式列表。");

    public static string UnknownAstcQuality(string text) => T(
        $"unknown ASTC quality: {text} (fast|standard|high)",
        $"未知的 ASTC 质量档位：{text}（可用 fast|standard|high）");

    public static string UnknownLzham(string text) => T(
        $"unknown --lzham level '{text}': use normal, fast or turbo.",
        $"未知的 --lzham 档位 '{text}'：可用 normal、fast 或 turbo。");

    public static string UnknownAstcBackend(string text) => T(
        $"unknown ASTC backend: {text} (auto|cpu|gpu)",
        $"未知的 ASTC 编码后端：{text}（可用 auto|cpu|gpu）");

    public static string UnknownOption(string arg) => T($"unknown option: {arg}", $"未知选项：{arg}");

    public static string UnknownTarget(string target) => T(
        $"Unknown --target '{target}': use fs4 or fsg.",
        $"未知的 --target '{target}'：可用 fs4 或 fsg。");

    public static string NoMatchingFiles => T("No matching files found.", "没有找到可转换的文件。");

    public static string SingleOutputOnly => T(
        "-o/--output only works with a single input file; ignoring it.",
        "-o/--output 只能在只有一个输入文件时使用，已忽略。");

    public static string NeedsValue(string option) => T($"{option} needs a value", $"{option} 缺少参数值");

    public static string UnknownMode(string value) => T($"unknown mode: {value}", $"未知模式：{value}");

    public static string PngQualityMessage => T(
        "--png-quality must be fast, balanced or best",
        "--png-quality 只能是 fast、balanced 或 best");

    public static string ObjWindingMessage(string bad) => T(
        $"--obj-winding expects keep or flip, got '{bad}'",
        $"--obj-winding 只能是 keep 或 flip，收到 '{bad}'");

    public static string Converted(int d, int t, string name, string summary, double ms) => Zh
        ? $"[{d}/{t}] {name} → {summary}  ({ms:0} 毫秒)"
        : $"[{d}/{t}] {name} -> {summary}  ({ms:0} ms)";

    public static string SummaryLine(int ok, int count, double seconds, double filesPerSec, double mbPerSec) => T(
        $"{ok}/{count} converted in {seconds:0.00} s ({filesPerSec:0.0} files/s, {mbPerSec:0.0} MB/s output)",
        $"{ok}/{count} 个文件已转换，用时 {seconds:0.00} 秒（{filesPerSec:0.0} 个/秒，输出 {mbPerSec:0.0} MB/s）");

    public static string InfoError(string message) => T($"    ERROR: {message}", $"    错误：{message}");

    public const string HelpEnglish = """
        Horizon Converter - textures, sound and 3D models for Aerofly FS (C#)

        Usage:
          HorizonConverter <file-or-folder> [more paths...] [options]

        The mode is detected from the file extension unless -m is given:
          .ttx                      -> PNG
          .png .jpg .bmp .gif      -> TTX (texture)
          .ttc                      -> PNG (scenery tile)
          .tmb                      -> OBJ (3D model + MTL + textures)
          .obj .gltf .glb           -> TMB (3D model import, with -m obj2tmb)
          .tsb                      -> WAV
          .wav                      -> TSB
          .mp3 .ogg .wav            -> WAV
          .toc .tsc .wad .tsl       -> TXT (generic TM dump)
          .zip                      -> TME
          .tme                      -> ZIP

        Options:
          -m, --mode <name>       auto|ttx2png|png2ttx|tsb2wav|wav2tsb|audio2wav|
                                  tm2txt|ttc2png|png2ttc|zip2tme|tme2zip|
                                  audio2tsb|ttx2ttx|tmb2obj|obj2tmb|png2preview
          -o, --output <path>     output path (single input only)
          -d, --outdir <dir>      write outputs below this folder (mirrors input folders).
                                  Needed when the source folder is read-only, e.g. inside the
                                  SteamLibrary game directory.
          --target <platform>     fs4 (PC: DXT5/DXT1) or fsg (mobile: ASTC 6x6/ETC2);
                                  sets the default format, --format still wins
          --lzham <level>         LZHAM effort: auto (default: fast, turbo above 8 MiB) |
                         fast | normal | turbo.
                                  Only the match search changes, so the output
                                  stays a normal LZHAM stream.
          -f, --format <fmt>      TTX target format (default dxt_auto):
                                  dxt_auto, dxt1, dxt5, type_rgba, type_r,
                                  etc2, type_rgba_etc2,
                                  astc6x6, astc5x5, type_rgba_astc_6x6,
                                  type_rgb_astc_6x6, astc_auto
          --ttc-format <f>        TTC target format: dxt1 (default), dxt5, etc2, r8
          --flip/--no-flip        flip textures vertically (default: on for texture modes,
                                  Aerofly stores textures bottom-up)
          --no-mipmaps            TTC: write the top mip only
          --no-compress           TTX: write an uncompressed container
          --png-quality <q>       fast (default) | balanced | best
          --size <n>              force the output texture size (power of two, e.g. 4096)
          --no-fit                do not match the size/format of an existing .ttx
          --astc-quality <q>      ASTC encoding: fast | standard (default) | high
          --astc-backend <b>      ASTC encoder: auto (default) | cpu | gpu
          --y-up                  tmb2obj: convert Z-up source to Y-up (Blender/glTF)
          --no-textures           tmb2obj: geometry only, skip texture conversion
          --no-uv-flip            tmb2obj: keep UVs as stored (for models that look mirrored)
          --livery <folder>       tmb2obj: use this livery sub folder for textures
          --sp, --substance       tmb2obj: flat textures next to the OBJ, named <material>_basecolor.png
          --tmb-format <fmt>      obj2tmb: texture format for the emitted .ttx files
                                  (dxt1, dxt5, type_rgba, astc6x6, ... default: by alpha)
          --no-import-flip        obj2tmb: keep UVs as stored (v=0 at the bottom)
          --texture-subdir        obj2tmb: rejected - the engine only looks for .ttx next to the
                                  .tmb and drops parts whose textures are missing
          --obj-keep-axis         obj2tmb: OBJ is already Z-up (e.g. written by this tool);
                                  default rotates Y-up sources to Z-up
          --obj-winding <m>       obj2tmb: keep (Blender, most exporters) or flip (X-Plane OBJ8,
                                  the default; flip swaps the last two indices of each triangle)
          --shader-hint <h>       obj2tmb: shader for every material (default "standard exterior";
                                  use "glass exterior" for transparent parts)
          --no-collision          obj2tmb: skip the per-part collision mesh
          --zoom <n>              TTC header "extra"/zoom (default: from map_N_ name)
          --no-overwrite          skip files that already exist
          --info                  only print metadata
          --lang <zh|en>          language of the CLI messages (default: HORIZON_LANG, then the OS UI language)
          --accept-terms          confirm you hold the rights for the files you convert
                                  (or set HORIZON_ACCEPT_TERMS=1; see EULA.md)
          -j, --jobs <n>          parallel workers (default: CPU count)
          -h, --help              this help

        Examples:
          HorizonConverter "C:\Aerofly FS 4\aircraft" -m ttx2png -j 8
          HorizonConverter livery.png -m png2ttx -f dxt_auto --flip
          HorizonConverter scenery.tmb -m tm2txt
          HorizonConverter a350_1000.tmb -m tmb2obj
          (tmb2obj extras: --y-up, --no-textures, --no-uv-flip, --livery, --sp)
          HorizonConverter "E:\SteamLibrary\...\aircraft" -d D:\extracted -j 16
        """;

    public const string HelpChinese = """
        Horizon 转换器 - Aerofly FS 的贴图、音效与 3D 模型工具（纯 C#）

        用法：
          HorizonConverter <文件或文件夹> [更多路径...] [选项]

        没有指定 -m 时按文件扩展名自动识别模式：
          .ttx                      → PNG
          .png .jpg .bmp .gif      → TTX（贴图）
          .ttc                      → PNG（地景分块）
          .tmb                      → OBJ（3D 模型 + MTL + 贴图）
          .obj .gltf .glb           → TMB（3D 模型导入，需要 -m obj2tmb）
          .tsb                      → WAV
          .wav                      → TSB
          .mp3 .ogg .wav            → WAV
          .toc .tsc .wad .tsl       → TXT（通用 TM 文本导出）
          .zip                      → TME
          .tme                      → ZIP

        选项：
          -m, --mode <名称>        auto|ttx2png|png2ttx|tsb2wav|wav2tsb|audio2wav|
                                  tm2txt|ttc2png|png2ttc|zip2tme|tme2zip|
                                  audio2tsb|ttx2ttx|tmb2obj|obj2tmb|png2preview
          -o, --output <路径>     输出路径（只支持单个输入文件）
          -d, --outdir <目录>     把输出写到此目录下（保留输入的子目录结构）。
                                  源目录只读时（例如 SteamLibrary 游戏目录）需要指定。
          --target <平台>         fs4（PC：DXT5/DXT1）或 fsg（手机：ASTC 6x6/ETC2）；
                                  设置默认格式，显式给出的 --format 仍然优先
          --lzham <档位>          LZHAM 压缩力度：auto（默认：小图 fast，8 MiB 以上 turbo）|
                         fast | normal | turbo。
                                  只改变匹配搜索，输出仍是标准 LZHAM 流。
          -f, --format <格式>     TTX 目标格式（默认 dxt_auto）：
                                  dxt_auto, dxt1, dxt5, type_rgba, type_r,
                                  etc2, type_rgba_etc2,
                                  astc6x6, astc5x5, type_rgba_astc_6x6,
                                  type_rgb_astc_6x6, astc_auto
          --ttc-format <格式>     TTC 目标格式：dxt1（默认）、dxt5、etc2、r8
          --flip/--no-flip        垂直翻转贴图（贴图模式默认开启，Aerofly 贴图行序自下而上）
          --no-mipmaps            TTC：只写最大的一级 mip
          --no-compress           TTX：写出不压缩的容器
          --png-quality <档>      fast（默认）| balanced | best
          --size <n>              强制输出贴图尺寸（2 的幂，如 4096）
          --no-fit                不沿用已有 .ttx 的尺寸和格式
          --astc-quality <档>     ASTC 编码：fast | standard（默认）| high
          --astc-backend <后端>   ASTC 编码器：auto（默认）| cpu | gpu
          --y-up                  tmb2obj：把 Z 轴向上的源模型转成 Y 轴向上（Blender/glTF）
          --no-textures           tmb2obj：只导出几何体，不转换贴图
          --no-uv-flip            tmb2obj：UV 保持原样（模型看起来镜像时使用）
          --livery <文件夹>       tmb2obj：使用指定的涂装子目录贴图
          --sp, --substance       tmb2obj：在 OBJ 旁输出平铺贴图，命名 <材质>_basecolor.png
          --tmb-format <格式>     obj2tmb：输出 .ttx 的贴图格式
                                  （dxt1、dxt5、type_rgba、astc6x6… 默认按透明通道选择）
          --no-import-flip        obj2tmb：UV 保持原样（v=0 在底部）
          --texture-subdir        obj2tmb：不支持 - 引擎只会读取 .tmb 旁的 .ttx，
                                  找不到贴图的部件会被丢弃
          --obj-keep-axis         obj2tmb：OBJ 已是 Z 轴向上（例如本工具导出的）；
                                  默认会把 Y 轴向上的源模型转成 Z 轴向上
          --obj-winding <模式>    obj2tmb：keep（Blender 及多数导出器）或 flip（X-Plane OBJ8，
                                  默认；flip 会交换每个三角形最后两个索引）
          --shader-hint <名称>    obj2tmb：所有材质使用的着色器（默认 "standard exterior"；
                                  透明部件用 "glass exterior"）
          --no-collision          obj2tmb：跳过每个部件的碰撞网格
          --zoom <n>              TTC 文件头的 "extra"/zoom（默认按 map_N_ 文件名推断）
          --no-overwrite          已存在的输出文件跳过
          --info                  只显示元数据
          --lang <zh|en>          CLI 消息语言（默认取 HORIZON_LANG，其次系统界面语言）
          --accept-terms          确认你对所转换的文件拥有相应权利
                                  （或设置环境变量 HORIZON_ACCEPT_TERMS=1；详见 EULA.md）
          -j, --jobs <n>          并行工作线程数（默认 CPU 核数）
          -h, --help              显示本帮助

        示例：
          HorizonConverter "C:\Aerofly FS 4\aircraft" -m ttx2png -j 8
          HorizonConverter livery.png -m png2ttx -f dxt_auto --flip
          HorizonConverter scenery.tmb -m tm2txt
          HorizonConverter a350_1000.tmb -m tmb2obj
          （tmb2obj 额外参数：--y-up、--no-textures、--no-uv-flip、--livery、--sp）
          HorizonConverter "E:\SteamLibrary\...\aircraft" -d D:\extracted -j 16
        """;

    public static string Help => Zh ? HelpChinese : HelpEnglish;

    public static string TermsNotice => Zh
        ? "Horizon Converter 按 PolyForm Perimeter License 1.0.0 许可发布。" +
          "请加上 --accept-terms（或设置 HORIZON_ACCEPT_TERMS=1）确认你对自己转换的文件拥有相应权利。"
        : AeroflyConv.Core.Terms.CliNotice;
}
