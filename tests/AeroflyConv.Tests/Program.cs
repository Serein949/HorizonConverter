using Af4.Tmb;
using AeroflyConv.Core;
using AeroflyConv.Core.Tm;
using AeroflyConv.Core.Aerofly;
using AeroflyConv.Core.Conversion;
using AeroflyConv.Core.Media;
using AeroflyConv.Core.Modeling;
using AeroflyConv.Core.Textures;

namespace AeroflyConv.Tests;

/// <summary>
/// Small, dependency-free test runner. The collision hull regression this guards against was
/// invisible to the bounding-box check that already existed: the points were right, but the index
/// list held one entry per vertex instead of three per triangle.
/// </summary>
internal static class Program
{
    private static int _failures;

    private static int Main(string[] args)
    {
        bool skipSlow = args.Contains("--skip-slow", StringComparer.OrdinalIgnoreCase) ||
                        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HORIZON_SKIP_SLOW"));

        Run("quad hull is a triangle list", QuadHull);
        Run("triangle strip patches are exported to OBJ", StripPatchExports);
        Run("missing texture fails the conversion", MissingTexture);
        Run("etc2 ttc uses the tmcompress payload", TtcEtc2Payload);

    Run("shipped scenery tiles are readable", ShippedTileLayout);
    Run("preview container matches the converter layout", PreviewContainer);
        Run("managed PNG decoder round trips the writer", PngRoundTrip);
        if (skipSlow) Console.WriteLine("skip: A350 hull (slow)");
        else Run("A350 hull matches geometry", A350Hull);
        if (skipSlow) Console.WriteLine("skip: shipped tmb round trip (slow)");
        else Run("shipped aircraft tmb round trips byte exactly", ShippedRoundTrip);

        Console.WriteLine(_failures == 0 ? "RESULT: all checks passed" : $"RESULT: {_failures} check(s) failed");
        return _failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// Guards the layout of preview.ttx: magic, TM header, and a tmcompress block that inflates to
    /// the inner texture tree. Field-by-field this mirrors aircraft\a319\preview.ttx.
    /// </summary>
    private static void PreviewContainer()
    {
        const int size = 128;
        byte[] rgba = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int i = (y * size + x) * 4;
                rgba[i + 0] = (byte)(x * 2);
                rgba[i + 1] = (byte)(y * 2);
                rgba[i + 2] = (byte)((x + y) & 0xff);
                rgba[i + 3] = 255;
            }
        }

        byte[] file = PreviewWriter.Build(rgba, size, size);
        ReadOnlySpan<byte> span = file;
        if (!span[..8].SequenceEqual(new byte[] { 0xb5, 0xfe, 0x24, 0xc7, 0xb7, 0x3c, 0xeb, 0xb7 }))
            throw new InvalidOperationException("preview magic is wrong");
        if (BitConverter.ToUInt64(span.Slice(16, 8)) != (ulong)file.Length)
            throw new InvalidOperationException("preview header length does not match the file");

        // Outer container type, then its first leaf: the uncompressed inner length.
        if (BitConverter.ToUInt64(span.Slice(32, 8)) != 0xB7EB3CB7C724FEB5)
            throw new InvalidOperationException("outer container type is wrong");
        ulong innerLength = BitConverter.ToUInt64(span.Slice(96, 8));
        if (innerLength < 200)
            throw new InvalidOperationException("inner length looks wrong: " + innerLength);

