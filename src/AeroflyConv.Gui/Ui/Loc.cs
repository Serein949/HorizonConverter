using System.Globalization;

namespace AeroflyConv.Gui.Ui;

/// <summary>
/// User-interface language. Chinese when the Windows display language is Chinese (or when the
/// <c>--lang zh|en</c> switch / <c>HORIZON_LANG</c> environment variable asks for it), English
/// otherwise. Every visible string in the desktop app comes from here.
/// </summary>
internal static class Loc
{
    /// <summary>True when the interface is shown in Simplified Chinese.</summary>
    /// <remarks>
    /// This is a field initializer on purpose: the translated fields below are also field initializers and run in
    /// textual order, so this one must come first. (A static constructor would run after all of them.)
    /// </remarks>
    public static readonly bool Chinese = DetectChinese();

    private static bool DetectChinese()
    {
        string? want = null;
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--lang" && i + 1 < args.Length) want = args[i + 1];
            else if (args[i].StartsWith("--lang=", StringComparison.OrdinalIgnoreCase)) want = args[i][7..];
        }
        want ??= Environment.GetEnvironmentVariable("HORIZON_LANG");
        if (!string.IsNullOrWhiteSpace(want))
            return want.Trim().StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        try { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh"; }
        catch (Exception) { return false; }
    }

    private static string T(string en, string zh) => Chinese ? zh : en;

    // ---- navigation -------------------------------------------------------------------------
    public static readonly string GroupTextures = T("Textures", "纹理");
    public static readonly string Group3D = T("3D", "3D");
    public static readonly string GroupAudio = T("Audio", "音频");
    public static readonly string GroupScenery = T("Scenery", "场景");
    public static readonly string GroupPackages = T("Packages", "压缩包");

    public static readonly string NavTtxToPng = "TTX \u2192 PNG";
    public static readonly string NavPngToTtx = T("Image \u2192 TTX", "图片 \u2192 TTX");
    public static readonly string NavTtxToTtx = "TTX \u2192 TTX";
    public static readonly string NavPreview = T("Preview \u2192 TTX", "预览 \u2192 TTX");
    public static readonly string NavTmbToObj = "TMB \u2192 OBJ";
    public static readonly string NavObjToTmb = "OBJ \u2192 TMB";
    public static readonly string NavTsbToWav = "TSB \u2192 WAV";
    public static readonly string NavAudioToTsb = T("Audio \u2192 TSB", "音频 \u2192 TSB");
    public static readonly string NavAudioToWav = "MP3 / OGG \u2192 WAV";
    public static readonly string NavTtcToPng = "TTC \u2192 PNG";
    public static readonly string NavImageToTtc = T("Image \u2192 TTC", "图片 \u2192 TTC");
    public static readonly string NavCompressedToTxt = T("Compressed \u2192 TXT", "压缩数据 \u2192 TXT");
    public static readonly string NavZipToTme = "ZIP \u2192 TME";
    public static readonly string NavTmeToZip = "TME \u2192 ZIP";

    // ---- buttons / options ------------------------------------------------------------------
    public static readonly string AddFiles = T("Add files", "添加文件");
    public static readonly string Clear = T("Clear", "清空");
    public static readonly string Convert = T("Convert", "开始转换");
    public static readonly string OpenOutputFolder = T("Open output folder", "打开输出文件夹");
    public static readonly string SameFolderAsSource = T("Same folder as source", "与源文件同目录");
    public static readonly string Options = T("Options", "选项");
    public static readonly string Threads = T("Threads", "线程");
    public static readonly string Target = T("Target", "目标");
    public static readonly string Format = T("Format", "格式");
    public static readonly string Texture = T("Texture", "纹理");
    public static readonly string Output = T("Output", "输出");
    public static readonly string Size = T("Size", "尺寸");

