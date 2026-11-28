using System.Globalization;
using System.Text;
using AeroflyConv.Core.Aerofly;

namespace AeroflyConv.Core.Modeling;

/// <summary>A texture referenced by an imported material: <paramref name="Name"/> is the Aerofly
/// texture name (no extension), <paramref name="Path"/> the file it came from.</summary>
public sealed record ModelTexture(string Name, string? Path, byte[]? Bytes = null);

public sealed class ModelImportOptions
{
    /// <summary>OBJ puts v=0 at the bottom, Aerofly samples from the top edge.</summary>
    public bool FlipV { get; set; } = true;

    /// <summary>Source is Y-up (Blender / Max / Maya): rotate to Aerofly's Z-up. Turn off for OBJ this tool wrote itself.</summary>
    public bool SourceYUp { get; set; } = true;

    /// <summary>OBJ treats clockwise as front facing, Aerofly the other way round.</summary>
    public bool ReverseWinding { get; set; } = true;

    /// <summary>Emit a convex-hull style collision mesh per part (positions + indices).</summary>
    public bool BuildCollision { get; set; } = true;

    /// <summary>Tag written into every part, e.g. "static". Empty by default.</summary>
    public string DefaultTag { get; set; } = "";

    /// <summary>Shader the imported materials use. Aerofly needs a known one ("standard exterior"), otherwise the part renders unlit/black.</summary>
    public string ShaderHint { get; set; } = "standard exterior";

    public Action<string>? Log { get; set; }
}

public sealed class ModelImportResult
{
    public TmbScene Scene { get; } = new();
    public List<ModelTexture> Textures { get; } = [];
    public List<string> Warnings { get; } = [];
    public int Parts => Scene.Geometries.Count;
    public int Triangles => Scene.TriangleCount;
    public int Vertices => Scene.VertexCount;
}

/// <summary>
/// Reads a Wavefront OBJ (+MTL) into an Aerofly scene graph: every <c>o</c> group becomes one
/// part (name preserved verbatim), every material inside it becomes a patch, so the game sees the
/// same part names the author used. Geometry only - no animation, no tags beyond -tag.
/// </summary>
public static class ObjImporter
{
    private sealed class Source
    {
        public readonly List<double[]> Positions = [];
        public readonly List<double[]> Uvs = [];
        public readonly List<double[]> Normals = [];
        public readonly List<string> Materials = [];
        public string CurrentObject = "";
        public string CurrentMaterial = "";
    }

    private sealed class MaterialInfo
    {
        public string Name = "";
        public string? Diffuse;
        public string? Normal;
        public string? Specular;
        public string? Ambient;
    }

