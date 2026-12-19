using System.Numerics;

namespace Af4.Tmb;

/// <summary>How a patch stores its triangles.</summary>
public enum TmbPatchMode
{
    /// <summary>Plain triangle list in <c>index_list</c> (what new geometry is written with).</summary>
    IndexList,

    /// <summary>Triangle strip in <c>strip_index_list</c> (what 33,308 of 37,709 shipped patches use).</summary>
    Strip
}

/// <summary>
/// A mutable triangle mesh in aircraft coordinates. Feed it to <see cref="TmbAssembler"/>
/// to produce a geometry; <see cref="Bounds"/> gives the box the tmd <c>Pivot</c> has to match.
/// </summary>
public sealed class TmbMesh
{
    private readonly List<float> _vertices = new();
    private readonly List<uint> _indices = new();

    public TmbMesh(TmbVertexLayout? layout = null) =>
        Layout = layout ?? TmbGeometryConventions.PositionNormalUv();

    public TmbVertexLayout Layout { get; }

    public int VertexCount => _vertices.Count / Layout.VfSize;
    public int TriangleCount => _indices.Count / 3;
    public IReadOnlyList<float> Vertices => _vertices;
    public IReadOnlyList<uint> Indices => _indices;

    /// <summary>Appends a vertex given a full set of floats (<see cref="TmbVertexLayout.VfSize"/> values).</summary>
    public int AddVertex(ReadOnlySpan<float> attributes)
    {
        if (attributes.Length != Layout.VfSize)
            throw new ArgumentException($"vertex needs {Layout.VfSize} floats, got {attributes.Length}", nameof(attributes));
        int index = _vertices.Count / Layout.VfSize;
        foreach (float f in attributes) _vertices.Add(f);
        return index;
    }

    /// <summary>Appends a position/normal/uv vertex to a position-normal-uv mesh.</summary>
    public int AddVertex(Vector3 position, Vector3 normal, Vector2 uv)
    {
        RequirePnu();
        return AddVertex([position.X, position.Y, position.Z, normal.X, normal.Y, normal.Z, uv.X, uv.Y]);
    }

    /// <summary>Appends a position/normal/uv vertex to a position-normal-tangent-uv mesh.</summary>
    public int AddVertex(Vector3 position, Vector3 normal, Vector4 tangent, Vector2 uv)
    {
        if (Layout.VfSize != 12)
            throw new InvalidOperationException($"mesh layout {Layout} is not position/normal/tangent/uv");
        return AddVertex([position.X, position.Y, position.Z, normal.X, normal.Y, normal.Z,
                          tangent.X, tangent.Y, tangent.Z, tangent.W, uv.X, uv.Y]);
    }

    public void AddTriangle(int a, int b, int c)
    {
        foreach (int i in (int[])[a, b, c])
            if (i < 0 || i >= VertexCount)
                throw new ArgumentOutOfRangeException(nameof(a), $"index {i} outside 0..{VertexCount - 1}");
        _indices.Add((uint)a);
        _indices.Add((uint)b);
        _indices.Add((uint)c);
    }

    public void AddQuad(int a, int b, int c, int d)
    {
        AddTriangle(a, b, c);
        AddTriangle(a, c, d);
    }

    /// <summary>Appends another mesh, remapping its indices.</summary>
    public void Append(TmbMesh other)
    {
        if (other.Layout.VfSize != Layout.VfSize ||
            !other.Layout.Size.SequenceEqual(Layout.Size) ||
            !other.Layout.Offset.SequenceEqual(Layout.Offset))
            throw new ArgumentException("layouts differ", nameof(other));
        int baseIndex = VertexCount;
        foreach (float f in other._vertices) _vertices.Add(f);
        foreach (uint i in other._indices) _indices.Add((uint)(i + baseIndex));
    }

    public Vector3 Vertex(int index)
    {
        int offset = index * Layout.VfSize;
        return new Vector3(_vertices[offset], _vertices[offset + 1], _vertices[offset + 2]);
    }