    public static readonly string FlipShort = T("Flip V (Aerofly is bottom-up)", "垂直翻转（Aerofly 行序自下而上）");
    public static readonly string TtcMipmaps = T("TTC mipmaps", "TTC 多级贴图");
    public static readonly string Compress = T("Compress (LZHAM)", "压缩 (LZHAM)");
    public static readonly string YUpOutput = T("Y-up output", "Y 轴朝上输出");
    public static readonly string SubstanceFriendly = T("Substance-friendly", "Substance 友好贴图");
    public static readonly string ClockwiseWinding = T("Clockwise winding", "顺时针绕序");

    public static readonly string FlipLong = T("Flip vertically (Aerofly stores textures bottom-up)",
        "垂直翻转（Aerofly 贴图行序自下而上）");
    public static readonly string FlipUvLong = T("Flip UV vertically (Aerofly stores V bottom-up)",
        "垂直翻转 UV（Aerofly 的 V 轴自下而上）");
    public static readonly string YUpOutputLong = T("Y-up (Blender / glTF)", "Y 轴朝上（Blender / glTF）");
    public static readonly string SourceYUpLong = T("Source is Y-up (Blender / Max)", "源为 Y-up（Blender / Max）");

    public static readonly string[] TargetItems = ["Aerofly FS 4", "Aerofly FS Global"];
    public static readonly string[] SizeItems =
    [
        T("Match original", "匹配原尺寸"),
        T("4096 px", "4096 像素"),
        T("2048 px", "2048 像素"),
        T("1024 px", "1024 像素"),
        T("Source (max PO2)", "源尺寸（2 的幂）"),
    ];
    public static readonly string[] QualityItems =
    [
        T("Fast", "快速"),
        T("Standard", "标准"),
        T("High", "高质量"),
    ];

    public static readonly string FormatR8Mask = T("R8 mask", "R8 遮罩");
    public static readonly string FormatAstc6x6 = T("ASTC 6x6 RGB", "ASTC 6x6 RGB");
    public static readonly string FormatAstc5x5 = T("ASTC 5x5 RGBA", "ASTC 5x5 RGBA");
    public static readonly string FormatEtc2Rgb = T("ETC2 RGB", "ETC2 RGB");
    public static readonly string FormatEtc2Rgba = T("ETC2 RGBA", "ETC2 RGBA");
    public static readonly string FormatRgba = T("Lossless RGBA", "RGBA 无损");
    public static readonly string FormatDxt5Alpha = T("DXT5 (alpha)", "DXT5（含透明）");
    public static readonly string FormatDxt1Opaque = T("DXT1 (opaque)", "DXT1（不透明）");
    public static readonly string FormatGrayR8 = T("Grayscale R8", "灰度 R8");

    public static string ThreadsAuto(int n) => Chinese ? $"自动 ({n})" : $"Auto ({n})";
    public static string ThreadsCount(int n) => Chinese ? $"{n} 线程" : $"{n} threads";

    // ---- cards / chrome ---------------------------------------------------------------------
    public static readonly string Files = T("Files", "文件");
    public static readonly string Log = T("Log", "日志");
    public static readonly string QueuedNone = T("nothing queued yet", "尚未添加文件");
    public static string QueuedCount(int n) => Chinese ? $"已排队 {n} 个文件" : $"{n} file(s) queued";
    public static readonly string DragFilesHint = T("Drag files or folders here", "把文件或文件夹拖到这里");
    public static readonly string Ready = T("Ready", "就绪");
    public static readonly string ErrorsOnly = T("Errors only", "仅显示错误");
    public static readonly string OpenContainingFolder = T("Open containing folder", "打开所在文件夹");
    public static readonly string CopyPath = T("Copy path", "复制路径");
    public static readonly string RemoveFromList = T("Remove from list", "从列表移除");
    public static readonly string PathCopied = T("Path copied", "已复制路径");
    public static readonly string ClipboardFailed = T("Could not copy to the clipboard", "无法复制到剪贴板");
    public static readonly string LogLineCopied = T("Log line copied", "已复制日志行");
    public static readonly string Cancelling = T("Cancelling\u2026", "正在取消\u2026");
    public static readonly string Cancelled = T("Cancelled.", "已取消。");
    public static readonly string DismissSuffix = T("   (click to dismiss)", "   （点击关闭）");
    public static readonly string FailuresTip = T("Tip: right-click a row to open its folder, Ctrl+Shift+C copies the selection.",
        "提示：右键文件行可打开所在文件夹，Ctrl+Shift+C 复制选中项。");

