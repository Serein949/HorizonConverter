namespace AeroflyConv.Core.Codecs;

/// <summary>
/// Speed/quality trade-off for <see cref="AstcEncoder"/>. Only affects encoding;
/// decoding is identical for every tier.
/// </summary>
public enum AstcQuality
{
    /// <summary>
    /// Cheapest tier: three weight grids, one refinement pass, a +-1 level weight
    /// search.  About 15% faster than <see cref="Standard"/> for ~0.2 dB less.
    /// </summary>
    Fast = 0,

    /// <summary>
    /// Default. Every candidate grid gets a cheap score, the best four are refined
    /// twice with a +-2 level weight search.  On a 2048x2048 texture this is about
    /// 3 seconds; dropping from eight refined grids to four cut the time by 45%
    /// while the measured PSNR moved by at most 0.1 dB on photographic content.
    /// </summary>
    Standard = 1,

    /// <summary>
    /// Ten refined grids with a wider (+-3 level) weight search.  Roughly 2.4x
    /// slower than <see cref="Standard"/> for a fraction of a dB more.
    /// </summary>
    High = 2,
}

/// <summary>Human readable helpers for <see cref="AstcQuality"/>.</summary>
public static class AstcQualityNames
{
    /// <summary>Stable identifiers used by the CLI, the GUI and the Android app.</summary>
    public static readonly string[] Ids = { "fast", "standard", "high" };

    /// <summary>Chinese labels for the Android UI.</summary>
    public static readonly string[] LabelsZh = { "快速", "标准", "高质量" };

    /// <summary>Parses <c>fast</c>/<c>standard</c>/<c>high</c> (case-insensitive).</summary>
    public static bool TryParse(string? text, out AstcQuality quality)
    {
        quality = AstcQuality.Standard;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        switch (text.Trim().ToLowerInvariant())
        {
            case "fast":
            case "0":
                quality = AstcQuality.Fast;
                return true;
            case "standard":
            case "normal":
            case "1":
                quality = AstcQuality.Standard;
                return true;
            case "high":
            case "best":
            case "2":
                quality = AstcQuality.High;
                return true;
            default:
                return false;
        }
    }
}
