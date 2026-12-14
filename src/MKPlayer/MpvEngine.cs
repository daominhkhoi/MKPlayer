using System.Runtime.InteropServices;

namespace MKPlayer;

internal interface IMediaEngine : IDisposable
{
    void Command(params string[] args);
    ulong Seek(double seconds, bool keyframes = false);
    double Number(string property);
    string? Read(string property);
    MediaEvent Poll();
    void RequestSeekPosition();
    AmbientFrame? SampleFrame(int width, int height);
    double ObservedNumber(string property);
    bool? ObservedFlag(string property);
    /// <summary>Last finite time-pos the decoder reported; survives mpv clearing time-pos just before END_FILE.</summary>
    double LastDecodedPosition { get; }
}

/// <summary>Tiny BGRA frame (premultiplied-free, alpha 255) used to paint the ambient background.</summary>
internal sealed record AmbientFrame(int Width, int Height, byte[] Pixels);

internal readonly record struct MediaEvent(int Id, int Error, int Reason, ulong Request, double? Position = null);

internal sealed class MpvEngine : IMediaEngine
{
    private nint handle;
    private ulong seekRequest;
    private readonly Dictionary<string, double> observed = new(StringComparer.Ordinal);
    private readonly object nativeLock = new();
    public const ulong SeekPositionRequest = ulong.MaxValue;
    private const string Library = "libmpv-2.dll";

