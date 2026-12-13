using System.Buffers.Binary;
using System.Text;
using AeroflyConv.Core.Tm;

namespace Af4.Tmb;

/// <summary>
/// Reads a <c>tmxglscene</c> tree (the inflated payload of an aircraft <c>.tmb</c>) into
/// <see cref="TmbScene"/>. Unknown children are preserved so that reading and writing a
/// shipped file reproduces it exactly.
/// </summary>
public static class TmbReader
{
    private const string TypeScene = "tmxglscene";
    private const string TypeMaterialList = "list_tmxglmaterial";
    private const string TypeGeometryList = "pointer_list_tmxglgeometry";
    private const string TypeReferenceList = "list_tmxglgeometry_reference";
    private const string TypeVirtualList = "list_tmxglgeometry_virtual";

    public static TmbScene Load(string path) => Parse(File.ReadAllBytes(path));

    /// <summary>Parses a compressed or plain .tmb file.</summary>
    public static TmbScene Parse(byte[] fileBytes) => FromNodes(TmTree.Parse(TmCompress.InflateFile(fileBytes)), null);

    /// <summary>Parses an already inflated TM object stream ("plain" bytes).</summary>
    public static TmbScene ParsePlain(byte[] plain) => FromNodes(TmTree.Parse(plain), null);

    /// <summary>One-line summary of a scene, used by the CLI's <c>--info</c>.</summary>
    public static string FormatStats(TmbScene scene) =>
        $"{scene.Materials.Count} materials, {scene.Geometries.Count} parts, " +
        $"{scene.TriangleCount:N0} triangles, {scene.VertexCount:N0} vertices";

    public static TmbScene FromNodes(List<TmNode> roots, string? path)
    {
        if (roots.Count != 1)
            throw new TmbFormatException($"expected exactly one root chunk, found {roots.Count}", path);

        TmNode root = roots[0];
        if (Name(root) != TypeScene)
            throw new TmbFormatException($"root chunk is {Name(root)}, expected {TypeScene}", path);

        var scene = new TmbScene { Name = NameName(root.NameId) == "" ? "" : NameName(root.NameId) };

        foreach (TmNode child in root.Children)
        {
            switch (Name(child))
            {
                case TypeMaterialList:
                    foreach (TmNode item in Items(child))
                        scene.Materials.Add(ReadMaterial(item, path));
                    break;
                case TypeGeometryList:
                    foreach (TmNode item in Items(child))
                        scene.Geometries.Add(ReadGeometry(item, path));
                    break;
                case TypeReferenceList:
                    foreach (TmNode item in Items(child))
                        scene.References.Add(ReadReference(item, path));
                    break;
                case TypeVirtualList:
                    scene.VirtualList = child;
                    break;
                default:
                    scene.UnknownRootChildren.Add(child);
                    break;
            }
        }

        return scene;
    }

    // ------------------------------------------------------------------ items

    /// <summary>List items reuse the list's own type and name ids.</summary>
    public static IEnumerable<TmNode> Items(TmNode list) =>
        list.Children.Where(c => c.TypeId == list.TypeId && c.NameId == list.NameId);

    // ------------------------------------------------------------------ entities

    private static TmbMaterial ReadMaterial(TmNode node, string? path)
    {
        var material = new TmbMaterial();
        foreach (TmNode child in node.Children)
        {
            switch (Field(child))
            {
                case "name":
                    material.Name = Str(child);
                    break;
                case "shader_hint":
                    material.ShaderHint = Str(child);
                    break;
                case "texture_list":
                    foreach (TmNode item in Items(child))
                        material.Textures.Add(ReadTexture(item, path));
                    break;
                case "uniform_list":
                    foreach (TmNode item in Items(child)) material.Uniforms.Add(item);
                    break;
                default:
                    throw new TmbFormatException($"unexpected material child {Descriptor(child)}", path);
            }
        }

        return material;
    }

    private static TmbTexture ReadTexture(TmNode node, string? path)
    {
        var texture = new TmbTexture();
        foreach (TmNode child in node.Children)
        {
            switch (Field(child))
            {
                case "channel":
                    texture.Channel = Str(child);
                    break;
                case "name":
                    texture.Name = Str(child);
                    break;
                case "repeat_s":
                    texture.RepeatS = Bool(child);
                    break;
                case "repeat_t":
                    texture.RepeatT = Bool(child);
                    break;
                case "uvscaling":
                    texture.UvScaling = Float(child);
                    break;
                default:
                    throw new TmbFormatException($"unexpected texture child {Descriptor(child)}", path);
            }
        }

        return texture;
    }

    private static TmbGeometry ReadGeometry(TmNode node, string? path)
    {
        var geometry = new TmbGeometry();
        foreach (TmNode child in node.Children)
        {
            switch (Field(child))
            {
                case "id":
                    geometry.Id = Int32(child);
                    break;
                case "name":
                    geometry.Name = Str(child);
                    break;
                case "tag":
                    geometry.Tag = child.Payload.Length >= 8 ? child.Payload[..8] : Pad8(child.Payload);
                    break;
                case "matrix":
                    geometry.Matrix = Doubles(child);
                    break;
                case "mesh_collision":
                    geometry.Collision = ReadCollision(child, path);
                    break;
                case "patch_list":
                    foreach (TmNode item in Items(child))
                        geometry.Patches.Add(ReadPatch(item, path));
                    break;
                default:
                    throw new TmbFormatException($"unexpected geometry child {Descriptor(child)}", path);
            }
        }

        return geometry;
    }

