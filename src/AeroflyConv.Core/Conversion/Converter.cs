using System.Diagnostics;
using Af4.Tmb;
using AeroflyConv.Core.Aerofly;
using AeroflyConv.Core.Media;
using AeroflyConv.Core.Modeling;
using AeroflyConv.Core.Textures;
using AeroflyConv.Core.Tm;

namespace AeroflyConv.Core.Conversion;

/// <summary>Conversion modes exposed by the CLI and the GUI.</summary>
public enum ConversionMode
{
    TtxToPng,
    PngToTtx,
    TsbToWav,
    WavToTsb,
    AudioToWav,
    TmToTxt,
    TtcToPng,
    PngToTtc,
    ZipToTme,
    TmeToZip,
    AudioToTsb,
    TtxToTtx,
    TmbToObj,
    ModelToTmb,
    PngToPreview,
    Auto,
}

public sealed class ConvertOptions
{
    /// <summary>Flip textures vertically (Aerofly liveries are stored bottom-up).</summary>
    public bool Flip { get; set; }

    /// <summary>Target TTX format: <c>dxt_auto</c> (default), <c>type_rgba</c>, <c>dxt1</c>, ...</summary>
    public string TtxFormat { get; set; } = TextureFormats.AutoDxt;

    /// <summary>Target TTC format: <c>dxt1</c>, <c>dxt5</c>, <c>etc2</c> or <c>r8</c>.</summary>
    public string TtcFormat { get; set; } = "dxt1";

    public bool TtcMipmaps { get; set; } = true;

    /// <summary>Header "extra"/zoom for TTC output; null = derive from the file name.</summary>
    public int? TtcZoom { get; set; }

    /// <summary>Write TTX as <c>compress_file=true</c> (LZHAM).</summary>
    public bool CompressTtx { get; set; } = true;

    public int MaxParallelism { get; set; } = Environment.ProcessorCount;

    public bool Overwrite { get; set; } = true;

    /// <summary>PNG output speed/size trade-off.</summary>
    public PngQuality PngQuality { get; set; } = PngQuality.Fast;

    /// <summary>
    /// Where to write outputs. Null = next to each source file (original behaviour).
    /// When set, the input folder structure is mirrored below this directory.
    /// </summary>
    public string? OutputDirectory { get; set; }

    /// <summary>
    /// When overwriting an existing .ttx, resize the source image to match the original
    /// texture dimensions (Aerofly slots expect a fixed size, usually power-of-two).
    /// </summary>
    public bool FitExistingTexture { get; set; } = true;

    /// <summary>
    /// Force the output texture's longest side to this many pixels (must be a power of two).
    /// Null = automatic: match the existing slot when overwriting, otherwise the nearest
    /// power of two below the source size.
    /// </summary>
    public int? TargetTextureSize { get; set; }

    /// <summary>
    /// True when <see cref="Flip"/> was chosen explicitly (CLI --flip/--no-flip, GUI checkbox).
    /// When false the pipeline decides per file: texture modes flip, everything else does not.
    /// </summary>
    public bool FlipExplicit { get; set; }

    /// <summary>
    /// Speed/quality trade-off for ASTC encoding (ignored for DXT/ETC2/R8).
    /// </summary>
    public Codecs.AstcQuality AstcQuality { get; set; } = Codecs.AstcQuality.Standard;

    /// <summary>
    /// LZHAM effort: 0 = reference-quality search, 1 = fast (default for textures), 2 = turbo.
    /// Only the match search changes, so every level still writes a normal LZHAM stream.
    /// </summary>
    public int LzhamLevel { get; set; } = 1;

    /// <summary>
    /// Which ASTC encoder to use: <c>auto</c> (GPU whenever an installed backend passes its
    /// start-up self-check, on any vendor, otherwise CPU), <c>cpu</c> or <c>gpu</c>.
    /// </summary>
    public Codecs.AstcBackend AstcBackend { get; set; } = Codecs.AstcBackend.Auto;

    /// <summary>Model export: convert referenced .ttx textures to PNG next to the OBJ.</summary>
    public bool ModelTextures { get; set; } = true;

    /// <summary>Model export: convert the Z-up scene to Y-up (game engine convention).</summary>
    public bool ModelYUp { get; set; }

    /// <summary>Model export: flip the V texture coordinate (TTX rows are bottom-up).</summary>
    public bool ModelFlipV { get; set; }
    /// <summary>Force one livery sub folder when exporting a model.</summary>
    public string? ModelLivery { get; set; }

    /// <summary>Model export: flat PNGs next to the OBJ, named &lt;material&gt;_basecolor.png (Substance Painter friendly).</summary>
    public bool ModelSubstance { get; set; }

    /// <summary>Texture format written next to an imported model (dxt1 / dxt5 / type_rgba / astc6x6 ...).</summary>
    public string ModelTextureFormat { get; set; } = TextureFormats.AutoDxt;

    /// <summary>Flip v when importing a model (OBJ has v=0 at the bottom, Aerofly at the top).</summary>
    public bool ModelImportFlipV { get; set; } = true;
    /// <summary>
    /// Kept so old scripts still parse, but unusable: the engine only looks for .ttx next to the
    /// .tmb and drops parts whose textures it cannot find (verified in game), so the conversion
    /// refuses this option instead of writing a model that loads with holes.
    /// </summary>
    public bool ModelTextureSubdir { get; set; }
    /// <summary>OBJ only: treat the source as Y-up (Blender/Max/Maya default) and rotate it to Aerofly's Z-up.</summary>
    public bool ModelSourceYUp { get; set; } = true;
    /// <summary>
    /// OBJ only: swap the last two indices of every triangle. X-Plane OBJ8 files are clockwise and
    /// need it; Blender and most other exporters are counter-clockwise and must keep their winding.
    /// </summary>
    public bool ModelReverseWinding { get; set; } = true;
    /// <summary>Emit a collision mesh per part (default on; the engine uses it for contacts).</summary>
    public bool ModelBuildCollision { get; set; } = true;

