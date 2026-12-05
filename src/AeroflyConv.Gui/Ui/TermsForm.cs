using System.Drawing;
using System.Windows.Forms;
using AeroflyConv.Core;

namespace AeroflyConv.Gui.Ui;

/// <summary>
/// First-run agreement. Shown before the first conversion and again whenever <see cref="Terms.Version"/>
/// changes; the accepted revision is stored in <see cref="UiSettings.TermsVersion"/>.
/// </summary>
internal sealed class TermsForm : Form
{
    public TermsForm()
    {
        Text = ProductInfo.Name + " \u2014 End User License Agreement";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        BackColor = Theme.BaseTop;
        ForeColor = Theme.Text;
        Font = Theme.FontBody;
        ClientSize = new Size(560, 486);
        DoubleBuffered = true;

        var title = new Label
        {
            Text = "Before you start",
            Font = new Font("Segoe UI Semibold", 14f),
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new Point(24, 20),
            BackColor = Color.Transparent,
        };
        var version = new Label
        {
            Text = $"Agreement {Terms.Version}  \u00b7  {ProductInfo.Name} {ProductInfo.Version}",
            ForeColor = Theme.TextMuted,
            AutoSize = true,
            Location = new Point(26, 50),
            BackColor = Color.Transparent,
        };

        var body = new TextBox
        {
            Text = Terms.English.Replace("\n", Environment.NewLine),
            Multiline = true,
            ReadOnly = true,
            TabStop = false,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.InputBack,
            ForeColor = Theme.TextMuted,
            Font = new Font("Segoe UI", 9.5f),
            Location = new Point(24, 80),
            Size = new Size(512, 272),
        };
        body.SelectionStart = 0;
        body.SelectionLength = 0;

        var note = new Label
        {
            Text = "Full agreement: EULA.md beside the executable \u00b7 Quit closes the app.",
            ForeColor = Theme.TextDim,
            AutoSize = false,
            Size = new Size(512, 24),
            Location = new Point(26, 362),
            BackColor = Color.Transparent,
        };

        var accept = new GlassButton
        {
            Text = "I agree",
            Primary = true,
            Width = 140,
            Height = 36,
            Location = new Point(ClientSize.Width - 188, ClientSize.Height - 60),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
        };
        accept.Click += (_, _) =>
        {
            Accepted = true;
            DialogResult = DialogResult.OK;
            Close();
        };

        var decline = new GlassButton
        {
            Text = "Quit",
            Width = 100,
            Height = 36,
            Location = new Point(ClientSize.Width - 300, ClientSize.Height - 60),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
        };
        decline.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        Controls.Add(title);
        Controls.Add(version);
        Controls.Add(body);
        Controls.Add(note);
        Controls.Add(decline);
        Controls.Add(accept);
        AcceptButton = null;
        CancelButton = null;
        Shown += (_, _) => accept.Focus();
    }

    /// <summary>True when the user pressed "I agree".</summary>
    public bool Accepted { get; private set; }
}
