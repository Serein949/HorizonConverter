import io, sys
from pathlib import Path

root = Path(__file__).resolve().parent.parent
targets = [
    root / "src/AeroflyConv.Android/MainActivity.cs",
    root / "src/AeroflyConv.Android/Resources/layout/activity_main.xml",
]

MAIN = {
    # mode labels
    '"Auto detect"': '"自动识别"',
    '"Image \\u2192 TTX"': '"图片 \\u2192 TTX"',
    '"Image \\u2192 TTC"': '"图片 \\u2192 TTC"',
    '"Audio \\u2192 TSB"': '"音频 \\u2192 TSB"',
    # hints
    '"Picks the conversion direction from the file extension."': '"根据文件扩展名自动判断转换方向。"',
    '"Decodes DXT1/3/5, BC5, ETC1/2, ASTC and raw RGBA/R8 into PNG."':
        '"把 DXT1/3/5、BC5、ETC1/2、ASTC 与裸 RGBA/R8 解码成 PNG。"',
    '"Re-encodes PNG / JPG / BMP images into a TTX texture (DXT1 / DXT5 / ETC2 / ASTC / R8 / RGBA)."':
        '"把 PNG / JPG / BMP 重新编码成 TTX 贴图（DXT1 / DXT5 / ETC2 / ASTC / R8 / RGBA）。"',
    '"Unpacks an Aerofly sound package into WAV."': '"把 Aerofly 音效包解包成 WAV。"',
    '"Packs WAV / MP3 / OGG straight into an Aerofly TSB sound package."':
        '"把 WAV / MP3 / OGG 直接打包成 Aerofly TSB 音效包。"',
    '"Dumps a TOC / TSC / WAD / TMB / TSL container as readable text."':
        '"把 TOC / TSC / WAD / TMB / TSL 容器导出成可读文本。"',
    '"Exports the base level of a scenery texture container (.ttc) to PNG."':
        '"把地景贴图容器（.ttc）的第 0 级导出成 PNG。"',
    '"Encodes an image into a .ttc scenery texture."': '"把图片编码成 .ttc 地景贴图。"',
    '"Decodes a TTX on the device and re-encodes it in another format."':
        '"在手机上解码 TTX，再按另一种格式重新编码。"',
    '"Exports a 3D model as OBJ + MTL + PNG textures, packed in one zip."':
        '"把 3D 模型导出成 OBJ + MTL + PNG 贴图，打包成一个 zip。"',
    # pickers
    '"RGBA lossless"': '"RGBA 无损"',
    '"Match original"': '"匹配原尺寸"',
    '"Source (max PO2)"': '"源尺寸（2 的幂）"',
    '["Fast", "Standard", "High"]': '["快速", "标准", "高质量"]',
    # buttons and status
    '_btnConvert.Text = "Convert"': '_btnConvert.Text = "开始转换"',
    '_btnConvert.Text = "Cancel"': '_btnConvert.Text = "取消"',
    'SetStatus("Ready")': 'SetStatus("就绪")',
    # log lines
    '"Could not create the folder: "': '"无法创建输出目录："',
    'Log("Ready \\u00b7 " + ProductLabel': 'Log("就绪 \\u00b7 " + ProductLabel',
    '"Could not persist the folder permission: "': '"无法保存文件夹授权："',
    'Log("Output folder: "': 'Log("输出目录："',
    'Log("Added " + name)': 'Log("已添加 " + name)',
    'Log($"Folder scan: {added} convertible file(s)")': 'Log($"文件夹扫描：找到 {added} 个可转换文件")',
    'Log("Folder scan failed: " + ex.Message)': 'Log("文件夹扫描失败：" + ex.Message)',
    'Log("Read failed: " + ex.Message)': 'Log("读取失败：" + ex.Message)',
    'Log("Cancelling\\u2026")': 'Log("正在取消\\u2026")',
    'Log("Add a file first.")': 'Log("请先添加文件。")',
    'Log($"\\n\\u2014 {files.Count} file(s) \\u00b7 {ModeLabels[RealMode]} \\u2014")':
        'Log($"\\n\\u2014 {files.Count} 个文件 \\u00b7 {ModeLabels[RealMode]} \\u2014")',
    'Log("Cancelled.")': 'Log("已取消。")',
    'SetStatus($"Converting {done}/{files.Count}")': 'SetStatus($"正在转换 {done}/{files.Count}")',
    'Log($"Failed {file.DisplayName}: {outcome.Error}")': 'Log($"失败 {file.DisplayName}：{outcome.Error}")',
    'Log($"Skipped {file.DisplayName}: {outcome.Summary}")': 'Log($"跳过 {file.DisplayName}：{outcome.Summary}")',
    'Log($"Done {file.DisplayName} \\u2192 {where}")': 'Log($"完成 {file.DisplayName} \\u2192 {where}")',
    'Log($"Write failed {name}: {ex.Message}")': 'Log($"写入失败 {name}：{ex.Message}")',
    'SetStatus($"{done}/{files.Count} \\u00b7 {ok} ok, {failed} failed")':
        'SetStatus($"{done}/{files.Count} \\u00b7 成功 {ok}，失败 {failed}")',
    'Log("Writing to the selected folder failed: " + ex.Message)': 'Log("写入所选目录失败：" + ex.Message)',
    'Log("Could not replace the existing file: " + ex.Message)': 'Log("无法替换已存在的文件：" + ex.Message)',
    'Log("Could not open " + item.DisplayName)': 'Log("无法打开 " + item.DisplayName)',
    'Log("No app can open this file: " + ex.Message)': 'Log("没有能打开此文件的应用：" + ex.Message)',
    'Log("Share failed: " + ex.Message)': 'Log("分享失败：" + ex.Message)',
    '_logCount + (_logCount == 1 ? " entry" : " entries")': '_logCount + " 条"',
    'Toast.MakeText(this, "Log is empty"': 'Toast.MakeText(this, "日志为空"',
    'Toast.MakeText(this, "Log copied"': 'Toast.MakeText(this, "日志已复制"',
    'Toast.MakeText(this, "Copy failed: " + ex.Message': 'Toast.MakeText(this, "复制失败：" + ex.Message',
    'Log("Could not list the input files: " + ex.Message)': 'Log("无法列出输入文件：" + ex.Message)',
    'Log($"UI demo: {_picked.Count} file(s)")': 'Log($"界面演示：{_picked.Count} 个文件")',
    'Log($"Autorun: {files.Count} file(s) in {inputDir}")': 'Log($"自动运行：{inputDir} 中 {files.Count} 个文件")',
    'Log($"Skipped {Path.GetFileName(file)}")': 'Log($"跳过 {Path.GetFileName(file)}")',
    'Log($"Failed {Path.GetFileName(file)}: {outcome.Error}")': 'Log($"失败 {Path.GetFileName(file)}：{outcome.Error}")',
    'Log("Result written: " + path)': 'Log("结果已写入：" + path)',
    'Log("Could not write the result: " + ex.Message)': 'Log("无法写出结果：" + ex.Message)',
}

