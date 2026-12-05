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
        ImageIo.BytesDecoder = DecodeBytes;
    }

    private static (byte[] Rgba, int Width, int Height) DecodeFile(string path)
    {
        using Bitmap? bitmap = BitmapFactory.DecodeFile(path, NoPremultiply);
        return Convert(bitmap, path);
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

            var rgba = new byte[width * height * 4];
            for (int i = 0; i < pixels.Length; i++)
            {
                int value = pixels[i];
                int o = i * 4;
                rgba[o] = (byte)((value >> 16) & 0xFF);
                rgba[o + 1] = (byte)((value >> 8) & 0xFF);
                rgba[o + 2] = (byte)(value & 0xFF);
                rgba[o + 3] = (byte)((value >> 24) & 0xFF);
            }

            return (rgba, width, height);
        }
        finally
        {
            if (dispose) bitmap.Dispose();
        }
    }
}
