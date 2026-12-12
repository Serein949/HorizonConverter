using AeroflyConv.Core.Codecs;
using ClBuffer = System.IntPtr;

namespace AeroflyConv.Gpu;

/// <summary>
/// Desktop ASTC encoder running the same single-partition / single-plane kernel the Android
/// build uses, but through an OpenCL device (NVIDIA/AMD/Intel all ship a runtime). OpenCL is
/// used instead of WGL because the GDI pixel-format path is unreliable on some machines, and
/// the kernel is compiled at runtime by the driver, so nothing extra has to be shipped.
/// </summary>
public sealed class OpenClAstcEncoder : IAstcGpuEncoder, IDisposable
{
    private const string KernelSource = @"__kernel void astc_encode(
    __global const uint* src,
    __global uint* dst,
    const int width,
    const int height,
    const int blocksX,
    const int bw,
    const int bh,
    const int gw,
    const int gh,
    const int wBits,
    const int epBits,
    const int mode,
    const int cem)
{
    int blockIndex = (int)get_global_id(0);
    int blocksY = (height + bh - 1) / bh;
    if (blockIndex >= blocksX * blocksY) return;

    int bx = blockIndex % blocksX;
    int by = blockIndex / blocksX;

    int r0 = 255, r1 = 0, g0 = 255, g1 = 0, b0 = 255, b1 = 0;
    for (int y = 0; y < bh; y++) {
        int py = min(by * bh + y, height - 1);
        for (int x = 0; x < bw; x++) {
            int px = min(bx * bw + x, width - 1);
            uint texel = src[py * width + px];
            int r = (int)(texel & 0xFFu);
            int g = (int)((texel >> 8) & 0xFFu);
            int b = (int)((texel >> 16) & 0xFFu);
            r0 = min(r0, r); r1 = max(r1, r);
            g0 = min(g0, g); g1 = max(g1, g);
            b0 = min(b0, b); b1 = max(b1, b);
        }
    }

    uint levels = (1u << (uint)epBits) - 1u;
    uint qr0 = ((uint)r0 * levels + 127u) / 255u;
    uint qr1 = ((uint)r1 * levels + 127u) / 255u;
    uint qg0 = ((uint)g0 * levels + 127u) / 255u;
    uint qg1 = ((uint)g1 * levels + 127u) / 255u;
    uint qb0 = ((uint)b0 * levels + 127u) / 255u;
    uint qb1 = ((uint)b1 * levels + 127u) / 255u;

    int er0 = (int)((qr0 * 255u + levels / 2u) / levels);
    int er1 = (int)((qr1 * 255u + levels / 2u) / levels);
    int eg0 = (int)((qg0 * 255u + levels / 2u) / levels);
    int eg1 = (int)((qg1 * 255u + levels / 2u) / levels);
    int eb0 = (int)((qb0 * 255u + levels / 2u) / levels);
    int eb1 = (int)((qb1 * 255u + levels / 2u) / levels);

    int wLevels = (1 << wBits) - 1;
    int baseIndex = blockIndex * 4;
    dst[baseIndex + 0] = 0u;
    dst[baseIndex + 1] = 0u;
    dst[baseIndex + 2] = 0u;
    dst[baseIndex + 3] = 0u;

    for (int y = 0; y < gh; y++) {
        int py = min(by * bh + y, height - 1);
        for (int x = 0; x < gw; x++) {
            int px = min(bx * bw + x, width - 1);
            uint texel = src[py * width + px];
            float r = (float)(texel & 0xFFu);
            float g = (float)((texel >> 8) & 0xFFu);
            float b = (float)((texel >> 16) & 0xFFu);

            float dr = (float)(er1 - er0), dg = (float)(eg1 - eg0), db = (float)(eb1 - eb0);
            float dd = dr * dr + dg * dg + db * db;
            float t = 0.0f;
            if (dd > 0.001f) {
                t = ((r - (float)er0) * dr + (g - (float)eg0) * dg + (b - (float)eb0) * db) / dd;
            }
            t = clamp(t, 0.0f, 1.0f);
            int q = (int)(t * (float)wLevels + 0.5f);

            int value = q;
            int reversed = 0;
            for (int i = 0; i < wBits; i++) {
                reversed = (reversed << 1) | (value & 1);
                value >>= 1;
            }

            int index = y * gw + x;
            int fieldStart = 128 - (index + 1) * wBits;
            for (int i = 0; i < wBits; i++) {
                int bit = fieldStart + i;
                if (((reversed >> i) & 1) != 0) {
                    dst[baseIndex + (bit >> 5)] |= 1u << (uint)(bit & 31);
                }
            }
        }
    }

    for (int i = 0; i < 11; i++) {
        if (((mode >> i) & 1) != 0) dst[baseIndex] |= 1u << (uint)i;
    }
    for (int i = 0; i < 4; i++) {
        if (((cem >> i) & 1) != 0) dst[baseIndex] |= 1u << (uint)(13 + i);
    }

    int position = 17;
    int values[6] = { (int)qr0, (int)qr1, (int)qg0, (int)qg1, (int)qb0, (int)qb1 };
    for (int channel = 0; channel < 6; channel++) {
        for (int i = 0; i < epBits; i++) {
            int bit = position++;
            if (((values[channel] >> i) & 1) != 0) {
                dst[baseIndex + (bit >> 5)] |= 1u << (uint)(bit & 31);
            }
        }
    }
}
";

    private readonly object _gate = new();
    private IntPtr _device;
    private IntPtr _context;
    private IntPtr _queue;
    private IntPtr _program;
    private IntPtr _kernel;
    private IntPtr _srcBuffer;
    private IntPtr _dstBuffer;
    private string _status = "not probed";
    private bool _broken;

    /// <summary>PSNR of the most recent self check, for diagnostics.</summary>
    public double LastPsnr { get; private set; }

    public string Name => "Desktop OpenCL compute";

    public bool IsAvailable => _kernel != IntPtr.Zero && !_broken;

    public string Status => _status;

    public void Probe()
    {
        try
        {
            if (!EnsureReady())
                return;

            const int side = 128;
            byte[] probe = new byte[side * side * 4];
            for (int y = 0; y < side; y++)
            {
                for (int x = 0; x < side; x++)
                {
                    int o = (y * side + x) * 4;
                    probe[o] = (byte)(x * 2);
                    probe[o + 1] = (byte)(y * 2);
                    probe[o + 2] = (byte)((x + y) & 0xFF);
                    probe[o + 3] = 255;
                }
            }

            byte[] blocks = new byte[((side + 5) / 6) * ((side + 5) / 6) * 16];
            var watch = System.Diagnostics.Stopwatch.StartNew();
            bool ok = TryEncode(probe, side, side, 6, 6, AstcQuality.Fast, blocks);
            watch.Stop();
            _status = ok ? $"GPU ready · {watch.ElapsedMilliseconds} ms (128x128) · {OpenCl.DeviceNameOf(_device)}" : _status;
            if (!ok)
                _broken = true;
        }
        catch (Exception ex)
        {
            _status = $"{ex.GetType().Name}: {ex.Message}";
            _broken = true;
        }
    }

    public bool TryEncode(
        ReadOnlySpan<byte> rgba,
        int width,
        int height,
        int blockWidth,
        int blockHeight,
        AstcQuality quality,
        Span<byte> output)
    {
        if (_broken || blockWidth is not (4 or 5 or 6) || blockHeight != blockWidth)
            return false;

        lock (_gate)
        {
            if (!EnsureReady())
                return false;

            try
            {
                int blocksX = (width + blockWidth - 1) / blockWidth;
                int blocksY = (height + blockHeight - 1) / blockHeight;
                int blockCount = blocksX * blocksY;
                if (blockCount <= 0)
                    return false;

                var table = AstcEncoder.ConfigTable(blockWidth, blockHeight, 3);
                if (table.Length == 0)
                    return false;

                var config = table[0];
                foreach (var candidate in table)
                {
                    if (candidate.Gw * candidate.Gh > config.Gw * config.Gh)
                        config = candidate;
                }

                byte[] packed = PackRgba(rgba);
                int blockBytes = blockCount * 16;

                if (OpenCl.Write(_queue, _srcBuffer, packed) != 0)
                {
                    _status = "write failed";
                    return false;
                }

                IntPtr kernel = _kernel;
                OpenCl.SetBufferArg(kernel, 0, _srcBuffer);
                OpenCl.SetBufferArg(kernel, 1, _dstBuffer);
                OpenCl.SetIntArg(kernel, 2, width);
                OpenCl.SetIntArg(kernel, 3, height);
                OpenCl.SetIntArg(kernel, 4, blocksX);
                OpenCl.SetIntArg(kernel, 5, blockWidth);
                OpenCl.SetIntArg(kernel, 6, blockHeight);
                OpenCl.SetIntArg(kernel, 7, config.Gw);
                OpenCl.SetIntArg(kernel, 8, config.Gh);
                OpenCl.SetIntArg(kernel, 9, config.WBits);
                OpenCl.SetIntArg(kernel, 10, config.EpBits);
                OpenCl.SetIntArg(kernel, 11, config.Mode);
                OpenCl.SetIntArg(kernel, 12, 8);

                if (OpenCl.Dispatch(_queue, kernel, blockCount) != 0)
                {
                    _status = "dispatch failed";
                    return false;
                }

                OpenCl.Finish(_queue);

                var raw = new byte[blockBytes];
                if (OpenCl.Read(_queue, _dstBuffer, raw) != 0)
                {
                    _status = "read failed";
                    return false;
                }

                if (!QualityOk(raw, width, height, blockWidth, blockHeight, rgba))
                {
                    _status = "self-check rejected the GPU blocks";
                    _broken = true;
                    return false;
                }

                raw.AsSpan(0, Math.Min(output.Length, raw.Length)).CopyTo(output);
                _status = "ok";
                return true;
            }
            catch (Exception ex)
            {
                _status = $"{ex.GetType().Name}: {ex.Message}";
                return false;
            }
        }
    }

    private static byte[] PackRgba(ReadOnlySpan<byte> rgba)
    {
        var packed = new byte[rgba.Length];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            packed[i] = rgba[i];
            packed[i + 1] = rgba[i + 1];
            packed[i + 2] = rgba[i + 2];
            packed[i + 3] = rgba[i + 3];
        }

        return packed;
    }

    private bool QualityOk(
        byte[] blocks, int width, int height, int blockWidth, int blockHeight, ReadOnlySpan<byte> source)
    {
        try
        {
            // Decoding every block on the CPU costs more than the GPU encode itself on large
            // images, so check a spread-out sample instead (8x8 blocks).
            int blocksX = (width + blockWidth - 1) / blockWidth;
            int blocksY = (height + blockHeight - 1) / blockHeight;
            int sampleX = Math.Min(8, blocksX);
            int sampleY = Math.Min(8, blocksY);
            // Edge blocks are padded, so sample only whole blocks.
            int spanX = Math.Max(1, Math.Min(blocksX, width / blockWidth));
            int spanY = Math.Max(1, Math.Min(blocksY, height / blockHeight));
            byte[] sampleBlocks = new byte[sampleX * sampleY * 16];
            for (int by = 0; by < sampleY; by++)
            {
                int srcBy = sampleY == 1 ? 0 : by * (spanY - 1) / (sampleY - 1);
                for (int bx = 0; bx < sampleX; bx++)
                {
                    int srcBx = sampleX == 1 ? 0 : bx * (spanX - 1) / (sampleX - 1);
                    int src = (srcBy * blocksX + srcBx) * 16;
                    if (src + 16 > blocks.Length)
                        return false;
                    Array.Copy(blocks, src, sampleBlocks, (by * sampleX + bx) * 16, 16);
                }
            }

            int sampleWidth = sampleX * blockWidth;
            int sampleHeight = sampleY * blockHeight;
            byte[] decoded = new byte[sampleWidth * sampleHeight * 4];
            AstcCodec.Decode(sampleBlocks, sampleWidth, sampleHeight, blockWidth, blockHeight, decoded);

            byte[] reference = new byte[decoded.Length];
            for (int by = 0; by < sampleY; by++)
            {
                int srcBy = sampleY == 1 ? 0 : by * (spanY - 1) / (sampleY - 1);
                for (int bx = 0; bx < sampleX; bx++)
                {
                    int srcBx = sampleX == 1 ? 0 : bx * (spanX - 1) / (sampleX - 1);
                    for (int row = 0; row < blockHeight; row++)
                    {
                        int sy = srcBy * blockHeight + row;
                        int dy = by * blockHeight + row;
                        for (int col = 0; col < blockWidth; col++)
                        {
                            int sx = srcBx * blockWidth + col;
                            int dx = bx * blockWidth + col;
                            int so = (sy * width + sx) * 4;
                            int dO = (dy * sampleWidth + dx) * 4;
                            if (so + 4 > source.Length)
                                return false;
                            reference[dO] = source[so];
                            reference[dO + 1] = source[so + 1];
                            reference[dO + 2] = source[so + 2];
                            reference[dO + 3] = source[so + 3];
                        }
                    }
                }
            }

            double sum = 0;
            int count = sampleWidth * sampleHeight;
            for (int i = 0; i < count; i++)
            {
                int o = i * 4;
                int dr = decoded[o] - reference[o];
                int dg = decoded[o + 1] - reference[o + 1];
                int db = decoded[o + 2] - reference[o + 2];
                sum += dr * dr + dg * dg + db * db;
            }

            double mse = sum / (count * 3.0);
            double psnr = 10 * Math.Log10(255.0 * 255.0 / mse);

            // A single-partition CEM8 kernel never matches the source exactly; anything above
            // 20 dB is normal, below 12 dB means the dispatch produced garbage.
            LastPsnr = psnr;
            return psnr >= 20.0;
        }
        catch
        {
            return false;
        }
    }

    private bool EnsureReady()
    {
        if (_kernel != IntPtr.Zero)
            return true;
        if (_broken)
            return false;

        try
        {
            if (!OpenCl.TryCreateContext(out _device, out string deviceName, out string reason))
            {
                _status = "OpenCL: " + reason;
                _broken = true;
                return false;
            }

            _context = OpenCl.CreateContext(_device, out int error);
            if (_context == IntPtr.Zero)
            {
                _status = $"clCreateContext failed ({error})";
                _broken = true;
                return false;
            }

            _queue = OpenCl.CreateQueue(_context, _device, out error);
            if (_queue == IntPtr.Zero)
            {
                _status = $"clCreateCommandQueue failed ({error})";
                _broken = true;
                return false;
            }

            _program = OpenCl.CreateProgram(_context, KernelSource, out error);
            if (_program == IntPtr.Zero)
            {
                _status = $"clCreateProgramWithSource failed ({error})";
                _broken = true;
                return false;
            }

            string log = OpenCl.Build(_program, _device, out error);
            if (error != 0)
            {
                _status = "kernel build failed: " + (log.Length > 400 ? log[..400] : log);
                _broken = true;
                return false;
            }

            _kernel = OpenCl.clCreateKernel(_program, "astc_encode", out error);
            if (_kernel == IntPtr.Zero)
            {
                _status = $"clCreateKernel failed ({error})";
                _broken = true;
                return false;
            }

            _srcBuffer = OpenCl.CreateBuffer(_context, 4096 * 4096 * 4, out error);
            _dstBuffer = OpenCl.CreateBuffer(_context, (4096 / 4) * (4096 / 4) * 16, out error);
            if (_srcBuffer == IntPtr.Zero || _dstBuffer == IntPtr.Zero)
            {
                _status = $"clCreateBuffer failed ({error})";
                _broken = true;
                return false;
            }

            _status = $"ready · {deviceName}";
            return true;
        }
        catch (DllNotFoundException)
        {
            _status = "OpenCL runtime not installed";
            _broken = true;
            return false;
        }
        catch (Exception ex)
        {
            _status = $"{ex.GetType().Name}: {ex.Message}";
            _broken = true;
            return false;
        }
    }

    public void Dispose()
    {
        _broken = true;
        _kernel = IntPtr.Zero;
        _program = IntPtr.Zero;
        _srcBuffer = IntPtr.Zero;
        _dstBuffer = IntPtr.Zero;
        _queue = IntPtr.Zero;
        _context = IntPtr.Zero;
        _device = IntPtr.Zero;
    }
}