    /// <summary>Shader hint written into imported materials ("standard exterior" is what the game uses).</summary>
    public string ModelShaderHint { get; set; } = "standard exterior";

    /// <summary>Set by <see cref="Converter.ConvertAll"/> so folder conversions mirror their layout.</summary>
    public string? MirrorRoot { get; set; }

    public ConvertOptions Clone() => (ConvertOptions)MemberwiseClone();
}

public sealed class ConversionOutcome
{
    public required string Input { get; init; }
    public string? Output { get; init; }
    public required ConversionMode Mode { get; init; }
    public bool Ok { get; init; }
    public string Summary { get; init; } = "";
    public string? Error { get; init; }
    public double Milliseconds { get; init; }
}

/// <summary>File level conversion pipeline (shared by CLI and GUI).</summary>
public static class Converter
{
    public static string[] InputExtensions(ConversionMode mode) => mode switch
    {
        ConversionMode.TtxToPng => [".ttx"],
        ConversionMode.PngToTtx => ImageIo.SupportedExtensions,
        ConversionMode.TsbToWav => [".tsb"],
        ConversionMode.WavToTsb => [".wav"],
        ConversionMode.AudioToWav => [".mp3", ".ogg"],
        ConversionMode.TmToTxt => [".toc", ".tsc", ".wad", ".tmb", ".tsl"],
        ConversionMode.TtcToPng => [".ttc"],
        ConversionMode.PngToTtc => ImageIo.SupportedExtensions,
        ConversionMode.ZipToTme => [".zip"],
        ConversionMode.TmeToZip => [".tme"],
        ConversionMode.AudioToTsb => [".mp3", ".ogg", ".wav"],
        ConversionMode.TtxToTtx => [".ttx"],
        ConversionMode.TmbToObj => [".tmb", ".tmo"],
        ConversionMode.ModelToTmb => [".obj", ".gltf", ".glb"],
        ConversionMode.PngToPreview => ImageIo.SupportedExtensions,
        _ => [],
    };

