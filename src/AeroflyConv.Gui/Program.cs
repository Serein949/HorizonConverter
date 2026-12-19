using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using AeroflyConv.Core;

namespace AeroflyConv.Gui;

internal static class Program
{
    private static readonly string TracePath = Path.Combine(AppContext.BaseDirectory, "shot_trace.txt");
    private static readonly string ErrorLogPath = Path.Combine(AppContext.BaseDirectory, "AeroflyConv-error.log");
    private static bool _trace;
    private static GpuWorkerEncoder? _gpuWorker;

    [STAThread]
    private static void Main(string[] args)
    {
        try
        {
            // Windows Forms writes a temporary activation-context manifest on startup. On machines
            // where %TEMP% is not writable that throws and the app dies without any window, so point
            // TMP/TEMP at a folder we know we can write before touching WinForms.
            PrepareTempDirectory();
            // `--lang zh|en` only selects the interface language (Ui.Loc reads it); drop it before switch handling.
            args = StripLanguageSwitch(args);
            AeroflyConv.Desktop.DesktopImageDecoder.Install();
            AeroflyConv.Core.Media.ImageIo.PreferManagedPng = true;
            AeroflyConv.Core.EngineText.Chinese = Ui.Loc.Chinese;

            // Desktop GPU acceleration: WinForms loads GDI+, which crashes every OpenCL ICD inside this
            // process, so the OpenCL ASTC encoder lives in the console executable and runs as a hidden
            // worker. Missing worker or no OpenCL device simply leaves the CPU encoder in place.
            try { _gpuWorker = GpuWorkerEncoder.TryInstall(out _); }
            catch (Exception) { _gpuWorker = null; }


            try
            {
                ApplicationConfiguration.Initialize();
            }
            catch (Exception ex)
            {
                LogCrash("Initialize", ex);
                try { Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); }
                catch (Exception) { }
            }

            try { Application.SetColorMode(SystemColorMode.Dark); }
            catch (Exception ex) { LogCrash("SetColorMode", ex); }

            Application.ThreadException += (_, e) =>
            {
                Trace("ThreadException " + e.Exception);
                LogCrash("ThreadException", e.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                var error = e.ExceptionObject as Exception;
                Trace("Unhandled " + error);
                LogCrash("Unhandled", error);
            };

            // `AeroflyConv.exe --screenshot out.png` captures the live window and exits (docs / UI tests).
            // `--selftest-settings` writes ui.json once and exits; used by the UI smoke test.
            if (args.Length >= 1 && args[0] == "--selftest-settings")
            {
                using var probe = new MainForm();
                probe.SaveSettingsForTest();
                Console.WriteLine("settings: " + Ui.UiSettings.FilePath);
                return;
            }

            // `--selftest-about` builds and tears down the About dialog once; used by the UI smoke test.
            if (args.Length >= 1 && args[0] == "--selftest-about")
            {
                using var about = new Ui.AboutForm();
                about.Show();
                Application.DoEvents();
                about.Close();
                Console.WriteLine("about: ok");
                return;
            }

            // `--resize-bench` measures the synchronous relayout + repaint cost of a resize step;
            // used to verify that the UI stays cheap enough for live window resizing / maximize.
            if (args.Length >= 1 && args[0] == "--resize-bench")
            {
                using var bench = new MainForm();
                bench.Show();
                Application.DoEvents();
                var clock = System.Diagnostics.Stopwatch.StartNew();
                double layoutMs = 0, paintMs = 0;
                const int steps = 30;
                for (int i = 0; i < steps; i++)
                {
                    clock.Restart();
                    bench.Bounds = new Rectangle(bench.Left, bench.Top, 1100 + i * 12, 720 + i * 8);
                    layoutMs += clock.Elapsed.TotalMilliseconds;
                    clock.Restart();
                    bench.Update();
                    Application.DoEvents();
                    paintMs += clock.Elapsed.TotalMilliseconds;
                }
                clock.Stop();
                Console.WriteLine($"resize: layout {layoutMs / steps:0.0} ms + paint {paintMs / steps:0.0} ms per step ({steps} steps)");
                clock.Restart();
                bench.WindowState = FormWindowState.Maximized;
                bench.Update();
                Application.DoEvents();
                clock.Stop();
                Console.WriteLine($"maximize repaint: {clock.Elapsed.TotalMilliseconds:0} ms");
                bench.Close();
                return;
            }

            // `--screenshot-terms out.png` captures the licence dialog for the docs.
            if (args.Length >= 2 && args[0] == "--screenshot-terms")
            {
                using var terms = new Ui.TermsForm();
                terms.Show();
                Application.DoEvents();
                System.Threading.Thread.Sleep(300);
                Application.DoEvents();
                Capture(terms, Path.GetFullPath(args[1]));
                terms.Close();
                return;
            }
            if (args.Length >= 2 && args[0] == "--screenshot")
            {
                string path = Path.GetFullPath(args[1]);
                bool runConvert = false;
                var resizeShots = new List<Size>();
                _trace = Environment.GetEnvironmentVariable("AEROFLYCONV_UI_TRACE") == "1";
                using var form = new MainForm();
                for (int i = 2; i < args.Length; i++)
                {
                    if (args[i] == "--nav" && int.TryParse(args[i + 1], out int navIndex))
                        form.SelectNav(navIndex);
                    else if (args[i] == "--target" && int.TryParse(args[i + 1], out int targetIndex))
                        form.SetTargetForScreenshot(targetIndex);
                    else if (args[i] == "--queue" && i + 1 < args.Length)
                        form.QueueForScreenshot(args[i + 1]);
                    else if (args[i] == "--resize" && i + 1 < args.Length)
                    {
                        string[] wh = args[i + 1].Split('x');
                        if (wh.Length == 2 && int.TryParse(wh[0], out int rw) && int.TryParse(wh[1], out int rh))
                            resizeShots.Add(new Size(rw, rh));
                    }
                    else if (args[i] == "--run")
                        runConvert = true;
                }

                if (resizeShots.Count > 0)
                {
                    // Layout regression aid: walk through a list of window sizes and save one capture each.
                    int shotIndex = -1;
                    bool captureNext = false;
                    var resizeTimer = new System.Windows.Forms.Timer { Interval = 400 };
                    resizeTimer.Tick += (_, _) =>
                    {
                        try
                        {
                            if (captureNext)
                            {
                                Size done = resizeShots[shotIndex];
                                string shot = Path.Combine(Path.GetDirectoryName(path) ?? "",
                                    Path.GetFileNameWithoutExtension(path) + "_" + done.Width + "x" + done.Height + ".png");
                                Capture(form, shot);
                                captureNext = false;
                                resizeTimer.Interval = 400;
                                return;
                            }
                            shotIndex++;
                            if (shotIndex >= resizeShots.Count)
                            {
                                resizeTimer.Stop();
                                form.Close();
                                return;
                            }
                            form.Bounds = new Rectangle(form.Left, form.Top, resizeShots[shotIndex].Width, resizeShots[shotIndex].Height);
                            captureNext = true;
                            resizeTimer.Interval = 700;
                        }
                        catch (Exception ex)
                        {
                            Trace("resize capture failed: " + ex);
                            resizeTimer.Stop();
                            form.Close();
                        }
                    };
                    form.Shown += (_, _) => { Trace("shown (resize walk)"); resizeTimer.Start(); };
                    Application.Run(form);
                    return;
                }
                var timer = new System.Windows.Forms.Timer { Interval = 1000 };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    try
                    {
                        Capture(form, path);
                    }
                    catch (Exception ex)
                    {
                        Trace("capture failed: " + ex);
                        LogCrash("screenshot", ex);
                    }
                    finally
                    {
                        form.Close();
                    }
                };
                form.Shown += (_, _) =>
                {
                    Trace("shown");
                    if (runConvert)
                    {
                        form.StartConvertForScreenshot();
                        timer.Interval = 6000;
                    }
                    timer.Start();
                };
                Application.Run(form);
                return;
            }

            if (!EnsureTermsAccepted(args)) return;

            Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            LogCrash("Fatal", ex);
            ShowFatalError(ex);
        }
    }

    private static string[] StripLanguageSwitch(string[] args)
    {
        var list = new List<string>(args.Length);
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--lang") { i++; continue; }
            if (args[i].StartsWith("--lang=", StringComparison.OrdinalIgnoreCase)) continue;
            list.Add(args[i]);
        }
        return list.ToArray();
    }

    /// <summary>
    /// Shows the licence dialog once per agreement revision. Screenshot/selftest runs and the explicit
    /// <c>--accept-terms</c> switch skip it so automation never blocks on a modal window.
    /// </summary>
    private static bool EnsureTermsAccepted(string[] args)
    {
        if (args.Contains("--accept-terms", StringComparer.OrdinalIgnoreCase)) return true;
        if (args.Length >= 1 && (args[0] == "--screenshot" || args[0].StartsWith("--selftest", StringComparison.Ordinal)))
            return true;

        var settings = Ui.UiSettings.Load();
        if (string.Equals(settings.TermsVersion, Terms.Version, StringComparison.Ordinal)) return true;

        using var terms = new Ui.TermsForm();
        if (terms.ShowDialog() != DialogResult.OK || !terms.Accepted) return false;

        settings.TermsVersion = Terms.Version;
        settings.Save();
        return true;
    }

    /// <summary>Makes sure %TMP%/%TEMP% point somewhere writable before any WinForms call.</summary>
    private static void PrepareTempDirectory()
    {
        string[] candidates =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AeroflyConv", "temp"),
            Path.Combine(AppContext.BaseDirectory, "temp"),
        ];

        foreach (string candidate in candidates)
        {
            try
            {
                Directory.CreateDirectory(candidate);
                string probe = Path.Combine(candidate, "probe.tmp");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                Environment.SetEnvironmentVariable("TMP", candidate);
                Environment.SetEnvironmentVariable("TEMP", candidate);
                return;
            }
            catch (Exception)
            {
                // try the next candidate
            }
        }
    }

    private static void ShowFatalError(Exception ex)
    {
        string message = Ui.Loc.FatalMessage(ex.GetType().Name, ex.Message, ErrorLogPath);
        try
        {
            MessageBox.Show(message, "Horizon Converter", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception)
        {
            try { Console.Error.WriteLine(message); }
            catch (Exception) { }
        }
    }

    private static void Capture(Form form, string path)
    {
        Trace($"capture start {form.Width}x{form.Height} visible={form.Visible} loc={form.Location}");
        using var bmp = new Bitmap(form.Width, form.Height);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            form.Invalidate(true);
            form.Update();
            Application.DoEvents();
            IntPtr hdc = g.GetHdc();
            bool ok = PrintWindow(form.Handle, hdc, 2);
            g.ReleaseHdc(hdc);
            Trace("printwindow=" + ok);
            if (!ok)
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                Trace("drawtobitmap fallback");
            }
        }
        bmp.Save(path, ImageFormat.Png);
        Trace("saved " + path);
    }

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    internal static void Trace(string message)
    {
        if (!_trace) return;
        try
        {
            File.AppendAllText(TracePath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine);
        }
        catch (Exception)
        {
            // tracing is best effort only
        }
    }

    internal static void LogCrash(string kind, Exception? ex)
    {
        try
        {
            File.AppendAllText(ErrorLogPath,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {kind}: {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // never let logging mask the original failure
        }
    }
}
