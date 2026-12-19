using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace AeroflyConv.Gui.Ui;

/// <summary>
/// Flat visual language: solid near-black surfaces, one accent colour (cyan), a single
/// hairline border and consistent corner radii. No gradients, glows, highlights or blur.
/// </summary>
internal static class Theme
{
    // Surfaces
    public static readonly Color BaseTop = Color.FromArgb(11, 13, 17);
    public static readonly Color BaseBottom = BaseTop;
    public static readonly Color Sidebar = Color.FromArgb(15, 18, 23);
    public static readonly Color CardTop = Color.FromArgb(22, 25, 32);
    public static readonly Color CardBottom = CardTop;
    public static readonly Color SurfaceRaised = Color.FromArgb(32, 37, 47);
    public static readonly Color SurfaceHover = Color.FromArgb(40, 46, 58);
    public static readonly Color SurfacePressed = Color.FromArgb(25, 29, 38);
    public static readonly Color CardBorder = Color.FromArgb(38, 43, 55);
    public static readonly Color BorderStrong = Color.FromArgb(64, 72, 88);

    // Text
    public static readonly Color Text = Color.FromArgb(242, 245, 250);
    public static readonly Color TextMuted = Color.FromArgb(160, 168, 182);
    public static readonly Color TextDim = Color.FromArgb(118, 126, 141);

    // Accent + status
    public static readonly Color Accent = Color.FromArgb(0, 184, 255);
    public static readonly Color AccentHover = Color.FromArgb(48, 201, 255);
    public static readonly Color AccentPressed = Color.FromArgb(0, 153, 214);
    public static readonly Color AccentDeep = Color.FromArgb(0, 120, 170);
    public static readonly Color AccentSoft = Color.FromArgb(16, 42, 56);
    public static readonly Color OnAccent = Color.FromArgb(4, 18, 26);
    public static readonly Color Success = Color.FromArgb(46, 229, 140);
    public static readonly Color Warning = Color.FromArgb(255, 196, 107);
    public static readonly Color Danger = Color.FromArgb(255, 112, 112);

    public static readonly Color InputBack = Color.FromArgb(15, 18, 24);
    public static readonly Color LogBack = Color.FromArgb(14, 16, 22);

    public const int CardRadius = 10;
    public const int ButtonRadius = 6;
    public const int InputRadius = 6;

    public static readonly Font FontBody = new("Segoe UI", 9.5f);
    public static readonly Font FontSmall = new("Segoe UI", 8.5f);
    public static readonly Font FontTitle = new("Segoe UI Semibold", 19f);
    public static readonly Font FontPageTitle = new("Segoe UI Semibold", 16f);
    public static readonly Font FontSection = new("Segoe UI Semibold", 10.5f);
    public static readonly Font FontMono = new("Cascadia Mono", 9f);
    public static readonly Font FontItem = new("Segoe UI", 9.5f);
    public static readonly Font FontItemSelected = new("Segoe UI Semibold", 9.5f);
    public static readonly Font FontHeader = new("Segoe UI Semibold", 8f);
    public static readonly Font FontCardTitle = new("Segoe UI Semibold", 8.5f);

    public static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        if (d <= 0.5f)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Flat window backdrop: one solid fill, nothing to cache or recompute on resize.</summary>
    public static void PaintBackdrop(Graphics g, Rectangle bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        g.Clear(BaseTop);
    }

    /// <summary>Flat card: solid surface, 1px border, optional accent border.</summary>
    public static void PaintCard(Graphics g, RectangleF rect, float radius = CardRadius, bool accentEdge = false)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = RoundedRect(rect, radius);
        using (var fill = new SolidBrush(CardTop))
            g.FillPath(fill, path);
        using var border = new Pen(accentEdge ? Accent : CardBorder, 1f);
        g.DrawPath(border, path);
    }

    public static void EnableModernWindow(IntPtr handle)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763)) return;

        // DWMWA_USE_IMMERSIVE_DARK_MODE (20) / legacy 19 on older builds
        int dark = 1;
        int hr20 = DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
        if (hr20 != 0) DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));
        Program.Trace($"dwm dark hr={hr20}");

        // DWMWA_WINDOW_CORNER_PREFERENCE (33) = round corners
        int corner = 2;
        DwmSetWindowAttribute(handle, 33, ref corner, sizeof(int));

        // DWMWA_SYSTEMBACKDROP_TYPE (38) = DWMSBT_NONE: the client area is an opaque solid fill,
        // so no blurred DWM backdrop should ever show through while the window is resizing.
        int backdrop = 1;
        DwmSetWindowAttribute(handle, 38, ref backdrop, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
