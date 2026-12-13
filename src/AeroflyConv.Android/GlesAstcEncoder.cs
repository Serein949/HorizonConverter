using AeroflyConv.Core.Codecs;

namespace AeroflyConv.Android;

/// <summary>
/// GLES 3.1 compute ASTC encoder (Adreno, Mali, Xclipse, ...): one invocation per block,
/// single partition, single plane, CEM 8 (RGB). Nothing in the kernel is vendor specific;
/// the GPU output is decoded again with our own decoder before it is accepted, so a driver
/// that mis-compiles the kernel or misses a feature falls back to the CPU automatically.
/// </summary>
public sealed class GlesAstcEncoder : IAstcGpuEncoder
{
    private const string KernelSource = @"#version 310 es
precision highp float;
precision highp int;

layout(local_size_x = 64) in;
layout(std430, binding = 0) readonly buffer Src { uint src[]; };
layout(std430, binding = 1) buffer Dst { uint dst[]; };

uniform int uWidth, uHeight, uBlocksX, uBw, uBh, uGw, uGh;
uniform int uWBits, uEpBits, uMode, uCem;

void setBits(int base, int pos, uint value, int count) {
    for (int i = 0; i < count; i++) {
        int bit = pos + i;
        if (((value >> uint(i)) & 1u) != 0u) {
            dst[base + (bit >> 5)] |= 1u << uint(bit & 31);
        }
    }
}

uint reverseBits(uint value, int bits) {
    uint result = 0u;
    for (int i = 0; i < bits; i++) {
        result = (result << 1) | (value & 1u);
        value >>= 1;
    }
    return result;
}

uint expandEp(uint p, int bits) {
    uint levels = (1u << uint(bits)) - 1u;
    return (p * 255u + levels / 2u) / levels;
}

uint pickEp(uint v, int bits) {
    uint levels = (1u << uint(bits)) - 1u;
    return (v * levels + 127u) / 255u;
}

void main() {
    uint blockIndex = gl_GlobalInvocationID.x;
    int blocksY = (uHeight + uBh - 1) / uBh;
    if (int(blockIndex) >= uBlocksX * blocksY) return;

    int bx = int(blockIndex) % uBlocksX;
    int by = int(blockIndex) / uBlocksX;

    int r0 = 255, r1 = 0, g0 = 255, g1 = 0, b0 = 255, b1 = 0;
    for (int y = 0; y < uBh; y++) {
        int py = min(by * uBh + y, uHeight - 1);
        for (int x = 0; x < uBw; x++) {
            int px = min(bx * uBw + x, uWidth - 1);
            uint texel = src[py * uWidth + px];
            int r = int(texel & 0xFFu);
            int g = int((texel >> 8) & 0xFFu);
            int b = int((texel >> 16) & 0xFFu);
            r0 = min(r0, r); r1 = max(r1, r);
            g0 = min(g0, g); g1 = max(g1, g);
            b0 = min(b0, b); b1 = max(b1, b);
        }
    }

    uint qr0 = pickEp(uint(r0), uEpBits);
    uint qr1 = pickEp(uint(r1), uEpBits);
    uint qg0 = pickEp(uint(g0), uEpBits);
    uint qg1 = pickEp(uint(g1), uEpBits);
    uint qb0 = pickEp(uint(b0), uEpBits);
    uint qb1 = pickEp(uint(b1), uEpBits);

    int er0 = int(expandEp(qr0, uEpBits));
    int er1 = int(expandEp(qr1, uEpBits));
    int eg0 = int(expandEp(qg0, uEpBits));
    int eg1 = int(expandEp(qg1, uEpBits));
    int eb0 = int(expandEp(qb0, uEpBits));
    int eb1 = int(expandEp(qb1, uEpBits));

    int levels = (1 << uWBits) - 1;
    int base = int(blockIndex) * 4;

    for (int y = 0; y < uGh; y++) {
        int py = min(by * uBh + y, uHeight - 1);
        for (int x = 0; x < uGw; x++) {
            int px = min(bx * uBw + x, uWidth - 1);
            uint texel = src[py * uWidth + px];
            float r = float(texel & 0xFFu);
            float g = float((texel >> 8) & 0xFFu);
            float b = float((texel >> 16) & 0xFFu);

            float dr = float(er1 - er0), dg = float(eg1 - eg0), db = float(eb1 - eb0);
            float dd = dr * dr + dg * dg + db * db;
            float t = 0.0;
            if (dd > 0.001) {
                t = ((r - float(er0)) * dr + (g - float(eg0)) * dg + (b - float(eb0)) * db) / dd;
            }
            t = clamp(t, 0.0, 1.0);
            int q = int(t * float(levels) + 0.5);
            int index = y * uGw + x;
            int fieldStart = 128 - (index + 1) * uWBits;
            setBits(base, fieldStart, reverseBits(uint(q), uWBits), uWBits);
        }
    }

    setBits(base, 0, uint(uMode), 11);
    setBits(base, 13, uint(uCem), 4);
    setBits(base, 17 + 0 * uEpBits, qr0, uEpBits);
    setBits(base, 17 + 1 * uEpBits, qr1, uEpBits);
    setBits(base, 17 + 2 * uEpBits, qg0, uEpBits);
    setBits(base, 17 + 3 * uEpBits, qg1, uEpBits);
    setBits(base, 17 + 4 * uEpBits, qb0, uEpBits);
    setBits(base, 17 + 5 * uEpBits, qb1, uEpBits);
}
";

