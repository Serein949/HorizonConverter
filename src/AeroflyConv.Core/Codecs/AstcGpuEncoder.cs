namespace AeroflyConv.Core.Codecs;

/// <summary>
/// A GPU implementation of the ASTC block encoder. Implementations live in the host
/// (Android ships a GLES 3.1 compute one); the core only routes work to it and falls
/// back to the managed encoder when it is missing or fails.
/// </summary>
public interface IAstcGpuEncoder
{
    /// <summary>Human readable name, e.g. "Adreno GLES31 compute".</summary>
    string Name { get; }

    /// <summary>True when the device is able to run the kernel right now.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Encodes the whole image. Returns false when this backend cannot handle the
    /// request (unsupported block size, driver failure, ...), in which case the caller
    /// must fall back to <see cref="AstcEncoder"/>.
    /// </summary>
    bool TryEncode(
        ReadOnlySpan<byte> rgba,
        int width,
        int height,
        int blockWidth,
        int blockHeight,
        AstcQuality quality,
        Span<byte> output);
}

/// <summary>Registry and routing for GPU ASTC encoding.</summary>
public static class AstcGpuEncoder
{
    private static IAstcGpuEncoder? _encoder;

    /// <summary>Requested behaviour; set once per conversion from the options.</summary>
    public static AstcBackend Mode { get; set; } = AstcBackend.Auto;

    /// <summary>Last status message, for logs and the about box.</summary>
    public static string Status { get; private set; } = "no GPU encoder installed";

    public static void Install(IAstcGpuEncoder? encoder)
    {
        _encoder = encoder;
        Status = encoder is null ? "no GPU encoder installed" : encoder.Name;
    }

    public static string InstalledName => _encoder?.Name ?? "none";

    /// <summary>
    /// True when a GPU attempt makes sense: the caller allows it, an encoder is installed and its
    /// last self-check passed. The check is deliberately vendor neutral - Adreno, Mali, Xclipse and
    /// desktop GPUs all go through the same GLES/OpenCL kernel, and a driver that cannot run it
    /// fails the self-check once and is then skipped for the rest of the process.
    /// </summary>
    public static bool ShouldTryGpu => Mode switch
    {
        AstcBackend.Cpu => false,
        AstcBackend.Gpu => _encoder is not null && _encoder.IsAvailable,
        _ => _encoder is not null && _encoder.IsAvailable,
    };

    /// <summary>
    /// Attempts the GPU path. Never throws: any failure means "use the CPU encoder".
    /// </summary>
    public static bool TryEncode(
        ReadOnlySpan<byte> rgba,
        int width,
        int height,
        int blockWidth,
        int blockHeight,
        AstcQuality quality,
        Span<byte> output)
    {
        if (!ShouldTryGpu || _encoder is null)
            return false;

        try
        {
            bool done = _encoder.TryEncode(rgba, width, height, blockWidth, blockHeight, quality, output);
            Status = done ? $"{_encoder.Name}: ok" : $"{_encoder.Name}: declined";
            return done;
        }
        catch (Exception ex)
        {
            Status = $"{_encoder.Name} failed ({ex.GetType().Name}: {ex.Message}); using CPU";
            return false;
        }
    }
}
