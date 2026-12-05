using Af4.Tmb;
using AeroflyConv.Core.Aerofly;

namespace AeroflyConv.Core.Modeling;

/// <summary>
/// Builds the collision hull of a part from the vertices that were actually written into its
/// patches. Reading the source mesh instead (as the OBJ importer used to) silently skipped the
/// Y-up to Z-up rotation, leaving the hull 90 degrees away from the visible geometry.
/// </summary>
public static class CollisionBuilder
{
    /// <summary>Largest tolerated difference between hull and geometry bounds.</summary>
    public const double BoundsTolerance = 1e-4;

    public static void Build(TmbGeometry geometry, List<string> warnings)
    {
        var lookup = new Dictionary<(float X, float Y, float Z), uint>();
        var points = new List<float>();
        var faces = new List<uint>();
        int expectedIndices = 0;

        foreach (TmbPatch patch in geometry.Patches)
        {
            int stride = patch.VertexSize;
            if (stride <= 0) continue;
            int positionOffset = PositionOffset(patch);
            int vertexCount = patch.Vertices.Length / stride;
            if (vertexCount == 0) continue;

            // Weld the patch vertices into the hull and remember which hull point each one became,
            // so the triangle list below keeps the patch's own winding and vertex order.
            var map = new int[vertexCount];
            for (int vertex = 0; vertex < vertexCount; vertex++)
            {
                int start = vertex * stride;
                var key = (
                    patch.Vertices[start + positionOffset],
                    patch.Vertices[start + positionOffset + 1],
                    patch.Vertices[start + positionOffset + 2]);

                if (!lookup.TryGetValue(key, out uint index))
                {
                    index = (uint)(points.Count / 3);
                    lookup[key] = index;
                    points.Add(key.Item1);
                    points.Add(key.Item2);
                    points.Add(key.Item3);
                }

                map[vertex] = (int)index;
            }

            uint[] indices = patch.Indices;
            expectedIndices += indices.Length;
            for (int i = 0; i + 2 < indices.Length; i += 3)
            {
                faces.Add((uint)map[indices[i]]);
                faces.Add((uint)map[indices[i + 1]]);
                faces.Add((uint)map[indices[i + 2]]);
            }
        }

        if (points.Count == 0)
        {
            warnings.Add($"{geometry.Name}: collision hull is empty (part has no vertices)");
            return;
        }

        Validate(geometry, points);

        if (faces.Count != expectedIndices)
        {
            throw new AeroflyFormatException(
                $"{geometry.Name}: collision hull has {faces.Count} indices but the geometry lists " +
                $"{expectedIndices} (hull must be a triangle list with the patch winding)");
        }

        if (faces.Count % 3 != 0)
        {
            throw new AeroflyFormatException(
                $"{geometry.Name}: collision hull has {faces.Count} indices, which is not a multiple of 3");
        }

        geometry.Collision = new TmbCollisionMesh
        {
            Points = [.. points],
            FaceIndices = [.. faces],
        };
    }

    /// <summary>Offset of the position slot: the first attribute that has three components.</summary>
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

    /// <summary>Guards the invariant that broke once already: hull and geometry share one space.</summary>
    private static void Validate(TmbGeometry geometry, List<float> hull)
    {
        (double gx0, double gy0, double gz0, double gx1, double gy1, double gz1) = GeometryBounds(geometry);

        double x0 = double.MaxValue, y0 = double.MaxValue, z0 = double.MaxValue;
        double x1 = double.MinValue, y1 = double.MinValue, z1 = double.MinValue;
        for (int i = 0; i + 2 < hull.Count; i += 3)
        {
            x0 = Math.Min(x0, hull[i]); x1 = Math.Max(x1, hull[i]);
            y0 = Math.Min(y0, hull[i + 1]); y1 = Math.Max(y1, hull[i + 1]);
            z0 = Math.Min(z0, hull[i + 2]); z1 = Math.Max(z1, hull[i + 2]);
        }

        double worst = Math.Max(
            Math.Max(Math.Abs(x0 - gx0), Math.Abs(x1 - gx1)),
            Math.Max(Math.Max(Math.Abs(y0 - gy0), Math.Abs(y1 - gy1)),
                     Math.Max(Math.Abs(z0 - gz0), Math.Abs(z1 - gz1))));

        if (worst > BoundsTolerance)
            throw new AeroflyFormatException(
                $"{geometry.Name}: collision bounds differ from geometry bounds by {worst:G4} " +
                $"(hull {x0:0.###}..{x1:0.###} {y0:0.###}..{y1:0.###} {z0:0.###}..{z1:0.###}, " +
                $"geometry {gx0:0.###}..{gx1:0.###} {gy0:0.###}..{gy1:0.###} {gz0:0.###}..{gz1:0.###})");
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
}
