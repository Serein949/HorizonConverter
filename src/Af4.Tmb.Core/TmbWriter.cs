using AeroflyConv.Core.Tm;

namespace Af4.Tmb;

/// <summary>
/// Serialises a <see cref="TmbScene"/> back into an aircraft <c>.tmb</c>. The chunk order
/// mirrors the shipped files exactly (verified byte for byte over all 49 aircraft tmbs):
/// <code>
/// tmxglscene
///   material_list, geometry_list, reference_geometry_list, virtual_geometry_list
/// material: name, shader_hint, texture_list, uniform_list
/// texture:  channel, name, repeat_s, repeat_t, uvscaling
/// geometry: id, name, tag, matrix, mesh_collision, patch_list
/// patch:    num_faces, material_id, vf_size, vertex_attrib_size, vertex_attrib_offset,
///           vertices, index_list, strip_index_list
/// collision: point_list, face_indices_list
/// </code>
/// </summary>
public static class TmbWriter
{
    public const string TypeScene = "tmxglscene";
    public const string TypeMaterialList = "list_tmxglmaterial";
    public const string TypeGeometryList = "pointer_list_tmxglgeometry";
    public const string TypeReferenceList = "list_tmxglgeometry_reference";
    public const string TypeVirtualList = "list_tmxglgeometry_virtual";
    public const string TypeTexture = "list_tm_tmtexture_index_pair";
    public const string TypePatch = "list_tmxglpatch";

    /// <summary>Serialises to the inflated TM object stream (no file wrapper).</summary>
    public static byte[] ToPlain(TmbScene scene) => TmTree.Write([Build(scene)]);

    /// <summary>
    /// Serialises to a complete <c>.tmb</c> file. <paramref name="compress"/> writes the LZHAM
    /// container the game loads; <c>false</c> writes the bare chunk stream (debugging only).
    /// </summary>
    public static byte[] ToFile(TmbScene scene, bool compress = true) =>
        compress ? TmTree.WriteContainer([Build(scene)], true) : TmTree.Write([Build(scene)]);

    public static void Save(TmbScene scene, string path, bool compress = true)
    {
        string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllBytes(path, ToFile(scene, compress));
    }

    public static TmNode Build(TmbScene scene)
    {
        TmNode root = TmTree.Container(TypeScene, scene.Name);

        TmNode materials = TmTree.Container(TypeMaterialList, "material_list");
        foreach (TmbMaterial material in scene.Materials) AddItem(materials, BuildMaterial(material));
        root.Add(materials);

        TmNode geometries = TmTree.Container(TypeGeometryList, "geometry_list");
        foreach (TmbGeometry geometry in scene.Geometries) AddItem(geometries, BuildGeometry(geometry));
        root.Add(geometries);

        TmNode references = TmTree.Container(TypeReferenceList, "reference_geometry_list");
        foreach (TmbGeometryReference reference in scene.References)
        {
            var item = new TmNode(references.TypeId, references.NameId);
            foreach (TmNode child in reference.Children) item.Add(child);
            references.Add(item);
        }
        root.Add(references);

        root.Add(scene.VirtualList ?? TmTree.Container(TypeVirtualList, "virtual_geometry_list"));
        foreach (TmNode child in scene.UnknownRootChildren) root.Add(child);

        return root;
    }

    private static TmNode BuildMaterial(TmbMaterial material)
    {
        TmNode node = TmTree.Container(TypeMaterialList, "material_list");
        node.Add(TmTree.StringLeaf("string8u", "name", material.Name));
        node.Add(TmTree.StringLeaf("string8u", "shader_hint", material.ShaderHint));

        TmNode textures = TmTree.Container(TypeTexture, "texture_list");
        foreach (TmbTexture texture in material.Textures)
        {
            TmNode item = TmTree.Container(TypeTexture, "texture_list");
            item.Add(TmTree.StringLeaf("string8u", "channel", texture.Channel));
            item.Add(TmTree.StringLeaf("string8", "name", texture.Name));
            item.Add(Leaf("bool", "repeat_s", TmTree.BoolPayload(texture.RepeatS)));
            item.Add(Leaf("bool", "repeat_t", TmTree.BoolPayload(texture.RepeatT)));
            item.Add(Leaf("float32", "uvscaling", TmTree.Float32Payload(texture.UvScaling)));
            textures.Add(item);
        }
        node.Add(textures);

        TmNode uniforms = TmTree.Container("list_tm_shader_fixed_uniform", "uniform_list");
        foreach (TmNode uniform in material.Uniforms) AddItem(uniforms, uniform);
        node.Add(uniforms);

        return node;
    }

