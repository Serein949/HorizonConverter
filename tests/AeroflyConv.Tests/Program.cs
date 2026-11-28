using AeroflyConv.Core.Aerofly;
using AeroflyConv.Core.Conversion;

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
        if (skipSlow) Console.WriteLine("skip: A350 hull (slow)");
        else Run("A350 hull matches geometry", A350Hull);

        Console.WriteLine(_failures == 0 ? "RESULT: all checks passed" : $"RESULT: {_failures} check(s) failed");
        return _failures == 0 ? 0 : 1;
    }

    /// <summary>%TEMP% is not writable for spawned processes on this machine, so stay beside the binary.</summary>
    private static string WorkRoot => Path.Combine(AppContext.BaseDirectory, "tmp-tests");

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

            TmbScene scene = TmbReader.Read(tmb);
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

            TmbScene scene = TmbReader.Read(tmb);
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

        if (geometry.CollisionIndices.Count != patchIndices)
            throw new InvalidOperationException(
                $"{geometry.Name}: hull has {geometry.CollisionIndices.Count} indices, expected {patchIndices}");

        if (geometry.CollisionIndices.Count % 3 != 0)
            throw new InvalidOperationException(
                $"{geometry.Name}: hull index count is not a multiple of 3");

        foreach (uint index in geometry.CollisionIndices)
        {
            if (index * 3 + 2 >= geometry.CollisionPoints.Count)
                throw new InvalidOperationException($"{geometry.Name}: hull index {index} is out of range");
        }

        (double x0, double y0, double z0, double x1, double y1, double z1) = Bounds(geometry.CollisionPoints);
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
}
