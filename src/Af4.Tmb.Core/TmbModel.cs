using AeroflyConv.Core.Tm;

namespace Af4.Tmb;

/// <summary>
/// Object model of a <c>tmxglscene</c> container as shipped in aircraft <c>.tmb</c> files:
/// a material list, a flat list of geometries (each with its own 4x4 matrix, optional
/// collision mesh and one or more triangle patches), plus the reference/virtual lists that
/// some aircraft use.
/// </summary>
public sealed class TmbScene
{
    /// <summary>Name of the scene root chunk. Aircraft files use an empty name.</summary>
    public string Name { get; set; } = "";

    public List<TmbMaterial> Materials { get; } = new();
    public List<TmbGeometry> Geometries { get; } = new();
    public List<TmbGeometryReference> References { get; } = new();

    /// <summary>The <c>virtual_geometry_list</c> node, kept verbatim (always empty in shipped files).</summary>
    public TmNode? VirtualList { get; set; }

    /// <summary>Any root child this model does not understand, kept verbatim for round trips.</summary>
    public List<TmNode> UnknownRootChildren { get; } = new();

    public TmbMaterial? Material(string name) =>
        Materials.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.Ordinal));

    public int TriangleCount => Geometries.Sum(g => g.TriangleCount);

    public int VertexCount => Geometries.Sum(g => g.Patches.Sum(p => p.VertexCount));

    /// <summary>Adds a material unless an equal instance is already present, and returns its index.</summary>
    public int AddMaterial(TmbMaterial material)
    {
        int index = Materials.IndexOf(material);
        if (index >= 0) return index;
        Materials.Add(material);
        return Materials.Count - 1;
    }
}

/// <summary>One entry of <c>material_list</c>: a shader hint plus the texture channels it binds.</summary>
public sealed class TmbMaterial
{
    public string Name { get; set; } = "";
    public string ShaderHint { get; set; } = "";
    public List<TmbTexture> Textures { get; } = new();

    /// <summary>Uniform chunks, preserved verbatim (empty in every shipped aircraft file).</summary>
    public List<TmNode> Uniforms { get; } = new();

    public TmbTexture? Texture(string channel) =>
        Textures.FirstOrDefault(t => string.Equals(t.Channel, channel, StringComparison.OrdinalIgnoreCase));
}

/// <summary>One <c>channel / name</c> pair of a material. <see cref="Name"/> is a texture basename (no extension).</summary>
public sealed class TmbTexture
{
    public string Channel { get; set; } = "";
    public string Name { get; set; } = "";
    public bool RepeatS { get; set; }
    public bool RepeatT { get; set; }
    public float UvScaling { get; set; } = 1f;
}

/// <summary>The 8 slot vertex layout of a patch, mirroring the engine's attribute table.</summary>
public sealed class TmbVertexLayout
{
    /// <summary>Component count per attribute slot; 0 means the slot is unused.</summary>
    public int[] Size { get; } = new int[8];

    /// <summary>Float offset of each attribute slot inside a vertex; -1 for unused slots.</summary>
    public int[] Offset { get; } = new int[8];

    /// <summary>Floats per vertex (<c>vf_size</c>).</summary>
    public int VfSize { get; set; }

    public TmbVertexLayout Clone()
    {
        var clone = new TmbVertexLayout { VfSize = VfSize };
        Array.Copy(Size, clone.Size, 8);
        Array.Copy(Offset, clone.Offset, 8);
        return clone;
    }

    public static TmbVertexLayout FromArrays(int vfSize, int[] size, int[] offset)
    {
        var layout = new TmbVertexLayout { VfSize = vfSize };
        for (int i = 0; i < 8 && i < size.Length; i++) layout.Size[i] = size[i];
        for (int i = 0; i < 8 && i < offset.Length; i++) layout.Offset[i] = offset[i];
        return layout;
    }

    public override string ToString() =>
        $"vf={VfSize} size=[{string.Join(",", Size)}] offset=[{string.Join(",", Offset)}]";
}

/// <summary>One <c>tmxglgeometry</c> entry: name, matrix, optional collision mesh, triangle patches.</summary>
public sealed class TmbGeometry
{
    /// <summary>Engine id, 1000 + index in the shipped files.</summary>
    public int Id { get; set; }

    /// <summary>Name referenced by tmd <c>GeometryList</c> fields (space separated, no extension).</summary>
    public string Name { get; set; } = "";

    /// <summary>Raw 8 byte tag (<c>string8u</c> payload with an empty string in every shipped file).</summary>
    public byte[] Tag { get; set; } = new byte[8];

    /// <summary>Row major 4x4 transform, 16 doubles.</summary>
    public double[] Matrix { get; set; } = Identity();

    public TmbCollisionMesh? Collision { get; set; }
    public List<TmbPatch> Patches { get; } = new();

    public int TriangleCount => Patches.Sum(p => p.TriangleCount);

    public static double[] Identity() => [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];
}

/// <summary>One <c>tmxglpatch</c>: one vertex buffer, one index list (or a triangle strip list), one material.</summary>
public sealed class TmbPatch
{
    public int MaterialId { get; set; }
    public TmbVertexLayout Layout { get; set; } = TmbGeometryConventions.PositionNormalUv();

    /// <summary>Interleaved vertex data, <see cref="TmbVertexLayout.VfSize"/> floats per vertex.</summary>
    public float[] Vertices { get; set; } = [];

    /// <summary>Triangle list indices. Empty when the patch uses <see cref="StripIndices"/>.</summary>
    public uint[] Indices { get; set; } = [];

    /// <summary>Triangle strip indices (alternating winding). Empty when the patch uses <see cref="Indices"/>.</summary>
    public uint[] StripIndices { get; set; } = [];

    /// <summary>Face count as stored in the file (see <see cref="TmbGeometryConventions.FaceCount"/>).</summary>
    public uint NumFaces { get; set; }

    public int VertexCount => Layout.VfSize > 0 ? Vertices.Length / Layout.VfSize : 0;

    /// <summary>Floats per vertex (<c>vf_size</c>). Shorthand for <c>Layout.VfSize</c>.</summary>
    public int VertexSize => Layout.VfSize;

    /// <summary>Per-slot component counts. Shorthand for <c>Layout.Size</c>.</summary>
    public int[] AttribSize => Layout.Size;

    /// <summary>Per-slot float offsets, -1 when unused. Shorthand for <c>Layout.Offset</c>.</summary>
    public int[] AttribOffset => Layout.Offset;

    /// <summary>
    /// Triangles after expanding the strip, without the degenerate zero-area triangles that only
    /// stitch strip segments together. This is the number the OBJ exporter writes.
    /// </summary>
    public int TriangleCount => Indices.Length > 0 ? Indices.Length / 3 : TmbStrips.Count(StripIndices);
}

/// <summary>Convex point cloud used for clickspots / collision on a geometry.</summary>
public sealed class TmbCollisionMesh
{
    /// <summary>Flat xyz triples.</summary>
    public float[] Points { get; set; } = [];
    public uint[] FaceIndices { get; set; } = [];

    public int PointCount => Points.Length / 3;
}

/// <summary>Entry of <c>reference_geometry_list</c> (present in 658 places across the aircraft set).</summary>
public sealed class TmbGeometryReference
{
    public string Name { get; set; } = "";
    public double[] Matrix { get; set; } = TmbGeometry.Identity();

    /// <summary>All children in file order, kept verbatim (two field ids are not in the id table yet).</summary>
    public List<TmNode> Children { get; } = new();
}

public sealed class TmbFormatException(string message, string? path = null) : Exception(
    path is null ? message : $"{path}: {message}");
