namespace AeroflyConv.Core.Codecs;

/// <summary>
/// What the host knows about its graphics hardware. Desktop builds leave this mostly
/// empty; the Android host fills it from <c>Build</c> properties and the GL renderer
/// string before the first conversion.
/// </summary>
public static class GpuEnvironment
{
    /// <summary>Marketing SoC name, e.g. "Snapdragon 750G". Empty when unknown.</summary>
    public static string SocModel { get; set; } = string.Empty;

    /// <summary>GL renderer string, e.g. "Adreno (TM) 619". Empty when unknown.</summary>
    public static string GpuName { get; set; } = string.Empty;

    /// <summary>Vendor platform id, e.g. "lito" (Android <c>ro.board.platform</c>).</summary>
    public static string Platform { get; set; } = string.Empty;

    /// <summary>True when the host reported a Qualcomm SoC.</summary>
    public static bool IsQualcomm { get; set; }

    /// <summary>Result of the host's GPU compute smoke test, for logs.</summary>
    public static string ProbeMessage { get; set; } = string.Empty;

    public static bool IsSnapdragon =>
        IsQualcomm ||
        SocModel.Contains("snapdragon", StringComparison.OrdinalIgnoreCase) ||
        SocModel.Contains("qualcomm", StringComparison.OrdinalIgnoreCase);

    public static bool IsAdreno =>
        GpuName.Contains("adreno", StringComparison.OrdinalIgnoreCase);

    /// <summary>Short human readable summary for logs and the about box.</summary>
    public static string Describe()
    {
        string soc = SocModel.Length > 0 ? SocModel : (IsQualcomm ? "Qualcomm SoC" : "unknown SoC");
        string gpu = GpuName.Length > 0 ? GpuName : "unknown GPU";
        return $"{soc} · {gpu}";
    }

    public static void Reset()
    {
        SocModel = string.Empty;
        GpuName = string.Empty;
        Platform = string.Empty;
        IsQualcomm = false;
    }
}
