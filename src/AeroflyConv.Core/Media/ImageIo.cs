namespace AeroflyConv.Core.Media;

/// <summary>
/// Image input. Decoding itself is supplied by the host platform (Windows uses GDI+,
/// Android uses BitmapFactory) so the converter core carries no third-party image codec.
/// </summary>
public static class ImageIo
{
    /// <summary>Extensions the converter accepts; the platform decoder decides what it can read.</summary>
    public static readonly string[] SupportedExtensions =
    [
        ".png", ".jpg", ".jpeg", ".bmp", ".gif",
    ];

    /// <summary>
    /// Decodes an image file. The host registers <see cref="Decoder"/> once at startup
    /// (see the CLI / GUI / Android entry points).
    /// </summary>
    public static Func<string, (byte[] Rgba, int Width, int Height)>? Decoder;

    /// <summary>Optional decoder for images that only exist in memory (glTF embedded textures).
    /// The host registers it together with <see cref="Decoder"/>.</summary>
    public static Func<byte[], (byte[] Rgba, int Width, int Height)>? BytesDecoder;

    /// <summary>
    /// Optional decoder that can honour a "decode no larger than this" hint, which lets a phone
    /// decode a 4K photo straight at 2K instead of materialising the full bitmap. Hosts that
    /// cannot sub-sample leave it null and the plain decoder is used.
    /// </summary>
    public static Func<string, int, (byte[] Rgba, int Width, int Height)>? DecoderWithTarget;

    /// <summary>
    /// Decode PNG through <see cref="PngReader"/> instead of the host decoder. GDI+ and a GPU
    /// compute backend cannot safely share a process on some Windows machines, and the managed
    /// path is also faster for the common 8-bit images.
    /// </summary>
    public static bool PreferManagedPng { get; set; }

    public static (byte[] Rgba, int Width, int Height) LoadRgba(string path, int targetSize = 0)
    {
        Func<string, (byte[] Rgba, int Width, int Height)>? decoder = Decoder;
        if (decoder is null)
            throw new AeroflyFormatException("no image decoder registered (host did not call ImageIo.Decoder)");

        if (PreferManagedPng && targetSize < 32 &&
            path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                if (PngReader.TryDecode(bytes, out byte[] managed, out int managedWidth, out int managedHeight))
                    return (managed, managedWidth, managedHeight);
            }
            catch (IOException)
            {
                // fall through to the platform decoder
            }
        }

        try
        {
            (byte[] rgba, int width, int height) = targetSize >= 32 && DecoderWithTarget is { } targeted
                ? targeted(path, targetSize)
                : decoder(path);
            if (width <= 0 || height <= 0 || rgba.Length < width * height * 4)
                throw new AeroflyFormatException($"decoder returned an empty image for {Path.GetFileName(path)}");
            return (rgba, width, height);
        }
        catch (AeroflyFormatException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new AeroflyFormatException(
                $"cannot read image {Path.GetFileName(path)}: {ex.Message}", ex);
        }
    }

    /// <summary>Decodes an image that only exists in memory (glTF embedded texture).</summary>
    public static (byte[] Rgba, int Width, int Height) LoadRgbaBytes(byte[] data, string name)
    {
        Func<byte[], (byte[] Rgba, int Width, int Height)>? decoder = BytesDecoder;
        if (decoder is null)
            throw new AeroflyFormatException("no in-memory image decoder registered (host did not call ImageIo.BytesDecoder)");

        if (PreferManagedPng && PngReader.TryDecode(data, out byte[] managed, out int managedWidth, out int managedHeight))
            return (managed, managedWidth, managedHeight);

        try
        {
            (byte[] rgba, int width, int height) = decoder(data);
            if (width <= 0 || height <= 0 || rgba.Length < width * height * 4)
                throw new AeroflyFormatException($"decoder returned an empty image for {name}");
            return (rgba, width, height);
        }
        catch (AeroflyFormatException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new AeroflyFormatException($"cannot read embedded image {name}: {ex.Message}", ex);
        }
    }

    public static bool HasUsefulAlpha(ReadOnlySpan<byte> rgba)    {
        for (int i = 3; i < rgba.Length; i += 4)
            if (rgba[i] < 255) return true;
        return false;
    }

    /// <summary>Writes a PNG; opaque formats are written as 24-bit RGB like the reference tool.</summary>
    public static void SavePng(string path, ReadOnlySpan<byte> rgba, int width, int height, bool withAlpha,
        PngQuality quality = PngQuality.Fast) =>
        PngWriter.Write(path, rgba, width, height, withAlpha, quality);
}
