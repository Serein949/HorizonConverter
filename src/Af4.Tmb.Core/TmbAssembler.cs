namespace Af4.Tmb;

public enum TmbSeverity
{
    Info,
    Warning,
    Error
}

public sealed record TmbIssue(TmbSeverity Severity, string Code, string Message)
{
    public override string ToString() => $"{Severity} {Code}: {Message}";
}

/// <summary>
/// Builds an aircraft <see cref="TmbScene"/> out of meshes: registers materials, keeps
/// geometry ids at 1000+index, validates names/indices and writes one patch per material part.
/// </summary>
public sealed class TmbAssembler
{
    private readonly List<TmbMaterial> _materials = new();
    private readonly Dictionary<string, int> _materialIndex = new(StringComparer.Ordinal);
    private readonly List<TmbGeometry> _geometries = new();

    /// <summary>Scene root name; shipped aircraft files use an empty name.</summary>
    public string SceneName { get; set; } = "";

    public IReadOnlyList<TmbMaterial> Materials => _materials;
    public IReadOnlyList<TmbGeometry> Geometries => _geometries;

    /// <summary>Registers a material (idempotent by name) and returns its index.</summary>
    public int Material(string name, string shaderHint = "standard exterior")
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("material name is empty", nameof(name));
        if (_materialIndex.TryGetValue(name, out int existing)) return existing;

        int index = _materials.Count;
        _materials.Add(new TmbMaterial { Name = name, ShaderHint = shaderHint });
        _materialIndex[name] = index;
        return index;
    }

    public TmbAssembler Texture(int material, string channel, string file, bool repeat = true, float uvScaling = 1f)
    {
        TmbMaterial m = _materials[material];
        m.Textures.RemoveAll(t => string.Equals(t.Channel, channel, StringComparison.OrdinalIgnoreCase));
        m.Textures.Add(new TmbTexture
        {
            Channel = channel,
            Name = file,
            RepeatS = repeat,
            RepeatT = repeat,
            UvScaling = uvScaling
        });
        return this;
    }

    /// <summary>Adds a geometry made of one mesh. The tmd <c>GeometryList</c> must name it.</summary>
    public TmbGeometry Add(string name, TmbMesh mesh, int materialId, TmbMesh? collision = null,
        TmbPatchMode mode = TmbPatchMode.IndexList) =>
        Add(name, [(mesh, materialId)], collision, mode);

    /// <summary>Adds a geometry with several material parts (one patch per part).</summary>
    public TmbGeometry Add(string name, IEnumerable<(TmbMesh Mesh, int MaterialId)> parts,
        TmbMesh? collision = null, TmbPatchMode mode = TmbPatchMode.IndexList)
    {
        var geometry = new TmbGeometry
        {
            Id = TmbGeometryConventions.FirstGeometryId + _geometries.Count,
            Name = name,
            Matrix = TmbGeometry.Identity(),
            Tag = new byte[8]
        };

        foreach ((TmbMesh mesh, int materialId) in parts)
        {
            if (materialId < 0 || materialId >= _materials.Count)
                throw new ArgumentOutOfRangeException(nameof(parts), $"material id {materialId} is not registered");
            geometry.Patches.Add(mesh.ToPatch(materialId, mode));
        }

        if (collision is not null)
            geometry.Collision = TmbCollisionBuilder.FromMesh(collision);

        _geometries.Add(geometry);
        return geometry;
    }

    /// <summary>Produces the scene and (by default) refuses to build one with errors.</summary>
    public TmbScene Build(bool validate = true)
    {
        var scene = new TmbScene { Name = SceneName };
        scene.Materials.AddRange(_materials);
        scene.Geometries.AddRange(_geometries);

        if (validate)
        {
            List<TmbIssue> issues = TmbSceneValidator.Validate(scene);
            TmbIssue? error = issues.FirstOrDefault(i => i.Severity == TmbSeverity.Error);
            if (error is not null)
                throw new TmbFormatException($"scene has errors, first: {error}");
        }
        return scene;
    }
}

/// <summary>Turns a render mesh into the convex point cloud the engine uses for clickspots.</summary>
public static class TmbCollisionBuilder
{
    public static TmbCollisionMesh FromMesh(TmbMesh mesh, bool weld = true)
    {
        var points = new List<float>();
        var indexOf = new Dictionary<(float, float, float), uint>();
        var remap = new Dictionary<uint, uint>();

        for (int v = 0; v < mesh.VertexCount; v++)
        {
            float x = (float)Math.Round(mesh.Vertex(v).X, 4);
            float y = (float)Math.Round(mesh.Vertex(v).Y, 4);
            float z = (float)Math.Round(mesh.Vertex(v).Z, 4);
            var key = weld ? (x, y, z) : (x + v * 1e-6f, y, z);
            if (!indexOf.TryGetValue(key, out uint index))
            {
                index = (uint)(points.Count / 3);
                indexOf[key] = index;
                points.Add(x);
                points.Add(y);
                points.Add(z);
            }
            remap[(uint)v] = index;
        }

        var faces = new List<uint>(mesh.Indices.Count);
        for (int i = 0; i + 2 < mesh.Indices.Count; i += 3)
        {
            uint a = remap[mesh.Indices[i]], b = remap[mesh.Indices[i + 1]], c = remap[mesh.Indices[i + 2]];
            if (a == b || b == c || a == c) continue;
            faces.Add(a);
            faces.Add(b);
            faces.Add(c);
        }

        return new TmbCollisionMesh { Points = points.ToArray(), FaceIndices = faces.ToArray() };
    }
}

