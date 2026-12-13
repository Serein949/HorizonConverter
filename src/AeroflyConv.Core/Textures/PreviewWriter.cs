using System.Buffers.Binary;
using System.Text;
using AeroflyConv.Core.Codecs;
using AeroflyConv.Core.Tm;

namespace AeroflyConv.Core.Textures;

/// <summary>
/// Writes the <c>preview.ttx</c> / <c>preview_small.ttx</c> pair the Aircraft Converter renders and
/// then packs: a TM container holding a tmcompress(LZHAM) block, whose inner tree carries a
/// <c>type_rgba_s3tc_dxt5</c> texture with a full mip chain. Layout was reverse-engineered field by
/// field from <c>aircraft\a319\preview.ttx</c>.
/// </summary>
public static class PreviewWriter
{
    private static ReadOnlySpan<byte> Magic => new byte[]
    {
        0xb5, 0xfe, 0x24, 0xc7, 0xb7, 0x3c, 0xeb, 0xb7,
        0xc3, 0xe3, 0x86, 0xcb, 0x20, 0x6d, 0x5f, 0xec,
    };

    private const ulong RootType = 0xB7EB3CB7C724FEB5;
    private const ulong RootField = 0x26D45B846B0825CE;
    private const ulong InnerType = 0x7CC1FCF9ACE997A6;
    private const ulong StrType = 0xBDD1AC684B2DDB9D;
    private const ulong U32Type = 0xC34634723ED123A2;
    private const ulong BlobType = 0x020202020256769E;
    private const ulong SizeType = 0xF382702AD28E62BC;
    private const ulong CrcType = 0xC23E709884AF8C9E;

    private const ulong FieldUncompressed = 0xE014B2EA6EFA52CE;
    private const ulong FieldCompressed = 0xA08F53B2AC520083;
    private const ulong FieldCrcUncompressed = 0x7C0D820A3F615AE8;
    private const ulong FieldCrcCompressed = 0x9CE2EFAB6AE05F19;
    private const ulong FieldOuterBlob = 0x34F2F18984D8B79C;
    private const ulong FieldTypeString = 0xBB7A9EEFAAD76077;
    private const ulong FieldTarget = 0xEF50F7AB38ED4338;
    private const ulong FieldWidth = 0x66B5101A41B02F8D;
    private const ulong FieldHeight = 0x0B3C75D6C01DEFC6;
    private const ulong FieldOne = 0xF22B9D832F766F9E;
    private const ulong FieldMips = 0xF950FDE67211AF51;
    private const ulong FieldInnerBlob = 0x3D7C2357A576C67F;

    /// <summary>Square side sizes the converter writes: one preview and one thumbnail.</summary>
    public const int PreviewSize = 2048;
    public const int SmallSize = 256;

    /// <summary>Builds a square preview (contain fit, transparent background) of the requested size.</summary>
    public static byte[] FromImage(byte[] rgba, int width, int height, int size = PreviewSize)
    {
        byte[] square = FitSquare(rgba, width, height, size);
        return Build(square, size, size);
    }

