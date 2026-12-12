using System.Runtime.InteropServices;
using System.Text;

namespace AeroflyConv.Gpu;

/// <summary>
/// Minimal OpenCL 1.2/2.0 interop: platform and device enumeration, one context and queue,
/// plus buffer helpers. Kept deliberately small - the encoder only needs a compute program
/// and two buffers.
/// </summary>
internal static class OpenCl
{
    private const uint ClDeviceTypeGpu = 1u << 2;
    private const ulong ClMemReadWrite = 1u << 0;

    internal const uint DeviceName = 0x102B;
    internal const uint DeviceVendor = 0x102C;
    internal const uint ProgramBuildLog = 0x1183;

    [DllImport("OpenCL.dll", SetLastError = true)]
    private static extern int clGetPlatformIDs(uint entries, [Out] IntPtr[]? platforms, out uint count);

    [DllImport("OpenCL.dll", SetLastError = true)]
    private static extern int clGetDeviceIDs(IntPtr platform, ulong deviceType, uint entries, [Out] IntPtr[]? devices, out uint count);

    [DllImport("OpenCL.dll", SetLastError = true)]
    private static extern int clGetDeviceInfo(IntPtr device, uint param, UIntPtr size, IntPtr value, out UIntPtr sizeReturned);

    [DllImport("OpenCL.dll", SetLastError = true)]
    private static extern IntPtr clCreateContext(IntPtr properties, uint count, IntPtr[] devices, IntPtr callback, IntPtr userData, out int error);

    [DllImport("OpenCL.dll", EntryPoint = "clCreateCommandQueueWithProperties", SetLastError = true)]
    private static extern IntPtr clCreateCommandQueueWithProperties(IntPtr context, IntPtr device, IntPtr properties, out int error);

    [DllImport("OpenCL.dll", EntryPoint = "clCreateCommandQueue", SetLastError = true)]
    private static extern IntPtr clCreateCommandQueueLegacy(IntPtr context, IntPtr device, ulong properties, out int error);

    [DllImport("OpenCL.dll", SetLastError = true)]
    private static extern IntPtr clCreateProgramWithSource(IntPtr context, uint count, IntPtr[] strings, IntPtr[]? lengths, out int error);

    [DllImport("OpenCL.dll", SetLastError = true)]
    private static extern int clBuildProgram(IntPtr program, uint count, IntPtr[]? devices, string? options, IntPtr callback, IntPtr userData);

    [DllImport("OpenCL.dll", SetLastError = true)]
    internal static extern int clGetProgramBuildInfo(IntPtr program, IntPtr device, uint param, UIntPtr size, IntPtr value, out UIntPtr sizeReturned);

    [DllImport("OpenCL.dll", SetLastError = true)]
    internal static extern IntPtr clCreateKernel(IntPtr program, string name, out int error);

    [DllImport("OpenCL.dll", SetLastError = true)]
    internal static extern IntPtr clCreateBuffer(IntPtr context, ulong flags, UIntPtr size, IntPtr hostPointer, out int error);

    [DllImport("OpenCL.dll", SetLastError = true)]
    internal static extern int clEnqueueWriteBuffer(IntPtr queue, IntPtr buffer, uint blocking, UIntPtr offset, UIntPtr size, IntPtr source, uint eventCount, IntPtr[]? events, IntPtr completion);

    [DllImport("OpenCL.dll", SetLastError = true)]
    internal static extern int clEnqueueReadBuffer(IntPtr queue, IntPtr buffer, uint blocking, UIntPtr offset, UIntPtr size, IntPtr destination, uint eventCount, IntPtr[]? events, IntPtr completion);

    [DllImport("OpenCL.dll", SetLastError = true)]
    internal static extern int clSetKernelArg(IntPtr kernel, uint index, UIntPtr size, IntPtr value);

    [DllImport("OpenCL.dll", SetLastError = true)]
    internal static extern int clEnqueueNDRangeKernel(
        IntPtr queue,
        IntPtr kernel,
        uint dimensions,
        IntPtr[]? globalOffset,
        IntPtr[] globalSize,
        IntPtr[]? localSize,
        uint eventCount,
        IntPtr[]? events,
        IntPtr completion);

    [DllImport("OpenCL.dll", SetLastError = true)]
    internal static extern int clFinish(IntPtr queue);

