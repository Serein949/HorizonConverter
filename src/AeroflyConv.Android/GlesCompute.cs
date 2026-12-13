using Android.Opengl;
using Java.Nio;
using EGL14 = Android.Opengl.EGL14;
using EglConfig = Android.Opengl.EGLConfig;
using EglContext = Android.Opengl.EGLContext;
using EglDisplay = Android.Opengl.EGLDisplay;
using EglSurface = Android.Opengl.EGLSurface;

namespace AeroflyConv.Android;

/// <summary>
/// Headless GLES 3.1 compute helper: an EGL pbuffer context plus one SSBO-to-SSBO
/// dispatch. <see cref="TryCreate"/> reports why the context or the kernel could not be
/// created so the caller can log it and fall back to the CPU encoder.
/// </summary>
internal sealed class GlesCompute : IDisposable
{
    private const int EglOpenGlEs3Bit = 0x0040;

    private EglDisplay _display = EGL14.EglNoDisplay;
    private EglContext _context = EGL14.EglNoContext;
    private EglSurface _surface = EGL14.EglNoSurface;
    private int _program;
    private int _srcBuffer;
    private int _dstBuffer;
    private readonly object _gate = new();
    private readonly Java.Nio.IntBuffer _bufferIds = Java.Nio.IntBuffer.Allocate(2);
    private readonly Java.Nio.IntBuffer _deleteIds = Java.Nio.IntBuffer.Allocate(1);

    public static GlesCompute? TryCreate(string shaderSource, out string reason)
    {
        return TryCreate(shaderSource, out reason, out _);
    }

    public static GlesCompute? TryCreate(string shaderSource, out string reason, out string renderer)
    {
        var compute = new GlesCompute();
        if (compute.Initialize(shaderSource, out reason))
        {
            renderer = compute.ReadRenderer();
            return compute;
        }

        renderer = string.Empty;
        compute.Dispose();
        return null;
    }

