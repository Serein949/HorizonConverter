using Android.OS;
using AeroflyConv.Core.Codecs;

namespace AeroflyConv.Android;

/// <summary>
/// Fills <see cref="GpuEnvironment"/> on Android: SoC name, platform id and (when a GL
/// context exists) the renderer string. Everything is best effort -- a failure just
/// leaves the fields empty and the CPU encoder stays in charge.
/// </summary>
public static class AndroidGpuInfo
{
    public static void Install()
    {
        try
        {
            string hardware = Build.Hardware ?? string.Empty;
            string manufacturer = Build.Manufacturer ?? string.Empty;

            string soc = string.Empty;
            if (Build.VERSION.SdkInt >= BuildVersionCodes.S)
                soc = Build.SocModel ?? string.Empty;

            if (soc.Length == 0)
            {
                string model = Build.Model ?? string.Empty;
                soc = model.Length > 0 ? model : hardware;
            }

            GpuEnvironment.SocModel = soc;
            GpuEnvironment.Platform = hardware;
            GpuEnvironment.IsQualcomm =
                hardware.Contains("qcom", StringComparison.OrdinalIgnoreCase) ||
                manufacturer.Contains("qualcomm", StringComparison.OrdinalIgnoreCase) ||
                soc.Contains("snapdragon", StringComparison.OrdinalIgnoreCase);

            TryReadGpuName();
        }
        catch
        {
            // detection is optional; the CPU encoder always works
        }
    }

    /// <summary>Reads the Adreno model from sysfs when the kernel exposes it.</summary>
    private static void TryReadGpuName()
    {
        foreach (string path in new[]
                 {
                     "/sys/class/kgsl/kgsl-3d0/gpu_model",
                     "/sys/class/kgsl/kgsl-3d0/devfreq/device/of_node/compatible",
                 })
        {
            try
            {
                if (File.Exists(path))
                {
                    string text = File.ReadAllText(path).Trim();
                    if (text.Length > 0)
                    {
                        GpuEnvironment.GpuName = text;
                        return;
                    }
                }
            }
            catch
            {
                // ignore and try the next source
            }
        }
    }
}
