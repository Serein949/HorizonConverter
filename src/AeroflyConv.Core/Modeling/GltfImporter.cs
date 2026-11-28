using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using AeroflyConv.Core.Aerofly;

namespace AeroflyConv.Core.Modeling;

/// <summary>
/// Reads glTF 2.0 (.gltf + .bin, or a self-contained .glb) into an Aerofly scene graph.
/// Every node that carries a mesh becomes one part, named after the node (or the mesh, or
/// "part_N"); nodes keep their world transform, so the hierarchy collapses into flat parts.
/// Geometry only - no animation, no tags beyond <see cref="ModelImportOptions.DefaultTag"/>.
/// </summary>
public static class GltfImporter
{
    private sealed class Doc
    {
        public required JsonElement Root { get; init; }
        public required IReadOnlyList<Buffer> Buffers { get; init; }
        public required IReadOnlyList<BufferView> Views { get; init; }
        public required IReadOnlyList<JsonElement> Accessors { get; init; }
        public required IReadOnlyList<JsonElement> Meshes { get; init; }
        public required IReadOnlyList<JsonElement> Nodes { get; init; }
        public required IReadOnlyList<JsonElement> Materials { get; init; }
        public required IReadOnlyList<JsonElement> Textures { get; init; }
        public required IReadOnlyList<JsonElement> Images { get; init; }
        public required string Folder { get; init; }
    }

    private sealed record Buffer(byte[] Data);

    private sealed record BufferView(byte[] Data, int Stride);

    private sealed record Primitive(
        float[] Positions,
        float[]? Normals,
        float[]? Uvs,
        uint[] Indices,
        int Material);

    public static ModelImportResult Read(string path, ModelImportOptions options)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
        (JsonElement root, byte[]? bin) = LoadDocument(path);
        Doc doc = BuildDocument(root, folder, bin, options);
        var result = new ModelImportResult();
        string shaderHint = string.IsNullOrWhiteSpace(options.ShaderHint) ? "standard exterior" : options.ShaderHint;

        var materialIndex = new Dictionary<int, int>();
        var imageElements = new List<JsonElement>();
        var imageNames = new Dictionary<int, string>();
        int partIndex = 0;

        foreach ((JsonElement node, Matrix4x4 world) in EnumerateMeshes(doc))
        {
            JsonElement mesh = doc.Meshes[node.GetProperty("mesh").GetInt32()];
            string partName = Name(node) ?? Name(mesh) ?? $"part_{partIndex}";
            var geometry = new TmbGeometry
            {
                Id = 1000 + result.Scene.Geometries.Count,
                Name = Sanitise(partName),
                Tag = options.DefaultTag ?? "",
            };

            var byMaterial = new Dictionary<int, List<Primitive>>();
            var order = new List<int>();
            foreach (JsonElement primitive in Elements(mesh, "primitives"))
            {
                int mode = Int(primitive, "mode", 4);
                if (mode != 4) { options.Log?.Invoke($"skip {(mode == 5 ? "triangle strip" : mode == 6 ? "triangle fan" : "primitive mode " + mode)} in {partName}"); continue; }

                Primitive? read = ReadPrimitive(doc, primitive);
                if (read is null) continue;
                if (!byMaterial.TryGetValue(read.Material, out List<Primitive>? list))
                {
                    list = [];
                    byMaterial[read.Material] = list;
                    order.Add(read.Material);
                }
                list.Add(read);
            }

            // Primitives of the same material are merged into one patch, like the OBJ importer does.
            foreach (int material in order)
            {
                if (!materialIndex.TryGetValue(material, out int mi))
                {
                    mi = result.Scene.Materials.Count;
                    materialIndex[material] = mi;
                    result.Scene.Materials.Add(BuildMaterial(doc, material, shaderHint, result.Textures, imageNames, imageElements));
                }
                TmbPatch patch = BuildPatch(byMaterial[material], mi, world, options, geometry.Name, result.Warnings);
                if (patch.NumFaces > 0) geometry.Patches.Add(patch);
            }

            partIndex++;
            if (geometry.Patches.Count == 0) continue;
            result.Scene.Geometries.Add(geometry);
            if (options.BuildCollision) BuildCollision(geometry);
        }

