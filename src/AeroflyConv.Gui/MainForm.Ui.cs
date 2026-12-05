using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Windows.Forms;
using AeroflyConv.Core.Conversion;
using AeroflyConv.Gui.Ui;

namespace AeroflyConv.Gui;

/// <summary>
/// UI shell behaviours that do not belong to layout: window state, shortcuts, drag overlay,
/// per-file status in the queue list, log presentation and the progress/summary line.
/// </summary>
internal sealed partial class MainForm
{
    private readonly Dictionary<string, (string Glyph, Color Colour)> _fileStatus = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _fileErrors = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, long> _fileSizes = new(StringComparer.OrdinalIgnoreCase);
    private UiSettings _settings = new();
    private DropOverlay? _dropOverlay;
    private CheckBox? _errorsOnlyCheck;
    private RowStyle? _filesRow;
    private ToolTip? _tips;
    private System.Windows.Forms.Timer? _toastTimer;
    private string _toastSaved = "";
    private DateTime _convertStarted;
    private int _convertTotal;
    private bool _errorsOnly;
    private string _baseTitle = "";
    private Label? _envBanner;
    private System.Windows.Forms.Timer? _envTimer;

    private static readonly (string Glyph, Color Colour) StatusQueued = ("\u00b7", Color.FromArgb(120, 130, 145));
    private static readonly (string Glyph, Color Colour) StatusOk = ("\u2713", Theme.Success);
    private static readonly (string Glyph, Color Colour) StatusFailed = ("\u2715", Theme.Danger);
    private static readonly (string Glyph, Color Colour) StatusSkipped = ("\u2013", Color.FromArgb(150, 158, 172));

    // ---------------------------------------------------------------- startup / shutdown

    private void InitializeShell()
    {
        KeyPreview = true;
        _baseTitle = Text;
        _settings = UiSettings.Load();

        Rectangle bounds = _settings.ClampToScreen();
        if (!bounds.IsEmpty)
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
        }
        if (_settings.Maximized) WindowState = FormWindowState.Maximized;

        if (_settings.OutputDirectory is { Length: > 0 } dir && Directory.Exists(dir))
        {
            _outputDirectory = dir;
            _outDirButton.Text = dir;
        }
        ApplyIndex(_targetSelect, _settings.TargetIndex);
        ApplyIndex(_formatSelect, _settings.FormatIndex);
        ApplyIndex(_threadsSelect, _settings.ThreadsIndex);
        ApplyIndex(_sizeSelect, _settings.SizeIndex);
        ApplyIndex(_qualitySelect, _settings.QualityIndex);
        _compressCheck.Checked = _settings.Compress;
        _mipmapsCheck.Checked = _settings.Mipmaps;
        _flipCheck.Checked = _settings.Flip;
        _errorsOnly = _settings.ErrorsOnly;
        if (_errorsOnlyCheck is not null) _errorsOnlyCheck.Checked = _errorsOnly;

