using AeroflyConv.Core;

namespace Af4.Tmb;

/// <summary>A texture a scene references whose <c>.ttx</c> is not next to the <c>.tmb</c>.</summary>
public sealed record TmbMissingTexture(string Material, string Channel, string Name, string ExpectedPath)
{
    public override string ToString() =>
        $"'{Material}' needs {Channel} texture '{Name}.ttx' ({ExpectedPath})";
}

/// <summary>
/// The engine looks for a texture only in the folder of the <c>.tmb</c> and, when it is missing,
/// drops the whole part instead of rendering it untextured (verified in game with an A320 fuselage
/// replacement). So "the part vanished" and "the texture is missing" are the same bug, and both the
/// converter and the pre-flight checker have to look at this list.
/// </summary>
public static class TmbTextureAudit
{
    /// <summary>Textures referenced by the scene that have no matching <c>.ttx</c> beside the model.</summary>
    public static IReadOnlyList<TmbMissingTexture> Missing(TmbScene scene, string tmbPath)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(tmbPath))!;
        var missing = new List<TmbMissingTexture>();
        foreach (TmbMaterial material in scene.Materials)
        {
            foreach (TmbTexture texture in material.Textures)
            {
                if (string.IsNullOrEmpty(texture.Name)) continue;
                string expected = Path.Combine(folder, texture.Name + ".ttx");
                if (File.Exists(expected)) continue;
                missing.Add(new TmbMissingTexture(material.Name, texture.Channel, texture.Name, expected));
            }
        }

        return missing;
    }

    /// <summary>Throws when anything is missing; logs one line per missing texture first.</summary>
    public static void Ensure(TmbScene scene, string tmbPath, Action<string>? log = null)
    {
        IReadOnlyList<TmbMissingTexture> missing = Missing(scene, tmbPath);
        if (missing.Count == 0) return;

        foreach (TmbMissingTexture entry in missing) log?.Invoke($"missing texture: {entry}");
        throw new AeroflyFormatException(
            $"{missing.Count} texture reference(s) have no .ttx next to {Path.GetFileName(tmbPath)} " +
            "(the engine drops such parts instead of showing them untextured)");
    }
}
