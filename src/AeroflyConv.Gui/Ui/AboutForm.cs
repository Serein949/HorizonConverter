using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using AeroflyConv.Core;

namespace AeroflyConv.Gui.Ui;

/// <summary>Minimal about box: version, runtime, licence note and the three links people ask for.</summary>
internal sealed class AboutForm : Form
{
    public AboutForm()
    {
        Text = Loc.AboutTitle + ProductInfo.Name;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = Theme.BaseTop;
        ForeColor = Theme.Text;
        Font = Theme.FontBody;
        ClientSize = new Size(460, 268);
        DoubleBuffered = true;

        var title = new Label
        {
            Text = ProductInfo.Name,
            Font = new Font("Segoe UI Semibold", 15f),
            ForeColor = Theme.Text,
            AutoSize = true,
            Location = new Point(24, 22),
            BackColor = Color.Transparent,
        };
        var version = new Label
        {
            Text = Loc.VersionLine(ProductInfo.Version, Environment.Version.ToString(), Environment.Is64BitProcess),
            ForeColor = Theme.TextMuted,
            AutoSize = true,
            Location = new Point(26, 54),
            BackColor = Color.Transparent,
        };
        var blurb = new Label
        {
            Text = Loc.AboutBlurb,
            ForeColor = Theme.TextMuted,
            AutoSize = false,
            Size = new Size(410, 44),
            Location = new Point(26, 82),
            BackColor = Color.Transparent,
        };
        var licence = new Label
        {
            Text = Loc.AboutLicence(Terms.Version),
            ForeColor = Theme.TextDim,
            AutoSize = false,
            Size = new Size(410, 36),
            Location = new Point(26, 132),
            BackColor = Color.Transparent,
        };
        var viewTerms = new LinkLabel
        {
            Text = Loc.ViewAgreement,
            LinkColor = Theme.Accent,
            ActiveLinkColor = Theme.Accent,
            VisitedLinkColor = Theme.Accent,
            AutoSize = true,
            Location = new Point(26, 172),
            BackColor = Color.Transparent,
        };
        viewTerms.LinkClicked += (_, _) =>
        {
            using var terms = new TermsForm();
            terms.ShowDialog(this);
        };
        var ok = new GlassButton
        {
            Text = Loc.Close,
            Primary = true,
            Width = 108,
            Height = 32,
            Location = new Point(ClientSize.Width - 132, ClientSize.Height - 52),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
        };
        ok.Click += (_, _) => Close();

        var logFolder = new LinkLabel
        {
            Text = Loc.OpenSettingsFolder,
            LinkColor = Theme.Accent,
            ActiveLinkColor = Theme.Accent,
            VisitedLinkColor = Theme.Accent,
            AutoSize = true,
            Location = new Point(26, ClientSize.Height - 44),
            BackColor = Color.Transparent,
        };
        logFolder.LinkClicked += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(UiSettings.Directory);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{UiSettings.Directory}\"") { UseShellExecute = true });
            }
            catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception) { }
        };

        Controls.Add(title);
        Controls.Add(version);
        Controls.Add(blurb);
        Controls.Add(licence);
        Controls.Add(viewTerms);
        Controls.Add(logFolder);
        Controls.Add(ok);
    }
}
