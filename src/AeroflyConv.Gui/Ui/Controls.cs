using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace AeroflyConv.Gui.Ui;

/// <summary>Rounded glass card used to group the file list / log.</summary>
internal sealed class GlassCard : Panel
{
    public GlassCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Padding = new Padding(14, 34, 14, 14);
    }

    public string? Title { get; set; }

    private string? _subtitle;

    /// <summary>Optional second line under the title; reserves the extra header height when set.</summary>
    public string? Subtitle
    {
        get => _subtitle;
        set
        {
            _subtitle = value;
            Padding = new Padding(14, value is null ? 34 : 48, 14, 14);
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        try { PaintCardSurface(e); }
        catch (Exception ex) { Program.LogCrash("GlassCard.Paint", ex); }
    }

    private void PaintCardSurface(PaintEventArgs e)
    {
        if (Width <= 4 || Height <= 4) return;
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        float s = DeviceDpi / 96f;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Theme.PaintCard(g, rect, Theme.CardRadius * s);

        float titleY = 10 * s;
        float titleHeight = 0f;
        if (Title is not null)
        {
            using var brush = new SolidBrush(Theme.TextMuted);
            titleHeight = g.MeasureString(Title.ToUpperInvariant(), Theme.FontCardTitle).Height;
            g.DrawString(Title.ToUpperInvariant(), Theme.FontCardTitle, brush, 16 * s, titleY);
        }
        if (Subtitle is not null)
        {
            using var brush = new SolidBrush(Theme.TextDim);
            g.DrawString(Subtitle, Theme.FontSmall, brush, 16 * s, titleY + titleHeight - 3 * s);
        }
    }
}

/// <summary>Rounded button: accent-filled ("primary") or translucent glass.</summary>
internal sealed class GlassButton : Control
{
    private bool _hover;
    private bool _down;

    public GlassButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Font = new Font("Segoe UI Semibold", 9f);
        Cursor = Cursors.Hand;
        AutoSize = false;
        Height = 36;
    }

    public bool Primary { get; set; }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _down = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _down = true;
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _down = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        Invalidate();
        base.OnTextChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        float s = DeviceDpi / 96f;

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float radius = Theme.ButtonRadius * s;
        using var path = Theme.RoundedRect(rect, radius);

        bool enabled = Enabled;
        Color fillColor;
        Color borderColor;
        Color textColor;
        if (Primary)
        {
            fillColor = !enabled ? Theme.CardTop
                : _down ? Theme.AccentPressed
                : _hover ? Theme.AccentHover
                : Theme.Accent;
            borderColor = !enabled ? Theme.CardBorder : fillColor;
            textColor = enabled ? Theme.OnAccent : Theme.TextDim;
        }
        else
        {
            fillColor = !enabled ? Theme.CardTop
                : _down ? Theme.SurfacePressed
                : _hover ? Theme.SurfaceHover
                : Theme.SurfaceRaised;
            borderColor = !enabled ? Theme.CardBorder
                : _hover ? Theme.BorderStrong
                : Theme.CardBorder;
            textColor = enabled ? Theme.Text : Theme.TextDim;
        }
        using (var fill = new SolidBrush(fillColor))
            g.FillPath(fill, path);
        using (var border = new Pen(borderColor, 1f))
            g.DrawPath(border, path);

        using var brush = new SolidBrush(textColor);
        using var format = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap,
        };
        g.DrawString(Text, Font, brush, rect, format);
    }

}

/// <summary>Flat progress bar: solid track, solid accent fill.</summary>
internal sealed class GlowProgressBar : Control
{
    private int _value;
    private int _maximum = 100;

