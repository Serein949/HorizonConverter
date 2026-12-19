using System.Diagnostics;
using System.Text;
using AeroflyConv.Core.Codecs;

namespace AeroflyConv.Gui;

/// <summary>
/// ASTC encoding on the desktop GPU (OpenCL).
/// <para>
/// WinForms loads GDI+, and in this process the OpenCL ICD crashes inside <c>clGetPlatformIDs</c> once
/// GDI+ is loaded, so the real encoder cannot live here. Instead the console executable is started in a
/// hidden worker mode and this class talks to it over stdin/stdout. When the worker is missing, has no
/// usable OpenCL device or dies, <see cref="TryEncode"/> simply returns false and the CPU encoder takes over.
/// </para>
/// </summary>
internal sealed class GpuWorkerEncoder : IAstcGpuEncoder, IDisposable
{
    private const int HandshakeTimeoutMs = 30000;

    private readonly string _workerPath;
    private readonly object _gate = new();
    private Process? _process;
    private BinaryWriter? _writer;
    private BinaryReader? _reader;
    private bool _ready;
    private bool _broken;
    private string _device = "OpenCL";
    private bool _disposed;



    public GpuWorkerEncoder(string workerPath)
    {
        _workerPath = workerPath;
    }

    public string Name => $"OpenCL GPU ({_device})";

    public bool IsAvailable => _ready && !_broken && !_disposed;

    /// <summary>Last status reported by the worker, e.g. "GPU ready · 107 ms · NVIDIA GeForce RTX 3060".</summary>
    public string Status { get; private set; } = "not started";