LAYOUT = {
    'android:text="FILES"': 'android:text="文件"',
    'android:text="No files yet\\nadd .ttx / .png / .jpg / .bmp / .mp3 / .ogg / .wav"':
        'android:text="还没有文件\\n添加 .ttx / .png / .jpg / .bmp / .mp3 / .ogg / .wav"',
    'android:text="Add files"': 'android:text="添加文件"',
    'android:text="Folder"': 'android:text="文件夹"',
    'android:text="Clear"': 'android:text="清空"',
    'android:text="OUTPUT"': 'android:text="输出"',
    'android:text="Change"': 'android:text="更改"',
    'android:text="OPTIONS"': 'android:text="选项"',
    'android:text="Format"': 'android:text="格式"',
    'android:text="Texture size"': 'android:text="贴图尺寸"',
    'android:text="Quality"': 'android:text="编码质量"',
    'android:text="ASTC only: fast is quicker, high is closer."':
        'android:text="仅对 ASTC 生效：快速更快，高质量更接近原图。"',
    'android:text="Flip vertically"': 'android:text="垂直翻转"',
    'android:text="Aerofly stores texture rows bottom-up"': 'android:text="Aerofly 贴图行序自下而上"',
    'android:text="Compress TTX (LZHAM)"': 'android:text="压缩 TTX（LZHAM）"',
    'android:text="Same container the game ships"': 'android:text="与游戏内文件相同的容器"',
    'android:text="TTC mipmaps"': 'android:text="TTC 多级贴图"',
    'android:text="Convert"': 'android:text="开始转换"',
    'android:text="Ready"': 'android:text="就绪"',
    'android:text="Open"': 'android:text="打开"',
    'android:text="Share"': 'android:text="分享"',
    'android:text="LOG"': 'android:text="日志"',
    'android:text="Copy"': 'android:text="复制"',
    'android:text="Alpha"': 'android:text=""',
}

missing = []
for path in targets:
    text = io.open(path, "r", encoding="utf-8", newline="").read()
    table = MAIN if path.suffix == ".cs" else LAYOUT
    for old, new in table.items():
        if old in text:
            text = text.replace(old, new)
        else:
            missing.append((path.name, old[:70]))
    io.open(path, "w", encoding="utf-8", newline="").write(text)

print("missing:", len(missing))
for name, old in missing:
    print("  ", name, "|", old)