    // ---- page header per mode: (drop hint, one-line page description) -----------------------
    public static readonly (string Hint, string PageHint) HintTtxToPng =
        T("Drag && drop .ttx textures here\nor use \"Add files\"", "把 .ttx 贴图拖到这里\n或点击「添加文件」").Let(h =>
        (h, T("DXT1/3/5, BC5 normal maps, ETC2, raw RGBA and R8 textures to PNG",
            "DXT1/3/5、BC5 法线、ETC2、RGBA 与 R8 贴图 \u2192 PNG")));
    public static readonly (string Hint, string PageHint) HintPngToTtx =
        (T("Drag && drop PNG / JPG / BMP / PSD / TIFF images here", "把 PNG / JPG / BMP / PSD / TIFF 图片拖到这里"),
         T("PNG / JPG / BMP / PSD / TIFF images to TTX with a full mip chain (DXT / ETC2 / ASTC / RGBA)",
           "PNG / JPG / BMP / PSD / TIFF 图片 \u2192 TTX，生成完整 mip 链（DXT / ETC2 / ASTC / RGBA）"));
    public static readonly (string Hint, string PageHint) HintTtxToTtx =
        (T("Drag && drop .ttx textures here", "把 .ttx 贴图拖到这里"),
         T("Decodes and re-encodes a texture on this machine: change format, size or compression",
           "在本机解码后重新编码：可改格式、尺寸或压缩方式"));
    public static readonly (string Hint, string PageHint) HintAudioToTsb =
        (T("Drag && drop WAV / MP3 / OGG here", "把 WAV / MP3 / OGG 拖到这里"),
         T("Wraps any audio into an Aerofly TSB sound container", "把任意音频打包成 Aerofly TSB 音效容器"));
    public static readonly (string Hint, string PageHint) HintTmbToObj =
        (T("Drag && drop .tmb models here", "把 .tmb 模型拖到这里"),
         T("3D model to OBJ + MTL with every part named and its textures matched automatically",
           "3D 模型 \u2192 OBJ + MTL，保留部件名称并自动匹配贴图"));
    public static readonly (string Hint, string PageHint) HintModelToTmb =
        (T("Drag && drop .obj / .gltf / .glb models here (+ textures)", "把 .obj / .gltf / .glb 模型（连同贴图）拖到这里"),
         T("Builds a .tmb model: one part per OBJ object, textures converted to TTX next to it",
           "生成 .tmb 模型：每个 OBJ 对象一个部件，贴图同时转换为 TTX"));
    public static readonly (string Hint, string PageHint) HintTsbToWav =
        (T("Drag && drop .tsb sounds here", "把 .tsb 音效拖到这里"),
         T("Mono / stereo PCM containers to WAV", "单声道 / 立体声 PCM 容器 \u2192 WAV"));
    public static readonly (string Hint, string PageHint) HintWavToTsb =
        (T("Drag && drop .wav files here", "把 .wav 文件拖到这里"),
         T("Uncompressed PCM WAV to TSB", "未压缩 PCM WAV \u2192 TSB"));
    public static readonly (string Hint, string PageHint) HintAudioToWav =
        (T("Drag && drop .mp3 / .ogg files here", "把 .mp3 / .ogg 文件拖到这里"),
         T("Decodes to 16-bit PCM WAV", "解码为 16 位 PCM WAV"));
    public static readonly (string Hint, string PageHint) HintTmToTxt =
        (T("Drag && drop .toc / .tsc / .wad / .tmb / .tsl files here", "把 .toc / .tsc / .wad / .tmb / .tsl 文件拖到这里"),
         T("Inflates the TM container and writes the generic type / name / value text tree",
           "解压 TM 容器并输出通用的 类型 / 名称 / 值 文本树"));
    public static readonly (string Hint, string PageHint) HintTtcToPng =
        (T("Drag && drop .ttc scenery tiles here", "把 .ttc 场景瓦片拖到这里"),
         T("DXT1 / DXT5 / ETC2 / R8 tiles to PNG", "DXT1 / DXT5 / ETC2 / R8 瓦片 \u2192 PNG"));
    public static readonly (string Hint, string PageHint) HintPngToPreview =
        (T("Drag && drop a rendered preview PNG here", "把渲染好的预览 PNG 拖到这里"),
         T("Packs preview.ttx (2048) and preview_small.ttx (256) exactly like the Aircraft Converter",
           "按 Aircraft Converter 的布局打包 preview.ttx (2048) 与 preview_small.ttx (256)"));
    public static readonly (string Hint, string PageHint) HintPngToTtc =
        (T("Drag && drop PNG / JPG scenery tiles here", "把 PNG / JPG 场景瓦片拖到这里"),
         T("Writes a zlib-payload TTC with mipmaps", "写出带 mipmap 的 zlib 载荷 TTC"));
    public static readonly (string Hint, string PageHint) HintZipToTme =
        (T("Drag && drop .zip packages here", "把 .zip 压缩包拖到这里"),
         T("Remaps the folder tree for the mobile loader", "为移动端加载器重排目录结构"));
    public static readonly (string Hint, string PageHint) HintTmeToZip =
        (T("Drag && drop .tme packages here", "把 .tme 压缩包拖到这里"),
         T("Flattens the DLC tree back into a ZIP", "把 DLC 目录树还原为 ZIP"));
    public static readonly (string Hint, string PageHint) HintFallback =
        (T("Drag files here", "把文件拖到这里"), "");

