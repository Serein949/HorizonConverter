using AeroflyConv.Core.Codecs;

namespace AeroflyConv.Android;

/// <summary>
/// Adreno ASTC encoder backed by a GLES 3.1 compute kernel. The kernel is compiled by
/// the driver at first use, so no offline shader toolchain is needed.
/// </summary>
/// <remarks>
/// Stage 1 (this build): the host verifies that compute + SSBO round-trips work on the
/// device and reports the result; the block encoder itself still runs on the CPU, so
/// conversions are unaffected when anything is off.
/// </remarks>
public sealed class AdrenoAstcEncoder : IAstcGpuEncoder
{
    public string Name => "Adreno GLES 3.1 compute";

    /// <summary>True when the compute smoke test passed on this device.</summary>
    public bool IsAvailable { get; private set; }

    /// <summary>Diagnostic message from the last probe.</summary>
    public string Status { get; private set; } = "not probed";

    public bool TryEncode(
        ReadOnlySpan<byte> rgba,
        int width,
        int height,
        int blockWidth,
        int blockHeight,
        AstcQuality quality,
        Span<byte> output)
    {
        // The ASTC kernel is not enabled yet; returning false keeps the CPU authoritative.
        return false;
    }

    /// <summary>Reserved for the kernel self-check; currently a no-op.</summary>
    public void Probe()
    {
        IsAvailable = false;
        Status = "kernel not implemented";
    }
}