    /// <summary>Every extension any mode accepts (used when the mode is "auto").</summary>
    public static string[] AllInputExtensions { get; } =
        Enum.GetValues<ConversionMode>()
            .Where(m => m != ConversionMode.Auto)
            .SelectMany(InputExtensions)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public static ConversionMode DetectMode(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".ttx" => ConversionMode.TtxToPng,
            ".ttc" => ConversionMode.TtcToPng,
            ".tsb" => ConversionMode.TsbToWav,
            ".wav" => ConversionMode.WavToTsb,
            ".mp3" or ".ogg" => ConversionMode.AudioToWav,
            ".tmb" or ".tmo" => ConversionMode.TmbToObj,
            ".toc" or ".tsc" or ".wad" or ".tsl" => ConversionMode.TmToTxt,
            ".zip" => ConversionMode.ZipToTme,
            ".tme" => ConversionMode.TmeToZip,
            _ when ImageIo.SupportedExtensions.Contains(ext) => ConversionMode.PngToTtx,
            _ => ConversionMode.Auto,
        };
    }

    /// <summary>File extension produced by a mode (TM dumps keep the source extension).</summary>
    public static string OutputExtension(string input, ConversionMode mode) => mode switch
    {
        ConversionMode.TtxToPng => ".png",
        ConversionMode.PngToTtx => ".ttx",
        ConversionMode.TsbToWav => ".wav",
        ConversionMode.WavToTsb => ".tsb",
        ConversionMode.AudioToWav => ".wav",
        ConversionMode.TmToTxt => Path.GetExtension(input) + ".txt",
        ConversionMode.TtcToPng => ".png",
        ConversionMode.PngToTtc => ".ttc",
        ConversionMode.ZipToTme => ".tme",
        ConversionMode.TmeToZip => ".zip",
        ConversionMode.AudioToTsb => ".tsb",
        ConversionMode.TtxToTtx => ".ttx",
        ConversionMode.TmbToObj => ".obj",
        ConversionMode.ModelToTmb => ".tmb",
        ConversionMode.PngToPreview => ".ttx",
        _ => ".out",
    };

    public static string DefaultOutputPath(string input, ConversionMode mode) =>
        ResolveOutputPath(input, mode, new ConvertOptions());

    /// <summary>
    /// Resolves the output path: next to the source, or below <paramref name="root"/> while mirroring
    /// the input folder layout (so converting a whole tree keeps it organised).
    /// </summary>
    public static string ResolveOutputPath(string input, ConversionMode mode, ConvertOptions options, string? root = null)
    {
        string name = mode == ConversionMode.PngToPreview
            ? "preview.ttx"
            : Path.GetFileNameWithoutExtension(input) + OutputExtension(input, mode);
        string? outputRoot = root ?? options.OutputDirectory;
        if (outputRoot is null)
            return Path.Combine(Path.GetDirectoryName(input) ?? ".", name);

        string relative = "";
        if (!string.IsNullOrEmpty(options.MirrorRoot))
        {
            string dir = Path.GetDirectoryName(input) ?? "";
            if (dir.Length == 0) dir = ".";   // a bare file name has no directory part
            relative = Path.GetRelativePath(options.MirrorRoot!, dir);
            if (relative == "." || relative.StartsWith("..", StringComparison.Ordinal))
                relative = "";
        }
        string candidate = Path.Combine(outputRoot, relative, name);

        // TTX -> TTX would otherwise overwrite its own input when writing next to the source.
        if (mode == ConversionMode.TtxToTtx &&
            string.Equals(Path.GetFullPath(candidate), Path.GetFullPath(input), StringComparison.OrdinalIgnoreCase))
        {
            candidate = Path.Combine(outputRoot, relative,
                Path.GetFileNameWithoutExtension(input) + ".converted.ttx");
        }
        return candidate;
    }

    /// <summary>Creates the output directory and fails early with a clear message when it is read-only.</summary>
    private static void EnsureOutputDirectory(string outputPath)
    {
        string? dir = Path.GetDirectoryName(outputPath);
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
    }

    /// <summary>Expands folders recursively into files matching the mode's input extensions.</summary>
    public static List<string> Expand(IEnumerable<string> inputs, ConversionMode mode, bool recursive = true)
    {
        var files = new List<string>();
        foreach (string input in inputs)
        {
            if (Directory.Exists(input))
            {
                string[] exts = mode == ConversionMode.Auto ? AllInputExtensions : InputExtensions(mode);
                var options = new EnumerationOptions
                {
                    RecurseSubdirectories = recursive,
                    IgnoreInaccessible = true,
                };
                foreach (string file in Directory.EnumerateFiles(input, "*", options))
                {
                    if (exts.Length == 0 || exts.Contains(Path.GetExtension(file).ToLowerInvariant()))
                        files.Add(file);
                }
            }
            else if (File.Exists(input))
            {
                files.Add(input);
            }
        }
        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files;
    }

    /// <summary>Runs one file through the pipeline and writes the output.</summary>
    public static ConversionOutcome ConvertFile(string input, string? output, ConversionMode mode,
        ConvertOptions options, Action<string>? log = null)
    {
        var sw = Stopwatch.StartNew();
        if (mode == ConversionMode.Auto) mode = DetectMode(input);

        // A hand-picked file list can contain anything, so a file that this mode cannot read is
        // reported as an explicit skip instead of blowing up halfway through the batch.
        string[] accepted = InputExtensions(mode);
        if (accepted.Length > 0)
        {
            string ext = Path.GetExtension(input).ToLowerInvariant();
            if (!accepted.Contains(ext))
            {
                return new ConversionOutcome
                {
                    Input = input, Output = "", Mode = mode, Ok = true,
                    Summary = $"skipped: {mode} does not take {ext} (expected {string.Join(" ", accepted)})",
                    Milliseconds = 0,
                };
            }
        }

        bool explicitOutput = output is not null;
        output ??= ResolveOutputPath(input, mode, options);

        try
        {
            return Run(input, output, mode, options, log, sw);
        }
        catch (Exception ex) when (!explicitOutput && IsPermissionProblem(ex))
        {
            // Source folders under Program Files / SteamLibrary are often not writable - fall back
            // to the first writable output root so a batch never dies just because of where it reads.
            string? lastError = null;
            foreach (string root in FallbackRoots())
            {
                string fallback = ResolveOutputPath(input, mode, options, root);
                try
                {
                    ConversionOutcome outcome = Run(input, fallback, mode, options, log, sw);
                    return new ConversionOutcome
                    {
                        Input = outcome.Input,
                        Output = outcome.Output,
                        Mode = outcome.Mode,
                        Ok = true,
                        Summary = outcome.Summary + $"  [源目录不可写，已输出到{root}]",
                        Milliseconds = outcome.Milliseconds,
                    };
                }
                catch (Exception inner)
                {
                    lastError = DescribeWriteError(inner, fallback);
                }
            }
            return Failure(input, mode,
                (lastError ?? ex.Message) + "  [could not find a writable output folder]", sw);
        }
        catch (Exception ex)
        {
            string message = DescribeWriteError(ex, output);
            if (string.IsNullOrWhiteSpace(message))
                message = ex.GetType().Name + (ex.InnerException is null ? "" : " <- " + ex.InnerException.GetType().Name);
            return Failure(input, mode, message, sw);
        }
    }

    private static ConversionOutcome Run(string input, string output, ConversionMode mode,
        ConvertOptions options, Action<string>? log, Stopwatch sw)
    {
        if (!options.Overwrite && File.Exists(output) &&
            !string.Equals(Path.GetFullPath(input), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
        {
            return new ConversionOutcome
            {
                Input = input, Output = output, Mode = mode, Ok = true,
                Summary = "skipped (exists)", Milliseconds = 0,
            };
        }

        EnsureOutputDirectory(output);

        string summary = mode switch
        {
            ConversionMode.TtxToPng => TtxToPng(input, output, options, log),
            ConversionMode.PngToTtx => PngToTtx(input, output, options, log),
            ConversionMode.TsbToWav => TsbToWav(input, output, log),
            ConversionMode.WavToTsb => WavToTsb(input, output, log),
            ConversionMode.AudioToWav => AudioToWav(input, output, log),
            ConversionMode.TmToTxt => TmToTxt(input, output, log),
            ConversionMode.TtcToPng => TtcToPng(input, output, options, log),
            ConversionMode.PngToTtc => PngToTtc(input, output, options, log),
            ConversionMode.ZipToTme => ZipToTme(input, output),
            ConversionMode.TmeToZip => TmeToZip(input, output),
            ConversionMode.AudioToTsb => AudioToTsb(input, output, log),
            ConversionMode.TtxToTtx => TtxToTtx(input, output, options, log),
            ConversionMode.TmbToObj => TmbToObj(input, output, options, log),
            ConversionMode.ModelToTmb => ModelToTmb(input, output, options, log),
            ConversionMode.PngToPreview => PngToPreview(input, output, options, log),
            _ => throw new AeroflyFormatException($"cannot detect a conversion for {Path.GetFileName(input)}"),
        };

        sw.Stop();
        return new ConversionOutcome
        {
            Input = input, Output = output, Mode = mode, Ok = true,
            Summary = summary, Milliseconds = sw.Elapsed.TotalMilliseconds,
        };
    }

    private static ConversionOutcome Failure(string input, ConversionMode mode, string error, Stopwatch sw)
    {
        sw.Stop();
        return new ConversionOutcome
        {
            Input = input, Output = null, Mode = mode, Ok = false,
            Error = error, Milliseconds = sw.Elapsed.TotalMilliseconds,
        };
    }

    /// <summary>Writable output locations tried when the source folder refuses writes.</summary>
    private static IEnumerable<string> FallbackRoots()
    {
        string exeDir = AppContext.BaseDirectory;
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AeroflyConv-out");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AeroflyConv", "out");
        yield return Path.Combine(Path.GetTempPath(), "AeroflyConv-out");
        if (!string.IsNullOrEmpty(exeDir)) yield return Path.Combine(exeDir, "out");
    }

    private static bool IsTextureMode(ConversionMode mode) =>
        mode is ConversionMode.TtxToPng or ConversionMode.PngToTtx
            or ConversionMode.TtcToPng or ConversionMode.PngToTtc
            or ConversionMode.TtxToTtx;

    private static bool IsPermissionProblem(Exception ex) =>
        ex is UnauthorizedAccessException ||
        (ex is IOException && ex.Message.Contains("denied", StringComparison.OrdinalIgnoreCase));

    /// <summary>True when any pixel is not fully opaque (used to pick DXT5 over DXT1).</summary>
    private static bool HasAlpha(byte[] rgba, int w, int h)
    {
        for (int i = 3; i < w * h * 4; i += 4)
        {
            if (rgba[i] != 255) return true;
        }
        return false;
    }


    private static string DescribeWriteError(Exception ex, string? output)
    {
        if (IsPermissionProblem(ex) && output is not null)
        {
            return $"cannot write '{output}': permission denied. " +
                   "Choose another output folder (CLI: -d/--outdir, GUI: \u201cOutput \u2192 Choose\u2026\u201d) " +
                   "or run the app as administrator.";
        }
        return ex.Message;
    }

    /// <summary>Converts many files, optionally in parallel, reporting each outcome as it finishes.</summary>
    public static List<ConversionOutcome> ConvertAll(IReadOnlyList<string> files, ConversionMode mode,
        ConvertOptions options, Action<ConversionOutcome>? progress = null, Action<string>? log = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<ConversionOutcome>(files.Count);
        object gate = new();
        int parallelism = Math.Clamp(options.MaxParallelism, 1, 64);

        // ASTC routing is a per-run decision: set once, read by the encoder on any thread.
        Codecs.AstcGpuEncoder.Mode = options.AstcBackend;

        // mirror the folder layout when writing into a dedicated output directory
        options.MirrorRoot = options.OutputDirectory is null ? null : CommonRoot(files);

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = parallelism,
            CancellationToken = cancellationToken,
        };

        Parallel.ForEach(files, parallelOptions, file =>
        {
            if (cancellationToken.IsCancellationRequested) return;
            ConversionOutcome outcome = ConvertFile(file, null, mode, options, log);
            lock (gate)
            {
                results.Add(outcome);
                progress?.Invoke(outcome);
            }
        });

        results.Sort((a, b) => string.CompareOrdinal(a.Input, b.Input));
        return results;
    }

    /// <summary>Deepest directory that contains every input file (used to mirror folder layouts).</summary>
    private static string? CommonRoot(IReadOnlyList<string> files)
    {
        if (files.Count == 0) return null;
        string[] first = (Path.GetDirectoryName(Path.GetFullPath(files[0])) ?? "").Split(Path.DirectorySeparatorChar);
        int common = first.Length;
        for (int i = 1; i < files.Count; i++)
        {
            string[] parts = (Path.GetDirectoryName(Path.GetFullPath(files[i])) ?? "").Split(Path.DirectorySeparatorChar);
            common = Math.Min(common, parts.Length);
            for (int j = 0; j < common; j++)
            {
                if (!string.Equals(first[j], parts[j], StringComparison.OrdinalIgnoreCase))
                {
                    common = j;
                    break;
                }
            }
        }
        if (common == 0) return null;
        string root = string.Join(Path.DirectorySeparatorChar, first.Take(common));
        return root.Length == 0 ? Path.DirectorySeparatorChar.ToString() : root;
    }

    // ------------------------------------------------------------------ modes

    private static string TtxToPng(string input, string output, ConvertOptions options, Action<string>? log)
    {
        log?.Invoke($"Reading {Path.GetFileName(input)} ...");
        DecodedTexture texture = TtxFile.Decode(File.ReadAllBytes(input), options.Flip);
        if (!texture.PowerOfTwo)
            log?.Invoke(TmFormats.PowerOfTwoWarning(texture.Width, texture.Height));
        LogAlphaInfo(texture.Rgba, log);
        log?.Invoke($"Writing PNG ({texture.Format} {texture.Width}x{texture.Height} mips={texture.Mips}) ...");
        ImageIo.SavePng(output, texture.Rgba, texture.Width, texture.Height, texture.PngHasAlpha, options.PngQuality);
        return $"{texture.Format} {texture.Width}x{texture.Height} mips={texture.Mips}" +
               (texture.Compressed ? " (LZHAM)" : "");
    }

    /// <summary>
    /// Explains why a decoded texture may show a black area in ordinary image viewers: those pixels
    /// are fully transparent (alpha = 0) and many viewers paint transparency as black.
    /// </summary>
    /// <summary>Scales width/height so the longest side becomes <paramref name="longest"/> (power of two).</summary>
    private static (int W, int H) FitSize(int width, int height, int longest)
    {
        if (width <= 0 || height <= 0) return (longest, longest);
        double scale = longest / (double)Math.Max(width, height);
        int w = MipChain.NearestPowerOfTwo(Math.Max(1, (int)Math.Round(width * scale)));
        int h = MipChain.NearestPowerOfTwo(Math.Max(1, (int)Math.Round(height * scale)));
        return (Math.Min(w, 16384), Math.Min(h, 16384));
    }

    /// <summary>Explains why a decoded texture may show a black area in ordinary image viewers.</summary>
    private static void LogAlphaInfo(byte[] rgba, Action<string>? log)
    {
        if (log is null || rgba.Length == 0) return;
        int pixels = rgba.Length / 4;
        int transparent = 0;
        for (int i = 3; i < rgba.Length; i += 4)
            if (rgba[i] == 0) transparent++;
        if (transparent == 0) return;
        log.Invoke($"note: {transparent * 100.0 / pixels:0.0}% of the pixels are transparent (alpha=0); " +
                   "viewers that ignore alpha show them as black");
    }

    private static string PngToPreview(string input, string output, ConvertOptions options, Action<string>? log)
    {
        (byte[] rgba, int width, int height) = ImageIo.LoadRgba(input);
        string directory = Path.GetDirectoryName(output) ?? ".";
        Directory.CreateDirectory(directory);
        string bigPath = Path.Combine(directory, "preview.ttx");
        string smallPath = Path.Combine(directory, "preview_small.ttx");

        byte[] bigInput = PreviewWriter.FitSquare(rgba, width, height, PreviewWriter.PreviewSize);
        byte[] smallInput = MipChain.Resample(bigInput, PreviewWriter.PreviewSize, PreviewWriter.PreviewSize,
            PreviewWriter.SmallSize, PreviewWriter.SmallSize);
        byte[] big = PreviewWriter.Build(bigInput, PreviewWriter.PreviewSize, PreviewWriter.PreviewSize);
        byte[] small = PreviewWriter.Build(smallInput, PreviewWriter.SmallSize, PreviewWriter.SmallSize);

        File.WriteAllBytes(bigPath, big);
        File.WriteAllBytes(smallPath, small);
        log?.Invoke($"preview {width}x{height} -> preview.ttx {big.Length:N0} B, preview_small.ttx {small.Length:N0} B");
        return $"preview {PreviewWriter.PreviewSize}^2 + {PreviewWriter.SmallSize}^2 ({big.Length:N0} + {small.Length:N0} B)";
    }

    private static string PngToTtx(string input, string output, ConvertOptions options, Action<string>? log)
    {
        log?.Invoke($"Reading {Path.GetFileName(input)} ...");
        (byte[] rgba, int w, int h) = ImageIo.LoadRgba(input, options.TargetTextureSize ?? 0);

        // A texture slot expects a fixed size and GPU format. When we overwrite an existing .ttx,
        // adopt both so the game keeps sampling the slot correctly; an explicit --size / GUI "Size"
        // choice overrides the slot size (e.g. 4096 for a sharper livery).
        int targetW = 0, targetH = 0;
        string? targetFormat = null;
        string? slotFormat = null;

        if (options.TargetTextureSize is int forced && forced >= 32)
        {
            (targetW, targetH) = FitSize(w, h, forced);
        }
        else if (options.FitExistingTexture && File.Exists(output) &&
                 output.EndsWith(".ttx", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                TtxInfo existing = TtxFile.Parse(TtxFile.Inflate(File.ReadAllBytes(output)));
                if (existing.Width >= 4 && existing.Height >= 4)
                {
                    targetW = existing.Width;
                    targetH = existing.Height;
                    slotFormat = existing.Format;
                    // Only adopt formats we can write; BC5 normal maps and ASTC are read-only here.
                    if (TextureFormats.Encodable.ContainsKey(TextureFormats.Canonical(existing.Format)))
                        targetFormat = existing.Format;
                }
            }
            catch (Exception)
            {
                // unreadable existing file: fall back to power-of-two sizing below
            }
        }

        if (targetW > 0 && (targetW != w || targetH != h))
        {
            log?.Invoke($"resizing {w}x{h} -> {targetW}x{targetH}");
            rgba = MipChain.Resample(rgba, w, h, targetW, targetH);
            w = targetW;
            h = targetH;
        }
        else if (!TmFormats.IsPowerOfTwo(w) || !TmFormats.IsPowerOfTwo(h))
        {
            int nw = MipChain.FloorPowerOfTwo(w);
            int nh = MipChain.FloorPowerOfTwo(h);
            log?.Invoke($"{TmFormats.PowerOfTwoWarning(w, h)} - resizing to {nw}x{nh}");
            rgba = MipChain.Resample(rgba, w, h, nw, nh);
            w = nw;
            h = nh;
        }

        string format = targetFormat ?? options.TtxFormat;

        if (targetFormat is not null &&
            TextureFormats.Canonical(options.TtxFormat) != targetFormat &&
            options.TtxFormat != TextureFormats.AutoDxt)
        {
            log?.Invoke($"using the existing slot format ({targetFormat})");
        }
        else if (targetFormat is null && slotFormat is not null)
        {
            log?.Invoke($"slot uses {slotFormat}, which this build can read but not write - " +
                        $"writing {TextureFormats.Canonical(format)} instead");
        }

        log?.Invoke($"Encoding {format} ...");
        TtxFile.EncodeResult result = TtxFile.Encode(rgba, w, h, format, options.Flip,
            options.CompressTtx, log, options.AstcQuality, options.LzhamLevel);
        File.WriteAllBytes(output, result.Data);
        string summary = $"{result.Format} {result.Width}x{result.Height} mips={result.Mips} " +
                         $"{result.Data.Length:N0} bytes";
        if (result.Compressed && result.PayloadBytes > 0)
        {
            double ratio = (double)result.PayloadBytes / Math.Max(1, result.Data.Length);
            summary += $" (LZHAM {result.PayloadBytes:N0} -> {result.Data.Length:N0}, {ratio:0.0}x)";
        }
        return summary;
    }
    private static string TsbToWav(string input, string output, Action<string>? log)
    {
        log?.Invoke($"Decoding {Path.GetFileName(input)} ...");
        TsbSound sound = TsbFile.Parse(File.ReadAllBytes(input));
        File.WriteAllBytes(output, TsbFile.ToWav(sound));
        return $"{sound.Format} {sound.SampleRate:0} Hz {sound.Channels}ch {sound.Bits}-bit";
    }

    private static string WavToTsb(string input, string output, Action<string>? log)
    {
        log?.Invoke($"Encoding {Path.GetFileName(input)} ...");
        TsbSound sound = TsbFile.FromWav(File.ReadAllBytes(input));
        File.WriteAllBytes(output, TsbFile.Build(sound));
        return $"{sound.Format} {sound.SampleRate:0} Hz {sound.Frames} frames";
    }

    private static string AudioToWav(string input, string output, Action<string>? log)
    {
        DecodedAudio audio = AudioDecoder.Decode(input, log);
        File.WriteAllBytes(output, AudioDecoder.ToWav(audio));
        return $"{audio.Source} {audio.SampleRate} Hz {audio.Channels}ch {audio.Frames} frames";
    }

    private static string TmToTxt(string input, string output, Action<string>? log)
    {
        log?.Invoke($"Decoding {Path.GetFileName(input)} ...");
        string text = TmTextDump.DumpText(File.ReadAllBytes(input), out int inflated, wrapFile: true);
        File.WriteAllText(output, text, new System.Text.UTF8Encoding(false));
        int placements = TmTextDump.CountXrefs(text);
        return $"{inflated:N0} bytes inflated, placements={placements}";
    }

    private static string TtcToPng(string input, string output, ConvertOptions options, Action<string>? log)
    {
        log?.Invoke($"Reading {Path.GetFileName(input)} ...");
        DecodedTexture texture = TtcFile.Decode(File.ReadAllBytes(input), options.Flip);
        LogAlphaInfo(texture.Rgba, log);
        log?.Invoke($"Writing PNG ({texture.Format} {texture.Width}x{texture.Height}) ...");
        ImageIo.SavePng(output, texture.Rgba, texture.Width, texture.Height, withAlpha: true, options.PngQuality);
        return $"{texture.Format} {texture.Width}x{texture.Height} mips={texture.Mips}";
    }

    private static string PngToTtc(string input, string output, ConvertOptions options, Action<string>? log)
    {
        log?.Invoke($"Reading {Path.GetFileName(input)} ...");
        (byte[] rgba, int w, int h) = ImageIo.LoadRgba(input);
        if (!TmFormats.IsPowerOfTwo(w) || !TmFormats.IsPowerOfTwo(h))
        {
            int nw = MipChain.FloorPowerOfTwo(w);
            int nh = MipChain.FloorPowerOfTwo(h);
            log?.Invoke($"{TmFormats.PowerOfTwoWarning(w, h)} - resizing to {nw}x{nh}");
            rgba = MipChain.Resample(rgba, w, h, nw, nh);
            w = nw;
            h = nh;
        }
        TtcFile.EncodeResult result = TtcFile.Encode(rgba, w, h, options.TtcFormat, options.Flip,
            options.TtcMipmaps, options.TtcZoom, input, lzhamLevel: options.LzhamLevel);
        File.WriteAllBytes(output, result.Data);
        return $"{result.Format} {result.Width}x{result.Height} mips={result.Mips} extra={result.Extra} " +
               $"{result.Data.Length:N0} bytes";
    }

    private static string ZipToTme(string input, string output)
    {
        ZipTme.ZipToTme(input, output);
        return "zip -> tme";
    }

    private static string TmeToZip(string input, string output)
    {
        ZipTme.TmeToZip(input, output);
        return "tme -> zip";
    }

    /// <summary>Any supported audio file straight into an Aerofly TSB sound pack.</summary>
    private static string AudioToTsb(string input, string output, Action<string>? log)
    {
        DecodedAudio audio = AudioDecoder.Decode(input, log);
        byte[] wav = AudioDecoder.ToWav(audio);
        TsbSound sound = TsbFile.FromWav(wav);
        byte[] data = TsbFile.Build(sound);
        File.WriteAllBytes(output, data);
        return $"{audio.Source} {sound.Format} {sound.SampleRate:0} Hz {sound.Channels}ch " +
               $"{sound.Frames} frames, {data.Length:N0} bytes";
    }

    /// <summary>
    /// Re-encodes a TTX into another TTX (decode + encode on the current machine, i.e. on the
    /// phone when running in the Android app).
    /// </summary>
    private static string TtxToTtx(string input, string output, ConvertOptions options, Action<string>? log)
    {
        log?.Invoke($"Reading {Path.GetFileName(input)} ...");
        DecodedTexture texture = TtxFile.Decode(File.ReadAllBytes(input), options.Flip);

        int w = texture.Width, h = texture.Height;
        byte[] rgba = texture.Rgba;

        if (options.TargetTextureSize is int forced && forced >= 32)
        {
            (int tw, int th) = FitSize(w, h, forced);
            if (tw != w || th != h)
            {
                log?.Invoke($"resizing {w}x{h} -> {tw}x{th}");
                rgba = MipChain.Resample(rgba, w, h, tw, th);
                w = tw;
                h = th;
            }
        }
        else if (!TmFormats.IsPowerOfTwo(w) || !TmFormats.IsPowerOfTwo(h))
        {
            int nw = MipChain.FloorPowerOfTwo(w);
            int nh = MipChain.FloorPowerOfTwo(h);
            log?.Invoke($"{TmFormats.PowerOfTwoWarning(w, h)} - resizing to {nw}x{nh}");
            rgba = MipChain.Resample(rgba, w, h, nw, nh);
            w = nw;
            h = nh;
        }

        string format = TextureFormats.Canonical(options.TtxFormat);
        if (format == TextureFormats.AutoDxt)
            format = HasAlpha(rgba, w, h) ? "type_rgba_s3tc_dxt5" : "type_rgb_s3tc_dxt1";

        log?.Invoke($"Encoding {format} ...");
        TtxFile.EncodeResult result = TtxFile.Encode(rgba, w, h, format, options.Flip,
            options.CompressTtx, log, options.AstcQuality, options.LzhamLevel);
        File.WriteAllBytes(output, result.Data);
        string summary = $"{texture.Format} -> {result.Format} {result.Width}x{result.Height} " +
                         $"mips={result.Mips} {result.Data.Length:N0} bytes";
        if (result.Compressed && result.PayloadBytes > 0)
        {
            double ratio = (double)result.PayloadBytes / Math.Max(1, result.Data.Length);
            summary += $" (LZHAM {result.PayloadBytes:N0} -> {result.Data.Length:N0}, {ratio:0.0}x)";
        }
        return summary;
    }

    /// <summary>
    /// Converts an Aerofly .tmb model into Wavefront OBJ + MTL. Every geometry node becomes an
    /// OBJ group named after the part, materials keep their texture names, and the referenced
    /// .ttx textures are converted to PNG next to the model so DCC tools can show them.
    /// </summary>
    private static string TmbToObj(string input, string output, ConvertOptions options, Action<string>? log)
    {
        log?.Invoke($"Reading {Path.GetFileName(input)} ...");
        TmbScene scene = TmbReader.Load(input);
        if (scene.Geometries.Count == 0)
            throw new AeroflyFormatException("no geometry in this file (is it a .tmb scene?)");

        var exportOptions = new ObjExportOptions
        {
            ApplyTransform = true,
            ExportTextures = options.ModelTextures,
            FlipV = options.ModelFlipV,
            YUp = options.ModelYUp,
            LiveryFolder = options.ModelLivery,
            SubstanceMode = options.ModelSubstance,
            SearchRoot = Path.GetDirectoryName(Path.GetFullPath(input)),
            Log = log,
        };

        ObjExportResult result = ObjExporter.Export(scene, output, exportOptions);
        string summary = $"{result.Parts} parts, {result.Triangles:N0} triangles, " +
                         $"{result.Materials} materials, {result.TexturesWritten} textures";
        if (result.MissingTextures.Count > 0)
            summary += $", {result.MissingTextures.Count} textures not found";
        return summary;
    }

    /// <summary>OBJ / glTF (+materials +images) -> Aerofly .tmb with a sibling folder of .ttx files.</summary>
    private static string ModelToTmb(string input, string output, ConvertOptions options, Action<string>? log)
    {
        if (options.ModelTextureSubdir)
            throw new AeroflyFormatException(
                "--texture-subdir cannot produce a loadable model: the engine only looks for .ttx " +
                "next to the .tmb and silently drops the parts whose textures it cannot find");

        log?.Invoke($"Reading {Path.GetFileName(input)} ...");
        var importOptions = new ModelImportOptions
        {
            FlipV = options.ModelImportFlipV,
            ShaderHint = options.ModelShaderHint,
            SourceYUp = options.ModelSourceYUp,
            BuildCollision = options.ModelBuildCollision,
            ReverseWinding = options.ModelReverseWinding,
            Log = log,
        };
        string extension = Path.GetExtension(input).ToLowerInvariant();
        ModelImportResult imported = extension switch
        {
            ".gltf" or ".glb" => GltfImporter.Read(input, importOptions),
            _ => ObjImporter.Read(input, importOptions),
        };
        if (imported.Scene.Geometries.Count == 0)
            throw new AeroflyFormatException($"no triangle geometry found in {Path.GetFileName(input)}");

        foreach (string warning in imported.Warnings)
            log?.Invoke($"warning: {warning}");

        foreach (var duplicate in imported.Scene.Geometries
                     .GroupBy(g => g.Name, StringComparer.Ordinal)
                     .Where(group => group.Count() > 1))
            log?.Invoke($"warning: {duplicate.Count()} parts are named '{duplicate.Key}' " +
                        "(shipped models contain duplicates too; the engine does not key on the name)");

        string outDirectory = Path.GetDirectoryName(Path.GetFullPath(output))!;
        Directory.CreateDirectory(outDirectory);

        int textures = 0;
        if (options.ModelTextures && imported.Textures.Count > 0)
        {
            // Shipped aircraft keep their .ttx next to the .tmb, so that is the default.
            string textureFolder = options.ModelTextureSubdir
                ? Path.Combine(outDirectory, Path.GetFileNameWithoutExtension(output) + "_textures")
                : outDirectory;
            Directory.CreateDirectory(textureFolder);
            foreach (ModelTexture texture in imported.Textures)
            {
                (byte[] rgba, int width, int height) = texture.Bytes is { Length: > 0 } embedded
                    ? ImageIo.LoadRgbaBytes(embedded, texture.Name)
                    : ImageIo.LoadRgba(texture.Path!);
                string format = options.ModelTextureFormat;
                if (format == TextureFormats.AutoDxt)
                    format = HasAlpha(rgba, width, height) ? "type_rgba_s3tc_dxt5" : "type_rgb_s3tc_dxt1";
                format = TextureFormats.Canonical(format);
                TtxFile.EncodeResult encoded = TtxFile.Encode(rgba, width, height, format, flip: false,
            compress: options.CompressTtx, lzhamLevel: options.LzhamLevel);
                string target = Path.Combine(textureFolder, texture.Name + ".ttx");
                if (File.Exists(target)) log?.Invoke($"overwriting existing texture {texture.Name}.ttx");
                File.WriteAllBytes(target, encoded.Data);
                textures++;
                log?.Invoke($"texture {texture.Name}: {width}x{height} {encoded.Format} {encoded.Data.Length:N0} bytes");
            }
        }

        byte[] tmb = TmbWriter.ToFile(imported.Scene, options.CompressTtx);
        File.WriteAllBytes(output, tmb);

        // Read our own output back: catches container/layout mistakes without launching the game.
        // The bytes may be a wrapped (LZHAM) blob or a plain tree, depending on --no-compress.
        TmbScene verify = TmbReader.FromNodes(TmTree.ParseBytes(tmb), output);
        // Compare by index and triangle count: names can legitimately collide after Sanitise and
        // the shipped data itself contains duplicate part names.
        if (verify.Geometries.Count != imported.Scene.Geometries.Count)
            throw new AeroflyFormatException(
                $"round-trip check failed, {imported.Scene.Geometries.Count} parts were written but {verify.Geometries.Count} read back");

        for (int part = 0; part < imported.Scene.Geometries.Count; part++)
        {
            TmbGeometry expected = imported.Scene.Geometries[part];
            TmbGeometry actual = verify.Geometries[part];
            int expectedFaces = expected.Patches.Sum(p => p.Indices.Length) / 3;
            int actualFaces = actual.Patches.Sum(p => p.Indices.Length) / 3;
            if (expectedFaces != actualFaces)
                throw new AeroflyFormatException(
                    $"round-trip check failed, part {part} '{expected.Name}' has {expectedFaces} faces but {actualFaces} came back");
        }

        if (options.ModelTextures) VerifyTextures(imported.Scene, output, log);

        string summary = $"{imported.Parts} parts, {imported.Triangles:N0} triangles, " +
                         $"{imported.Scene.Materials.Count} materials, {textures} textures, {tmb.Length:N0} bytes" +
                         $" (round-trip verified: {verify.Geometries.Count} parts)";
        return summary;
    }

    /// <summary>
    /// Every texture a scene references must sit next to its .tmb. The renderer does not search
    /// project folders: an airplane with one missing .ttx loses the whole part in the air, so this
    /// fails the conversion instead of letting the model load with holes.
    /// </summary>
    public static void VerifyTextures(TmbScene scene, string tmbPath, Action<string>? log) =>
        TmbTextureAudit.Ensure(scene, tmbPath, log);

    /// <summary>Metadata-only description of a file (used by --info).</summary>
    public static string Describe(string input)
    {
        string ext = Path.GetExtension(input).ToLowerInvariant();
        byte[] raw = File.ReadAllBytes(input);
        switch (ext)
        {
            case ".ttx":
            {
                TtxInfo info = TtxFile.Parse(TtxFile.Inflate(raw));
                return $"{info.Format} {info.Width}x{info.Height} mips={info.Mips} " +
                       $"compressed={TmFormats.IsCompressedFile(raw)} pixels={info.Pixels.Length:N0}";
            }
            case ".ttc":
            {
                if (TtcFile.IsNativeTtc(raw))
                {
                    TtcFile.TtcInfo info = TtcFile.Parse(raw);
                    return $"native TTC {info.Format} {info.Width}x{info.Height} mips={info.Mips} " +
                           $"extra={info.Extra} {info.PayloadMethod} uncomp={info.Uncompressed:N0}";
                }
                DecodedTexture t = TtcFile.Decode(raw, flip: false);
                return $"TTX-twin .ttc {t.Format} {t.Width}x{t.Height} mips={t.Mips}";
            }
            case ".tsb":
            {
                TsbSound s = TsbFile.Parse(raw);
                return $"{s.Format} {s.SampleRate:0} Hz {s.Channels}ch {s.Bits}-bit frames={s.Frames}";
            }
            case ".tmb" or ".tmo":
            {
                TmbScene scene = TmbReader.FromNodes(TmTree.ParseBytes(raw), input);
                return $"3D model {TmbReader.FormatStats(scene)}";
            }
            case ".toc" or ".tsc" or ".wad" or ".tsl":
            {
                string text = TmTextDump.DumpText(raw, out int inflated, wrapFile: false);
                return $"TM container {inflated:N0} bytes inflated, " +
                       $"placements={TmTextDump.CountXrefs(text)}";
            }
            default:
                return $"{ext} file, {raw.Length:N0} bytes";
        }
    }
}