/// <summary>Rules the engine enforces implicitly; a scene failing these will not load or will misplace parts.</summary>
public static class TmbSceneValidator
{
    public static List<TmbIssue> Validate(TmbScene scene)
    {
        var issues = new List<TmbIssue>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<int>();
        var materialIds = new HashSet<int>(Enumerable.Range(0, scene.Materials.Count));

        for (int m = 0; m < scene.Materials.Count; m++)
        {
            TmbMaterial material = scene.Materials[m];
            if (string.IsNullOrWhiteSpace(material.Name))
                issues.Add(new(TmbSeverity.Error, "mat-name", $"material {m} has no name"));
            foreach (TmbTexture texture in material.Textures)
            {
                if (string.IsNullOrWhiteSpace(texture.Channel))
                    issues.Add(new(TmbSeverity.Error, "tex-channel", $"material '{material.Name}' has a texture without channel"));
                if (string.IsNullOrWhiteSpace(texture.Name))
                    issues.Add(new(TmbSeverity.Error, "tex-name", $"material '{material.Name}' channel '{texture.Channel}' has no texture"));
                else if (texture.Name.Contains('.') || texture.Name.Contains(' '))
                    issues.Add(new(TmbSeverity.Warning, "tex-file", $"material '{material.Name}' texture '{texture.Name}' should be a bare name (no extension, no spaces)"));
            }
        }

        var usedMaterials = new HashSet<int>();
        foreach (TmbGeometry geometry in scene.Geometries)
        {
            if (!TmbGeometryConventions.IsValidGeometryName(geometry.Name))
                issues.Add(new(TmbSeverity.Error, "geom-name",
                    $"geometry id {geometry.Id}: name '{geometry.Name}' must be a single token (letters, digits, _ or -)"));
            else if (!names.Add(geometry.Name))
                issues.Add(new(TmbSeverity.Warning, "geom-duplicate",
                    $"duplicate geometry name '{geometry.Name}' (shipped files do this too; GeometryList resolves to the first)"));
            if (!ids.Add(geometry.Id))
                issues.Add(new(TmbSeverity.Error, "geom-id", $"duplicate geometry id {geometry.Id}"));
            if (geometry.Id < TmbGeometryConventions.FirstGeometryId)
                issues.Add(new(TmbSeverity.Error, "geom-id", $"geometry '{geometry.Name}' id {geometry.Id} is below {TmbGeometryConventions.FirstGeometryId}"));
            if (geometry.Patches.Count == 0)
                issues.Add(new(TmbSeverity.Error, "geom-empty", $"geometry '{geometry.Name}' has no patches"));
            if (!TmbGeometryConventions.IsIdentity(geometry.Matrix))
                issues.Add(new(TmbSeverity.Warning, "geom-matrix",
                    $"geometry '{geometry.Name}' has a non-identity matrix; every shipped aircraft uses identity and the engine may ignore it"));

            for (int p = 0; p < geometry.Patches.Count; p++)
            {
                TmbPatch patch = geometry.Patches[p];
                string where = $"geometry '{geometry.Name}' patch {p}";
                if (patch.Layout.VfSize <= 0 || patch.Vertices.Length == 0)
                    issues.Add(new(TmbSeverity.Error, "patch-empty", $"{where} has no vertices"));
                else if (patch.Vertices.Length % patch.Layout.VfSize != 0)
                    issues.Add(new(TmbSeverity.Error, "patch-vf", $"{where} vertex data is not a multiple of vf_size {patch.Layout.VfSize}"));
                if (!materialIds.Contains(patch.MaterialId))
                    issues.Add(new(TmbSeverity.Error, "patch-material", $"{where} uses material {patch.MaterialId} which does not exist"));
                else usedMaterials.Add(patch.MaterialId);
                if (patch.TriangleCount == 0)
                    issues.Add(new(TmbSeverity.Error, "patch-tris", $"{where} has no triangles"));
                if (patch.Indices.Length > 0 && patch.StripIndices.Length > 0)
                    issues.Add(new(TmbSeverity.Error, "patch-both", $"{where} has both index_list and strip_index_list"));
                int vertexCount = patch.VertexCount;
                foreach (uint index in patch.Indices.Concat(patch.StripIndices))
                    if (index >= vertexCount)
                    {
                        issues.Add(new(TmbSeverity.Error, "patch-index", $"{where} index {index} is outside 0..{vertexCount - 1}"));
                        break;
                    }
            }

            if (geometry.Collision is { } collision)
            {
                if (collision.Points.Length == 0)
                    issues.Add(new(TmbSeverity.Warning, "collision-empty",
                        $"geometry '{geometry.Name}' has a mesh_collision node without points (shipped files do this too)"));
                else if (collision.Points.Length % 3 != 0)
                    issues.Add(new(TmbSeverity.Error, "collision-points", $"geometry '{geometry.Name}' collision points are not xyz triples"));
                if (collision.FaceIndices.Length % 3 != 0)
                    issues.Add(new(TmbSeverity.Error, "collision-faces", $"geometry '{geometry.Name}' collision faces are not triangles"));
                int points = collision.PointCount;
                foreach (uint index in collision.FaceIndices)
                    if (index >= points)
                    {
                        issues.Add(new(TmbSeverity.Error, "collision-index", $"geometry '{geometry.Name}' collision index {index} is outside 0..{points - 1}"));
                        break;
                    }
            }
        }

        foreach (int unused in materialIds.Except(usedMaterials))
            issues.Add(new(TmbSeverity.Warning, "mat-unused", $"material '{scene.Materials[unused].Name}' is not used by any patch"));

        if (scene.Geometries.Count == 0)
            issues.Add(new(TmbSeverity.Info, "scene-empty", "scene has no geometries"));

        return issues;
    }
}
