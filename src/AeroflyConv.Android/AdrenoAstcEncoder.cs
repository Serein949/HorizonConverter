using AeroflyConv.Core.Codecs;

namespace AeroflyConv.Android;

/// <summary>
/// Adreno ASTC encoder running as a GLES 3.1 compute kernel. The kernel is compiled by
/// the driver at first use (no offline shader toolchain needed), encodes every block in
/// parallel and hands the blocks back through an SSBO.
/// </summary>
/// <remarks>
/// Status: scaffolding only. <see cref="TryEncode"/> currently declines so the managed
/// encoder stays authoritative; the kernel lands in the next step, together with the
/// self-check that compares a small GPU-encoded strip against the CPU output.
/// </remarks>
public sealed class AdrenoAstcEncoder : IAstcGpuEncoder
{
    public string Name => "Adreno GLES 3.1 compute";

    /// <summary>Set once the kernel has been compiled and its self-check passed.</summary>
    public bool IsAvailable { get; private set; }

    public bool TryEncode(
        ReadOnlySpan<byte> rgba,
        int width,
        int height,
        int blockWidth,
        int blockHeight,
        AstcQuality quality,
        Span<byte> output)
    {
        // Not wired up yet -- returning false makes the core fall back to the CPU encoder.
        return false;
    }

    /// <summary>Runs the kernel self-check; safe to call on any build.</summary>
    public void Probe()
    {
        IsAvailable = false;
    }
}
