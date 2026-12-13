namespace Af4.Tmb;

/// <summary>Structural comparison of two scenes, used to check that a write/read cycle is lossless.</summary>
public static class TmbSceneComparer
{
    public static List<string> Differences(TmbScene a, TmbScene b)
    {
        var diffs = new List<string>();
        if (a.Name != b.Name) diffs.Add($"scene name '{a.Name}' vs '{b.Name}'");
        if (a.Materials.Count != b.Materials.Count) diffs.Add($"material count {a.Materials.Count} vs {b.Materials.Count}");
        for (int i = 0; i < Math.Min(a.Materials.Count, b.Materials.Count); i++)
        {
            TmbMaterial x = a.Materials[i], y = b.Materials[i];
            if (x.Name != y.Name) diffs.Add($"material {i} name '{x.Name}' vs '{y.Name}'");
            if (x.ShaderHint != y.ShaderHint) diffs.Add($"material '{x.Name}' shader '{x.ShaderHint}' vs '{y.ShaderHint}'");
            if (x.Textures.Count != y.Textures.Count)
                diffs.Add($"material '{x.Name}' textures {x.Textures.Count} vs {y.Textures.Count}");
            for (int t = 0; t < Math.Min(x.Textures.Count, y.Textures.Count); t++)
            {
                TmbTexture p = x.Textures[t], q = y.Textures[t];
                if (p.Channel != q.Channel || p.Name != q.Name || p.RepeatS != q.RepeatS ||
                    p.RepeatT != q.RepeatT || p.UvScaling != q.UvScaling)
                    diffs.Add($"material '{x.Name}' texture {t} '{p.Channel}/{p.Name}' vs '{q.Channel}/{q.Name}'");
            }
        }

        if (a.Geometries.Count != b.Geometries.Count) diffs.Add($"geometry count {a.Geometries.Count} vs {b.Geometries.Count}");
        for (int i = 0; i < Math.Min(a.Geometries.Count, b.Geometries.Count); i++)
        {
            TmbGeometry x = a.Geometries[i], y = b.Geometries[i];
            string id = $"geometry {i} '{x.Name}'";
            if (x.Id != y.Id) diffs.Add($"{id} id {x.Id} vs {y.Id}");
            if (x.Name != y.Name) diffs.Add($"{id} name '{x.Name}' vs '{y.Name}'");
            if (!x.Tag.SequenceEqual(y.Tag)) diffs.Add($"{id} tag differs");
            if (!x.Matrix.SequenceEqual(y.Matrix)) diffs.Add($"{id} matrix differs");
            if ((x.Collision?.Points.Length ?? -1) != (y.Collision?.Points.Length ?? -1))
                diffs.Add($"{id} collision points {x.Collision?.Points.Length} vs {y.Collision?.Points.Length}");
            else if (x.Collision is { } cx && y.Collision is { } cy)
            {
                if (!cx.Points.SequenceEqual(cy.Points)) diffs.Add($"{id} collision points differ");
                if (!cx.FaceIndices.SequenceEqual(cy.FaceIndices)) diffs.Add($"{id} collision faces differ");
            }

            if (x.Patches.Count != y.Patches.Count) diffs.Add($"{id} patch count {x.Patches.Count} vs {y.Patches.Count}");
            for (int p = 0; p < Math.Min(x.Patches.Count, y.Patches.Count); p++)
            {
                TmbPatch m = x.Patches[p], n = y.Patches[p];
                string pid = $"{id} patch {p}";
                if (m.MaterialId != n.MaterialId) diffs.Add($"{pid} material {m.MaterialId} vs {n.MaterialId}");
                if (m.NumFaces != n.NumFaces) diffs.Add($"{pid} num_faces {m.NumFaces} vs {n.NumFaces}");
                if (!m.Layout.Size.SequenceEqual(n.Layout.Size) || !m.Layout.Offset.SequenceEqual(n.Layout.Offset) ||
                    m.Layout.VfSize != n.Layout.VfSize)
                    diffs.Add($"{pid} layout {m.Layout} vs {n.Layout}");
                if (!m.Vertices.SequenceEqual(n.Vertices)) diffs.Add($"{pid} vertices differ");
                if (!m.Indices.SequenceEqual(n.Indices)) diffs.Add($"{pid} index_list differs");
                if (!m.StripIndices.SequenceEqual(n.StripIndices)) diffs.Add($"{pid} strip_index_list differs");
            }
        }

        if (a.References.Count != b.References.Count) diffs.Add($"reference count {a.References.Count} vs {b.References.Count}");
        if ((a.VirtualList?.Children.Count ?? 0) != (b.VirtualList?.Children.Count ?? 0))
            diffs.Add($"virtual list children {a.VirtualList?.Children.Count} vs {b.VirtualList?.Children.Count}");
        if (a.UnknownRootChildren.Count != b.UnknownRootChildren.Count)
            diffs.Add($"unknown root children {a.UnknownRootChildren.Count} vs {b.UnknownRootChildren.Count}");
        return diffs;
    }
}
