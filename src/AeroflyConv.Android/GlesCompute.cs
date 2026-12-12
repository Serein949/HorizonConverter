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
/// dispatch. Used by the Adreno ASTC encoder; every failure returns false so the
/// caller can fall back to the CPU.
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
    private readonly Java.Nio.IntBuffer _bufferIds = Java.Nio.IntBuffer.Allocate(2);
    private readonly Java.Nio.IntBuffer _deleteIds = Java.Nio.IntBuffer.Allocate(1);

    public static GlesCompute? TryCreate(string shaderSource)
    {
        var compute = new GlesCompute();
        return compute.Initialize(shaderSource) ? compute : null;
    }

    private bool Initialize(string shaderSource)
    {
        try
        {
            _display = EGL14.EglGetDisplay(EGL14.EglDefaultDisplay);
            if (_display == EGL14.EglNoDisplay)
                return false;

            int[] major = new int[1];
            int[] minor = new int[1];
            if (!EGL14.EglInitialize(_display, major, 0, minor, 0))
                return false;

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
                return false;
            }

            int[] contextAttributes = { EGL14.EglContextClientVersion, 3, EGL14.EglNone };
            _context = EGL14.EglCreateContext(_display, configs[0], EGL14.EglNoContext, contextAttributes, 0);
            if (_context == EGL14.EglNoContext)
                return false;

            int[] surfaceAttributes = { EGL14.EglWidth, 1, EGL14.EglHeight, 1, EGL14.EglNone };
            _surface = EGL14.EglCreatePbufferSurface(_display, configs[0], surfaceAttributes, 0);
            if (_surface == EGL14.EglNoSurface)
                return false;

            if (!EGL14.EglMakeCurrent(_display, _surface, _surface, _context))
                return false;

            int shader = GLES31.GlCreateShader(GLES31.GlComputeShader);
            GLES31.GlShaderSource(shader, shaderSource);
            GLES31.GlCompileShader(shader);
            int[] status = new int[1];
            GLES31.GlGetShaderiv(shader, GLES31.GlCompileStatus, status, 0);
            if (status[0] == 0)
                return false;

            _program = GLES31.GlCreateProgram();
            GLES31.GlAttachShader(_program, shader);
            GLES31.GlLinkProgram(_program);
            GLES31.GlGetProgramiv(_program, GLES31.GlLinkStatus, status, 0);
            GLES31.GlDeleteShader(shader);
            if (status[0] == 0)
                return false;

            GLES31.GlGenBuffers(1, new[] { _srcBuffer }, 0);
            GLES31.GlGenBuffers(1, new[] { _dstBuffer }, 0);
            return _srcBuffer != 0 && _dstBuffer != 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Runs the kernel over <paramref name="source"/> (RGBA bytes) and copies the
    /// 16-byte blocks back. Returns false on any driver/runtime failure.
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
        out uint[] blocks)
    {
        blocks = Array.Empty<uint>();
        int blocksX = (width + blockWidth - 1) / blockWidth;
        int blocksY = (height + blockHeight - 1) / blockHeight;
        int blockCount = blocksX * blocksY;
        if (blockCount <= 0)
            return false;

        try
        {
            GLES31.GlUseProgram(_program);

            GLES31.GlBindBuffer(GLES31.GlShaderStorageBuffer, _srcBuffer);
            GLES31.GlBufferData(GLES31.GlShaderStorageBuffer, source.Length, null, GLES31.GlDynamicDraw);
            var srcMap = GLES31.GlMapBufferRange(
                GLES31.GlShaderStorageBuffer, 0, source.Length,
                GLES31.GlMapWriteBit | GLES31.GlMapInvalidateBufferBit);
            if (srcMap is not ByteBuffer srcBytes)
                return false;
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

            GLES31.GlBindBuffer(GLES31.GlShaderStorageBuffer, _dstBuffer);
            var dstMap = GLES31.GlMapBufferRange(
                GLES31.GlShaderStorageBuffer, 0, dstLength,
                GLES31.GlMapReadBit | GLES31.GlMapInvalidateBufferBit);
            if (dstMap is not ByteBuffer dstBytes)
                return false;

            byte[] raw = new byte[dstLength];
            dstBytes.Get(raw);
            GLES31.GlUnmapBuffer(GLES31.GlShaderStorageBuffer);

            blocks = new uint[blockCount * 4];
            System.Buffer.BlockCopy(raw, 0, blocks, 0, dstLength);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        try
        {
            if (_srcBuffer != 0)
                GLES31.GlDeleteBuffers(1, _deleteIds);
            if (_dstBuffer != 0)
                GLES31.GlDeleteBuffers(1, _deleteIds);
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
