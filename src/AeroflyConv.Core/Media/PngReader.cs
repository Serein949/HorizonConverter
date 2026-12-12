using System.IO.Compression;

namespace AeroflyConv.Core.Media;

/// <summary>
/// Minimal managed PNG decoder. Used on machines where the graphics driver and GDI+
/// cannot share a process with a GPU compute backend, and to keep image decoding out of
/// the host's platform layer for the common 8-bit case.
/// Supports: 8-bit greyscale, RGB, palette, greyscale+alpha and RGBA, non-interlaced.
/// Returns false for anything else so the caller can fall back to the platform decoder.
/// </summary>
public static class PngReader
{
    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static bool TryDecode(byte[] data, out byte[] rgba, out int width, out int height)
    {
        rgba = [];
        width = 0;
        height = 0;

        if (data.Length < 8 || !data.AsSpan(0, 8).SequenceEqual(Signature))
            return false;

        int offset = 8;
        byte bitDepth = 0, colorType = 0, interlace = 0;
        byte[]? palette = null;
        byte[]? transparency = null;
        using var idat = new MemoryStream();

        while (offset + 8 <= data.Length)
        {
            int length = ReadBigEndianInt32(data, offset);
            if (length < 0 || offset + 12 + length > data.Length)
                return false;

            string type = System.Text.Encoding.ASCII.GetString(data, offset + 4, 4);
            int payload = offset + 8;

            switch (type)
            {
                case "IHDR":
                    if (length < 13)
                        return false;
                    width = ReadBigEndianInt32(data, payload);
                    height = ReadBigEndianInt32(data, payload + 4);
                    bitDepth = data[payload + 8];
                    colorType = data[payload + 9];
                    interlace = data[payload + 12];
                    if (width <= 0 || height <= 0 || width > 16384 || height > 16384)
                        return false;
                    break;

                case "PLTE":
                    palette = data.AsSpan(payload, length).ToArray();
                    break;

                case "tRNS":
                    transparency = data.AsSpan(payload, length).ToArray();
                    break;

                case "IDAT":
                    idat.Write(data, payload, length);
                    break;

                case "IEND":
                    offset = data.Length;
                    continue;
            }

            offset += 12 + length;
        }

        if (width == 0 || height == 0 || bitDepth != 8 || interlace != 0)
            return false;

        int channels = colorType switch
        {
            0 => 1,
            2 => 3,
            3 => 1,
            4 => 2,
            6 => 4,
            _ => 0,
        };
        if (channels == 0)
            return false;
        if (colorType == 3 && palette is null)
            return false;

        int stride = width * channels;
        byte[] raw = new byte[(stride + 1) * height];
        try
        {
            idat.Position = 0;
            using var zlib = new ZLibStream(idat, CompressionMode.Decompress, leaveOpen: true);
            int read = 0;
            while (read < raw.Length)
            {
                int n = zlib.Read(raw, read, raw.Length - read);
                if (n <= 0)
                    return false;
                read += n;
            }
        }
        catch (InvalidDataException)
        {
            return false;
        }

        byte[] pixels = new byte[stride * height];
        int prior = 0;
        for (int y = 0; y < height; y++)
        {
            int filter = raw[y * (stride + 1)];
            int src = y * (stride + 1) + 1;
            int dst = y * stride;
            int prev = dst - stride;
            for (int x = 0; x < stride; x++)
            {
                int value = raw[src + x];
                int left = x >= channels ? pixels[dst + x - channels] : 0;
                int up = y > 0 ? pixels[prev + x] : 0;
                int upLeft = y > 0 && x >= channels ? pixels[prev + x - channels] : 0;
                value = filter switch
                {
                    0 => value,
                    1 => value + left,
                    2 => value + up,
                    3 => value + ((left + up) >> 1),
                    4 => value + Paeth(left, up, upLeft),
                    _ => -1,
                };
                if (value < 0)
                    return false;
                pixels[dst + x] = (byte)value;
            }
            prior = dst;
        }

        rgba = new byte[width * height * 4];
        int o = 0;
        for (int i = 0; i < width * height; i++)
        {
            int p = i * channels;
            switch (colorType)
            {
                case 0:
                    rgba[o++] = pixels[p];
                    rgba[o++] = pixels[p];
                    rgba[o++] = pixels[p];
                    rgba[o++] = 255;
                    break;
                case 2:
                    rgba[o++] = pixels[p];
                    rgba[o++] = pixels[p + 1];
                    rgba[o++] = pixels[p + 2];
                    rgba[o++] = 255;
                    break;
                case 3:
                {
                    int index = pixels[p] * 3;
                    if (index + 2 >= palette!.Length)
                        return false;
                    rgba[o++] = palette[index];
                    rgba[o++] = palette[index + 1];
                    rgba[o++] = palette[index + 2];
                    byte alpha = transparency is not null && pixels[p] < transparency.Length
                        ? transparency[pixels[p]]
                        : (byte)255;
                    rgba[o++] = alpha;
                    break;
                }
                case 4:
                    rgba[o++] = pixels[p];
                    rgba[o++] = pixels[p];
                    rgba[o++] = pixels[p];
                    rgba[o++] = pixels[p + 1];
                    break;
                default:
                    rgba[o++] = pixels[p];
                    rgba[o++] = pixels[p + 1];
                    rgba[o++] = pixels[p + 2];
                    rgba[o++] = pixels[p + 3];
                    break;
            }
        }

        return true;
    }

    private static int Paeth(int left, int up, int upLeft)
    {
        int estimate = left + up - upLeft;
        int dl = Math.Abs(estimate - left);
        int du = Math.Abs(estimate - up);
        int dul = Math.Abs(estimate - upLeft);
        if (dl <= du && dl <= dul)
            return left;
        return du <= dul ? up : upLeft;
    }

    private static int ReadBigEndianInt32(byte[] data, int offset) =>
        (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
}
