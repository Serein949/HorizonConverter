using AeroflyConv.Core.Tm;

namespace AeroflyConv.Core;

/// <summary>
/// Wording of the per-file notes the conversion engine writes through its <c>log</c> callback.
/// The host picks the language (<see cref="Chinese"/>); English stays the default so the engine
/// works without any UI.
/// </summary>
public static class EngineText
{
    /// <summary>True when the progress notes should be written in Simplified Chinese.</summary>
    public static bool Chinese { get; set; }

    private static string T(string en, string zh) => Chinese ? zh : en;

    public static string PowerOfTwoWarning(int w, int h) => T(
        $"WARNING: {w}x{h} is not power-of-two - Aerofly textures are expected to be " +
        "power-of-two (e.g. 1024x1024, 1024x512)",
        $"警告：{w}x{h} 不是 2 的幂 - Aerofly 贴图应为 2 的幂（如 1024x1024、1024x512）");

    public static string ResizingNotice(int w, int h, int nw, int nh) => T(
        $"{TmFormats.PowerOfTwoWarning(w, h)} - resizing to {nw}x{nh}",
        $"{PowerOfTwoWarning(w, h)} - 已缩放到 {nw}x{nh}");

    public static string Reading(string name) => T($"Reading {name} ...", $"读取 {name} …");

    public static string Decoding(string name) => T($"Decoding {name} ...", $"正在解码 {name} …");

    public static string Encoding(string name) => T($"Encoding {name} ...", $"正在编码 {name} …");

    public static string WritingPng(string detail) => T($"Writing PNG ({detail}) ...", $"写出 PNG（{detail}）…");

    public static string Resizing(int w, int h, int tw, int th) => T($"resizing {w}x{h} -> {tw}x{th}", $"缩放 {w}x{h} → {tw}x{th}");

    public static string ExistingSlotFormat(string format) => T(
        $"using the existing slot format ({format})", $"沿用现有槽位格式（{format}）");

    public static string SlotReadOnly(string slotFormat, string format) => T(
        $"slot uses {slotFormat}, which this build can read but not write - writing {format} instead",
        $"槽位格式为 {slotFormat}，本版本可以读取但不能写入 - 改为写出 {format}");

    public static string AlphaNote(double percent) => T(
        $"note: {percent:0.0}% of the pixels are transparent (alpha=0); viewers that ignore alpha show them as black",
        $"提示：{percent:0.0}% 的像素完全透明（alpha=0）；忽略透明通道的查看器会把它们显示成黑色");

    public static string Warning(string text) => T($"warning: {text}", $"警告：{text}");

    public static string OverwritingTexture(string name) => T(
        $"overwriting existing texture {name}.ttx", $"覆盖已有贴图 {name}.ttx");

    public static string TextureEncoded(string name, string detail) => T(
        $"texture {name}: {detail}", $"贴图 {name}：{detail}");

    public static string PreviewPacked(int width, int height, string big, string small) => T(
        $"preview {width}x{height} -> preview.ttx {big} B, preview_small.ttx {small} B",
        $"预览 {width}x{height} → preview.ttx {big} B，preview_small.ttx {small} B");

    public static string SkippedNotTaken(string mode, string ext, string accepted) => T(
        $"skipped: {mode} does not take {ext} (expected {accepted})",
        $"跳过：{mode} 不处理 {ext}（需要 {accepted}）");

    public static string SkippedExists => T("skipped (exists)", "已存在，跳过");
}