    private static TmNode BuildGeometry(TmbGeometry geometry)
    {
        TmNode node = TmTree.Container(TypeGeometryList, "geometry_list");
        node.Add(Leaf("int32", "id", TmTree.Int32Payload(geometry.Id)));
        node.Add(TmTree.StringLeaf("string8u", "name", geometry.Name));
        node.Add(Leaf("string8u", "tag", geometry.Tag.Length == 8 ? geometry.Tag : Pad8(geometry.Tag)));
        node.Add(Leaf("matrix4_float64", "matrix", TmTree.DoublesPayload(geometry.Matrix)));

        TmNode mesh = TmTree.Container("tmxglmesh", "mesh_collision");
        TmbCollisionMesh collision = geometry.Collision ?? new TmbCollisionMesh();
        mesh.Add(Leaf("list_vector3_float32", "point_list", TmTree.Floats32Payload(collision.Points)));
        mesh.Add(Leaf("uint32", "face_indices_list", TmTree.UInt32sPayload(collision.FaceIndices)));
        node.Add(mesh);

        TmNode patches = TmTree.Container(TypePatch, "patch_list");
        foreach (TmbPatch patch in geometry.Patches) AddItem(patches, BuildPatch(patch));
        node.Add(patches);

        return node;
    }

    private static TmNode BuildPatch(TmbPatch patch)
    {
        TmNode node = TmTree.Container(TypePatch, "patch_list");
        node.Add(Leaf("uint32", "num_faces", TmTree.UInt32Payload(patch.NumFaces)));
        node.Add(Leaf("int32", "material_id", TmTree.Int32Payload(patch.MaterialId)));
        node.Add(Leaf("int32", "vf_size", TmTree.Int32Payload(patch.Layout.VfSize)));
        node.Add(Leaf("int32", "vertex_attrib_size", TmTree.Int32sPayload(patch.Layout.Size)));
        node.Add(Leaf("int32", "vertex_attrib_offset", TmTree.Int32sPayload(patch.Layout.Offset)));
        node.Add(Leaf("float32", "vertices", TmTree.Floats32Payload(patch.Vertices)));
        node.Add(Leaf("uint32", "index_list", TmTree.UInt32sPayload(patch.Indices)));
        node.Add(Leaf("uint32", "strip_index_list", TmTree.UInt32sPayload(patch.StripIndices)));
        return node;
    }

    /// <summary>
    /// Writes an empty payload as an empty container: the shipped files store empty
    /// <c>index_list</c> / <c>uniform_list</c> leaves with header size 32, not 40.
    /// </summary>
    private static TmNode Leaf(string type, string name, byte[] payload)
    {
        TmNode node = TmTree.Leaf(type, name, payload);
        if (payload.Length == 0) node.RawHeaderSize = TmFormats.ChunkHeaderSize;
        return node;
    }

    private static void AddItem(TmNode list, TmNode built)
    {
        // List items reuse the list's type/name ids; the engine tells them apart by position.
        var item = new TmNode(list.TypeId, list.NameId);
        item.Children.AddRange(built.Children);
        item.Payload = built.Payload;
        list.Add(item);
    }

    private static byte[] Pad8(byte[] payload)
    {
        var tag = new byte[8];
        payload.AsSpan(0, Math.Min(8, payload.Length)).CopyTo(tag);
        return tag;
    }
}