    internal static bool TryCreateContext(out IntPtr device, out string deviceName, out string reason)
    {
        device = IntPtr.Zero;
        deviceName = string.Empty;
        reason = string.Empty;

        try
        {
            if (clGetPlatformIDs(0, null, out uint platformCount) != 0 || platformCount == 0)
            {
                reason = "no OpenCL platform";
                return false;
            }

            var platforms = new IntPtr[platformCount];
            if (clGetPlatformIDs(platformCount, platforms, out _) != 0)
            {
                reason = "clGetPlatformIDs failed";
                return false;
            }

            IntPtr best = IntPtr.Zero;
            string bestName = string.Empty;
            int bestScore = -1;

            foreach (IntPtr platform in platforms)
            {
                if (clGetDeviceIDs(platform, ClDeviceTypeGpu, 0, null, out uint deviceCount) != 0)
                    continue;

                var devices = new IntPtr[deviceCount];
                if (clGetDeviceIDs(platform, ClDeviceTypeGpu, deviceCount, devices, out _) != 0)
                    continue;

                foreach (IntPtr candidate in devices)
                {
                    string name = GetDeviceString(candidate, DeviceName);
                    string vendor = GetDeviceString(candidate, DeviceVendor);
                    int score = Score(name, vendor);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = candidate;
                        bestName = string.IsNullOrWhiteSpace(name) ? "unknown GPU" : name;
                    }
                }
            }

            if (best == IntPtr.Zero)
            {
                reason = "no GPU OpenCL device";
                return false;
            }

            device = best;
            deviceName = bestName;
            return true;
        }
        catch (Exception ex)
        {
            reason = $"{ex.GetType().Name}: {ex.Message}";
            return false;
        }
    }

    private static int Score(string name, string vendor)
    {
        string text = (name + " " + vendor).ToLowerInvariant();
        int score = 1;
        if (text.Contains("geforce") || text.Contains("radeon") || text.Contains("arc"))
            score += 4;
        if (text.Contains("rtx") || text.Contains("rx "))
            score += 2;
        if (text.Contains("uhd") || text.Contains("hd graphics"))
            score -= 1;
        return score;
    }

    private static string GetDeviceString(IntPtr device, uint param)
    {
        var buffer = Marshal.AllocHGlobal(512);
        try
        {
            if (clGetDeviceInfo(device, param, 512, buffer, out _) != 0)
                return string.Empty;
            return Marshal.PtrToStringAnsi(buffer)?.Trim() ?? string.Empty;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    internal static IntPtr CreateContext(IntPtr device, out int error)
        => clCreateContext(IntPtr.Zero, 1, new[] { device }, IntPtr.Zero, IntPtr.Zero, out error);

    internal static IntPtr CreateQueue(IntPtr context, IntPtr device, out int error)
    {
        try
        {
            return clCreateCommandQueueWithProperties(context, device, IntPtr.Zero, out error);
        }
        catch (EntryPointNotFoundException)
        {
            return clCreateCommandQueueLegacy(context, device, 0, out error);
        }
    }

    internal static IntPtr CreateProgram(IntPtr context, string source, out int error)
    {
        IntPtr text = Marshal.StringToHGlobalAnsi(source);
        try
        {
            return clCreateProgramWithSource(context, 1, new[] { text }, null, out error);
        }
        finally
        {
            Marshal.FreeHGlobal(text);
        }
    }

    internal static string Build(IntPtr program, IntPtr device, out int error)
    {
        error = clBuildProgram(program, 1, new[] { device }, null, IntPtr.Zero, IntPtr.Zero);
        var log = Marshal.AllocHGlobal(8192);
        try
        {
            clGetProgramBuildInfo(program, device, ProgramBuildLog, 8192, log, out _);
            return Marshal.PtrToStringAnsi(log)?.Trim() ?? string.Empty;
        }
        finally
        {
            Marshal.FreeHGlobal(log);
        }
    }

    internal static IntPtr CreateBuffer(IntPtr context, int bytes, out int error)
        => clCreateBuffer(context, ClMemReadWrite, (UIntPtr)bytes, IntPtr.Zero, out error);

    internal static unsafe int SetIntArg(IntPtr kernel, uint index, int value)
    {
        int local = value;
        return clSetKernelArg(kernel, index, (UIntPtr)sizeof(int), (IntPtr)(&local));
    }

    internal static unsafe int SetBufferArg(IntPtr kernel, uint index, IntPtr buffer)
    {
        IntPtr local = buffer;
        return clSetKernelArg(kernel, index, (UIntPtr)IntPtr.Size, (IntPtr)(&local));
    }

    internal static unsafe int Write(IntPtr queue, IntPtr buffer, ReadOnlySpan<byte> data)
    {
        fixed (byte* pointer = data)
            return clEnqueueWriteBuffer(queue, buffer, 1, UIntPtr.Zero, (UIntPtr)data.Length, (IntPtr)pointer, 0, null, IntPtr.Zero);
    }

    internal static unsafe int Read(IntPtr queue, IntPtr buffer, Span<byte> data)
    {
        fixed (byte* pointer = data)
            return clEnqueueReadBuffer(queue, buffer, 1, UIntPtr.Zero, (UIntPtr)data.Length, (IntPtr)pointer, 0, null, IntPtr.Zero);
    }

    internal static int Dispatch(IntPtr queue, IntPtr kernel, int workItems)
    {
        var global = new[] { (IntPtr)workItems };
        return clEnqueueNDRangeKernel(queue, kernel, 1, null, global, null, 0, null, IntPtr.Zero);
    }

    internal static int Finish(IntPtr queue) => clFinish(queue);

    internal static string DeviceNameOf(IntPtr device) => GetDeviceString(device, DeviceName);
}
