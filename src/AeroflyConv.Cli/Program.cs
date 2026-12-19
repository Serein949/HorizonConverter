using System.Diagnostics;
using System.Runtime.InteropServices;
using AeroflyConv.Core;
using AeroflyConv.Core.Conversion;
using AeroflyConv.Core.Media;
using AeroflyConv.Desktop;

namespace AeroflyConv.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        // Hidden mode for the desktop GUI: WinForms loads GDI+, which crashes some OpenCL ICDs inside
        // the same process, so the GUI runs its ASTC encoding here, in a plain console process.
        if (args.Length > 0 && args[0] == "--astc-gpu-worker") return RunAstcGpuWorker();

        // Language: --lang zh|en (wins), then HORIZON_LANG, then the OS UI language. Strip the flag
        // before the option loop so its value is never mistaken for an input path.
        string? requestedLang = null;
        {
            var kept = new List<string>(args.Length);
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--lang" && i + 1 < args.Length) { requestedLang = args[++i]; continue; }
                if (args[i].StartsWith("--lang=", StringComparison.Ordinal)) { requestedLang = args[i].Substring(7); continue; }
                kept.Add(args[i]);
            }
            args = kept.ToArray();
        }
        CliText.Zh = CliText.ResolveChinese(requestedLang);
        AeroflyConv.Core.EngineText.Chinese = CliText.Zh;
        if (OperatingSystem.IsWindows()) DesktopImageDecoder.Install();
        ImageIo.PreferManagedPng = true;

        if (args.Length > 0 && args[0] is "-v" or "--version" or "version")
        {
            Console.WriteLine($"{ProductInfo.Name} / {ProductInfo.Banner}");
            Console.WriteLine(CliText.VersionTagline);
            return 0;
        }

        if (args.Length == 0 || args.Any(a => a is "-h" or "--help" or "help"))
        {
            PrintHelp();
            return args.Length == 0 ? 2 : 0;
        }

        ConversionMode mode = ConversionMode.Auto;
        string? output = null;
        var options = new ConvertOptions();
        var paths = new List<string>();
        bool info = false;
        bool flipSet = false;
        bool formatSet = false;
        bool ttcFormatSet = false;
        string? target = null;
        bool acceptedTerms = false;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "-m":
                case "--mode":
                    string modeText = RequireArg(args, ref i, arg);
                    try
                    {
                        mode = ParseMode(modeText);
                    }
                    catch (ArgumentException ex)
                    {
                        Console.Error.WriteLine(ex.Message);
                        Console.Error.WriteLine(CliText.HelpForModes);
                        return 2;
                    }
                    break;
                case "-o":
                case "--output":
                    output = RequireArg(args, ref i, arg);
                    break;
                case "-d":
                case "--outdir":
                    options.OutputDirectory = Path.GetFullPath(RequireArg(args, ref i, arg));
                    break;
                case "-f":
                case "--format":
                    options.TtxFormat = RequireArg(args, ref i, arg);
                    formatSet = true;
                    break;
                case "--ttc-format":
                    options.TtcFormat = RequireArg(args, ref i, arg);
                    ttcFormatSet = true;
                    break;
                case "--target":
                    target = RequireArg(args, ref i, arg).ToLowerInvariant();
                    break;
                case "-j":
                case "--jobs":
                    options.MaxParallelism = int.Parse(RequireArg(args, ref i, arg));
                    break;
                case "--flip":
                    options.Flip = true;
                    flipSet = true;
                    break;
                case "--no-flip":
                    options.Flip = false;
                    flipSet = true;
                    break;
                case "--no-mipmaps":
                    options.TtcMipmaps = false;
                    break;
                case "--no-compress":
                    options.CompressTtx = false;
                    break;
                case "--png-quality":
                    options.PngQuality = RequireArg(args, ref i, arg).ToLowerInvariant() switch
                    {
                        "fast" => PngQuality.Fast,
                        "balanced" => PngQuality.Balanced,
                        "best" => PngQuality.Best,
                        _ => throw new ArgumentException(CliText.PngQualityMessage),
                    };
                    break;
                case "--info":
                    info = true;
                    break;
                case "--no-overwrite":
                    options.Overwrite = false;
                    break;
                case "--size":
                    options.TargetTextureSize = int.Parse(RequireArg(args, ref i, arg));
                    break;
                case "--no-fit":
                    options.FitExistingTexture = false;
                    break;
                case "--astc-quality":
                {
                    string text = RequireArg(args, ref i, arg);
                    if (!AeroflyConv.Core.Codecs.AstcQualityNames.TryParse(text, out var quality))
                    {
                        Console.Error.WriteLine(CliText.UnknownAstcQuality(text));
                        return 2;
                    }

                    options.AstcQuality = quality;
                    break;
                }
                case "--lzham":
                {
                    string text = RequireArg(args, ref i, arg).ToLowerInvariant();
                    if (text == "auto")
                    {
                        options.LzhamLevel = -1;
                        break;
                    }
                    options.LzhamLevel = text switch
                    {
                        "normal" or "0" or "best" => 0,
                        "fast" or "1" or "default" => 1,
                        "turbo" or "2" => 2,
                        _ => -1,
                    };
                    if (options.LzhamLevel < 0)
                    {
                        Console.Error.WriteLine(CliText.UnknownLzham(text));
                        return 2;
                    }
                    break;
                }
                case "--astc-backend":
                {
                    string text = RequireArg(args, ref i, arg);
                    if (!AeroflyConv.Core.Codecs.AstcBackendNames.TryParse(text, out var backend))
                    {
                        Console.Error.WriteLine(CliText.UnknownAstcBackend(text));
                        return 2;
                    }

                    options.AstcBackend = backend;
                    break;
                }
                case "--y-up":
                    options.ModelYUp = true;
                    break;
                case "--no-textures":
                    options.ModelTextures = false;
                    break;
                case "--livery":
                    options.ModelLivery = RequireArg(args, ref i, arg);
                    break;
                case "--no-uv-flip":
                    options.ModelFlipV = false;
                    break;
                case "--tmb-format":
                    options.ModelTextureFormat = RequireArg(args, ref i, arg);
                    break;
                case "--shader-hint":
                    options.ModelShaderHint = RequireArg(args, ref i, arg);
                    break;
                case "--no-import-flip":
                    options.ModelImportFlipV = false;
                    break;
                case "--texture-subdir":
                    options.ModelTextureSubdir = true;
                    break;
                case "--obj-winding":
                    options.ModelReverseWinding = RequireArg(args, ref i, arg) switch
                    {
                        "flip" => true,
                        "keep" => false,
                        var bad => throw new ArgumentException(CliText.ObjWindingMessage(bad)),
                    };
                    break;
                case "--obj-y-up":
                    options.ModelSourceYUp = true;
                    break;
                case "--obj-keep-axis":
                    options.ModelSourceYUp = false;
                    break;
                case "--no-collision":
                    options.ModelBuildCollision = false;
                    break;
                case "--sp":
                case "--substance":
                    options.ModelSubstance = true;
                    break;
                case "--zoom":
                    options.TtcZoom = int.Parse(RequireArg(args, ref i, arg));
                    break;
                case "--accept-terms":
                    acceptedTerms = true;
                    break;
                default:
                    if (arg.StartsWith('-'))
                    {
                        Console.Error.WriteLine(CliText.UnknownOption(arg));
                        return 2;
                    }
                    paths.Add(arg);
                    break;
            }
        }

        if (paths.Count == 0)
        {
            PrintHelp();
            return 2;
        }

        // --target picks the platform's native formats instead of guessing from the alpha channel.
        if (target is not null)
        {
            switch (target)
            {
                case "fs4":
                case "pc":
                    if (!formatSet) options.TtxFormat = "dxt5";
                    if (!ttcFormatSet) options.TtcFormat = "dxt1";
                    break;
                case "fsg":
                case "global":
                case "mobile":
                    if (!formatSet) options.TtxFormat = "astc6x6";
                    if (!ttcFormatSet) options.TtcFormat = "etc2";
                    break;
                default:
                    Console.Error.WriteLine(CliText.UnknownTarget(target));
                    return 2;
            }
        }

        // Aerofly stores texture rows bottom-up: texture modes flip unless --no-flip was given.
        options.FlipExplicit = flipSet;

        // Desktop GPU backend: OpenGL 4.3 compute, installed once per process.
        if (OperatingSystem.IsWindows() && options.AstcBackend != AeroflyConv.Core.Codecs.AstcBackend.Cpu)
        {
            var gpuEncoder = new AeroflyConv.Gpu.OpenClAstcEncoder();
            AeroflyConv.Core.Codecs.AstcGpuEncoder.Install(gpuEncoder);
            gpuEncoder.Probe();
            Console.WriteLine($"astc: {AeroflyConv.Core.Codecs.AstcGpuEncoder.Status} (backend {AeroflyConv.Core.Codecs.AstcBackendNames.Describe(options.AstcBackend)})");
        }

        if (info)
            return RunInfo(paths);

        // Proprietary licence: conversions need an explicit acknowledgement, one flag or one env var.
        bool termsOk = acceptedTerms ||
                       Environment.GetEnvironmentVariable("HORIZON_ACCEPT_TERMS") == "1";
        if (!termsOk)
        {
            Console.Error.WriteLine(CliText.TermsNotice);
            return 3;
        }

        List<string> files = Converter.Expand(paths, mode);
        if (files.Count == 0)
        {
            Console.Error.WriteLine(CliText.NoMatchingFiles);
            return 1;
        }
        if (files.Count > 1 && output is not null)
        {
            Console.Error.WriteLine(CliText.SingleOutputOnly);
            output = null;
        }

        var total = Stopwatch.StartNew();
        int failures = 0;
        long bytes = 0;
        int done = 0;
        var gate = new object();

        void Report(ConversionOutcome outcome)
        {
            lock (gate)
            {
                done++;
                string label = Path.GetFileName(outcome.Input);
                if (outcome.Ok)
                {
                    bytes += SafeLength(outcome.Output);
                    Console.WriteLine(
                        $"[{done}/{files.Count}] {label} -> {Path.GetFileName(outcome.Output)}  " +
                        $"{outcome.Summary}  ({outcome.Milliseconds:0} ms)");
                }
                else
                {
                    failures++;
                    Console.Error.WriteLine(CliText.Zh
                        ? $"[{done}/{files.Count}] {label}  错误：{outcome.Error}"
                        : $"[{done}/{files.Count}] {label}  ERROR: {outcome.Error}");
                }
            }
        }

        if (files.Count == 1 && output is not null)
        {
            Report(Converter.ConvertFile(files[0], output, mode, options));
        }
        else
        {
            Converter.ConvertAll(files, mode, options, progress: Report, log: null);
        }

        total.Stop();
        double seconds = Math.Max(total.Elapsed.TotalSeconds, 0.0001);
        Console.WriteLine();
        Console.WriteLine(CliText.SummaryLine(files.Count - failures, files.Count, seconds,
            files.Count / seconds, bytes / 1048576.0 / seconds));
        return failures == 0 ? 0 : 1;
    }

    private static long SafeLength(string? path)
    {
        try { return path is not null && File.Exists(path) ? new FileInfo(path).Length : 0; }
        catch (IOException) { return 0; }
    }

    private static int RunInfo(List<string> paths)
    {
        List<string> files = Converter.Expand(paths, ConversionMode.Auto);
        if (files.Count == 0)
        {
            Console.Error.WriteLine(CliText.NoMatchingFiles);
            return 1;
        }
        int failures = 0;
        foreach (string file in files)
        {
            try
            {
                Console.WriteLine($"{file}");
                Console.WriteLine($"    {Converter.Describe(file)}");
            }
            catch (Exception ex)
            {
                failures++;
                Console.Error.WriteLine(CliText.InfoError(ex.Message));
            }
        }
        return failures == 0 ? 0 : 1;
    }

    private static string RequireArg(string[] args, ref int i, string option)
    {
        if (i + 1 >= args.Length)
            throw new ArgumentException(CliText.NeedsValue(option));
        return args[++i];
    }

    private static ConversionMode ParseMode(string value) => value.ToLowerInvariant() switch
    {
        "auto" => ConversionMode.Auto,
        "ttx2png" or "ttx" or "decode" => ConversionMode.TtxToPng,
        "png2ttx" or "image2ttx" or "ttxencode" or "encode" => ConversionMode.PngToTtx,
        "tsb2wav" or "tsb" => ConversionMode.TsbToWav,
        "wav2tsb" => ConversionMode.WavToTsb,
        "audio2wav" or "audio" or "mp3" => ConversionMode.AudioToWav,
        "tm2txt" or "toc" or "txt" => ConversionMode.TmToTxt,
        "ttc2png" or "ttc" => ConversionMode.TtcToPng,
        "png2ttc" or "image2ttc" or "ttcencode" => ConversionMode.PngToTtc,
        "zip2tme" => ConversionMode.ZipToTme,
        "tme2zip" => ConversionMode.TmeToZip,
        "audio2tsb" or "tsbencode" => ConversionMode.AudioToTsb,
        "ttx2ttx" or "recode" or "retranscode" => ConversionMode.TtxToTtx,
        "tmb2obj" or "tmb2model" or "model" or "obj" => ConversionMode.TmbToObj,
        "obj2tmb" or "model2tmb" or "import" => ConversionMode.ModelToTmb,
        "png2preview" or "preview" or "make2preview" => ConversionMode.PngToPreview,
        _ => throw new ArgumentException(CliText.UnknownMode(value)),
    };

    private static void PrintHelp()
    {
        Console.WriteLine(CliText.Help);
    }


    /// <summary>
    /// Hidden worker mode used by the desktop GUI. Protocol (little endian over stdin/stdout):
    ///   worker -> client: i32 ready (1/0), string name, string status
    ///   client -> worker: i32 width, height, blockWidth, blockHeight, quality, length, then RGBA bytes
    ///   worker -> client: i32 ok, i32 outputLength, then the ASTC blocks
    /// </summary>
    private static int RunAstcGpuWorker()
    {
        if (!OperatingSystem.IsWindows()) return 2;
        using var stdin = Console.OpenStandardInput();
        using var stdout = Console.OpenStandardOutput();
        using var reader = new BinaryReader(stdin);
        using var writer = new BinaryWriter(stdout);
        try
        {
            using var gpu = new AeroflyConv.Gpu.OpenClAstcEncoder();
            gpu.Probe();
            bool ready = gpu.IsAvailable;
            writer.Write(ready ? 1 : 0);
            writer.Write(gpu.Name);
            writer.Write(gpu.Status);
            writer.Flush();
            if (!ready) return 3;

            while (true)
            {
                int width;
                try { width = reader.ReadInt32(); }
                catch (EndOfStreamException) { return 0; }
                int height = reader.ReadInt32();
                int blockWidth = reader.ReadInt32();
                int blockHeight = reader.ReadInt32();
                int quality = reader.ReadInt32();
                int length = reader.ReadInt32();
                if (width <= 0 || height <= 0 || length <= 0 || length != width * height * 4) return 4;
                byte[] rgba = reader.ReadBytes(length);
                if (rgba.Length != length) return 4;
                int blocksX = (width + blockWidth - 1) / blockWidth;
                int blocksY = (height + blockHeight - 1) / blockHeight;
                byte[] output = new byte[blocksX * blocksY * 16];
                bool ok = gpu.TryEncode(rgba, width, height, blockWidth, blockHeight,
                    (AeroflyConv.Core.Codecs.AstcQuality)quality, output);
                writer.Write(ok ? 1 : 0);
                writer.Write(output.Length);
                if (ok) writer.Write(output);
                writer.Flush();
            }
        }
        catch (Exception)
        {
            return 1;
        }
    }
}
