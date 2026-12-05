using System.Text.Json;

namespace AeroflyConv.Gui.Ui;

/// <summary>
/// Small persisted slice of the window state: geometry, last output folder and the option
/// selections the user actually cares about. Written per user, falling back to the next
/// writable location when the preferred folder is blocked (roaming profile, locked-down
/// AppData, portable copies on read-only media).
/// </summary>
internal sealed class UiSettings
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static string? _directory;

    public int WindowX { get; set; } = int.MinValue;
    public int WindowY { get; set; } = int.MinValue;
    public int WindowWidth { get; set; } = 1260;
    public int WindowHeight { get; set; } = 820;
    public bool Maximized { get; set; }

    public string? OutputDirectory { get; set; }
    public int TargetIndex { get; set; }
    public int FormatIndex { get; set; }
    public int ThreadsIndex { get; set; }
    public int SizeIndex { get; set; }
    public int QualityIndex { get; set; } = 1;
    public bool Compress { get; set; } = true;
    public bool Mipmaps { get; set; } = true;
    public bool Flip { get; set; } = true;
    public bool ErrorsOnly { get; set; }

    /// <summary>Agreement revision the user accepted; empty means the dialog has not been shown yet.</summary>
    public string TermsVersion { get; set; } = string.Empty;

    public static string Directory => _directory ??= ResolveDirectory();

    public static string FilePath => Path.Combine(Directory, "ui.json");

    /// <summary>
    /// Picks the first folder this process can actually write to. Some machines block
    /// %LOCALAPPDATA%\HorizonConverter through policy or endpoint protection, and a settings
    /// file is never worth failing a conversion over.
    /// </summary>
    private static string ResolveDirectory()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string[] candidates =
        [
            Path.Combine(local, "HorizonConverter"),
            Path.Combine(roaming, "HorizonConverter"),
            Path.Combine(Path.GetTempPath(), "HorizonConverter"),
        ];

        foreach (string candidate in candidates)
        {
            try
            {
                System.IO.Directory.CreateDirectory(candidate);
                string probe = Path.Combine(candidate, ".probe");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return candidate;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                // Try the next candidate.
            }
        }

        return Path.Combine(Path.GetTempPath(), "HorizonConverter");
    }

    public static UiSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                UiSettings? loaded = JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(FilePath), Json);
                if (loaded is not null) return loaded;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Unreadable settings must never stop the app from starting.
        }

        return new UiSettings();
    }

    public void Save()
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Settings are a convenience; never let them break shutdown.
        }
    }

    /// <summary>Clamps a stored rectangle onto the current virtual screen before restoring it.</summary>
    public Rectangle ClampToScreen()
    {
        Rectangle bounds = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
        if (WindowX == int.MinValue || WindowY == int.MinValue) return Rectangle.Empty;
        int w = Math.Clamp(WindowWidth, 1080, Math.Max(1080, bounds.Width * 2));
        int h = Math.Clamp(WindowHeight, 720, Math.Max(720, bounds.Height * 2));
        int x = Math.Clamp(WindowX, bounds.Left - w / 2, bounds.Right - 200);
        int y = Math.Clamp(WindowY, bounds.Top - 10, bounds.Bottom - 200);
        return new Rectangle(x, y, w, h);
    }
}