    // ---- tooltips ---------------------------------------------------------------------------
    public static readonly string TipFlip = T(
        "Aerofly stores texture rows bottom-up, so most game textures need a vertical flip when exported to PNG.",
        "Aerofly 贴图行序自下而上，因此导出 PNG 时通常需要垂直翻转。");
    public static readonly string TipMipmaps = T(
        "Keep the full mip chain when writing .ttc scenery containers.",
        "写出 .ttc 场景容器时保留完整 mip 链。");
    public static readonly string TipCompress = T(
        "Compress the container with LZHAM, the same codec the sim ships.",
        "使用 LZHAM 压缩容器，与游戏内置编码一致。");
    public static readonly string TipYUp = T(
        "Rotate the model from Y-up to Z-up (Aerofly). Turn this off for models that are already Z-up.",
        "把模型从 Y 轴朝上旋转为 Z 轴朝上（Aerofly）。模型已是 Z-up 时请关闭。");
    public static readonly string TipSubstance = T(
        "Write flat textures named <material>_basecolor.png next to the OBJ, easier to assign in Substance Painter.",
        "在 OBJ 旁输出按 <材质>_basecolor.png 命名的平铺贴图，方便在 Substance Painter 中分配。");
    public static readonly string TipWinding = T(
        "Reverse triangle winding for sources that use clockwise front faces.",
        "若源模型以顺时针为正面则反转三角形绕序。");

    // ---- dialogs ----------------------------------------------------------------------------
    public static readonly string BrowseOutputDescription = T(
        "Choose an output folder (the source tree is mirrored)", "选择输出文件夹（会镜像源文件目录结构）");
    public static readonly string BrowseInputDescription = T("Select a folder to convert", "选择要转换的文件夹");
    public static readonly string FileDialogTitle = T("Select files to convert", "选择要转换的文件");
    public static readonly string AllFilesFilter = T("All files", "所有文件");
    public static string SupportedFilesFilter(string patterns) => Chinese
        ? $"支持的文件|{patterns}|所有文件|*.*"
        : $"Supported files|{patterns}|All files|*.*";