    public MpvEngine(nint window, bool hardware, VideoQuality? quality = null)
    {
        handle = mpv_create();
        if (handle == 0) throw new InvalidOperationException("Không thể tạo libmpv.");
        try
        {
            if (window != 0) Option("wid", window.ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture));
            else { Option("vo", "null"); Option("ao", "null"); }
            Option("config", "no");
            Option("terminal", "no");
            Option("load-scripts", "no");
            Option("input-default-bindings", "no");
            Option("hwdec", hardware ? "auto-safe" : "no");
            foreach (var (name, value) in (quality ?? new()).Options()) Option(name, value);
            Option("pause", "yes");
            Option("keep-open", "no");
            Check(mpv_initialize(handle));
            // Subtitles are not a product feature: never auto-load or display them.
            Option("sid", "no");
            Option("sub-auto", "no");
            foreach (var name in new[] { "time-pos", "duration", "demuxer-cache-time" })
                Check(mpv_observe_property(handle, 0, name, 5));
            foreach (var name in new[] { "pause", "seekable", "seeking" })
                Check(mpv_observe_property(handle, 0, name, 3));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void Option(string name, string value) => Check(mpv_set_option_string(handle, name, value));
    public void Command(params string[] args) => Send(0, args);
    public ulong Seek(double seconds, bool keyframes = false)
    {
        var request = ++seekRequest;
        Send(request, ["seek", seconds.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            keyframes ? "absolute+keyframes" : "absolute+exact"]);
        return request;
    }


    private void Send(ulong request, string[] args)
    {
        var pointers = new nint[args.Length + 1];
        try
        {
            for (var i = 0; i < args.Length; i++) pointers[i] = Marshal.StringToCoTaskMemUTF8(args[i]);
            Check(mpv_command_async(handle, request, pointers));
        }
        finally
        {
            foreach (var pointer in pointers) Marshal.FreeCoTaskMem(pointer);
        }
    }

    public double Number(string property) => mpv_get_property(handle, property, 5, out var value) >= 0 ? value : double.NaN;

    public string? Read(string property)
    {
        var value = mpv_get_property_string(handle, property);
        try { return Marshal.PtrToStringUTF8(value); }
        finally { mpv_free(value); }
    }

    public double ObservedNumber(string property) => observed.GetValueOrDefault(property, double.NaN);
    public double LastDecodedPosition { get; private set; } = double.NaN;
    public bool? ObservedFlag(string property) => observed.TryGetValue(property, out var value) ? value != 0 : null;

    public void RequestSeekPosition() => Check(mpv_get_property_async(handle, SeekPositionRequest, "time-pos", 5));

    public MediaEvent Poll()
    {
        var result = Marshal.PtrToStructure<NativeEvent>(mpv_wait_event(handle, 0));
        if (result.Id == 22 && result.Data != 0)
        {
            var property = Marshal.PtrToStructure<NativeProperty>(result.Data);
            if (Marshal.PtrToStringUTF8(property.Name) is { } name)
            {
                if (property.Format == 5 && property.Data != 0)
                {
                    observed[name] = Marshal.PtrToStructure<double>(property.Data);
                    if (name == "time-pos" && double.IsFinite(observed[name])) LastDecodedPosition = observed[name];
                }
                else if (property.Format == 3 && property.Data != 0) observed[name] = Marshal.ReadInt32(property.Data);
                else observed.Remove(name);
            }
        }
        var reason = result.Id == 7 && result.Data != 0 ? Marshal.ReadInt32(result.Data) : -1;
        var error = reason == 4 ? Marshal.ReadInt32(result.Data, 4) : result.Error;
        double? position = null;
        if (result.Id == 3 && result.Request == SeekPositionRequest && result.Error >= 0 && result.Data != 0)
        {
            var property = Marshal.PtrToStructure<NativeProperty>(result.Data);
            if (property.Format == 5 && property.Data != 0) position = Marshal.PtrToStructure<double>(property.Data);
        }
        return new(result.Id, error, reason, result.Request, position);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeNode { public long Value; public int Format; public readonly nint Pointer => (nint)Value; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeNodeList { public int Count; public nint Values; public nint Keys; }
    /// <summary>
    /// Grabs the current decoded frame through <c>screenshot-raw video</c> (no seek, no pause) and box-downsamples it.
    /// Thread-safe: may run on a worker thread; Dispose waits for an in-flight sample.
    /// </summary>
    public AmbientFrame? SampleFrame(int width, int height)
    {
        lock (nativeLock)
        {
            if (handle == 0) return null;
            var args = new nint[4];
            var result = new NativeNode();
            try
            {
                args[0] = Marshal.StringToCoTaskMemUTF8("screenshot-raw");
                args[1] = Marshal.StringToCoTaskMemUTF8("video");
                args[2] = Marshal.StringToCoTaskMemUTF8("bgra");
                if (mpv_command_ret(handle, args, ref result) < 0)
                {
                    // Older libmpv builds reject the format argument; their default bgr0 has the same byte layout.
                    Marshal.FreeCoTaskMem(args[2]);
                    args[2] = 0;
                    result = new NativeNode();
                    if (mpv_command_ret(handle, args, ref result) < 0) return null;
                }
                try { return Downsample(result, width, height); }
                finally { mpv_free_node_contents(ref result); }
            }
            finally { foreach (var pointer in args) if (pointer != 0) Marshal.FreeCoTaskMem(pointer); }
        }
    }

    private static AmbientFrame? Downsample(NativeNode root, int outW, int outH)
    {
        if (root.Format != 8 || root.Pointer == 0) return null;
        var map = Marshal.PtrToStructure<NativeNodeList>(root.Pointer);
        var size = Marshal.SizeOf<NativeNode>();
        long w = 0, h = 0, stride = 0;
        nint data = 0;
        long length = 0;
        for (var i = 0; i < map.Count; i++)
        {
            var key = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(map.Keys, i * IntPtr.Size));
            var value = Marshal.PtrToStructure<NativeNode>(map.Values + i * size);
            switch (key)
            {
                case "w" when value.Format == 4: w = value.Value; break;
                case "h" when value.Format == 4: h = value.Value; break;
                case "stride" when value.Format == 4: stride = value.Value; break;
                case "data" when value.Format == 9 && value.Pointer != 0:
                    data = Marshal.ReadIntPtr(value.Pointer);
                    length = Marshal.ReadInt64(value.Pointer, IntPtr.Size);
                    break;
            }
        }
        if (w <= 0 || h <= 0 || stride < w * 4 || data == 0 || length < stride * h || outW <= 0 || outH <= 0) return null;
        var pixels = new byte[outW * outH * 4];
        var row = new byte[stride];
        var sums = new long[outW * outH * 3];
        var counts = new int[outW * outH];
        // Sample every Nth source row/column: enough for a blurred ambient glow, cheap on 4K frames.
        var stepY = Math.Max(1, (int)(h / (outH * 4)));
        var stepX = Math.Max(1, (int)(w / (outW * 4)));
        for (long y = 0; y < h; y += stepY)
        {
            Marshal.Copy(data + (nint)(y * stride), row, 0, (int)Math.Min(stride, w * 4));
            var oy = (int)(y * outH / h);
            for (long x = 0; x < w; x += stepX)
            {
                var o = oy * outW + (int)(x * outW / w);
                var p = (int)x * 4;
                sums[o * 3] += row[p]; sums[o * 3 + 1] += row[p + 1]; sums[o * 3 + 2] += row[p + 2];
                counts[o]++;
            }
        }
        for (var i = 0; i < counts.Length; i++)
        {
            var c = Math.Max(1, counts[i]);
            pixels[i * 4] = (byte)(sums[i * 3] / c);
            pixels[i * 4 + 1] = (byte)(sums[i * 3 + 1] / c);
            pixels[i * 4 + 2] = (byte)(sums[i * 3 + 2] / c);
            pixels[i * 4 + 3] = 255;
        }
        return new(outW, outH, pixels);
    }

    public void Dispose()
    {
        lock (nativeLock)
        {
            if (handle == 0) return;
            mpv_terminate_destroy(handle);
            handle = 0;
        }
    }

    private static void Check(int result)
    {
        if (result < 0) throw new InvalidOperationException(Marshal.PtrToStringUTF8(mpv_error_string(result)));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeEvent { public int Id; public int Error; public ulong Request; public nint Data; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeProperty { public nint Name; public int Format; public nint Data; }

    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int mpv_get_property_async(nint context, ulong request, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int format);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int mpv_observe_property(nint context, ulong request, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int format);

    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint mpv_create();
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int mpv_initialize(nint context);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void mpv_terminate_destroy(nint context);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int mpv_set_option_string(nint context, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int mpv_command_async(nint context, ulong request, [In] nint[] args);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint mpv_wait_event(nint context, double timeout);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int mpv_get_property(nint context, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int format, out double value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint mpv_get_property_string(nint context, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint mpv_error_string(int error);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void mpv_free(nint value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int mpv_command_ret(nint context, [In] nint[] args, ref NativeNode result);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void mpv_free_node_contents(ref NativeNode node);
}