    private GlesCompute? _compute;
    private string _status = "not probed";
    private bool _kernelBroken;

    public string Name => string.IsNullOrEmpty(GpuEnvironment.GpuName)
        ? "GLES 3.1 compute"
        : GpuEnvironment.GpuName + " · GLES 3.1 compute";

    public bool IsAvailable => _compute is not null && !_kernelBroken;

    public string Status => _status;

    public bool TryEncode(
        ReadOnlySpan<byte> rgba,
        int width,
        int height,
        int blockWidth,
        int blockHeight,
        AstcQuality quality,
        Span<byte> output)
    {
        if (_kernelBroken)
            return false;
        if (blockWidth is not (4 or 5 or 6) || blockHeight != blockWidth)
            return false;

        try
        {
            if (_compute is null)
            {
                _compute = GlesCompute.TryCreate(KernelSource, out string createReason, out string renderer);
                if (!string.IsNullOrEmpty(renderer))
                {
                    // The driver is the only reliable source of the GPU name: sysfs covers Adreno and
                    // some Mali kernels, GL_RENDERER covers everything else (Xclipse, PowerVR, ...).
                    GpuEnvironment.GpuName = renderer;
                    GpuEnvironment.Platform ??= "android";
                }

                if (_compute is null)
                {
                    _status = "GPU unavailable: " + createReason;
                    _kernelBroken = true;
                    return false;
                }
            }

            var table = AstcEncoder.ConfigTable(blockWidth, blockHeight, 3);
            if (table.Length == 0)
                return false;

            var config = table[0];
            foreach (var candidate in table)
            {
                if (candidate.Gw * candidate.Gh > config.Gw * config.Gh)
                    config = candidate;
            }

            byte[] source = new byte[width * height * 4];
            rgba.CopyTo(source);

            if (!_compute.Run(
                    source, width, height, blockWidth, blockHeight,
                    config.Mode, config.Gw, config.Gh, config.WBits, config.EpBits, config.EpCount, 8,
                    out uint[] blocks,
                    out string runError))
            {
                _status = "dispatch failed: " + runError;
                return false;
            }

            byte[] bytes = new byte[blocks.Length * 4];
            Buffer.BlockCopy(blocks, 0, bytes, 0, bytes.Length);

            if (!QualityOk(bytes, width, height, blockWidth, blockHeight, rgba))
            {
                _status = "self-check rejected the GPU blocks";
                _kernelBroken = true;
                return false;
            }

            bytes.AsSpan(0, Math.Min(output.Length, bytes.Length)).CopyTo(output);
            _status = "ok";
            return true;
        }
        catch (Exception ex)
        {
            _status = $"{ex.GetType().Name}: {ex.Message}";
            return false;
        }
    }

    /// <summary>
    /// Decodes the GPU blocks with our own decoder and compares against the source; a
    /// driver that produced garbage never reaches the file.
    /// </summary>
    private static bool QualityOk(
        byte[] blocks, int width, int height, int blockWidth, int blockHeight, ReadOnlySpan<byte> source)
    {
        try
        {
            byte[] decoded = new byte[width * height * 4];
            AstcCodec.Decode(blocks, width, height, blockWidth, blockHeight, decoded);

            double sum = 0;
            int count = width * height;
            for (int i = 0; i < count; i++)
            {
                int o = i * 4;
                int dr = decoded[o] - source[o];
                int dg = decoded[o + 1] - source[o + 1];
                int db = decoded[o + 2] - source[o + 2];
                sum += dr * dr + dg * dg + db * db;
            }

            double mse = sum / (count * 3.0);
            if (mse <= 0.0001)
                return true;

            return 10 * Math.Log10(255.0 * 255.0 / mse) >= 30.0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>True when the kernel was created and produced an acceptable probe result.</summary>
    public bool KernelReady => _compute is not null && !_kernelBroken;


    /// <summary>Compiles the kernel ahead of the first conversion.</summary>
    public void Probe()
    {
        if (!GpuEnvironment.IsAdreno)
        {
            _status = "not an Adreno device";
            return;
        }

        try
        {
            string createReason = "not attempted";
            if (_compute is null)
                _compute = GlesCompute.TryCreate(KernelSource, out createReason);
            if (_compute is null)
            {
                _status = "GPU unavailable: " + createReason;
                _kernelBroken = true;
                return;
            }

            // Short self test: encode a 128x128 gradient, decode it again and compare.
            const int side = 128;
            byte[] probe = new byte[side * side * 4];
            for (int y = 0; y < side; y++)
            {
                for (int x = 0; x < side; x++)
                {
                    int o = (y * side + x) * 4;
                    probe[o] = (byte)(x * 2);
                    probe[o + 1] = (byte)(y * 2);
                    probe[o + 2] = (byte)((x + y) * 1);
                    probe[o + 3] = 255;
                }
            }

            var watch = System.Diagnostics.Stopwatch.StartNew();
            byte[] probeBlocks = new byte[((side + 5) / 6) * ((side + 5) / 6) * 16];
            bool encoded = TryEncode(probe, side, side, 6, 6, AstcQuality.Fast, probeBlocks);
            watch.Stop();
            _status = encoded
                ? $"GPU ready · {watch.ElapsedMilliseconds} ms (128x128)"
                : "GPU unavailable: " + _status;
            if (!encoded)
                _kernelBroken = true;
        }
        catch (Exception ex)
        {
            _status = $"{ex.GetType().Name}: {ex.Message}";
            _compute = null;
            _kernelBroken = true;
        }
    }
}