    // ---- toasts / progress / log lines ------------------------------------------------------
    public static string AddedToast(int added, int queued) =>
        Chinese ? $"已添加 {added} 个  \u00b7  已排队 {queued} 个" : $"{added} added  \u00b7  {queued} queued";
    public static readonly string NothingToAdd = T("nothing to add", "没有可添加的文件");
    public static string SkippedSuffix(int skipped) => Chinese ? $"\u00b7  跳过 {skipped} 个" : $"\u00b7  {skipped} skipped";
    public static string ProgressTail(string elapsed) => $"  \u00b7  {elapsed}";
    public static string EtaLeft(string span) => Chinese ? $"  \u00b7  剩余约 {span}" : $"  \u00b7  ~{span} left";
    public static string FailedCount(int n) => Chinese ? $"  \u00b7  {n} 个失败" : $"  \u00b7  {n} failed";
    public static string FailureHeader(int n) => Chinese ? $"\u2500\u2500 {n} 个文件失败 \u2500\u2500" : $"\u2500\u2500 {n} file(s) failed \u2500\u2500";
    public static string ModeLine(string mode, int files, int threads) =>
        Chinese ? $"模式：{mode}    文件：{files}    线程：{threads}" : $"Mode: {mode}    files: {files}    threads: {threads}";

    public static readonly string CpuOnlyEncoder = "";

    public static string AstcEncoderLine(bool gpu, string status) => !gpu
        ? (Chinese ? "ASTC 编码器：CPU（没有可用的 OpenCL GPU）" : "ASTC encoder: CPU (no usable OpenCL GPU)")
        : (Chinese ? $"ASTC 编码器：{status}" : $"ASTC encoder: {status}");
    public static string AllDone(int total, double seconds) =>
        Chinese ? $"{total}/{total} 完成  \u00b7  {seconds:0.00} 秒" : $"{total}/{total} done  \u00b7  {seconds:0.00} s";
    public static string DoneWithFailures(int ok, int total, int failures, double seconds) =>
        Chinese ? $"{ok}/{total} 完成  \u00b7  {failures} 失败  \u00b7  {seconds:0.00} 秒"
                : $"{ok}/{total} done  \u00b7  {failures} failed  \u00b7  {seconds:0.00} s";
    public static string DoneWithSkips(int converted, int total, int skipped, double seconds) =>
        Chinese ? $"{converted}/{total} 已转换  \u00b7  {skipped} 跳过  \u00b7  {seconds:0.00} 秒"
                : $"{converted}/{total} converted  \u00b7  {skipped} skipped  \u00b7  {seconds:0.00} s";

    // ---- environment warnings ---------------------------------------------------------------
    public static string NahimicLog1(string module) => Chinese
        ? $"警告：{module} 已注入本进程。"
        : $"Warning: {module} is injected into this process.";
    public static readonly string NahimicLog2 = T(
        "This Nahimic / Alienware Sound Center OSD module has a known crash bug (0xC0000005) that can take " +
        "the app down after a while. Run \"stop-NahimicOSD.cmd\" from the program folder and try again.",
        "Nahimic / Alienware Sound Center 的 OSD 模块存在已知崩溃缺陷 (0xC0000005)，运行一段时间后可能导致程序闪退。" +
        "请先运行程序目录下的 stop-NahimicOSD.cmd 再试。");
    public static readonly string NahimicBanner = T(
        "Nahimic OSD is injected into this process and can crash it after a while \u2014 see the log",
        "Nahimic OSD 已注入本进程，可能导致闪退 \u2014 详见日志");
    public static readonly string NahimicBoxTitle = T("Horizon Converter - compatibility warning", "Horizon Converter — 兼容性警告");
    public static readonly string NahimicBoxText = T(
        "NahimicOSD.dll (Alienware Sound Center / Nahimic audio OSD) is injected into this process.\n\n" +
        "That module has a known defect that can crash the app after a while\n" +
        "(this is the 0xC0000005 entry you may see in the Windows event log).\n\n" +
        "Workaround:\n" +
        "1. Close this app;\n" +
        "2. Right-click \"stop-NahimicOSD.cmd\" in the program folder and run it as administrator;\n" +
        "3. Start Horizon Converter again.\n\n" +
        "(The script only stops the Nahimic service temporarily; \"restore-NahimicOSD.cmd\" undoes it.)",
        "NahimicOSD.dll（Alienware Sound Center / Nahimic 音频 OSD）已注入本进程。\n\n" +
        "该模块存在已知缺陷，运行一段时间后可能让程序闪退\n" +
        "（即 Windows 事件日志中可能看到的 0xC0000005）。\n\n" +
        "解决办法：\n" +
        "1. 关闭本程序；\n" +
        "2. 右键程序目录下的 \"stop-NahimicOSD.cmd\"，以管理员身份运行；\n" +
        "3. 重新打开 Horizon Converter。\n\n" +
        "（该脚本只会临时停止 Nahimic 服务；\"restore-NahimicOSD.cmd\" 可恢复。）");

