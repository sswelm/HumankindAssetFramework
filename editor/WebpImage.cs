// WebpImage.cs (HAF editor) - a WebP picture as pixels, through Windows' own image decoder.
//
// WHY (2026-12-16, user: "you should also add support for webp"). Unity reads PNG and JPG; a browser saves most
// flag pictures as .webp. Windows 10 and 11 decode WebP through the Windows Imaging Component with the "WebP Image
// Extensions" (part of Windows 11, a free Store package on Windows 10): lossy, lossless and transparent files alike.
// The game and its mod tools are Windows-only, so the package ships no decoder of its own. A PC without the extension
// gets a sentence that says what to install, or to save the picture as PNG.
//
// The COM objects are called through their tables, by slot: no interop assembly, and nothing of Unity in here, so it
// may be compiled and tested outside the editor.
using System;
using System.Runtime.InteropServices;

public static class WebpImage
{
    /// <summary>More than any flag picture; a file that claims more is refused before its pixels are asked for.</summary>
    public const int MaxSide = 16384;
    const long MaxPixels = 40L * 1000 * 1000;   // 160 MB a copy; a stored flag is at most 1,024 a side

    /// <summary>RIFF....WEBP: the file's own first bytes, whatever its name.</summary>
    public static bool IsWebp(byte[] b) => b != null && b.Length >= 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' &&
                                           b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P';

    /// <summary>The picture (an animation's first frame) as RGBA, four bytes a pixel, not premultiplied, the BOTTOM row
    /// first - the order Unity's Texture2D.LoadRawTextureData takes. Null with `why` when it cannot be read.</summary>
    public static byte[] Decode(byte[] file, out int width, out int height, out string why)
    {
        width = height = 0; why = null;
        if (!IsWebp(file)) { why = "it is not a WebP file"; return null; }
        // RIFF stores the container length, excluding the first eight bytes, as a little-endian uint.
        // Reject incomplete files before asking Windows for a codec; trailing bytes can be ignored.
        uint size = file[4] | (uint)file[5] << 8 | (uint)file[6] << 16 | (uint)file[7] << 24;
        if (size < 12 || size > file.Length - 8 || (size & 1) != 0)
        {
            why = "the WebP container is damaged or incomplete";
            return null;
        }
        IntPtr factory = IntPtr.Zero, stream = IntPtr.Zero, decoder = IntPtr.Zero, frame = IntPtr.Zero, converter = IntPtr.Zero;
        var pin = GCHandle.Alloc(file, GCHandleType.Pinned);
        bool began = false;
        try
        {
            // Unity's main thread has COM; a thread without it is given it here and left as it was found
            began = CoInitializeEx(IntPtr.Zero, 0) >= 0;
            Guid clsid = new Guid("cacaf262-9370-4615-a13b-9f5539da4c0a"), iid = new Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70");
            int hr = CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out factory);
            if (hr < 0) { why = "Windows' image decoder did not start" + Code(hr); return null; }
            // IWICImagingFactory: 7 CreateDecoder, 10 CreateFormatConverter, 14 CreateStream.
            // Creating the decoder by format keeps codec availability separate from stream errors.
            Guid webp = new Guid("e094b0e2-67f2-45b3-b0ea-115337ca7cf3");   // GUID_ContainerFormatWebp
            hr = Slot<CreateDecoder>(factory, 7)(factory, ref webp, IntPtr.Zero, out decoder);
            if (hr == unchecked((int)0x88982F50) || hr == unchecked((int)0x88982F8B) || hr == unchecked((int)0x80040154))
            {
                why = "Windows' WebP decoder is unavailable: install \"WebP Image Extensions\" from the Microsoft Store, or save the picture as PNG";
                return null;
            }
            if (hr < 0) { why = "Windows' WebP decoder did not start" + Code(hr); return null; }
            Check(Slot<Create>(factory, 14)(factory, out stream));
            Check(Slot<FromMemory>(stream, 16)(stream, pin.AddrOfPinnedObject(), size + 8));   // IWICStream: InitializeFromMemory
            Check(Slot<InitializeDecoder>(decoder, 4)(decoder, stream, 0));
            Check(Slot<GetFrame>(decoder, 13)(decoder, 0, out frame));
            Check(Slot<GetSize>(frame, 3)(frame, out uint w, out uint h));
            if (w == 0 || h == 0 || w > MaxSide || h > MaxSide || (long)w * h > MaxPixels)
            {
                why = "the WebP dimensions (" + w + " x " + h + ") are outside the supported range";
                return null;
            }
            Check(Slot<Create>(factory, 10)(factory, out converter));
            Guid rgba = new Guid("f5c7ad2d-6a8d-43dd-a7a8-a29935261ae9");   // GUID_WICPixelFormat32bppRGBA
            Check(Slot<InitConverter>(converter, 8)(converter, frame, ref rgba, 0, IntPtr.Zero, 0.0, 0));
            int stride = (int)w * 4;
            var pixels = new byte[stride * (int)h];
            var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try { Check(Slot<CopyPixels>(converter, 7)(converter, IntPtr.Zero, (uint)stride, (uint)pixels.Length, pinned.AddrOfPinnedObject())); }
            finally { pinned.Free(); }
            var row = new byte[stride];
            for (int top = 0, bottom = pixels.Length - stride; top < bottom; top += stride, bottom -= stride)
            {
                Buffer.BlockCopy(pixels, top, row, 0, stride);
                Buffer.BlockCopy(pixels, bottom, pixels, top, stride);
                Buffer.BlockCopy(row, 0, pixels, bottom, stride);
            }
            width = (int)w; height = (int)h;
            return pixels;
        }
        catch (DllNotFoundException) { why = "WebP is read through Windows' own decoder, and this is not Windows; save the picture as PNG"; return null; }
        catch (COMException ex) { why = "the file is damaged or of a kind Windows does not read" + Code(ex.ErrorCode); return null; }
        finally
        {
            // the stream reads the pinned file: everything that can read it goes first
            foreach (var p in new[] { converter, frame, decoder, stream, factory }) if (p != IntPtr.Zero) Marshal.Release(p);
            pin.Free();
            if (began) CoUninitialize();
        }
    }

    static string Code(int hr) => " (0x" + hr.ToString("X8") + ")";
    static void Check(int hr) { if (hr < 0) throw new COMException("WIC", hr); }
    static T Slot<T>(IntPtr obj, int index) where T : class =>
        (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), index * IntPtr.Size), typeof(T));

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int Create(IntPtr self, out IntPtr made);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FromMemory(IntPtr self, IntPtr bytes, uint size);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateDecoder(IntPtr self, ref Guid format, IntPtr vendor, out IntPtr decoder);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int InitializeDecoder(IntPtr self, IntPtr stream, int options);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetFrame(IntPtr self, uint index, out IntPtr frame);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetSize(IntPtr self, out uint width, out uint height);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int InitConverter(IntPtr self, IntPtr source, ref Guid format, int dither, IntPtr palette, double alphaThreshold, int paletteKind);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CopyPixels(IntPtr self, IntPtr rect, uint stride, uint size, IntPtr buffer);

    [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, uint model);
    [DllImport("ole32.dll")] static extern void CoUninitialize();
    [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr made);
}