    /// <summary>Encodes an RGBA image into the preview TTX container.</summary>
    public static byte[] Build(byte[] rgba, int width, int height)
    {
        List<byte[]> levels = new();
        int mips = 0;
        foreach ((byte[] level, int lw, int lh) in MipChain.Levels(rgba, width, height))
        {
            byte[] padded = MipChain.PadToMultiple(level, lw, lh, 4, out int pw, out int ph);
            byte[] blocks = new byte[(pw / 4) * (ph / 4) * 16];
            BcCodec.EncodeBc3(padded, pw, ph, blocks);
            levels.Add(blocks);
            mips++;
        }

        int payloadLength = levels.Sum(x => x.Length);
        byte[] payload = new byte[payloadLength];
        int offset = 0;
        foreach (byte[] level in levels)
        {
            level.CopyTo(payload, offset);
            offset += level.Length;
        }

        byte[] inner = BuildInner(width, height, mips, payload);
        byte[] block = TmCompress.Compress(inner, 1);
        byte[] outerBody = Concat(
            U64Node(SizeType, FieldUncompressed, (ulong)inner.Length),
            U64Node(SizeType, FieldCompressed, (ulong)block.Length),
            U32Node(CrcType, FieldCrcUncompressed, TmFormats.Crc32(inner)),
            U32Node(CrcType, FieldCrcCompressed, TmFormats.Crc32(block)),
            BlobNode(BlobType, FieldOuterBlob, block));

        byte[] container = Container(RootType, RootField, outerBody);
        int total = 32 + container.Length;
        byte[] file = new byte[16 + 8 + 8 + container.Length];
        Magic.CopyTo(file);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(16, 8), (ulong)total);
        BinaryPrimitives.WriteUInt64LittleEndian(file.AsSpan(24, 8), 0x20);
        container.CopyTo(file, 32);
        return file;
    }

    private static byte[] BuildInner(int width, int height, int mips, byte[] payload)
    {
        byte[] body = Concat(
            StringNode(StrType, FieldTypeString, "type_rgba_s3tc_dxt5"),
            StringNode(StrType, FieldTarget, "target_2d"),
            U32Node(U32Type, FieldWidth, (uint)width),
            U32Node(U32Type, FieldHeight, (uint)height),
            U32Node(U32Type, FieldOne, 1),
            U32Node(U32Type, FieldMips, (uint)mips),
            BlobNode(BlobType, FieldInnerBlob, payload));
        return Container(InnerType, RootField, body);
    }

    /// <summary>Scales the image to fit a square canvas, centred, everything else transparent.</summary>
    public static byte[] FitSquare(byte[] rgba, int width, int height, int size)
    {
        double scale = Math.Min((double)size / width, (double)size / height);
        int nw = Math.Max(1, (int)Math.Round(width * scale));
        int nh = Math.Max(1, (int)Math.Round(height * scale));
        byte[] scaled = nw == width && nh == height
            ? (byte[])rgba.Clone()
            : MipChain.Resample(rgba, width, height, nw, nh);

        byte[] canvas = new byte[size * size * 4];
        int left = (size - nw) / 2;
        int top = (size - nh) / 2;
        for (int y = 0; y < nh; y++)
        {
            int src = y * nw * 4;
            int dst = ((top + y) * size + left) * 4;
            scaled.AsSpan(src, nw * 4).CopyTo(canvas.AsSpan(dst));
        }
        return canvas;
    }

    private static byte[] Container(ulong type, ulong field, byte[] body)
    {
        byte[] node = new byte[32 + body.Length];
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(0, 8), type);
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(8, 8), field);
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(16, 8), (ulong)node.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(24, 8), 0x20);
        body.CopyTo(node, 32);
        return node;
    }

    private static byte[] BlobNode(ulong type, ulong field, byte[] body)
    {
        byte[] node = new byte[32 + body.Length];
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(0, 8), type);
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(8, 8), field);
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(16, 8), (ulong)node.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(24, 8), (ulong)node.Length);
        body.CopyTo(node, 32);
        return node;
    }

    /// <summary>A 64-bit leaf; the game pads these to 8 bytes already.</summary>
    private static byte[] U64Node(ulong type, ulong field, ulong value)
    {
        byte[] node = new byte[40];
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(0, 8), type);
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(8, 8), field);
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(16, 8), 40);
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(24, 8), 40);
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(32, 8), value);
        return node;
    }

    /// <summary>A 32-bit leaf: 36-byte node followed by 4 bytes of padding.</summary>
    private static byte[] U32Node(ulong type, ulong field, uint value)
    {
        byte[] node = new byte[40];
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(0, 8), type);
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(8, 8), field);
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(16, 8), 36);
        BinaryPrimitives.WriteUInt64LittleEndian(node.AsSpan(24, 8), 40);
        BinaryPrimitives.WriteUInt32LittleEndian(node.AsSpan(32, 4), value);
        return node;
    }

    private static byte[] StringNode(ulong type, ulong field, string text)
    {
        byte[] raw = Encoding.UTF8.GetBytes(text);
        int bodyLength = 8 + raw.Length;
        int padded = (bodyLength + 7) & ~7;
        byte[] body = new byte[padded];
        BinaryPrimitives.WriteUInt64LittleEndian(body.AsSpan(0, 8), (ulong)raw.Length);
        raw.CopyTo(body, 8);
        return BlobNode(type, field, body);
    }

    private static byte[] Concat(params byte[][] parts)
    {
        int total = parts.Sum(p => p.Length);
        byte[] result = new byte[total];
        int offset = 0;
        foreach (byte[] part in parts)
        {
            part.CopyTo(result, offset);
            offset += part.Length;
        }
        return result;
    }
}