        // Children: u64, u64, u32, u32, blob -> the block starts at 64 + 40 + 40 + 40 + 40.
        int blob = 224;
        int blockLength = (int)(BitConverter.ToUInt64(span.Slice(blob + 16, 8)) - 32);
        byte[] block = span.Slice(blob + 32, blockLength).ToArray();
        byte[] inner = TmCompress.Inflate(block);
        if ((ulong)inner.Length != innerLength)
            throw new InvalidOperationException($"inflated {inner.Length}, header says {innerLength}");
        if (BitConverter.ToUInt64(inner.AsSpan(0, 8)) != 0x7CC1FCF9ACE997A6)
            throw new InvalidOperationException("inner container type is wrong");
    }

    /// <summary>%TEMP% is not writable for spawned processes on this machine, so stay beside the binary.</summary>
    private static string WorkRoot => Path.Combine(AppContext.BaseDirectory, "tmp-tests");

    private static void PngRoundTrip()
    {
        const int width = 37, height = 23;
        byte[] rgba = new byte[width * height * 4];
        var random = new Random(7);
        for (int i = 0; i < width * height; i++)
        {
            rgba[i * 4] = (byte)random.Next(256);
            rgba[i * 4 + 1] = (byte)(i * 255 / (width * height));
            rgba[i * 4 + 2] = (byte)(i % 256);
            rgba[i * 4 + 3] = (byte)(i % 7 == 0 ? 128 : 255);
        }

        using var buffer = new MemoryStream();
        PngWriter.Write(buffer, rgba, width, height, withAlpha: true);
        byte[] png = buffer.ToArray();
        if (!PngReader.TryDecode(png, out byte[] decoded, out int w, out int h))
            throw new InvalidOperationException("managed decoder declined its own writer output");
        if (w != width || h != height)
            throw new InvalidOperationException($"PNG size mismatch {w}x{h}");
        if (!decoded.AsSpan().SequenceEqual(rgba))
            throw new InvalidOperationException("PNG round trip changed pixels");
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            Console.WriteLine($"ok   {name}");
        }
        catch (Exception ex)
        {
            _failures++;
            Console.WriteLine($"FAIL {name}: {ex.Message}");
        }
    }

    private static void QuadHull()
    {
        string folder = Path.Combine(WorkRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string obj = Path.Combine(folder, "quad.obj");
            File.WriteAllText(obj, """
                o quad
                v 0 0 0
                v 1 0 0
                v 1 0 1
                v 0 0 1
                f 1 2 3 4
                """);

            string tmb = Path.Combine(folder, "quad.tmb");
            ConversionOutcome outcome = Converter.ConvertFile(obj, tmb, ConversionMode.ModelToTmb, new ConvertOptions());
            if (!outcome.Ok || !File.Exists(tmb))
                throw new InvalidOperationException(outcome.Summary);

            TmbScene scene = TmbReader.Load(tmb);
            if (scene.Geometries.Count != 1)
                throw new InvalidOperationException($"expected 1 part, got {scene.Geometries.Count}");

            TmbGeometry geometry = scene.Geometries[0];
            int patchIndices = geometry.Patches.Sum(p => p.Indices.Length);
            if (patchIndices != 6)
                throw new InvalidOperationException($"expected 2 triangles (6 indices), got {patchIndices}");

            AssertHull(geometry, patchIndices);
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>
    /// Shipped aircraft keep most patches as triangle strips (strip_index_list). The OBJ exporter
    /// used to read only index_list and silently skipped those patches, so the file carried about
    /// 1% of the model. A strip of n indices is n-2 triangles with the winding flipped on odd
    /// steps; degenerate triangles that stitch strips together are dropped.
    /// </summary>
    private static void StripPatchExports()
    {
        string folder = Path.Combine(WorkRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var scene = new TmbScene();
            scene.Materials.Add(new TmbMaterial { Name = "strip", ShaderHint = "standard" });
            var geometry = new TmbGeometry { Id = 1000, Name = "strip_quad" };
            // 6 vertices, strip 0 1 2 3 3 4 5: (0,1,2), (2,1,3), two degenerates, (3,4,5).
            var vertices = new List<float>();
            for (int v = 0; v < 6; v++)
                vertices.AddRange([v * 0.5f, 0f, (v & 1), 0f, 1f, 0f, v * 0.1f, 0.5f]);
            geometry.Patches.Add(new TmbPatch
            {
                MaterialId = 0,
                Layout = TmbGeometryConventions.PositionNormalUv(),
                Vertices = vertices.ToArray(),
                StripIndices = [0u, 1, 2, 3, 3, 4, 5],
                NumFaces = 3,
            });
            scene.Geometries.Add(geometry);

            string tmbPath = Path.Combine(folder, "strip.tmb");
            TmbWriter.Save(scene, tmbPath, compress: false);
            TmbScene loaded = TmbReader.Load(tmbPath);
            if (loaded.Geometries[0].Patches[0].StripIndices.Length != 7)
                throw new InvalidOperationException("strip indices did not survive the round trip");

            string objPath = Path.Combine(folder, "strip.obj");
            ObjExportResult result = ObjExporter.Export(loaded, objPath, new ObjExportOptions
            {
                ExportTextures = false,
                WriteReport = false,
            });
            int faces = File.ReadLines(objPath).Count(line => line.StartsWith("f ", StringComparison.Ordinal));
            if (result.Triangles != 3 || faces != 3)
                throw new InvalidOperationException(
                    $"strip export wrote {faces} faces (result says {result.Triangles}), expected 3");
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }

    private static void A350Hull()
    {
        string source = Environment.GetEnvironmentVariable("HORIZON_A350_TMB") ?? Path.Combine(
            @"E:\SteamLibrary\steamapps\common\Aerofly FS 4 Flight Simulator\aircraft\a350_1000",
            "a350_1000.tmb");

        if (!File.Exists(source))
        {
            Console.WriteLine($"     (no A350 model at {source}, skipped)");
            return;
        }

        string folder = Path.Combine(WorkRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string obj = Path.Combine(folder, "a350.obj");
            ConversionOutcome toObj = Converter.ConvertFile(source, obj, ConversionMode.TmbToObj, new ConvertOptions
            {
                ModelTextures = false,
                ModelFlipV = false,
            });
            if (!toObj.Ok || !File.Exists(obj))
                throw new InvalidOperationException($"tmb2obj failed: ok={toObj.Ok} output={toObj.Output} error={toObj.Error} summary={toObj.Summary}");

            string tmb = Path.Combine(folder, "a350.tmb");
            var backOptions = new ConvertOptions
            {
                ModelSourceYUp = false,
                CompressTtx = false,
            };
            var logs = new List<string>();
            ConversionOutcome back = Converter.ConvertFile(obj, tmb, ConversionMode.ModelToTmb, backOptions, logs.Add);
            if (!back.Ok || !File.Exists(tmb))
                throw new InvalidOperationException($"obj2tmb failed: ok={back.Ok} output={back.Output} error={back.Error} log={string.Join(" | ", logs)}");

            TmbScene scene = TmbReader.Load(tmb);
            if (scene.Geometries.Count == 0)
                throw new InvalidOperationException("no parts were written");

            foreach (TmbGeometry geometry in scene.Geometries)
                AssertHull(geometry, geometry.Patches.Sum(p => p.Indices.Length));
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>Hull must be a triangle list over the same points as the geometry.</summary>
    private static void AssertHull(TmbGeometry geometry, int patchIndices)
    {
        const double tolerance = 1e-4;
        TmbCollisionMesh hull = geometry.Collision ??
            throw new InvalidOperationException($"{geometry.Name}: no collision hull was written");

        if (hull.FaceIndices.Length != patchIndices)
            throw new InvalidOperationException(
                $"{geometry.Name}: hull has {hull.FaceIndices.Length} indices, expected {patchIndices}");

        if (hull.FaceIndices.Length % 3 != 0)
            throw new InvalidOperationException(
                $"{geometry.Name}: hull index count is not a multiple of 3");

        foreach (uint index in hull.FaceIndices)
        {
            if (index * 3 + 2 >= hull.Points.Length)
                throw new InvalidOperationException($"{geometry.Name}: hull index {index} is out of range");
        }

        (double x0, double y0, double z0, double x1, double y1, double z1) = Bounds(hull.Points);
        (double gx0, double gy0, double gz0, double gx1, double gy1, double gz1) = GeometryBounds(geometry);

        double worst = Math.Max(
            Math.Max(Math.Abs(x0 - gx0), Math.Abs(x1 - gx1)),
            Math.Max(Math.Max(Math.Abs(y0 - gy0), Math.Abs(y1 - gy1)),
                     Math.Max(Math.Abs(z0 - gz0), Math.Abs(z1 - gz1))));

        if (worst > tolerance)
            throw new InvalidOperationException(
                $"{geometry.Name}: hull bounds differ from geometry bounds by {worst:G4}");
    }

    private static (double, double, double, double, double, double) Bounds(IReadOnlyList<float> points)
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, z0 = double.MaxValue;
        double x1 = double.MinValue, y1 = double.MinValue, z1 = double.MinValue;
        for (int i = 0; i + 2 < points.Count; i += 3)
        {
            x0 = Math.Min(x0, points[i]); x1 = Math.Max(x1, points[i]);
            y0 = Math.Min(y0, points[i + 1]); y1 = Math.Max(y1, points[i + 1]);
            z0 = Math.Min(z0, points[i + 2]); z1 = Math.Max(z1, points[i + 2]);
        }

        return (x0, y0, z0, x1, y1, z1);
    }

    private static (double, double, double, double, double, double) GeometryBounds(TmbGeometry geometry)
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, z0 = double.MaxValue;
        double x1 = double.MinValue, y1 = double.MinValue, z1 = double.MinValue;

        foreach (TmbPatch patch in geometry.Patches)
        {
            int stride = patch.VertexSize;
            if (stride <= 0) continue;
            int offset = PositionOffset(patch);
            for (int start = 0; start + stride <= patch.Vertices.Length; start += stride)
            {
                double x = patch.Vertices[start + offset];
                double y = patch.Vertices[start + offset + 1];
                double z = patch.Vertices[start + offset + 2];
                x0 = Math.Min(x0, x); x1 = Math.Max(x1, x);
                y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
                z0 = Math.Min(z0, z); z1 = Math.Max(z1, z);
            }
        }

        return (x0, y0, z0, x1, y1, z1);
    }

    private static int PositionOffset(TmbPatch patch)
    {
        int[] sizes = patch.AttribSize;
        int[] offsets = patch.AttribOffset;
        if (sizes.Length == 8 && offsets.Length == 8)
        {
            for (int slot = 0; slot < sizes.Length; slot++)
                if (sizes[slot] == 3 && offsets[slot] >= 0) return offsets[slot];
        }

        return 0;
    }

    /// <summary>
    /// A texture reference without a neighbouring .ttx makes the engine drop the whole part, so the
    /// converter must reject that combination instead of writing a model with invisible geometry.
    /// </summary>
    private static void MissingTexture()
    {
        var scene = new TmbScene();
        var material = new TmbMaterial { Name = "m", ShaderHint = "standard exterior" };
        material.Textures.Add(new TmbTexture { Channel = "diffuse", Name = "not_there" });
        scene.Materials.Add(material);
        scene.Geometries.Add(new TmbGeometry { Id = 1000, Name = "p" });

        string folder = Path.Combine(WorkRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string tmb = Path.Combine(folder, "probe.tmb");
            TmbWriter.Save(scene, tmb, compress: false);

            bool rejected = false;
            try
            {
                Converter.VerifyTextures(scene, tmb, null);
            }
            catch (AeroflyFormatException)
            {
                rejected = true;
            }

            if (!rejected)
                throw new InvalidOperationException("a texture reference without a .ttx was accepted");

            File.WriteAllBytes(Path.Combine(folder, "not_there.ttx"), [0]);
            Converter.VerifyTextures(scene, tmb, null);
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }

    /// <summary>
    /// The shared reader/writer pair must reproduce a shipped aircraft .tmb down to the byte,
    /// which is the only cheap proof that chunk order, empty containers and payload sizes are right.
    /// </summary>
    private static void ShippedRoundTrip()
    {
        string source = Environment.GetEnvironmentVariable("HORIZON_A320_TMB") ?? Path.Combine(
            @"E:\SteamLibrary\steamapps\common\Aerofly FS 4 Flight Simulator\aircraft\a320",
            "a320.tmb");
        if (!File.Exists(source))
        {
            Console.WriteLine($"     (no model at {source}, skipped)");
            return;
        }

        byte[] original = File.ReadAllBytes(source);
        TmbScene scene = TmbReader.Parse(original);
        if (scene.Geometries.Count == 0)
            throw new InvalidOperationException("the shipped model parsed into zero parts");

        byte[] expected = TmTree.Write(TmTree.Parse(TmCompress.InflateFile(original)).ToArray());
        byte[] written = TmbWriter.ToPlain(scene);
        if (!written.AsSpan().SequenceEqual(expected))
        {
            int at = 0;
            while (at < Math.Min(written.Length, expected.Length) && written[at] == expected[at]) at++;
            throw new InvalidOperationException(
                $"plain bytes differ at offset {at} ({written.Length} written, {expected.Length} expected)");
        }

        TmbScene again = TmbReader.ParsePlain(written);
        if (again.Geometries.Count != scene.Geometries.Count)
            throw new InvalidOperationException(
                $"{again.Geometries.Count} parts came back, {scene.Geometries.Count} went in");

        List<string> differences = TmbSceneComparer.Differences(scene, again);
        if (differences.Count != 0)
            throw new InvalidOperationException(string.Join(" | ", differences.Take(3)));
    }

    /// <summary>
    /// The game ships scenery tiles with a tmcompress (LZHAM) payload; a zlib body loads in our own
    /// reader but is not what the engine writes, so the writer must default to the tmcompress container.
    /// </summary>
    private static void TtcEtc2Payload()
    {
        const int size = 64;
        byte[] rgba = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int o = (y * size + x) * 4;
                rgba[o + 0] = (byte)(x * 4);
                rgba[o + 1] = (byte)(y * 4);
                rgba[o + 2] = (byte)((x + y) * 2);
                rgba[o + 3] = 255;
            }
        }

        TtcFile.EncodeResult encoded = TtcFile.Encode(rgba, size, size, "etc2", flip: false);
        if (encoded.PayloadMethod != "lzham")
            throw new InvalidOperationException($"TTC payload method is '{encoded.PayloadMethod}', expected lzham");

        TtcFile.TtcInfo info = TtcFile.Parse(encoded.Data);
        if (info.FormatId != TtcFile.FormatEtc2)
            throw new InvalidOperationException($"format id {info.FormatId}, expected {TtcFile.FormatEtc2}");
        if (!TmCompress.IsTmBlob(encoded.Data.AsSpan(TtcFile.HeaderSize)))
            throw new InvalidOperationException("payload is not a tmcompress blob");

        var decoded = TtcFile.Decode(encoded.Data, flip: false);
        if (decoded.Width != size || decoded.Height != size)
            throw new InvalidOperationException($"decoded {decoded.Width}x{decoded.Height}");

        double error = 0;
        for (int i = 0; i < rgba.Length; i += 4)
        {
            for (int c = 0; c < 3; c++)
            {
                int d = rgba[i + c] - decoded.Rgba[i + c];
                error += d * d;
            }
        }
        double mse = error / (size * size * 3);
        double psnr = 10 * Math.Log10(255 * 255 / Math.Max(mse, 1e-9));
        if (psnr < 30)
            throw new InvalidOperationException($"ETC2 round trip is only {psnr:F2} dB");
    }
    private static void ShippedTileLayout()
    {
        const int size = 64;
        byte[] rgba = new byte[size * size * 4];
        for (int i = 0; i < size * size; i++)
        {
            rgba[i * 4 + 0] = (byte)(i % 251);
            rgba[i * 4 + 1] = (byte)((i / 7) % 241);
            rgba[i * 4 + 2] = (byte)((i / 13) % 239);
            rgba[i * 4 + 3] = 255;
        }

        TtcFile.EncodeResult encoded = TtcFile.Encode(rgba, size, size, "dxt1", flip: false);
        int tag = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(encoded.Data.AsSpan(32, 4));
        if (tag != TtcFile.ShippedTileTag)
            throw new InvalidOperationException($"tag {tag:X8}, expected {TtcFile.ShippedTileTag:X8}");
        for (int i = 8; i < 12; i++)
            if (encoded.Data[i] != 0)
                throw new InvalidOperationException("extra must be zero on shipped tiles");
        for (int i = 36; i < 44; i++)
            if (encoded.Data[i] != 0)
                throw new InvalidOperationException("preview words must be zero on shipped tiles");

        TtcFile.TtcInfo info = TtcFile.Parse(encoded.Data);
        if (info.FormatId != TtcFile.FormatDxt1)
            throw new InvalidOperationException($"format id {info.FormatId}, expected dxt1");

        byte[] v2 = (byte[])encoded.Data.Clone();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(v2.AsSpan(32, 4), (uint)TtcFile.V2ContainerTag);
        try
        {
            TtcFile.Parse(v2);
            throw new InvalidOperationException("v2 container was accepted");
        }
        catch (AeroflyFormatException ex)
        {
            if (!ex.Message.Contains("v2"))
                throw new InvalidOperationException($"v2 rejection message is unclear: {ex.Message}");
        }
    }
}