    public (Vector3 Min, Vector3 Max) Bounds()
    {
        if (VertexCount == 0) throw new InvalidOperationException("mesh is empty");
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        for (int v = 0; v < VertexCount; v++)
        {
            var p = Vertex(v);
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        return (min, max);
    }

    /// <summary>Bounding box centre: this is what a tmd <c>Pivot</c> of a rotating part must be.</summary>
    public Vector3 Center
    {
        get
        {
            (Vector3 min, Vector3 max) = Bounds();
            return (min + max) * 0.5f;
        }
    }

    public Vector3 Size
    {
        get
        {
            (Vector3 min, Vector3 max) = Bounds();
            return max - min;
        }
    }

    /// <summary>Applies a transform to positions and (rotation part only) to normals.</summary>
    public TmbMesh Transform(Matrix4x4 matrix)
    {
        RequirePnu();
        var result = new TmbMesh(Layout.Clone());
        Matrix4x4 normalMatrix = matrix;
        bool invertible = Matrix4x4.Invert(matrix, out Matrix4x4 inverse);
        if (invertible) normalMatrix = Matrix4x4.Transpose(inverse);
        for (int v = 0; v < VertexCount; v++)
        {
            int o = v * Layout.VfSize;
            var p = Vector3.Transform(new Vector3(_vertices[o], _vertices[o + 1], _vertices[o + 2]), matrix);
            var n = Vector3.Normalize(Vector3.TransformNormal(
                new Vector3(_vertices[o + 3], _vertices[o + 4], _vertices[o + 5]), normalMatrix));
            var uv = new Vector2(_vertices[o + 6], _vertices[o + 7]);
            result.AddVertex(p, n, uv);
        }
        for (int i = 0; i < _indices.Count; i += 3)
            result.AddTriangle((int)_indices[i], (int)_indices[i + 1], (int)_indices[i + 2]);
        return result;
    }

    public TmbPatch ToPatch(int materialId, TmbPatchMode mode = TmbPatchMode.IndexList)
    {
        if (VertexCount == 0 || TriangleCount == 0)
            throw new InvalidOperationException("mesh has no triangles");

        var patch = new TmbPatch
        {
            MaterialId = materialId,
            Layout = Layout.Clone(),
            Vertices = _vertices.ToArray(),
            NumFaces = TmbGeometryConventions.FaceCount(TriangleCount)
        };
        if (mode == TmbPatchMode.IndexList) patch.Indices = _indices.ToArray();
        else patch.StripIndices = TmbStrips.Build(_indices.ToArray());
        return patch;
    }

    /// <summary>Axis aligned box centred on <paramref name="center"/>, useful for placeholders and tests.</summary>
    public static TmbMesh Box(Vector3 size, Vector3 center)
    {
        var mesh = new TmbMesh();
        Vector3 h = size * 0.5f;
        // 6 faces x 4 corners, flat normals, unit uvs
        AddFace(new Vector3(0, 0, 1), [(-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1)]);
        AddFace(new Vector3(0, 0, -1), [(1, -1, -1), (-1, -1, -1), (-1, 1, -1), (1, 1, -1)]);
        AddFace(new Vector3(1, 0, 0), [(1, -1, 1), (1, -1, -1), (1, 1, -1), (1, 1, 1)]);
        AddFace(new Vector3(-1, 0, 0), [(-1, -1, -1), (-1, -1, 1), (-1, 1, 1), (-1, 1, -1)]);
        AddFace(new Vector3(0, 1, 0), [(-1, 1, 1), (1, 1, 1), (1, 1, -1), (-1, 1, -1)]);
        AddFace(new Vector3(0, -1, 0), [(-1, -1, -1), (1, -1, -1), (1, -1, 1), (-1, -1, 1)]);
        return mesh;

        void AddFace(Vector3 normal, (int X, int Y, int Z)[] corners)
        {
            int baseIndex = mesh.VertexCount;
            var uvs = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) };
            for (int i = 0; i < 4; i++)
            {
                var p = new Vector3(corners[i].X * h.X, corners[i].Y * h.Y, corners[i].Z * h.Z) + center;
                mesh.AddVertex(p, normal, uvs[i]);
            }
            mesh.AddQuad(baseIndex, baseIndex + 1, baseIndex + 2, baseIndex + 3);
        }
    }

    private void RequirePnu()
    {
        if (Layout.VfSize != 8)
            throw new InvalidOperationException($"mesh layout {Layout} is not position/normal/uv");
    }
}

/// <summary>Triangle strip helpers (the engine stores strips in most shipped aircraft).</summary>
public static class TmbStrips
{
    /// <summary>Expands a strip into a triangle list, flipping winding on odd positions and dropping degenerates.</summary>
    public static uint[] Expand(ReadOnlySpan<uint> strip)
    {
        if (strip.Length < 3) return [];
        var triangles = new List<uint>(strip.Length * 3);
        for (int i = 0; i + 2 < strip.Length; i++)
        {
            uint a = strip[i], b = strip[i + 1], c = strip[i + 2];
            if (a == b || b == c || a == c) continue;
            if (i % 2 == 0)
            {
                triangles.Add(a);
                triangles.Add(b);
                triangles.Add(c);
            }
            else
            {
                triangles.Add(b);
                triangles.Add(a);
                triangles.Add(c);
            }
        }
        return triangles.ToArray();
    }

    /// <summary>Number of non-degenerate triangles a strip expands to (no allocation).</summary>
    public static int Count(ReadOnlySpan<uint> strip)
    {
        int count = 0;
        for (int i = 0; i + 2 < strip.Length; i++)
        {
            uint a = strip[i], b = strip[i + 1], c = strip[i + 2];
            if (a == b || b == c || a == c) continue;
            count++;
        }
        return count;
    }

    /// <summary>
    /// Builds a single continuous strip. Shipped files never contain restart markers
    /// (checked: 0 of 33,308 strip patches contain 0xFFFF and every index is below the vertex
    /// count), so a strip list is one strip; triangles that do not share the trailing edge
    /// cannot be represented and need <see cref="TmbPatchMode.IndexList"/>.
    /// </summary>
    public static uint[] Build(ReadOnlySpan<uint> triangles)
    {
        if (triangles.Length < 3) return [];
        var strip = new List<uint> { triangles[0], triangles[1], triangles[2] };
        for (int t = 3; t + 2 < triangles.Length; t += 3)
        {
            uint a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
            int n = strip.Count;
            bool append = n % 2 == 0
                ? strip[n - 2] == a && strip[n - 1] == b
                : strip[n - 2] == b && strip[n - 1] == a;
            if (!append)
                throw new InvalidOperationException(
                    $"triangle {t / 3} does not continue the strip; write the patch with TmbPatchMode.IndexList");
            strip.Add(c);
        }
        return strip.ToArray();
    }
}
