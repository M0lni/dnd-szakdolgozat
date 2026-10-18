#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
using System;
using System.Runtime.InteropServices;

// Native WIC calls use the documented COM ABI through P/Invoke delegates,
// without managed COM activation, a third-party package or a System.Drawing DLL.
// IWICBitmapSource prefix: IUnknown 0..2, GetSize 3, CopyPixels 7.
// IWICBitmapDecoder.GetFrame: 13; IWICBitmapScaler.Initialize: 8.
// IWICImagingFactory.CreateDecoderFromFilename: 3; CreateBitmapScaler: 11.
public static class MapImageWindowsDecoder
{
    public static MapImageImporter.Pixels Read(string path)
    {
        int init = CoInitializeEx(IntPtr.Zero, 0);
        bool uninitialize = init >= 0;
        if (init < 0 && init != unchecked((int)0x80010106)) Check(init, "Initialize image decoder");
        IntPtr factory = IntPtr.Zero, decoder = IntPtr.Zero, frame = IntPtr.Zero, scaler = IntPtr.Zero, converted = IntPtr.Zero;
        GCHandle pinned = default;
        try
        {
            var clsid = new Guid("cacaf262-9370-4615-a13b-9f5539da4c0a");
            var iid = new Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70");
            Check(CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out factory), "Create image decoder");
            Check(Method<CreateDecoder>(factory, 3)(factory, path, IntPtr.Zero, 0x80000000, 0, out decoder), "Open PNG/JPG");
            Check(Method<GetFrame>(decoder, 13)(decoder, 0, out frame), "Read image frame");
            Check(Method<GetSize>(frame, 3)(frame, out uint sourceWidth, out uint sourceHeight), "Read image dimensions");
            if (sourceWidth > int.MaxValue || sourceHeight > int.MaxValue) throw new FormatException("Invalid image dimensions.");
            MapImageImporter.TargetSize((int)sourceWidth, (int)sourceHeight, out int width, out int height);
            var bgra = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc90f");
            Check(WICConvertBitmapSource(ref bgra, frame, out converted), "Convert image colors");
            IntPtr source = converted;
            if (width != sourceWidth || height != sourceHeight)
            {
                Check(Method<CreateScaler>(factory, 11)(factory, out scaler), "Create image scaler");
                Check(Method<InitializeScaler>(scaler, 8)(scaler, converted, (uint)width, (uint)height, 3), "Scale image"); source = scaler;
            }
            var bytes = new byte[checked(width * height * 4)]; pinned = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            Check(Method<CopyPixels>(source, 7)(source, IntPtr.Zero, (uint)(width * 4), (uint)bytes.Length, pinned.AddrOfPinnedObject()), "Decode scaled image");
            // WIC supplies top-down BGRA. Unity raw array encoders use the same
            // bottom-up RGBA layout as Texture2D.GetRawTextureData.
            var rgba = new byte[bytes.Length];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int a = (y * width + x) * 4, b = ((height - 1 - y) * width + x) * 4;
                    rgba[b] = bytes[a + 2]; rgba[b + 1] = bytes[a + 1]; rgba[b + 2] = bytes[a]; rgba[b + 3] = bytes[a + 3];
                }
            return new MapImageImporter.Pixels { width = width, height = height, originalWidth = (int)sourceWidth, originalHeight = (int)sourceHeight, rgba = rgba };
        }
        finally
        {
            if (pinned.IsAllocated) pinned.Free();
            Release(scaler); Release(converted); Release(frame); Release(decoder); Release(factory);
            if (uninitialize) CoUninitialize();
        }
    }
    private static T Method<T>(IntPtr instance, int slot) where T : Delegate
    {
        if (instance == IntPtr.Zero) throw new InvalidOperationException("The native image decoder is unavailable.");
        IntPtr table = Marshal.ReadIntPtr(instance), function = Marshal.ReadIntPtr(table, slot * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(function);
    }
    private static void Release(IntPtr instance) { if (instance != IntPtr.Zero) Method<ReleaseDelegate>(instance, 2)(instance); }
    private static void Check(int result, string stage)
    { if (result < 0) throw new FormatException(stage + " failed (0x" + result.ToString("X8") + "). The file may be damaged or unsupported."); }
    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    private delegate int CreateDecoder(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string file, IntPtr vendor, uint access, uint cache, out IntPtr decoder);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetFrame(IntPtr self, uint index, out IntPtr frame);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetSize(IntPtr self, out uint width, out uint height);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateScaler(IntPtr self, out IntPtr scaler);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int InitializeScaler(IntPtr self, IntPtr source, uint width, uint height, uint interpolation);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CopyPixels(IntPtr self, IntPtr rectangle, uint stride, uint bufferSize, IntPtr buffer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint ReleaseDelegate(IntPtr self);
    [DllImport("ole32.dll", ExactSpelling = true)] private static extern int CoInitializeEx(IntPtr reserved, uint flags);
    [DllImport("ole32.dll", ExactSpelling = true)] private static extern void CoUninitialize();
    [DllImport("ole32.dll", ExactSpelling = true)] private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr instance);
    [DllImport("windowscodecs.dll", ExactSpelling = true)] private static extern int WICConvertBitmapSource(ref Guid format, IntPtr source, out IntPtr converted);
}
#endif
