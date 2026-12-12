using System.Runtime.InteropServices;
using AeroflyConv.Core;
using AeroflyConv.Core.Media;
using Bitmap = global::Android.Graphics.Bitmap;
using BitmapFactory = global::Android.Graphics.BitmapFactory;

namespace AeroflyConv.Android;

/// <summary>
/// Registers the platform image decoder with <see cref="ImageIo"/>.
///
/// The core assembly ships no image codec of its own (ImageSharp was removed in 1.0 so the
/// build carries no third-party licence), so every host has to install one. The desktop
/// build uses GDI+; Android uses <c>BitmapFactory</c>, which is part of the platform.
/// </summary>
public static class AndroidImageDecoder
{
    public static void Install()
    {
        ImageIo.Decoder = DecodeFile;
        ImageIo.DecoderWithTarget = DecodeFileWithTarget;
        ImageIo.BytesDecoder = DecodeBytes;
    }

    private static (byte[] Rgba, int Width, int Height) DecodeFile(string path)
    {
        using Bitmap? bitmap = BitmapFactory.DecodeFile(path, NoPremultiply);
        return Convert(bitmap, path);
    }

    /// <summary>
    /// Decodes straight at (roughly) the size the conversion needs. A phone asked to turn a 4096²
    /// screenshot into a 2048² texture otherwise allocates a 67 MB bitmap and then throws three
    /// quarters of it away; sub-sampling in the platform decoder is several times faster and keeps
    /// the large-allocation pressure off the GC.
    /// </summary>
    private static (byte[] Rgba, int Width, int Height) DecodeFileWithTarget(string path, int targetSize)
    {
        int sample = SampleSizeFor(path, targetSize);
        if (sample <= 1)
            return DecodeFile(path);

        var options = NoPremultiply;
        options.InSampleSize = sample;
        using Bitmap? bitmap = BitmapFactory.DecodeFile(path, options);
        return Convert(bitmap, path);
    }

    private static int SampleSizeFor(string path, int targetSize)
    {
        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeFile(path, bounds);

        int width = bounds.OutWidth;
        int height = bounds.OutHeight;
        if (width <= 0 || height <= 0)
            return 1;

        int smallest = Math.Min(width, height);
        int sample = 1;
        while (smallest / (sample * 2) >= targetSize)
            sample *= 2;

        return sample;
    }

    private static (byte[] Rgba, int Width, int Height) DecodeBytes(byte[] data)
    {
        using Bitmap? bitmap = BitmapFactory.DecodeByteArray(data, 0, data.Length, NoPremultiply);
        return Convert(bitmap, "embedded image");
    }

    // Premultiplied pixels would darken every semi-transparent texel once we un-premultiply
    // nothing, so ask the decoder for straight alpha.
    private static BitmapFactory.Options NoPremultiply => new() { InPremultiplied = false };

    private static (byte[] Rgba, int Width, int Height) Convert(Bitmap? decoded, string name)
    {
        if (decoded is null)
            throw new AeroflyFormatException($"'{name}' is not an image this device can decode");

        // BitmapFactory may hand back 565/4444 or a hardware bitmap; copy into ARGB_8888 so
        // GetPixels returns full 8-bit channels.
        Bitmap bitmap = decoded;
        bool dispose = false;
        if (bitmap.GetConfig() != Bitmap.Config.Argb8888)
        {
            Bitmap? copy = bitmap.Copy(Bitmap.Config.Argb8888, false);
            if (copy is null)
                throw new AeroflyFormatException($"'{name}' could not be converted to 8-bit RGBA");
            bitmap = copy;
            dispose = true;
        }

        try
        {
            int width = bitmap.Width;
            int height = bitmap.Height;
            if (width <= 0 || height <= 0)
                throw new AeroflyFormatException($"'{name}' has no pixels");

            var pixels = new int[width * height];
            bitmap.GetPixels(pixels, 0, width, 0, 0, width, height);

            // ARGB (0xAARRGGBB) -> RGBA (0xAABBGGRR) with one masked word per pixel instead of
            // four byte stores: on a 2048² livery that is ~170 ms saved per texture.
            var rgba = new byte[width * height * 4];
            Span<uint> words = MemoryMarshal.Cast<byte, uint>(rgba.AsSpan());
            for (int i = 0; i < pixels.Length; i++)
            {
                uint value = (uint)pixels[i];
                words[i] = (value & 0xFF00FF00u) | ((value & 0x00FF0000u) >> 16) | ((value & 0x000000FFu) << 16);
            }

            return (rgba, width, height);
        }
        finally
        {
            if (dispose) bitmap.Dispose();
        }
    }
}
