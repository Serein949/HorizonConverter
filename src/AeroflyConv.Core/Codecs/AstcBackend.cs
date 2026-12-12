namespace AeroflyConv.Core.Codecs;

/// <summary>Which encoder implements ASTC on this machine.</summary>
public enum AstcBackend
{
    /// <summary>Use the GPU when the device looks capable, otherwise the managed CPU encoder.</summary>
    Auto = 0,

    /// <summary>Always use the managed CPU encoder.</summary>
    Cpu = 1,

    /// <summary>Use the GPU encoder and fail the conversion if it is unavailable.</summary>
    Gpu = 2,
}

/// <summary>Parsing and display helpers for <see cref="AstcBackend"/>.</summary>
public static class AstcBackendNames
{
    public static string Describe(AstcBackend backend) => backend switch
    {
        AstcBackend.Cpu => "cpu",
        AstcBackend.Gpu => "gpu",
        _ => "auto",
    };

    public static bool TryParse(string? text, out AstcBackend backend)
    {
        backend = AstcBackend.Auto;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        switch (text.Trim().ToLowerInvariant())
        {
            case "auto": backend = AstcBackend.Auto; return true;
            case "cpu": backend = AstcBackend.Cpu; return true;
            case "gpu":
            case "vulkan":
            case "gl":
                backend = AstcBackend.Gpu;
                return true;
            default:
                return false;
        }
    }
}