    /// <summary>GL_RENDERER of the context we made, e.g. "Adreno (TM) 740", "Mali-G715", "Xclipse 920".</summary>
    private string ReadRenderer()
    {
        try
        {
            string? name = GLES20.GlGetString(GLES20.GlRenderer);
            return name ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private bool Initialize(string shaderSource, out string reason)
    {
        reason = "unknown failure";
        try
        {
            _display = EGL14.EglGetDisplay(EGL14.EglDefaultDisplay);
            if (_display == EGL14.EglNoDisplay)
            {
                reason = "eglGetDisplay returned EGL_NO_DISPLAY";
                return false;
            }

            int[] major = new int[1];
            int[] minor = new int[1];
            if (!EGL14.EglInitialize(_display, major, 0, minor, 0))
            {
                reason = $"eglInitialize failed (0x{EGL14.EglGetError():X4})";
                return false;
            }

            int[] configAttributes =
            {
                EGL14.EglRenderableType, EglOpenGlEs3Bit,
                EGL14.EglSurfaceType, EGL14.EglPbufferBit,
                EGL14.EglRedSize, 8,
                EGL14.EglGreenSize, 8,
                EGL14.EglBlueSize, 8,
                EGL14.EglNone,
            };

            var configs = new EglConfig[1];
            int[] configCount = new int[1];
            if (!EGL14.EglChooseConfig(_display, configAttributes, 0, configs, 0, 1, configCount, 0) ||
                configCount[0] < 1)
            {
                reason = $"eglChooseConfig found no ES3 pbuffer config (0x{EGL14.EglGetError():X4})";
                return false;
            }

            int[] contextAttributes = { EGL14.EglContextClientVersion, 3, EGL14.EglNone };
            _context = EGL14.EglCreateContext(_display, configs[0], EGL14.EglNoContext, contextAttributes, 0);
            if (_context == EGL14.EglNoContext)
            {
                reason = $"eglCreateContext failed (0x{EGL14.EglGetError():X4})";
                return false;
            }

            int[] surfaceAttributes = { EGL14.EglWidth, 1, EGL14.EglHeight, 1, EGL14.EglNone };
            _surface = EGL14.EglCreatePbufferSurface(_display, configs[0], surfaceAttributes, 0);
            if (_surface == EGL14.EglNoSurface)
            {
                reason = $"eglCreatePbufferSurface failed (0x{EGL14.EglGetError():X4})";
                return false;
            }

            if (!EGL14.EglMakeCurrent(_display, _surface, _surface, _context))
            {
                reason = $"eglMakeCurrent failed (0x{EGL14.EglGetError():X4})";
                return false;
            }

            reason = $"GLES {GLES31.GlGetString(GLES31.GlVersion)} / {GLES31.GlGetString(GLES31.GlRenderer)}";

            int shader = GLES31.GlCreateShader(GLES31.GlComputeShader);
            if (shader == 0)
            {
                reason = $"glCreateShader failed (0x{GLES31.GlGetError():X4})";
                return false;
            }

            GLES31.GlShaderSource(shader, shaderSource);
            GLES31.GlCompileShader(shader);
            int[] status = new int[1];
            GLES31.GlGetShaderiv(shader, GLES31.GlCompileStatus, status, 0);
            if (status[0] == 0)
            {
                reason = "shader compile failed: " + ShaderLog(shader);
                GLES31.GlDeleteShader(shader);
                return false;
            }

            _program = GLES31.GlCreateProgram();
            GLES31.GlAttachShader(_program, shader);
            GLES31.GlLinkProgram(_program);
            GLES31.GlGetProgramiv(_program, GLES31.GlLinkStatus, status, 0);
            GLES31.GlDeleteShader(shader);
            if (status[0] == 0)
            {
                reason = "program link failed: " + ProgramLog(_program);
                return false;
            }

            int[] ids = new int[2];
            GLES31.GlGenBuffers(2, ids, 0);
            int genError = GLES31.GlGetError();
            _srcBuffer = ids[0];
            _dstBuffer = ids[1];
            if (_srcBuffer == 0 || _dstBuffer == 0)
            {
                reason = $"glGenBuffers returned 0 (gl error 0x{genError:X4})";
                return false;
            }

            // The context stays bound to the thread that created it, so release it here and
            // re-bind on every Run() call.
            EGL14.EglMakeCurrent(_display, EGL14.EglNoSurface, EGL14.EglNoSurface, EGL14.EglNoContext);
            reason = "ready";
            return true;
        }
        catch (Exception ex)
        {
            reason = $"{ex.GetType().Name}: {ex.Message}";
            return false;
        }
    }

    private static string ShaderLog(int shader)
    {
        try
        {
            return GLES31.GlGetShaderInfoLog(shader)?.Trim() ?? "(no log)";
        }
        catch
        {
            return "(log unavailable)";
        }
    }

    private static string ProgramLog(int program)
    {
        try
        {
            return GLES31.GlGetProgramInfoLog(program)?.Trim() ?? "(no log)";
        }
        catch
        {
            return "(log unavailable)";
        }
    }

    /// <summary>
    /// Runs the kernel over <paramref name="source"/> (RGBA bytes) and copies the 16-byte
    /// blocks back. Returns false on any driver or runtime failure.
    /// </summary>
    public bool Run(
        byte[] source,
        int width,
        int height,
        int blockWidth,
        int blockHeight,
        int mode,
        int gridWidth,
        int gridHeight,
        int weightBits,
        int endpointBits,
        int endpointCount,
        int cem,
        out uint[] blocks,
        out string error)
    {
        blocks = Array.Empty<uint>();
        error = string.Empty;

        int blocksX = (width + blockWidth - 1) / blockWidth;
        int blocksY = (height + blockHeight - 1) / blockHeight;
        int blockCount = blocksX * blocksY;
        if (blockCount <= 0)
        {
            error = "empty image";
            return false;
        }

        lock (_gate)
        {
        try
        {
            if (!EGL14.EglMakeCurrent(_display, _surface, _surface, _context))
            {
                error = $"eglMakeCurrent failed (0x{EGL14.EglGetError():X4})";
                return false;
            }

            GLES31.GlUseProgram(_program);

            GLES31.GlBindBuffer(GLES31.GlShaderStorageBuffer, _srcBuffer);
            GLES31.GlBufferData(GLES31.GlShaderStorageBuffer, source.Length, null, GLES31.GlDynamicDraw);
            var srcMap = GLES31.GlMapBufferRange(
                GLES31.GlShaderStorageBuffer, 0, source.Length,
                GLES31.GlMapWriteBit | GLES31.GlMapInvalidateBufferBit);
            if (srcMap is not ByteBuffer srcBytes)
            {
                error = $"map(source) returned {srcMap?.GetType().Name ?? "null"}";
                return false;
            }

            srcBytes.Put(source);
            GLES31.GlUnmapBuffer(GLES31.GlShaderStorageBuffer);

            int dstLength = blockCount * 16;
            GLES31.GlBindBuffer(GLES31.GlShaderStorageBuffer, _dstBuffer);
            GLES31.GlBufferData(GLES31.GlShaderStorageBuffer, dstLength, null, GLES31.GlDynamicDraw);

            GLES31.GlBindBufferBase(GLES31.GlShaderStorageBuffer, 0, _srcBuffer);
            GLES31.GlBindBufferBase(GLES31.GlShaderStorageBuffer, 1, _dstBuffer);

            GLES31.GlUniform1i(GLES31.GlGetUniformLocation(_program, "uWidth"), width);
            GLES31.GlUniform1i(GLES31.GlGetUniformLocation(_program, "uHeight"), height);
            GLES31.GlUniform1i(GLES31.GlGetUniformLocation(_program, "uBlocksX"), blocksX);
            GLES31.GlUniform1i(GLES31.GlGetUniformLocation(_program, "uBw"), blockWidth);
            GLES31.GlUniform1i(GLES31.GlGetUniformLocation(_program, "uBh"), blockHeight);
            GLES31.GlUniform1i(GLES31.GlGetUniformLocation(_program, "uGw"), gridWidth);
            GLES31.GlUniform1i(GLES31.GlGetUniformLocation(_program, "uGh"), gridHeight);
            GLES31.GlUniform1i(GLES31.GlGetUniformLocation(_program, "uWBits"), weightBits);
            GLES31.GlUniform1i(GLES31.GlGetUniformLocation(_program, "uEpBits"), endpointBits);
            GLES31.GlUniform1i(GLES31.GlGetUniformLocation(_program, "uEpCount"), endpointCount);
            GLES31.GlUniform1i(GLES31.GlGetUniformLocation(_program, "uMode"), mode);
            GLES31.GlUniform1i(GLES31.GlGetUniformLocation(_program, "uCem"), cem);

            GLES31.GlDispatchCompute((blockCount + 63) / 64, 1, 1);
            GLES31.GlMemoryBarrier(GLES31.GlShaderStorageBarrierBit | GLES31.GlBufferUpdateBarrierBit);
            GLES31.GlFinish();

            int glError = GLES31.GlGetError();
            if (glError != GLES31.GlNoError)
            {
                error = $"gl error 0x{glError:X4} after dispatch";
                return false;
            }

            GLES31.GlBindBuffer(GLES31.GlShaderStorageBuffer, _dstBuffer);
            var dstMap = GLES31.GlMapBufferRange(
                GLES31.GlShaderStorageBuffer, 0, dstLength,
                GLES31.GlMapReadBit);
            if (dstMap is not ByteBuffer dstBytes)
            {
                error = $"map(output) returned {dstMap?.GetType().Name ?? "null"} (gl error 0x{GLES31.GlGetError():X4}, len {dstLength})";
                return false;
            }

            byte[] raw = new byte[dstLength];
            dstBytes.Get(raw);
            GLES31.GlUnmapBuffer(GLES31.GlShaderStorageBuffer);

            blocks = new uint[blockCount * 4];
            System.Buffer.BlockCopy(raw, 0, blocks, 0, dstLength);
            return true;
        }
        catch (Exception ex)
        {
            error = $"{ex.GetType().Name}: {ex.Message}";
            return false;
        }
        finally
        {
            try
            {
                EGL14.EglMakeCurrent(_display, EGL14.EglNoSurface, EGL14.EglNoSurface, EGL14.EglNoContext);
            }
            catch
            {
                // best effort
            }
        }
        }
    }

    public void Dispose()
    {
        try
        {
            if (_srcBuffer != 0 || _dstBuffer != 0)
            {
                int[] ids = { _srcBuffer, _dstBuffer };
                GLES31.GlDeleteBuffers(2, ids, 0);
            }

            if (_program != 0)
                GLES31.GlDeleteProgram(_program);

            if (_display != EGL14.EglNoDisplay)
            {
                EGL14.EglMakeCurrent(_display, EGL14.EglNoSurface, EGL14.EglNoSurface, EGL14.EglNoContext);
                if (_surface != EGL14.EglNoSurface)
                    EGL14.EglDestroySurface(_display, _surface);
                if (_context != EGL14.EglNoContext)
                    EGL14.EglDestroyContext(_display, _context);
                EGL14.EglTerminate(_display);
            }
        }
        catch
        {
            // best effort
        }

        _display = EGL14.EglNoDisplay;
        _context = EGL14.EglNoContext;
        _surface = EGL14.EglNoSurface;
        _program = 0;
        _srcBuffer = 0;
        _dstBuffer = 0;
    }
}