    // ---- drop overlay -----------------------------------------------------------------------
    public static readonly string DropToAdd = T("Drop to add files", "松开以添加文件");
    public static readonly string DropRecursive = T("folders are scanned recursively for the current mode", "文件夹会按当前模式递归扫描");

    // ---- about dialog -----------------------------------------------------------------------
    public static readonly string AboutTitle = T("About ", "关于 ");
    public static string VersionLine(string version, string dotnet, bool x64) =>
        Chinese ? $"版本 {version}  \u00b7  .NET {dotnet}  \u00b7  {(x64 ? "x64" : "x86")}"
                : $"Version {version}  \u00b7  .NET {dotnet}  \u00b7  {(x64 ? "x64" : "x86")}";
    public static readonly string AboutBlurb = T(
        "Converts Aerofly FS textures, sounds, scenery containers and 3D models.\n" +
        "Everything runs locally: no network access, no telemetry.",
        "转换 Aerofly FS 的贴图、音效、场景容器与 3D 模型。\n全部在本地运行：不联网、不收集遥测。");
    public static string AboutLicence(string termsVersion) => Chinese
        ? $"PolyForm Perimeter 1.0.0  \u00b7  协议版本 {termsVersion}  \u00b7  第三方声明见 THIRD-PARTY-NOTICES.md"
        : $"PolyForm Perimeter 1.0.0 \u00b7 notice {termsVersion} \u00b7 third-party notices in THIRD-PARTY-NOTICES.md";
    public static readonly string ViewAgreement = T("View the agreement", "查看许可协议");
    public static readonly string Close = T("Close", "关闭");
    public static readonly string OpenSettingsFolder = T("Open settings folder", "打开设置文件夹");

    // ---- licence dialog ---------------------------------------------------------------------
    public static readonly string TermsWindowTitle = T("End User License Agreement", "最终用户许可协议");
    public static readonly string TermsHeading = T("Before you start", "使用前请确认");
    public static string TermsVersionLine(string version, string product) =>
        Chinese ? $"协议版本 {version}  \u00b7  {product}" : $"Agreement {version}  \u00b7  {product}";
    public static readonly string TermsBody = T(AeroflyConv.Core.Terms.English, AeroflyConv.Core.Terms.Chinese);
    public static readonly string TermsNote = T(
        "Full agreement: EULA.md beside the executable \u00b7 Quit closes the app.",
        "完整协议：程序同目录的 EULA.md \u00b7 点「退出」将关闭程序。");
    public static readonly string IAgree = T("I agree", "同意并继续");
    public static readonly string Quit = T("Quit", "退出");

    // ---- fatal error ------------------------------------------------------------------------
    public static string FatalMessage(string type, string message, string logPath) => Chinese
        ? $"Horizon Converter 无法启动。\n\n{type}: {message}\n\n详细信息已写入：\n{logPath}"
        : $"Horizon Converter could not start.\n\n{type}: {message}\n\nDetails were written to:\n{logPath}";
}

internal static class LocExtensions
{
    /// <summary>Lets a translated string be fed into a tuple initializer.</summary>
    public static T Let<T>(this string value, Func<string, T> f) => f(value);
}