        BuildDropOverlay();
        _tips = new ToolTip { AutoPopDelay = 12000, InitialDelay = 500, ReshowDelay = 200 };
        _tips.SetToolTip(_flipCheck, "Aerofly stores texture rows bottom-up, so most game textures need a vertical flip when exported to PNG.");
        _tips.SetToolTip(_mipmapsCheck, "Keep the full mip chain when writing .ttc scenery containers.");
        _tips.SetToolTip(_compressCheck, "Compress the container with LZHAM, the same codec the sim ships.");
        _tips.SetToolTip(_yUpCheck, "Rotate the model from Y-up to Z-up (Aerofly). Turn this off for models that are already Z-up.");
        _tips.SetToolTip(_spCheck, "Write flat textures named <material>_basecolor.png next to the OBJ, easier to assign in Substance Painter.");
        _tips.SetToolTip(_windingCheck, "Reverse triangle winding for sources that use clockwise front faces.");
        _fileList.RowInfo = DescribeRow;
        _fileList.MouseMove += OnFileListMouseMove;
        _fileList.MouseDoubleClick += (_, _) => OpenContainingFolderOfSelection();
        if (_errorsOnlyCheck is not null) _errorsOnlyCheck.CheckedChanged += (_, _) => SetErrorsOnly(_errorsOnlyCheck.Checked);
    }

    private static void ApplyIndex(GlassSelect select, int index)
    {
        if (index < 0 || index >= select.Items.Length) return;
        select.SelectedIndex = index;
    }

    private void PersistSettings()
    {
        try
        {
            _settings.Maximized = WindowState == FormWindowState.Maximized;
            Rectangle bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            _settings.WindowX = bounds.X;
            _settings.WindowY = bounds.Y;
            _settings.WindowWidth = bounds.Width;
            _settings.WindowHeight = bounds.Height;
            _settings.OutputDirectory = _outputDirectory;
            _settings.TargetIndex = _targetSelect.SelectedIndex;
            _settings.FormatIndex = _formatSelect.SelectedIndex;
            _settings.ThreadsIndex = _threadsSelect.SelectedIndex;
            _settings.SizeIndex = _sizeSelect.SelectedIndex;
            _settings.QualityIndex = _qualitySelect.SelectedIndex;
            _settings.Compress = _compressCheck.Checked;
            _settings.Mipmaps = _mipmapsCheck.Checked;
            _settings.Flip = _flipCheck.Checked;
            _settings.ErrorsOnly = _errorsOnly;
            _settings.Save();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            // Settings are a convenience; never let them break shutdown.
        }
    }

    // ---------------------------------------------------------------- shortcuts

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.O:
                if (!_busy) BrowseFiles();
                return true;
            case Keys.Control | Keys.Enter:
                _ = ConvertAsync();
                return true;
            case Keys.Control | Keys.Shift | Keys.O:
                OpenOutputFolder();
                return true;
            case Keys.Control | Keys.L:
                _log.Clear();
                return true;
            case Keys.F1:
                ShowAbout();
                return true;
            case Keys.Escape when _busy:
                _cts?.Cancel();
                AppendLog("Cancelling…", warn: true);
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>Test hook used by --screenshot: pre-fills the queue so row rendering can be verified.</summary>
    internal void QueueForScreenshot(string path) => AddFiles([path]);

    /// <summary>Test hook: writes the settings file without going through window teardown.</summary>
    internal void SaveSettingsForTest() => PersistSettings();

    /// <summary>Test hook: selects the target platform (0 = FS4, 1 = FSG) before capture.</summary>
    internal void SetTargetForScreenshot(int index)
    {
        if (index >= 0 && index < _targetSelect.Items.Length) _targetSelect.SelectedIndex = index;
    }

    /// <summary>Test hook: kicks off a real conversion so screenshots can show live state.</summary>
    internal void StartConvertForScreenshot() => _ = ConvertAsync();

    private void ShowAbout()
    {
        using var about = new AboutForm();
        about.ShowDialog(this);
    }

    // ---------------------------------------------------------------- drag overlay

    private void BuildDropOverlay()
    {
        _dropOverlay = new DropOverlay();
        Controls.Add(_dropOverlay);
        _dropOverlay.BringToFront();
    }

    private void ShowDropHint(bool show)
    {
        if (_dropOverlay is null) return;
        _dropOverlay.Visible = show && !_busy;
        if (show) _dropOverlay.BringToFront();
    }

    // ---------------------------------------------------------------- queue rows

    private (string Glyph, Color Color, string? Detail, string? Error) DescribeRow(string path)
    {
        (string Glyph, Color Colour) status = _fileStatus.TryGetValue(path, out var s) ? s : StatusQueued;
        string? detail = _fileSizes.TryGetValue(path, out long size) && size > 0 ? HumanSize(size) : null;
        string? error = _fileErrors.TryGetValue(path, out string? message) ? message : null;
        return (status.Glyph, status.Colour, detail, error);
    }

    private void SetFileStatus(string path, (string Glyph, Color Colour) status, string? error = null)
    {
        _fileStatus[path] = status;
        if (error is null) _fileErrors.Remove(path);
        else _fileErrors[path] = error;
        _fileList.Invalidate();
    }

    private void ResetFileStatuses()
    {
        _fileStatus.Clear();
        _fileErrors.Clear();
        foreach (string path in _fileList.Items.Cast<string>())
            _fileStatus[path] = StatusQueued;
        _fileList.Invalidate();
    }

    private void OnFileListMouseMove(object? sender, MouseEventArgs e)
    {
        int index = _fileList.IndexFromPoint(e.Location);
        if (index < 0 || index >= _fileList.Items.Count) return;
        string path = _fileList.Items[index]?.ToString() ?? "";
        string text = _fileErrors.TryGetValue(path, out string? error) ? error : path;
        if (_tips?.GetToolTip(_fileList) != text) _tips?.SetToolTip(_fileList, text);
    }

    private void OpenContainingFolderOfSelection()
    {
        if (_fileList.SelectedItem is not string path) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception) { }
    }

    private static string HumanSize(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{bytes / (double)(1L << 30):0.0} GB",
        >= 1L << 20 => $"{bytes / (double)(1L << 20):0.0} MB",
        >= 1L << 10 => $"{bytes / (double)(1L << 10):0} KB",
        _ => $"{bytes} B",
    };

    // ---------------------------------------------------------------- toast + banner

    private void ShowToast(string message)
    {
        _toastTimer ??= new System.Windows.Forms.Timer { Interval = 4200 };
        if (_toastTimer.Tag is null)
        {
            _toastTimer.Tag = true;
            _toastTimer.Tick += (_, _) =>
            {
                _toastTimer.Stop();
                _statusLabel.Text = _toastSaved;
            };
        }
        _toastSaved = _statusLabel.Text;
        _statusLabel.Text = message;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    /// <summary>Drops a pending toast so real status updates are never overwritten by it.</summary>
    private void CancelToast()
    {
        _toastTimer?.Stop();
        _toastSaved = "";
    }

    private void ShowEnvironmentBanner(string message)
    {
        if (_envBanner is null)
        {
            _envBanner = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 30,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(26, 0, 12, 0),
                ForeColor = Color.FromArgb(255, 196, 107),
                BackColor = Color.FromArgb(46, 34, 12),
                Font = Theme.FontSmall,
            };
            Controls.Add(_envBanner);
            _envBanner.BringToFront();
        }
        _envBanner.Text = "  " + message + "   (click to dismiss)";
        _envBanner.Visible = true;
        _envBanner.Click += (_, _) => _envBanner.Visible = false;
        _envTimer ??= new System.Windows.Forms.Timer { Interval = 20000 };
        _envTimer.Tick += (_, _) =>
        {
            _envTimer.Stop();
            if (_envBanner is not null) _envBanner.Visible = false;
        };
        _envTimer.Start();
    }

    // ---------------------------------------------------------------- log presentation

    private void SetErrorsOnly(bool value)
    {
        _errorsOnly = value;
        if (_errorsOnlyCheck is not null && _errorsOnlyCheck.Checked != value)
            _errorsOnlyCheck.Checked = value;
    }

    private void AppendLogLine(string message, Color colour)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => AppendLogLine(message, colour));
            return;
        }
        bool important = colour == Theme.Danger || colour == Color.FromArgb(255, 196, 107);
        if (_errorsOnly && !important) return;

        _log.SelectionStart = _log.TextLength;
        _log.SelectionLength = 0;
        _log.SelectionColor = Color.FromArgb(110, 120, 136);
        _log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  ");
        _log.SelectionColor = colour;
        _log.AppendText(message + Environment.NewLine);
        _log.SelectionStart = _log.TextLength;
        _log.ScrollToCaret();
    }

    private void CopyCurrentLogLine()
    {
        int index = _log.GetLineFromCharIndex(_log.SelectionStart);
        int start = _log.GetFirstCharIndexFromLine(index);
        if (start < 0) return;
        int end = _log.GetFirstCharIndexFromLine(index + 1);
        if (end < 0) end = _log.TextLength;
        string text = _log.Text[start..end].TrimEnd('\r', '\n');
        if (text.Length == 0) return;
        try
        {
            Clipboard.SetText(text);
            ShowToast("Log line copied");
        }
        catch (ExternalException)
        {
            ShowToast("Could not copy to the clipboard");
        }
    }

    // ---------------------------------------------------------------- progress + summary

    private void BeginConvertProgress(int total)
    {
        _convertStarted = DateTime.UtcNow;
        _convertTotal = Math.Max(total, 1);
        _baseTitle = AeroflyConv.Core.ProductInfo.Banner;
    }

    private void UpdateConvertProgress(int done, int failed)
    {
        TimeSpan elapsed = DateTime.UtcNow - _convertStarted;
        string eta = "";
        if (done > 0 && done < _convertTotal)
        {
            double perFile = elapsed.TotalSeconds / done;
            double left = perFile * (_convertTotal - done);
            eta = $"  \u00b7  ~{FormatSpan(TimeSpan.FromSeconds(left))} left";
        }
        CancelToast();
        _statusLabel.Text = $"{done} / {_convertTotal}  \u00b7  {FormatSpan(elapsed)}" +
                            (failed > 0 ? $"  \u00b7  {failed} failed" : "") + eta;

        int percent = (int)Math.Round(done * 100.0 / _convertTotal);
        Text = $"{_baseTitle}  \u2014  {percent}%  ({done}/{_convertTotal})";
    }

    private void EndConvertProgress(int failures)
    {
        Text = _baseTitle;
        if (failures == 0) return;
        AppendLog($"\u2500\u2500 {failures} file(s) failed \u2500\u2500", true);
        foreach (string path in _fileList.Items.Cast<string>())
        {
            if (_fileErrors.TryGetValue(path, out string? error))
                AppendLog($"   {Path.GetFileName(path)}  \u2014  {error}", true);
        }
        AppendLog("Tip: right-click a row to open its folder, Ctrl+Shift+C copies the selection.",
            warn: true);
    }

    private static string FormatSpan(TimeSpan span) =>
        span.TotalHours >= 1
            ? $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}"
            : $"{span.Minutes}:{span.Seconds:00}";
}
