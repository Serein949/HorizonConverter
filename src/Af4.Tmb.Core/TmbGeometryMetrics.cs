using System.Numerics;

namespace Af4.Tmb;

/// <summary>Measurements over existing tmb geometry, e.g. to derive the tmd <c>Pivot</c>.</summary>
public static class TmbGeometryMetrics
{
    /// <summary>Triangle list of a patch, expanding the strip representation when needed.</summary>
    public static uint[] Triangles(TmbPatch patch) =>
        patch.Indices.Length > 0 ? patch.Indices : TmbStrips.Expand(patch.StripIndices);

    public static (Vector3 Min, Vector3 Max) Bounds(TmbGeometry geometry)
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        bool any = false;
        foreach (TmbPatch patch in geometry.Patches)
        {
            int stride = patch.Layout.VfSize;
            for (int v = 0; v + stride <= patch.Vertices.Length; v += stride)
            {
                var p = new Vector3(patch.Vertices[v], patch.Vertices[v + 1], patch.Vertices[v + 2]);
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
                any = true;
            }
        }
        if (!any) throw new InvalidOperationException($"geometry '{geometry.Name}' has no vertices");
        return (min, max);
    }

    /// <summary>Bounding box centre: what a rotating part's tmd <c>Pivot</c> must be.</summary>
    public static Vector3 Center(TmbGeometry geometry)
    {
        (Vector3 min, Vector3 max) = Bounds(geometry);
        return (min + max) * 0.5f;
    }

    public static Vector3 Size(TmbGeometry geometry)
    {
        (Vector3 min, Vector3 max) = Bounds(geometry);
        return max - min;
    }

    /// <summary>Every geometry whose name matches the filter (case insensitive).</summary>
    public static IEnumerable<TmbGeometry> Find(this TmbScene scene, string name) =>
        scene.Geometries.Where(g => g.Name.Contains(name, StringComparison.OrdinalIgnoreCase));

    public static TmbGeometry? Get(this TmbScene scene, string name) =>
        scene.Geometries.FirstOrDefault(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase));
}
