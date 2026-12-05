using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AeroflyConv.Gui.Ui;

/// <summary>
/// Full-window drag hint. Only visible while a file drag is over the form; it must not
/// swallow the drag itself, so it is hit-test transparent.
/// </summary>
internal sealed class DropOverlay : Control
{
    public DropOverlay()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor
               | ControlStyles.OptimizedDoubleBuffer
               | ControlStyles.AllPaintingInWmPaint
               | ControlStyles.UserPaint, true);
        BackColor = Color.Transparent;
        Dock = DockStyle.Fill;
        Visible = false;
        Enabled = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 8 || Height < 8) return;
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        using (var scrim = new SolidBrush(Color.FromArgb(150, 4, 6, 10)))
            g.FillRectangle(scrim, ClientRectangle);

        var border = new Rectangle(16, 16, Width - 33, Height - 33);
        using (var path = Theme.RoundedRect(border, 18))
        using (var pen = new Pen(Color.FromArgb(190, Theme.Accent), 2f) { DashStyle = DashStyle.Dash })
            g.DrawPath(pen, path);

        using var title = new Font("Segoe UI Semibold", 15f);
        using var body = new Font("Segoe UI", 10f);
        using var text = new SolidBrush(Theme.Text);
        using var dim = new SolidBrush(Theme.TextMuted);
        using var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        var box = new RectangleF(0, Height / 2f - 46, Width, 40);
        g.DrawString("Drop to add files", title, text, box, centre);
        var hint = new RectangleF(0, Height / 2f + 2, Width, 28);
        g.DrawString("folders are scanned recursively for the current mode", body, dim, hint, centre);
    }
}