        result.Warnings.Insert(0, $"{result.Parts} parts, {result.Triangles:N0} triangles, " +
                                   $"{result.Scene.Materials.Count} materials, {result.Textures.Count} textures");
        return result;
    }

    // ------------------------------------------------------------------ document

    private static (JsonElement Root, byte[]? Bin) LoadDocument(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        if (data.Length >= 12 && data[0] == 'g' && data[1] == 'l' && data[2] == 'T' && data[3] == 'F')
        {
            int offset = 12;
            JsonElement? json = null;
            byte[]? bin = null;
            while (offset + 8 <= data.Length)
            {
                int length = BitConverter.ToInt32(data, offset);
                int type = BitConverter.ToInt32(data, offset + 4);
                offset += 8;
                if (length < 0 || offset + length > data.Length) break;
                if (type == 0x4E4F534A) json = JsonDocument.Parse(data.AsMemory(offset, length)).RootElement.Clone();
                else if (type == 0x004E4942) bin = data[offset..(offset + length)];
                offset += length;
                offset = (offset + 3) & ~3;
            }
            if (json is null) throw new AeroflyFormatException("glb has no JSON chunk");
            return (json.Value, bin);
        }

        using JsonDocument doc = JsonDocument.Parse(data);
        return (doc.RootElement.Clone(), null);
    }

    private static Doc BuildDocument(JsonElement root, string folder, byte[]? bin, ModelImportOptions options)
    {
        var buffers = new List<Buffer>();
        int index = 0;
        foreach (JsonElement element in Elements(root, "buffers"))
        {
            byte[]? bytes = bin is not null && index == 0 && !element.TryGetProperty("uri", out _)
                ? bin
                : ReadUri(element, "uri", folder);
            if (bytes is null)
            {
                options.Log?.Invoke($"buffer {index} is missing; geometry using it will be skipped");
                bytes = [];
            }
            buffers.Add(new Buffer(bytes));
            index++;
        }

        var views = new List<BufferView>();
        foreach (JsonElement element in Elements(root, "bufferViews"))
        {
            int buffer = Int(element, "buffer", 0);
            int offset = Int(element, "byteOffset", 0);
            int length = Int(element, "byteLength", 0);
            int stride = Int(element, "byteStride", 0);
            byte[] source = buffer >= 0 && buffer < buffers.Count ? buffers[buffer].Data : [];
            if (offset < 0 || length < 0 || offset + length > source.Length)
            {
                views.Add(new BufferView([], stride));
                continue;
            }
            views.Add(new BufferView(source[offset..(offset + length)], stride));
        }

        return new Doc
        {
            Root = root,
            Buffers = buffers,
            Views = views,
            Accessors = [.. Elements(root, "accessors")],
            Meshes = [.. Elements(root, "meshes")],
            Nodes = [.. Elements(root, "nodes")],
            Materials = [.. Elements(root, "materials")],
            Textures = [.. Elements(root, "textures")],
            Images = [.. Elements(root, "images")],
            Folder = folder,
        };
    }

    private static byte[]? ReadUri(JsonElement element, string property, string folder)
    {
        if (!element.TryGetProperty(property, out JsonElement uri) || uri.ValueKind != JsonValueKind.String) return null;
        string text = uri.GetString() ?? "";
        if (text.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            int comma = text.IndexOf(',');
            if (comma < 0) return null;
            return Convert.FromBase64String(text[(comma + 1)..]);
        }
        string full = Path.GetFullPath(Path.Combine(folder, Uri.UnescapeDataString(text)));
        return File.Exists(full) ? File.ReadAllBytes(full) : null;
    }

    // ------------------------------------------------------------------ nodes

    private static IEnumerable<(JsonElement Node, Matrix4x4 World)> EnumerateMeshes(Doc doc)
    {
        var roots = new List<int>();
        if (doc.Root.TryGetProperty("scenes", out JsonElement scenes))
        {
            int sceneIndex = Int(doc.Root, "scene", 0);
            JsonElement[] list = [.. scenes.EnumerateArray()];
            if (sceneIndex >= 0 && sceneIndex < list.Length && list[sceneIndex].TryGetProperty("nodes", out JsonElement nodes))
                foreach (JsonElement node in nodes.EnumerateArray()) roots.Add(node.GetInt32());
        }
        if (roots.Count == 0)
            for (int i = 0; i < doc.Nodes.Count; i++) roots.Add(i);

        var visited = new HashSet<int>();
        var stack = new Stack<(int Index, Matrix4x4 Parent)>();
        for (int i = roots.Count - 1; i >= 0; i--) stack.Push((roots[i], Matrix4x4.Identity));

        while (stack.Count > 0)
        {
            (int index, Matrix4x4 parent) = stack.Pop();
            if (index < 0 || index >= doc.Nodes.Count || !visited.Add(index)) continue;
            JsonElement node = doc.Nodes[index];
            Matrix4x4 world = LocalMatrix(node) * parent;
            if (node.TryGetProperty("mesh", out JsonElement mesh) && mesh.ValueKind == JsonValueKind.Number)
                yield return (node, world);
            if (node.TryGetProperty("children", out JsonElement children))
            {
                JsonElement[] childList = [.. children.EnumerateArray()];
                for (int i = childList.Length - 1; i >= 0; i--)
                    if (childList[i].ValueKind == JsonValueKind.Number) stack.Push((childList[i].GetInt32(), world));
            }
        }
    }

    private static Matrix4x4 LocalMatrix(JsonElement node)
    {
        if (node.TryGetProperty("matrix", out JsonElement matrix) && matrix.ValueKind == JsonValueKind.Array)
        {
            Span<float> values = stackalloc float[16];
            int i = 0;
            foreach (JsonElement value in matrix.EnumerateArray())
            {
                if (i >= 16) break;
                values[i++] = value.GetSingle();
            }
            // glTF stores column-major; System.Numerics wants row-major.
            return new Matrix4x4(values[0], values[4], values[8], values[12],
                                 values[1], values[5], values[9], values[13],
                                 values[2], values[6], values[10], values[14],
                                 values[3], values[7], values[11], values[15]);
        }

        Vector3 translation = Vector(node, "translation", Vector3.Zero);
        Vector3 scale = Vector(node, "scale", Vector3.One);
        (float x, float y, float z, float w) q = Quaternion(node);
        var rotation = new Quaternion(q.x, q.y, q.z, q.w);
        return Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(translation);
    }

    private static Vector3 Vector(JsonElement element, string property, Vector3 fallback)
    {
        if (!element.TryGetProperty(property, out JsonElement array) || array.ValueKind != JsonValueKind.Array) return fallback;
        Span<float> values = stackalloc float[3];
        int i = 0;
        foreach (JsonElement value in array.EnumerateArray())
        {
            if (i >= 3) break;
            values[i++] = value.GetSingle();
        }
        return i == 3 ? new Vector3(values[0], values[1], values[2]) : fallback;
    }

    private static (float, float, float, float) Quaternion(JsonElement node)
    {
        if (!node.TryGetProperty("rotation", out JsonElement array) || array.ValueKind != JsonValueKind.Array)
            return (0, 0, 0, 1);
        Span<float> values = stackalloc float[4];
        int i = 0;
        foreach (JsonElement value in array.EnumerateArray())
        {
            if (i >= 4) break;
            values[i++] = value.GetSingle();
        }
        return i == 4 ? (values[0], values[1], values[2], values[3]) : (0, 0, 0, 1);
    }

    // ------------------------------------------------------------------ geometry

    private static Primitive? ReadPrimitive(Doc doc, JsonElement primitive)
    {
        if (!primitive.TryGetProperty("attributes", out JsonElement attributes)) return null;
        float[]? positions = ReadAccessor(doc, attributes, "POSITION");
        if (positions is null || positions.Length < 9) return null;

        float[]? normals = ReadAccessor(doc, attributes, "NORMAL");
        float[]? uvs = ReadAccessor(doc, attributes, "TEXCOORD_0");
        uint[] indices;
        if (primitive.TryGetProperty("indices", out JsonElement indexElement) && indexElement.ValueKind == JsonValueKind.Number)
            indices = ReadIndices(doc, indexElement.GetInt32());
        else
            indices = [.. Enumerable.Range(0, positions.Length / 3).Select(i => (uint)i)];

        int material = Int(primitive, "material", -1);
        return new Primitive(positions, normals, uvs, indices, material);
    }

    private static float[]? ReadAccessor(Doc doc, JsonElement attributes, string name)
    {
        if (!attributes.TryGetProperty(name, out JsonElement accessor) || accessor.ValueKind != JsonValueKind.Number) return null;
        int index = accessor.GetInt32();
        if (index < 0 || index >= doc.Accessors.Count) return null;
        return ReadFloatAccessor(doc, doc.Accessors[index]);
    }

    private static float[]? ReadFloatAccessor(Doc doc, JsonElement accessor)
    {
        int count = Int(accessor, "count", 0);
        int componentType = Int(accessor, "componentType", 5126);
        string type = accessor.TryGetProperty("type", out JsonElement typeElement) ? typeElement.GetString() ?? "SCALAR" : "SCALAR";
        int components = type switch { "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, _ => 1 };
        if (count <= 0) return null;
        if (!accessor.TryGetProperty("bufferView", out JsonElement viewElement) || viewElement.ValueKind != JsonValueKind.Number)
            return null;
        int viewIndex = viewElement.GetInt32();
        if (viewIndex < 0 || viewIndex >= doc.Views.Count) return null;
        BufferView view = doc.Views[viewIndex];
        if (view.Data.Length == 0) return null;

        int offset = Int(accessor, "byteOffset", 0);
        int elementSize = componentType switch
        {
            5120 or 5121 => 1,
            5122 or 5123 => 2,
            _ => 4,
        };
        int stride = view.Stride > 0 ? view.Stride : components * elementSize;
        // glTF: integer components are only usable as floats when `normalized` is set
        // (Blender's "compression" / KHR_mesh_quantization writes normals and UVs this way).
        bool normalized = accessor.TryGetProperty("normalized", out JsonElement normalizedElement)
            && normalizedElement.ValueKind == JsonValueKind.True;
        double divisor = normalized
            ? componentType switch
            {
                5120 => 127.0,
                5121 => 255.0,
                5122 => 32767.0,
                5123 => 65535.0,
                5125 => 4294967295.0,
                _ => 1.0,
            }
            : 1.0;
        var result = new float[count * components];
        for (int i = 0; i < count; i++)
        {
            int start = offset + i * stride;
            for (int c = 0; c < components; c++)
            {
                int at = start + c * elementSize;
                if (at + elementSize > view.Data.Length) return result;
                double raw = componentType switch
                {
                    5120 => (sbyte)view.Data[at],
                    5121 => view.Data[at],
                    5122 => BitConverter.ToInt16(view.Data, at),
                    5123 => BitConverter.ToUInt16(view.Data, at),
                    5125 => BitConverter.ToUInt32(view.Data, at),
                    _ => BitConverter.ToSingle(view.Data, at),
                };
                result[i * components + c] = (float)(raw / divisor);
            }
        }
        return result;
    }

    private static uint[] ReadIndices(Doc doc, int accessorIndex)
    {
        if (accessorIndex < 0 || accessorIndex >= doc.Accessors.Count) return [];
        JsonElement accessor = doc.Accessors[accessorIndex];
        int count = Int(accessor, "count", 0);
        int componentType = Int(accessor, "componentType", 5123);
        if (count <= 0) return [];
        if (!accessor.TryGetProperty("bufferView", out JsonElement viewElement) || viewElement.ValueKind != JsonValueKind.Number) return [];
        int viewIndex = viewElement.GetInt32();
        if (viewIndex < 0 || viewIndex >= doc.Views.Count) return [];
        BufferView view = doc.Views[viewIndex];
        int offset = Int(accessor, "byteOffset", 0);
        int elementSize = componentType is 5121 ? 1 : componentType is 5123 ? 2 : 4;
        var indices = new uint[count];
        for (int i = 0; i < count; i++)
        {
            int at = offset + i * elementSize;
            if (at + elementSize > view.Data.Length) { Array.Resize(ref indices, i); break; }
            indices[i] = componentType switch
            {
                5121 => view.Data[at],
                5123 => BitConverter.ToUInt16(view.Data, at),
                _ => BitConverter.ToUInt32(view.Data, at),
            };
        }
        return indices;
    }

    private static TmbPatch BuildPatch(List<Primitive> primitives, int materialIndex, Matrix4x4 world,
        ModelImportOptions options, string partName, List<string> warnings)
    {
        var map = new Dictionary<(ulong, ulong, ulong, ulong, ulong, ulong), int>(1024);
        var verts = new List<float>(4096);
        var indices = new List<uint>(4096);

        Matrix4x4 normalMatrix = world;
        if (Matrix4x4.Invert(world, out Matrix4x4 inverse))
            normalMatrix = Matrix4x4.Transpose(inverse);

        foreach (Primitive primitive in primitives)
        {
            int vertexCount = primitive.Positions.Length / 3;
            for (int i = 0; i + 2 < primitive.Indices.Length; i += 3)
            {
                uint a = primitive.Indices[i], b = primitive.Indices[i + 1], c = primitive.Indices[i + 2];
                if (a >= vertexCount || b >= vertexCount || c >= vertexCount) continue;
                if (options.ReverseWinding) (b, c) = (c, b);
                indices.Add((uint)Emit(a));
                indices.Add((uint)Emit(b));
                indices.Add((uint)Emit(c));
            }

            int Emit(uint vertex)
            {
                float u = 0f, v = 0f;
                if (primitive.Uvs is { } uvs && (int)vertex * 2 + 1 < uvs.Length)
                {
                    u = uvs[vertex * 2];
                    v = uvs[vertex * 2 + 1];
                    if (options.FlipV) v = 1f - v;
                }

                // glTF is Y-up right handed; Aerofly (and the OBJ importer) work in Z-up.
                // Blender writes (x, z, -y), so the inverse is (x, -z, y) - a rotation, no mirroring.
                var position = Vector3.Transform(new Vector3(primitive.Positions[vertex * 3],
                    primitive.Positions[vertex * 3 + 1], primitive.Positions[vertex * 3 + 2]), world);
                position = new Vector3(position.X, -position.Z, position.Y);

                Vector3 normal;
                if (primitive.Normals is { } normals && (int)vertex * 3 + 2 < normals.Length)
                {
                    Vector3 raw = Vector3.TransformNormal(new Vector3(normals[vertex * 3],
                        normals[vertex * 3 + 1], normals[vertex * 3 + 2]), normalMatrix);
                    normal = Vector3.Normalize(new Vector3(raw.X, -raw.Z, raw.Y));
                }
                else
                {
                    normal = Vector3.UnitZ;
                }

                var combined = ((ulong)BitConverter.SingleToUInt32Bits(position.X),
                                (ulong)BitConverter.SingleToUInt32Bits(position.Y),
                                (ulong)BitConverter.SingleToUInt32Bits(position.Z),
                                (ulong)BitConverter.SingleToUInt32Bits(u),
                                (ulong)BitConverter.SingleToUInt32Bits(v),
                                (ulong)BitConverter.SingleToUInt32Bits(normal.X) ^
                                ((ulong)BitConverter.SingleToUInt32Bits(normal.Y) << 1) ^
                                ((ulong)BitConverter.SingleToUInt32Bits(normal.Z) << 2));
                if (map.TryGetValue(combined, out int existing)) return existing;

                int local = verts.Count / 8;
                map[combined] = local;
                verts.Add(position.X);
                verts.Add(position.Y);
                verts.Add(position.Z);
                verts.Add(normal.X);
                verts.Add(normal.Y);
                verts.Add(normal.Z);
                verts.Add(u);
                verts.Add(v);
                return local;
            }
        }

        if (indices.Count == 0)
            warnings.Add($"{partName}: no triangles for material {materialIndex}");

        return new TmbPatch
        {
            NumFaces = indices.Count / 3,
            MaterialId = materialIndex,
            Vertices = verts.ToArray(),
            Indices = indices.ToArray(),
        };
    }

    private static void BuildCollision(TmbGeometry geometry)
    {
        var lookup = new Dictionary<(float, float, float), uint>();
        var points = new List<float>();
        var faces = new List<uint>();
        foreach (TmbPatch patch in geometry.Patches)
            for (int i = 0; i + 7 < patch.Vertices.Length; i += 8)
            {
                var key = (patch.Vertices[i], patch.Vertices[i + 1], patch.Vertices[i + 2]);
                if (!lookup.TryGetValue(key, out uint index))
                {
                    index = (uint)(points.Count / 3);
                    lookup[key] = index;
                    points.Add(key.Item1);
                    points.Add(key.Item2);
                    points.Add(key.Item3);
                }
                faces.Add(index);
            }
        geometry.CollisionPoints.AddRange(points);
        geometry.CollisionIndices.AddRange(faces);
    }

    // ------------------------------------------------------------------ materials

    private static TmbMaterial BuildMaterial(Doc doc, int materialIndex, string shaderHint,
        List<ModelTexture> textures, Dictionary<int, string> imageNames, List<JsonElement> images)
    {
        string name = "default";
        var material = new TmbMaterial { Name = name, ShaderHint = shaderHint };
        if (materialIndex < 0 || materialIndex >= doc.Materials.Count) return material;

        JsonElement source = doc.Materials[materialIndex];
        name = Name(source) ?? $"material_{materialIndex}";
        material.Name = Sanitise(name);

        if (source.TryGetProperty("pbrMetallicRoughness", out JsonElement pbr))
        {
            AddTexture(doc, material, pbr, "baseColorTexture", "diffuse", textures, imageNames, images);
            AddTexture(doc, material, pbr, "metallicRoughnessTexture", "specular", textures, imageNames, images);
        }
        AddTexture(doc, material, source, "normalTexture", "normal", textures, imageNames, images);
        AddTexture(doc, material, source, "occlusionTexture", "ambient", textures, imageNames, images);
        AddTexture(doc, material, source, "emissiveTexture", "illumination", textures, imageNames, images);
        return material;
    }

    private static void AddTexture(Doc doc, TmbMaterial material, JsonElement owner, string property,
        string channel, List<ModelTexture> textures, Dictionary<int, string> imageNames, List<JsonElement> images)
    {
        if (!owner.TryGetProperty(property, out JsonElement target)) return;
        if (target.TryGetProperty("index", out JsonElement indexElement) && indexElement.ValueKind == JsonValueKind.Number)
            AddTextureByIndex(doc, material, indexElement.GetInt32(), channel, textures, imageNames, images);
        else if (target.ValueKind == JsonValueKind.Number)
            AddTextureByIndex(doc, material, target.GetInt32(), channel, textures, imageNames, images);
    }

    private static void AddTextureByIndex(Doc doc, TmbMaterial material, int textureIndex, string channel,
        List<ModelTexture> textures, Dictionary<int, string> imageNames, List<JsonElement> images)
    {
        if (textureIndex < 0 || textureIndex >= doc.Textures.Count) return;
        int imageIndex = Int(doc.Textures[textureIndex], "source", -1);
        if (imageIndex < 0 || imageIndex >= doc.Images.Count) return;

        if (!imageNames.TryGetValue(imageIndex, out string? textureName))
        {
            JsonElement image = doc.Images[imageIndex];
            textureName = Sanitise(Name(image) ?? Stem(image) ?? $"texture_{imageIndex}");
            imageNames[imageIndex] = textureName;

            byte[]? bytes = null;
            if (image.TryGetProperty("bufferView", out JsonElement viewElement) && viewElement.ValueKind == JsonValueKind.Number)
            {
                int viewIndex = viewElement.GetInt32();
                if (viewIndex >= 0 && viewIndex < doc.Views.Count && doc.Views[viewIndex].Data.Length > 0)
                    bytes = doc.Views[viewIndex].Data;
            }
            else
            {
                bytes = ReadUri(image, "uri", doc.Folder);
            }

            string? path = null;
            string? uri = image.TryGetProperty("uri", out JsonElement uriElement) ? uriElement.GetString() : null;
            if (bytes is null) return;
            if (uri is not null && !uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                string local = uri.Replace('/', Path.DirectorySeparatorChar);
                path = Path.IsPathRooted(local) ? local : Path.Combine(doc.Folder, local);
            }

            textures.Add(new ModelTexture(textureName!, path, uri is null || uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ? bytes : null));
        }

        material.Textures.Add(new TmbTextureRef { Channel = channel, Name = textureName! });
    }

    private static string? Stem(JsonElement image)
    {
        string? uri = image.TryGetProperty("uri", out JsonElement element) ? element.GetString() : null;
        return uri is null ? null : Path.GetFileNameWithoutExtension(uri);
    }

    private static string? Name(JsonElement element) =>
        element.TryGetProperty("name", out JsonElement name) && name.ValueKind == JsonValueKind.String
            ? name.GetString()
            : null;

    // ------------------------------------------------------------------ helpers

    private static IEnumerable<JsonElement> Elements(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement array) && array.ValueKind == JsonValueKind.Array
            ? array.EnumerateArray()
            : [];

    private static int Int(JsonElement element, string property, int fallback) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.Number
            ? value.GetInt32()
            : fallback;

    private static string Sanitise(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (char ch in name)
            builder.Append(char.IsLetterOrDigit(ch) || ch is '_' or '-' or '.' ? ch : '_');
        string text = builder.ToString().Trim('_');
        return text.Length == 0 ? "part" : text;
    }
}
