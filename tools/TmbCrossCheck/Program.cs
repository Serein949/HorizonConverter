using AeroflyConv.Core.Aerofly;
using AeroflyConv.Core.Tm;

namespace TmbCrossCheck;

/// <summary>
/// Reads a .tmb with this project's reader, writes it again with the xp2af4 reference writer
/// (a separate implementation), reads that file back with our reader and compares the two
/// results part by part. Catches layout drift between the two writers without launching the game.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length < 1)
        {
            Console.Error.WriteLine("usage: TmbCrossCheck <model.tmb>");
            return 2;
        }

        string path = args[0];
        TmbScene original;
        try
        {
            original = TmbReader.FromNodes(TmTree.Parse(TmCompress.InflateFile(File.ReadAllBytes(path))));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"cannot read {path}: {ex.Message}");
            return 1;
        }

        Console.WriteLine($"source: {Path.GetFileName(path)}  {original.Geometries.Count} parts, " +
                          $"{original.Materials.Count} materials, {TriangleCount(original):N0} triangles");

#if HAS_XP2AF4
        byte[] bytes;
        try
        {
            bytes = Xp2Af4.Tm.Tmb.Build(Map(original), MapMaterials(original));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"xp2af4 writer failed: {ex.Message}");
            return 1;
        }

        string temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "tmb-crosscheck.tmb");
        File.WriteAllBytes(temp, bytes);
        Console.WriteLine($"xp2af4 wrote {bytes.Length:N0} bytes -> {temp}");

        TmbScene rebuilt;
        try
        {
            rebuilt = TmbReader.FromNodes(TmTree.Parse(TmCompress.InflateFile(bytes)));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"our reader rejected the xp2af4 output: {ex.Message}");
            return 1;
        }

        Console.WriteLine($"rebuilt: {rebuilt.Geometries.Count} parts, " +
                          $"{rebuilt.Materials.Count} materials, {TriangleCount(rebuilt):N0} triangles");

        int problems = 0;
        int collisionDiffs = 0;
        if (rebuilt.Geometries.Count != original.Geometries.Count)
        {
            Console.Error.WriteLine($"part count differs: {original.Geometries.Count} -> {rebuilt.Geometries.Count}");
            problems++;
        }
        else
        {
            for (int i = 0; i < original.Geometries.Count; i++)
            {
                TmbGeometry a = original.Geometries[i];
                TmbGeometry b = rebuilt.Geometries[i];
                int facesA = Faces(a), facesB = Faces(b);
                if (facesA != facesB)
                {
                    Console.Error.WriteLine($"part {i} '{a.Name}': {facesA} faces -> {facesB}");
                    problems++;
                }
                if (!string.Equals(a.Name, b.Name, StringComparison.Ordinal))
                {
                    Console.Error.WriteLine($"part {i}: name '{a.Name}' -> '{b.Name}'");
                    problems++;
                }
                // Collision hulls are rebuilt by each writer with its own simplification, so
                // point counts and hull bounds are expected to differ. Report, do not fail.
                if (!SameBounds(a.CollisionPoints, b.CollisionPoints)) collisionDiffs++;
            }
        }

        Console.WriteLine(problems == 0
            ? $"RESULT: xp2af4 round-trip matches (parts, faces, names); {collisionDiffs} part(s) got a different collision hull"
            : $"RESULT: {problems} difference(s)");
        return problems == 0 ? 0 : 1;
#else
        Console.WriteLine("xp2af4 checkout not found next to this repository; only the local reader ran.");
        Console.WriteLine("RESULT: skipped cross-check (set up ../xp2af4 to enable it)");
        return 3;
#endif
    }

    private static bool SameBounds(List<float> a, List<float> b)
    {
        if (a.Count == 0 || b.Count == 0) return a.Count == b.Count;
        (double[] minA, double[] maxA) = Box(a);
        (double[] minB, double[] maxB) = Box(b);
        for (int axis = 0; axis < 3; axis++)
        {
            if (Math.Abs(minA[axis] - minB[axis]) > 1e-4) return false;
            if (Math.Abs(maxA[axis] - maxB[axis]) > 1e-4) return false;
        }

        return true;
    }

    private static (double[] Min, double[] Max) Box(List<float> points)
    {
        double[] min = [double.MaxValue, double.MaxValue, double.MaxValue];
        double[] max = [double.MinValue, double.MinValue, double.MinValue];
        for (int i = 0; i + 2 < points.Count; i += 3)
            for (int axis = 0; axis < 3; axis++)
            {
                double value = points[i + axis];
                if (value < min[axis]) min[axis] = value;
                if (value > max[axis]) max[axis] = value;
            }

        return (min, max);
    }

    private static int Faces(TmbGeometry geometry)
    {
        int faces = 0;
        foreach (TmbPatch patch in geometry.Patches) faces += patch.Indices.Length / 3;
        return faces;
    }

    private static int TriangleCount(TmbScene scene)
    {
        int faces = 0;
        foreach (TmbGeometry geometry in scene.Geometries) faces += Faces(geometry);
        return faces;
    }

#if HAS_XP2AF4
    private static List<Xp2Af4.Tgi.Material> MapMaterials(TmbScene scene)
    {
        var list = new List<Xp2Af4.Tgi.Material>();
        foreach (TmbMaterial material in scene.Materials)
        {
            var mapped = new Xp2Af4.Tgi.Material { Name = material.Name, Texture = material.Textures.FirstOrDefault()?.Name ?? "" };
            foreach (TmbTextureRef texture in material.Textures)
                if (!mapped.Channels.Contains(texture.Channel)) mapped.Channels.Add(texture.Channel);
            list.Add(mapped);
        }

        return list;
    }

    private static List<Xp2Af4.Tgi.Geometry> Map(TmbScene scene)
    {
        var geometries = new List<Xp2Af4.Tgi.Geometry>();
        foreach (TmbGeometry geometry in scene.Geometries)
        {
            var mapped = new Xp2Af4.Tgi.Geometry { Name = geometry.Name };
            foreach (TmbPatch patch in geometry.Patches)
            {
                TmbMaterial? material = patch.MaterialId >= 0 && patch.MaterialId < scene.Materials.Count
                    ? scene.Materials[patch.MaterialId]
                    : null;

                var mappedPatch = new Xp2Af4.Tgi.Patch { Material = material?.Name ?? "" };
                mappedPatch.Verts.AddRange(patch.Vertices);
                foreach (uint index in patch.Indices) mappedPatch.Tris.Add((int)index);
                mapped.Patches.Add(mappedPatch);
            }

            geometries.Add(mapped);
        }

        return geometries;
    }
#endif
}