    public GlowProgressBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Height = 10;
        Maximum = 100;
    }

    public int Maximum
    {
        get => _maximum;
        set
        {
            _maximum = Math.Max(1, value);
            Invalidate();
        }
    }

    public int Value
    {
        get => _value;
        set
        {
            int clamped = Math.Clamp(value, 0, _maximum);
            if (clamped == _value) return;
            _value = clamped;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = DeviceDpi / 96f;
        float h = Math.Max(4f, Height - 2f);
        var track = new RectangleF(1f, 1f, Math.Max(2f, Width - 2f), h);
        using (var path = Theme.RoundedRect(track, h / 2f))
        using (var fill = new SolidBrush(Theme.SurfaceRaised))
        {
            g.FillPath(fill, path);
        }

        if (_value <= 0) return;
        float fraction = Math.Clamp(_value / (float)_maximum, 0f, 1f);
        float w = Math.Max(h, track.Width * fraction);
        var bar = new RectangleF(track.X, track.Y, w, track.Height);
        using (var path = Theme.RoundedRect(bar, h / 2f))
        {
            using var fill = new SolidBrush(Theme.Accent);
            g.FillPath(fill, path);
        }
    }
}

/// <summary>Dark owner-drawn ComboBox so the format selector matches the theme.</summary>
internal sealed class GlassCombo : ComboBox
{
    public GlassCombo()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        BackColor = Theme.InputBack;
        ForeColor = Theme.Text;
        Font = Theme.FontBody;
        ItemHeight = 24;
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(selected ? Color.FromArgb(40, Theme.Accent) : Theme.InputBack))
            e.Graphics.FillRectangle(back, e.Bounds);
        using var text = new SolidBrush(selected ? Theme.Text : Color.FromArgb(210, 218, 230));
        var rect = new RectangleF(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 10, e.Bounds.Height);
        using var format = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        e.Graphics.DrawString(Items[e.Index]?.ToString(), Font, text, rect, format);
    }
}

/// <summary>Dark owner-drawn list box for the queued files.</summary>
internal sealed class GlassListBox : ListBox
{
        /// <summary>Optional per-row decoration: status glyph, its colour, right-aligned detail and an error tooltip.</summary>
    public Func<string, (string Glyph, Color Color, string? Detail, string? Error)>? RowInfo { get; set; }

public GlassListBox()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        DrawMode = DrawMode.OwnerDrawFixed;
        BorderStyle = BorderStyle.None;
        // A native list box cannot be truly transparent; use a solid tone from the flat palette.
        BackColor = Theme.InputBack;
        ForeColor = Theme.Text;
        Font = Theme.FontBody;
        ItemHeight = 24;
        IntegralHeight = false;
        SelectionMode = SelectionMode.MultiExtended;
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(selected ? Theme.AccentSoft : Color.FromArgb(0, 0, 0, 0)))
            e.Graphics.FillRectangle(back, e.Bounds);
        if (selected)
        {
            using var bar = new SolidBrush(Theme.Accent);
            e.Graphics.FillRectangle(bar, e.Bounds.X, e.Bounds.Y + 4, 3, e.Bounds.Height - 8);
        }
        string item = Items[e.Index]?.ToString() ?? "";
        (string Glyph, Color Color, string? Detail, string? Error)? info = RowInfo?.Invoke(item);
        int left = e.Bounds.X + 10;
        if (info is { } row)
        {
            using var glyphBrush = new SolidBrush(row.Color);
            using var glyphFormat = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Center };
            e.Graphics.DrawString(row.Glyph, Font, glyphBrush, new RectangleF(left, e.Bounds.Y, 16, e.Bounds.Height), glyphFormat);
            left += 20;
        }
        using var text = new SolidBrush(selected ? Theme.Text : Color.FromArgb(215, 221, 231));
        using var format = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        int rightReserve = info?.Detail is { Length: > 0 } ? 104 : 14;
        var rect = new RectangleF(left, e.Bounds.Y, e.Bounds.Width - (left - e.Bounds.X) - rightReserve, e.Bounds.Height);
        e.Graphics.DrawString(System.IO.Path.GetFileName(item), Font, text, rect, format);
        if (info?.Detail is { Length: > 0 } detail)
        {
            using var detailBrush = new SolidBrush(Theme.TextDim);
            using var detailFormat = new StringFormat { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Far };
            e.Graphics.DrawString(detail, Font, detailBrush,
                new RectangleF(e.Bounds.Right - 90, e.Bounds.Y, 82, e.Bounds.Height), detailFormat);
        }
    }
}