    /// <summary>Looks for the console build that hosts the worker.</summary>
    public static string? FindWorkerExecutable()
    {
        string exe = OperatingSystem.IsWindows() ? "HorizonConverter.exe" : "HorizonConverter";
        var candidates = new List<string>();
        string? env = Environment.GetEnvironmentVariable("HORIZON_GPU_WORKER");
        if (!string.IsNullOrWhiteSpace(env)) candidates.Add(env.Trim().Trim('"'));
        string baseDir = AppContext.BaseDirectory;
        candidates.Add(Path.Combine(baseDir, "HorizonConverter.Cli.exe"));
        candidates.Add(Path.GetFullPath(Path.Combine(baseDir, "..", "cli", exe)));
        candidates.Add(Path.GetFullPath(Path.Combine(baseDir, "cli", exe)));
        candidates.Add(Path.GetFullPath(Path.Combine(baseDir, "..", "..", "cli", exe)));
        // development layout: src\AeroflyConv.Gui\bin\Release\net10.0-windows -> src\AeroflyConv.Cli\bin\Release\net10.0
        candidates.Add(Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "AeroflyConv.Cli", "bin", "Release", "net10.0", exe)));
        candidates.Add(Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "AeroflyConv.Cli", "bin", "Debug", "net10.0", exe)));
        foreach (string path in candidates)
        {
            try
            {
                if (File.Exists(path)) return path;
            }
            catch (Exception)
            {
                // keep looking at the next candidate
            }
        }
        return null;
    }

    /// <summary>
    /// Finds the worker executable, starts it and installs the encoder when the GPU is usable.
    /// Returns null (and leaves the CPU encoder in place) otherwise.
    /// </summary>
    public static GpuWorkerEncoder? TryInstall(out string detail)
    {
        detail = "";
        if (Environment.GetEnvironmentVariable("HORIZON_GUI_GPU") == "0")
        {
            detail = "disabled by HORIZON_GUI_GPU=0";
            return null;
        }

        string? path = FindWorkerExecutable();
        if (path is null)
        {
            detail = "worker executable not found";
            return null;
        }

        var encoder = new GpuWorkerEncoder(path);
        if (!encoder.Probe())
        {
            detail = encoder.Status;
            encoder.Dispose();
            return null;
        }
        AstcGpuEncoder.Install(encoder);
        detail = encoder.Status;
        return encoder;
    }

    /// <summary>Starts the worker and waits for its handshake. Safe to call more than once.</summary>
    public bool Probe()
    {
        lock (_gate) return EnsureStarted();
    }

    private bool EnsureStarted()
    {
        if (_ready && !_broken) return true;
        if (_broken || _disposed) return false;
        if (_process is not null) return false;

        try
        {
            var info = new ProcessStartInfo
            {
                FileName = _workerPath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(_workerPath) ?? AppContext.BaseDirectory,
            };
            info.ArgumentList.Add("--astc-gpu-worker");

            var process = new Process { StartInfo = info };
            if (!process.Start()) throw new InvalidOperationException("worker did not start");
            process.ErrorDataReceived += (_, _) => { };
            process.BeginErrorReadLine();
            _process = process;
            _writer = new BinaryWriter(process.StandardInput.BaseStream, Encoding.UTF8, leaveOpen: true);
            _reader = new BinaryReader(process.StandardOutput.BaseStream, Encoding.UTF8, leaveOpen: true);

            // The handshake runs OpenCL init + a 128x128 self-test; wait for it with a timeout so a stuck
            // driver can never hang the GUI at startup.
            int ready = 0;
            string name = "";
            string status = "";
            var handshake = new Thread(() =>
            {
                ready = _reader.ReadInt32();
                name = _reader.ReadString();
                status = _reader.ReadString();
            }) { IsBackground = true };
            handshake.Start();
            if (!handshake.Join(HandshakeTimeoutMs))
            {
                Status = "GPU worker did not answer in time";
                KillProcess();
                _broken = true;
                return false;
            }

            Status = status;
            if (ready != 1)
            {
                _broken = true;
                KillProcess();
                return false;
            }

            // "GPU ready · 44 ms (128x128) · NVIDIA GeForce RTX 3060 Laptop GPU"
            string? device = status.Split('\u00b7').Select(p => p.Trim()).LastOrDefault(p => p.Length > 0);
            _device = string.IsNullOrWhiteSpace(device) || device.StartsWith("GPU ready", StringComparison.Ordinal)
                ? name
                : device;
            _ready = true;
            return true;
        }
        catch (Exception ex)
        {
            Status = ex.GetType().Name + ": " + ex.Message;
            KillProcess();
            _broken = true;
            return false;
        }
    }

    public bool TryEncode(
        ReadOnlySpan<byte> rgba,
        int width,
        int height,
        int blockWidth,
        int blockHeight,
        AstcQuality quality,
        Span<byte> output)
    {
        if (_broken || _disposed) return false;
        if (width <= 0 || height <= 0 || rgba.Length != width * height * 4) return false;

        lock (_gate)
        {
            if (!EnsureStarted()) return false;
            try
            {
                int blocksX = (width + blockWidth - 1) / blockWidth;
                int blocksY = (height + blockHeight - 1) / blockHeight;
                int outLength = blocksX * blocksY * 16;
                if (outLength <= 0 || output.Length < outLength) return false;

                _writer!.Write(width);
                _writer.Write(height);
                _writer.Write(blockWidth);
                _writer.Write(blockHeight);
                _writer.Write((int)quality);
                _writer.Write(rgba.Length);
                _writer.Write(rgba);
                _writer.Flush();

                int ok = _reader!.ReadInt32();
                int length = _reader.ReadInt32();
                if (ok != 1) return false;
                if (length != outLength) throw new InvalidDataException("unexpected block byte count " + length);
                byte[] buffer = new byte[length];
                int read = 0;
                while (read < length)
                {
                    int n = _reader.Read(buffer, read, length - read);
                    if (n <= 0) throw new EndOfStreamException();
                    read += n;
                }
                buffer.AsSpan().CopyTo(output);
                return true;
            }
            catch (Exception ex)
            {
                Status = ex.GetType().Name + ": " + ex.Message;
                _broken = true;
                _ready = false;
                KillProcess();
                return false;
            }
        }
    }

    private void KillProcess()
    {
        try { _writer?.Dispose(); } catch (Exception) { }
        try { _reader?.Dispose(); } catch (Exception) { }
        _writer = null;
        _reader = null;
        try
        {
            if (_process is not null && !_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit(3000);
            }
        }
        catch (Exception)
        {
            // the process may already be gone
        }
        try { _process?.Dispose(); } catch (Exception) { }
        _process = null;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _ready = false;
            KillProcess();
        }
    }
}