    private static TmbCollisionMesh ReadCollision(TmNode node, string? path)
    {
        var mesh = new TmbCollisionMesh();
        foreach (TmNode child in node.Children)
        {
            switch (Field(child))
            {
                case "point_list":
                    mesh.Points = Floats(child);
                    break;
                case "face_indices_list":
                    mesh.FaceIndices = UInt32s(child);
                    break;
                default:
                    throw new TmbFormatException($"unexpected mesh_collision child {Descriptor(child)}", path);
            }
        }

        return mesh;
    }

    private static TmbPatch ReadPatch(TmNode node, string? path)
    {
        var patch = new TmbPatch();
        int[] size = new int[8], offset = new int[8];
        foreach (TmNode child in node.Children)
        {
            switch (Field(child))
            {
                case "material_id":
                    patch.MaterialId = Int32(child);
                    break;
                case "vf_size":
                    patch.Layout.VfSize = Int32(child);
                    break;
                case "vertex_attrib_size":
                    size = Int32s(child, 8);
                    break;
                case "vertex_attrib_offset":
                    offset = Int32s(child, 8);
                    break;
                case "vertices":
                    patch.Vertices = Floats(child);
                    break;
                case "index_list":
                    patch.Indices = UInt32s(child);
                    break;
                case "strip_index_list":
                    patch.StripIndices = UInt32s(child);
                    break;
                case "num_faces":
                    patch.NumFaces = (uint)Int64(child);
                    break;
                default:
                    throw new TmbFormatException($"unexpected patch child {Descriptor(child)}", path);
            }
        }

        for (int i = 0; i < 8; i++)
        {
            patch.Layout.Size[i] = size[i];
            patch.Layout.Offset[i] = offset[i];
        }
        return patch;
    }

    private static TmbGeometryReference ReadReference(TmNode node, string? path)
    {
        var reference = new TmbGeometryReference();
        foreach (TmNode child in node.Children)
        {
            reference.Children.Add(child);
            switch (NameName(child.NameId))
            {
                case "name":
                    reference.Name = Str(child);
                    break;
                case "matrix":
                    reference.Matrix = Doubles(child);
                    break;
            }
        }

        return reference;
    }

    // ------------------------------------------------------------------ payload helpers

    public static string Name(TmNode node) => TmTree.TypeName(node.TypeId);

    public static string NameName(ulong id) => TmTree.NameName(id);

    private static string Descriptor(TmNode node) => $"{Name(node)}/{TmTree.NameName(node.NameId)}";
    /// <summary>Field name of a child node (the type id names the value type, the name id names the field).</summary>
    private static string Field(TmNode node) => TmTree.NameName(node.NameId);

    public static string Str(TmNode node)
    {
        byte[] p = node.Payload;
        if (p.Length < 8) return "";
        ulong n = BinaryPrimitives.ReadUInt64LittleEndian(p);
        if (n > (ulong)(p.Length - 8)) return "";
        return Encoding.ASCII.GetString(p, 8, (int)n);
    }

    public static int Int32(TmNode node) =>
        node.Payload.Length >= 4 ? BinaryPrimitives.ReadInt32LittleEndian(node.Payload) : 0;

    public static long Int64(TmNode node) =>
        node.Payload.Length >= 8 ? (long)BinaryPrimitives.ReadUInt64LittleEndian(node.Payload)
        : node.Payload.Length >= 4 ? BinaryPrimitives.ReadUInt32LittleEndian(node.Payload) : 0;

    public static bool Bool(TmNode node) => node.Payload.Length >= 1 && node.Payload[0] != 0;

    public static float Float(TmNode node) =>
        node.Payload.Length >= 4 ? BinaryPrimitives.ReadSingleLittleEndian(node.Payload) : 0f;

    public static float[] Floats(TmNode node)
    {
        int n = node.Payload.Length / 4;
        var values = new float[n];
        for (int i = 0; i < n; i++) values[i] = BinaryPrimitives.ReadSingleLittleEndian(node.Payload.AsSpan(i * 4, 4));
        return values;
    }

    public static uint[] UInt32s(TmNode node)
    {
        int n = node.Payload.Length / 4;
        var values = new uint[n];
        for (int i = 0; i < n; i++) values[i] = BinaryPrimitives.ReadUInt32LittleEndian(node.Payload.AsSpan(i * 4, 4));
        return values;
    }

    public static int[] Int32s(TmNode node, int count)
    {
        var values = new int[count];
        int n = Math.Min(count, node.Payload.Length / 4);
        for (int i = 0; i < n; i++) values[i] = BinaryPrimitives.ReadInt32LittleEndian(node.Payload.AsSpan(i * 4, 4));
        return values;
    }

    public static double[] Doubles(TmNode node)
    {
        int n = node.Payload.Length / 8;
        var values = new double[n];
        for (int i = 0; i < n; i++) values[i] = BinaryPrimitives.ReadDoubleLittleEndian(node.Payload.AsSpan(i * 8, 8));
        return values;
    }

    private static byte[] Pad8(byte[] payload)
    {
        var tag = new byte[8];
        payload.AsSpan(0, Math.Min(8, payload.Length)).CopyTo(tag);
        return tag;
    }
}
