using System.Diagnostics;
using AeroflyConv.Core.Codecs;
using AeroflyConv.Core.Media;
using AeroflyConv.Core.Tm;

namespace LzhamBench;

/// <summary>
/// Times the LZHAM encoder on payloads shaped like the ones the converter produces (encoded texture
/// blocks), so a compressor change can be judged on time, ratio and decodability at once.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        string? image = null;
        int size = 4096;
        string format = "dxt5";

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--image": image = args[++i]; break;
                case "--size": size = int.Parse(args[++i]); break;
                case "--format": format = args[++i]; break;
                default: Console.Error.WriteLine($"unknown argument: {args[i]}"); return 2;
            }
        }

        byte[] rgba;
        if (image is null)
        {
            rgba = Synthetic(size);
            Console.WriteLine($"payload: synthetic {size}x{size}");
        }
        else
        {
            if (!File.Exists(image))
            {
                Console.Error.WriteLine($"missing image: {image}");
                return 2;
            }

            (rgba, _, _) = ImageIo.LoadRgba(image, size);
            Console.WriteLine($"payload: {Path.GetFileName(image)} @ {size}");
        }

        byte[] payload = Encode(rgba, size, format);
        Console.WriteLine($"payload bytes: {payload.Length:N0} ({format}, {size}x{size})");

        foreach (int level in new[] { 0, 1, 2 })
        {
            var watch = Stopwatch.StartNew();
            byte[] packed = TmCompress.Compress(payload, level);
            watch.Stop();

            byte[] back = TmCompress.Inflate(packed);
            bool ok = back.AsSpan().SequenceEqual(payload);
            double ratio = (double)payload.Length / Math.Max(1, packed.Length);
            double mbps = payload.Length / 1048576.0 / Math.Max(0.001, watch.Elapsed.TotalSeconds);

            Console.WriteLine(
                $"level {level}: {watch.ElapsedMilliseconds,6} ms · {packed.Length,10:N0} B · {ratio,5:F2}x · {mbps,5:F2} MB/s · decode {(ok ? "ok" : "MISMATCH")}");
        }

        return 0;
    }

    private static byte[] Synthetic(int size)
    {
        var rgba = new byte[size * size * 4];
        var random = new Random(1234);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int i = (y * size + x) * 4;
                // Smooth gradient + plates, roughly like a livery sheet.
                rgba[i] = (byte)(x * 255 / Math.Max(1, size - 1));
                rgba[i + 1] = (byte)(y * 255 / Math.Max(1, size - 1));
                rgba[i + 2] = (byte)(((x / 64) + (y / 64)) % 2 == 0 ? 40 : 200);
                rgba[i + 3] = (byte)(random.Next(8) == 0 ? 0 : 255);
            }
        }

        return rgba;
    }

    private static byte[] Encode(byte[] rgba, int size, string format)
    {
        var dest = format switch
        {
            "dxt1" => new byte[(size / 4) * (size / 4) * 8],
            "dxt5" => new byte[(size / 4) * (size / 4) * 16],
            "etc2" => new byte[(size / 4) * (size / 4) * 8],
            "astc6x6" => new byte[((size + 5) / 6) * ((size + 5) / 6) * 16],
            _ => throw new ArgumentException($"unknown format: {format}"),
        };

        switch (format)
        {
            case "dxt1": BcCodec.EncodeBc1(rgba, size, size, dest); break;
            case "dxt5": BcCodec.EncodeBc3(rgba, size, size, dest); break;
            case "etc2": EtcCodec.EncodeEtc2Rgb(rgba, size, size, dest); break;
            case "astc6x6": AstcEncoder.Encode(rgba, size, size, 6, 6, dest, AstcQuality.Fast); break;
        }

        return dest;
    }
}