    public static ModelImportResult Read(string objPath, ModelImportOptions options)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(objPath)) ?? ".";
        var source = new Source();
        var groups = new Dictionary<string, Dictionary<string, List<int[]>>>(StringComparer.Ordinal);
        var order = new List<string>();
        var materials = new Dictionary<string, MaterialInfo>(StringComparer.OrdinalIgnoreCase);
        var mtlFiles = new List<string>();

        foreach (string raw in File.ReadLines(objPath))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            string[] parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            switch (parts[0])
            {
                case "v" when parts.Length >= 4:
                    source.Positions.Add([N(parts[1]), N(parts[2]), N(parts[3])]);
                    break;
                case "vt" when parts.Length >= 3:
                    source.Uvs.Add([N(parts[1]), N(parts[2])]);
                    break;
                case "vn" when parts.Length >= 4:
                    source.Normals.Add([N(parts[1]), N(parts[2]), N(parts[3])]);
                    break;
                case "o":
                case "g":
                    source.CurrentObject = line.Length > parts[0].Length ? line[(parts[0].Length)..].Trim() : "default";
                    break;
                case "usemtl":
                    source.CurrentMaterial = line.Length > 6 ? line[6..].Trim() : "default";
                    break;
                case "mtllib":
                    if (line.Length > 6) mtlFiles.Add(line[6..].Trim());
                    break;
                case "f" when parts.Length >= 4:
                    AddFace(source, groups, order, parts, options);
                    break;
            }
        }

        foreach (string mtl in mtlFiles)
            ParseMtl(Path.Combine(folder, mtl), materials, options);

        var result = new ModelImportResult();
        string shaderHint = string.IsNullOrWhiteSpace(options.ShaderHint) ? "standard exterior" : options.ShaderHint;

        // Materials first: the scene keeps one slot per material name used by any patch.
        var materialIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string objectName in order)
        {
            var geometry = new TmbGeometry
            {
                Id = 1000 + result.Scene.Geometries.Count,
                Name = Sanitise(objectName.Length == 0 ? "default" : objectName),
                Tag = options.DefaultTag ?? "",
            };

            foreach ((string materialName, List<int[]> tris) in groups[objectName])
            {
                if (!materialIndex.TryGetValue(materialName, out int mi))
                {
                    mi = result.Scene.Materials.Count;
                    materialIndex[materialName] = mi;
                    result.Scene.Materials.Add(BuildMaterial(materialName, materials, folder, result.Textures, shaderHint));
                }
                TmbPatch patch = BuildPatch(source, tris, mi, options, geometry, result.Warnings);
                if (patch.NumFaces > 0) geometry.Patches.Add(patch);
            }

            if (geometry.Patches.Count == 0) continue;
            result.Scene.Geometries.Add(geometry);
            if (options.BuildCollision) BuildCollision(source, groups[objectName], geometry);
        }

        result.Warnings.Insert(0, $"{result.Parts} parts, {result.Triangles:N0} triangles, " +
                                   $"{result.Scene.Materials.Count} materials, {result.Textures.Count} textures");
        return result;
    }

    private static void AddFace(Source source, Dictionary<string, Dictionary<string, List<int[]>>> groups,
        List<string> order, string[] parts, ModelImportOptions options)
    {
        string objectName = source.CurrentObject.Length == 0 ? "default" : Sanitise(source.CurrentObject);
        string material = source.CurrentMaterial.Length == 0 ? "default" : source.CurrentMaterial;
        if (!groups.TryGetValue(objectName, out var byMaterial))
        {
            byMaterial = new Dictionary<string, List<int[]>>(StringComparer.OrdinalIgnoreCase);
            groups[objectName] = byMaterial;
            order.Add(objectName);
        }
        if (!byMaterial.TryGetValue(material, out var tris))
        {
            tris = [];
            byMaterial[material] = tris;
        }

        var corners = new int[parts.Length - 1][];
        for (int i = 1; i < parts.Length; i++)
        {
            string[] bits = parts[i].Split('/');
            corners[i - 1] =
            [
                Index(bits.Length > 0 ? bits[0] : "", source.Positions.Count),
                Index(bits.Length > 1 ? bits[1] : "", source.Uvs.Count),
                Index(bits.Length > 2 ? bits[2] : "", source.Normals.Count),
            ];
        }

        for (int i = 2; i < corners.Length; i++)
        {
            int[] a = (int[])corners[0].Clone(), b = (int[])corners[i - 1].Clone(), c = (int[])corners[i].Clone();
            if (options.ReverseWinding) (b, c) = (c, b);
            tris.Add(a);
            tris.Add(b);
            tris.Add(c);
        }
    }

    private static TmbPatch BuildPatch(Source source, List<int[]> tris, int materialIndex,
        ModelImportOptions options, TmbGeometry geometry, List<string> warnings)
    {
        var map = new Dictionary<(int, int, int), int>(tris.Count);
        var verts = new List<float>(tris.Count * 8);
        var indices = new uint[tris.Count];
        var normal = new double[3];

        for (int t = 0; t < tris.Count; t++)
        {
            int[] corner = tris[t];
            var key = (corner[0], corner[1], corner[2]);
            if (!map.TryGetValue(key, out int local))
            {
                local = verts.Count / 8;
                map[key] = local;

                double[] p = source.Positions[corner[0]];
                if (corner[2] >= 0 && corner[2] < source.Normals.Count) normal = source.Normals[corner[2]];
                else FaceNormal(source, tris, t, normal);

                double u = 0, v = 0;
                if (corner[1] >= 0 && corner[1] < source.Uvs.Count)
                {
                    u = source.Uvs[corner[1]][0];
                    v = source.Uvs[corner[1]][1];
                    if (options.FlipV) v = 1.0 - v;
                }

                // OBJ sources are usually Y-up; Aerofly is Z-up. (x, y, z) -> (x, -z, y).
                if (options.SourceYUp)
                {
                    verts.Add((float)p[0]);
                    verts.Add((float)(-p[2]));
                    verts.Add((float)p[1]);
                    verts.Add((float)normal[0]);
                    verts.Add((float)(-normal[2]));
                    verts.Add((float)normal[1]);
                }
                else
                {
                    verts.Add((float)p[0]);
                    verts.Add((float)p[1]);
                    verts.Add((float)p[2]);
                    verts.Add((float)normal[0]);
                    verts.Add((float)normal[1]);
                    verts.Add((float)normal[2]);
                }
                verts.Add((float)u);
                verts.Add((float)v);


            }
            indices[t] = (uint)local;
        }

        if (verts.Count == 0)
            warnings.Add($"{geometry.Name}: empty patch for material {materialIndex}");

        return new TmbPatch
        {
            NumFaces = tris.Count / 3,
            MaterialId = materialIndex,
            Vertices = verts.ToArray(),
            Indices = indices,
        };
    }

    private static void FaceNormal(Source source, List<int[]> tris, int t, double[] target)
    {
        int baseIndex = t - (t % 3);
        if (baseIndex + 2 >= tris.Count) { target[0] = 0; target[1] = 0; target[2] = 1; return; }
        double[] a = source.Positions[tris[baseIndex][0]];
        double[] b = source.Positions[tris[baseIndex + 1][0]];
        double[] c = source.Positions[tris[baseIndex + 2][0]];
        double ux = b[0] - a[0], uy = b[1] - a[1], uz = b[2] - a[2];
        double vx = c[0] - a[0], vy = c[1] - a[1], vz = c[2] - a[2];
        double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
        double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        if (len < 1e-12) { target[0] = 0; target[1] = 0; target[2] = 1; return; }
        target[0] = nx / len;
        target[1] = ny / len;
        target[2] = nz / len;
    }

    private static void BuildCollision(Source source,
        Dictionary<string, List<int[]>> byMaterial, TmbGeometry geometry)
    {
        var lookup = new Dictionary<(float, float, float), uint>();
        var points = new List<float>();
        var faces = new List<uint>();
        foreach (var tris in byMaterial.Values)
            foreach (int[] corner in tris)
            {
                double[] p = source.Positions[corner[0]];
                var key = ((float)p[0], (float)p[1], (float)p[2]);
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

    private static TmbMaterial BuildMaterial(string name, Dictionary<string, MaterialInfo> materials,
        string folder, List<ModelTexture> textures, string shaderHint)
    {
        var material = new TmbMaterial { Name = name, ShaderHint = shaderHint };
        if (!materials.TryGetValue(name, out MaterialInfo? info)) return material;

        AddChannel(material, "diffuse", info.Diffuse, folder, textures);
        AddChannel(material, "normal", info.Normal, folder, textures);
        AddChannel(material, "specular", info.Specular, folder, textures);
        AddChannel(material, "ambient", info.Ambient, folder, textures);
        return material;
    }

    private static void AddChannel(TmbMaterial material, string channel, string? file,
        string folder, List<ModelTexture> textures)
    {
        if (string.IsNullOrWhiteSpace(file)) return;
        string path = Path.IsPathRooted(file) ? file : Path.Combine(folder, file.Replace('\\', Path.DirectorySeparatorChar));
        if (!File.Exists(path)) return;
        string name = Sanitise(Path.GetFileNameWithoutExtension(path));
        if (!textures.Any(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)))
            textures.Add(new ModelTexture(name, path));
        material.Textures.Add(new TmbTextureRef { Channel = channel, Name = name });
    }

    private static void ParseMtl(string path, Dictionary<string, MaterialInfo> materials, ModelImportOptions options)
    {
        if (!File.Exists(path)) { options.Log?.Invoke($"mtl not found: {path}"); return; }
        MaterialInfo? current = null;
        foreach (string raw in File.ReadLines(path))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            string[] parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts[0].Equals("newmtl", StringComparison.OrdinalIgnoreCase) && parts.Length > 1)
            {
                current = new MaterialInfo { Name = line[6..].Trim() };
                materials[current.Name] = current;
                continue;
            }
            if (current is null || parts.Length < 2) continue;
            string value = line[(parts[0].Length)..].Trim();
            switch (parts[0].ToLowerInvariant())
            {
                case "map_kd": current.Diffuse = value; break;
                case "map_ka": current.Ambient = value; break;
                case "map_ks": current.Specular = value; break;
                case "map_bump":
                case "bump":
                case "norm": current.Normal = value; break;
            }
        }
    }

    private static int Index(string text, int count)
    {
        if (text.Length == 0 || count == 0) return -1;
        int value = int.Parse(text, CultureInfo.InvariantCulture);
        return value > 0 ? value - 1 : count + value;
    }

    private static double N(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    /// <summary>Aerofly part names are free-form, but keep them filename/JSON friendly.</summary>
    private static string Sanitise(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (char ch in name)
            builder.Append(char.IsLetterOrDigit(ch) || ch is '_' or '-' or '.' ? ch : '_');
        string text = builder.ToString().Trim('_');
        return text.Length == 0 ? "part" : text;
    }
}
