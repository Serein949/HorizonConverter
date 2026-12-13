using System.Globalization;
using System.Text;

namespace Af4.Tmb;

/// <summary>Human readable dump of a <see cref="TmbScene"/> for inspection and diffing.</summary>
public static class TmbText
{
    public static string Dump(TmbScene scene, bool vertices = false, int maxVertices = 8)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"tmxglscene \"{scene.Name}\"  materials={scene.Materials.Count} geometries={scene.Geometries.Count} references={scene.References.Count}");
        if (scene.UnknownRootChildren.Count > 0)
            sb.AppendLine($"  unknown root children: {string.Join(", ", scene.UnknownRootChildren.Select(TmbReader.Name))}");

        sb.AppendLine("materials:");
        foreach (TmbMaterial m in scene.Materials)
        {
            sb.AppendLine($"  [{m.Name}] shader=\"{m.ShaderHint}\" textures={m.Textures.Count} uniforms={m.Uniforms.Count}");
            foreach (TmbTexture t in m.Textures)
                sb.AppendLine($"      {t.Channel,-14} {t.Name}  repeat={t.RepeatS},{t.RepeatT} uv={F(t.UvScaling)}");
        }

        sb.AppendLine("geometries:");
        foreach (TmbGeometry g in scene.Geometries)
        {
            sb.AppendLine($"  [{g.Id}] {g.Name}  patches={g.Patches.Count} tris={g.TriangleCount} tag={Convert.ToHexString(g.Tag)}");
            sb.AppendLine($"      matrix {FormatMatrix(g.Matrix)}");
            if (g.Collision is { } c)
                sb.AppendLine($"      collision points={c.PointCount} faces={c.FaceIndices.Length / 3}");
            foreach (TmbPatch p in g.Patches)
            {
                sb.AppendLine($"      patch mat={p.MaterialId} {p.Layout} verts={p.VertexCount} tris={p.TriangleCount} " +
                              $"index_list={p.Indices.Length} strip={p.StripIndices.Length} num_faces={p.NumFaces}");
                if (vertices)
                {
                    int n = Math.Min(p.VertexCount, maxVertices);
                    for (int v = 0; v < n; v++)
                    {
                        var span = p.Vertices.AsSpan(v * p.Layout.VfSize, p.Layout.VfSize);
                        sb.AppendLine($"        v{v}: {string.Join(" ", span.ToArray().Select(F))}");
                    }
                    if (p.VertexCount > n) sb.AppendLine($"        ... {p.VertexCount - n} more");
                    if (p.Indices.Length > 0)
                        sb.AppendLine($"        idx: {string.Join(" ", p.Indices.Take(12))}{(p.Indices.Length > 12 ? " ..." : "")}");
                }
            }
        }

        if (scene.References.Count > 0)
        {
            sb.AppendLine("references:");
            foreach (TmbGeometryReference r in scene.References)
                sb.AppendLine($"  {r.Name} children={r.Children.Count} matrix {FormatMatrix(r.Matrix)}");
        }

        return sb.ToString();
    }

    private static string F(float v) => v.ToString("0.####", CultureInfo.InvariantCulture);

    private static string FormatMatrix(double[] m) =>
        m.Length == 16
            ? string.Join(" ", m.Select(v => v.ToString("0.####", CultureInfo.InvariantCulture)))
            : $"<{m.Length} values>";
}
