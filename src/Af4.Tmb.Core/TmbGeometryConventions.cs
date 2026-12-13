using AeroflyConv.Core;

namespace Af4.Tmb;

/// <summary>
/// Facts about aircraft <c>.tmb</c> geometry that were verified against the 49 shipped files
/// (36,541 geometries / 37,709 patches). See <c>docs/tmb-aircraft-conventions.md</c>.
/// </summary>
public static class TmbGeometryConventions
{
    /// <summary>Ids start at 1000 and are assigned in list order in every shipped file.</summary>
    public const int FirstGeometryId = 1000;

    /// <summary>Position + normal + uv, the layout used by 36,832 of 37,709 shipped patches.</summary>
    public static TmbVertexLayout PositionNormalUv() =>
        TmbVertexLayout.FromArrays(8, [3, 3, 0, 0, 2, 0, 0, 0], [0, 3, -1, -1, 6, -1, -1, -1]);

    /// <summary>Position + normal + tangent(4) + uv (274 patches).</summary>
    public static TmbVertexLayout PositionNormalTangentUv() =>
        TmbVertexLayout.FromArrays(12, [3, 3, 4, 0, 2, 0, 0, 0], [0, 3, 8, -1, 6, -1, -1, -1]);

    /// <summary>Position + normal + uv + second uv set (194 patches).</summary>
    public static TmbVertexLayout PositionNormalUvUv2() =>
        TmbVertexLayout.FromArrays(10, [3, 3, 0, 0, 2, 2, 0, 0], [0, 3, -1, -1, 6, 8, -1, -1]);

    /// <summary>Position + normal + tangent(3) + uv + second uv set (146 patches).</summary>
    public static TmbVertexLayout PositionNormalTangentUvUv2() =>
        TmbVertexLayout.FromArrays(13, [3, 3, 3, 0, 2, 2, 0, 0], [0, 3, 10, -1, 6, 8, -1, -1]);

    /// <summary>
    /// What <c>num_faces</c> holds for newly written patches. The shipped files carry legacy
    /// source-model face counts (a mix of triangles and quads, 888 vs 1,382 triangles on one
    /// landing gear), the engine appears not to need it for rendering and every writer in this
    /// repo (ObjImporter, xp2af4) stores the triangle count. Round trips preserve the original
    /// value; only new patches get this.
    /// </summary>
    public static uint FaceCount(int triangleCount) => (uint)Math.Max(0, triangleCount);

    /// <summary>
    /// Tag payload of a geometry. Every shipped aircraft part carries eight zero bytes (an empty
    /// <c>string8u</c>); a text tag would need a length prefix and therefore a different chunk
    /// size, so it is rejected rather than written as something the engine cannot read.
    /// </summary>
    public static byte[] TagBytes(string? tag)
    {
        if (string.IsNullOrEmpty(tag)) return new byte[8];
        throw new AeroflyFormatException(
            $"tag '{tag}' is not supported: shipped aircraft parts only carry an empty tag");
    }

    public static bool IsIdentity(double[] matrix)
    {
        if (matrix.Length != 16) return false;
        for (int i = 0; i < 16; i++)
            if (matrix[i] != (i % 5 == 0 ? 1.0 : 0.0)) return false;
        return true;
    }

    /// <summary>Geometry names must be a single token: tmd lists them space separated.</summary>
    public static bool IsValidGeometryName(string name) =>
        !string.IsNullOrWhiteSpace(name) &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
}
