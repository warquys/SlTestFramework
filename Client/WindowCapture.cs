using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace SlTest;

/// <summary>
/// A picture of the window of this game, even behind other windows. The ScreenCapture of Unity does not work through the interop
/// (strings through ReadOnlySpan: "Method not found").
/// </summary>
internal static class WindowCapture
{
    #region Properties & Variables

    private const uint RenderFullContent = 2;
    private const int ShowWithoutActivation = 4;
    private const int BytesPerPixel = 4;

    private static readonly byte[] PngSignature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    #endregion

    #region Methods

    /// <summary>
    /// Null, or why there is no picture.
    /// </summary>
    public static string Save(string path)
    {
        IntPtr window = Process.GetCurrentProcess().MainWindowHandle;
        if (window == IntPtr.Zero) return "the game has no window: set SlTestShowClient";

        if (IsIconic(window)) ShowWindow(window, ShowWithoutActivation);
        if (!GetWindowRect(window, out Rectangle area)) return "the window has no size";

        int width = area.Right - area.Left;
        int height = area.Bottom - area.Top;
        if (width <= 0 || height <= 0) return "the window has no size";

        byte[] pixels = Copy(window, width, height);
        if (pixels == null) return "Windows refused the capture";

        File.WriteAllBytes(path, EncodePng(pixels, width, height));
        return null;
    }

    /// <summary>
    /// Blue, green, red, unused; the first line is the top one.
    /// </summary>
    private static byte[] Copy(IntPtr window, int width, int height)
    {
        var info = new BitmapInfo
        {
            Size = Marshal.SizeOf<BitmapInfo>(),
            Width = width,
            Height = -height,
            Planes = 1,
            BitCount = 8 * BytesPerPixel,
        };
        IntPtr context = CreateCompatibleDC(IntPtr.Zero);
        IntPtr bitmap = CreateDIBSection(context, ref info, 0, out IntPtr bits, IntPtr.Zero, 0);
        if (bitmap == IntPtr.Zero)
        {
            DeleteDC(context);
            return null;
        }

        IntPtr previous = SelectObject(context, bitmap);
        byte[] pixels = null;
        if (PrintWindow(window, context, RenderFullContent))
        {
            pixels = new byte[width * height * BytesPerPixel];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
        }
        SelectObject(context, previous);
        DeleteObject(bitmap);
        DeleteDC(context);
        return pixels;
    }

    private static byte[] EncodePng(byte[] pixels, int width, int height)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            // One byte for the filter of the line (none), then red, green, blue.
            byte[] line = new byte[1 + width * 3];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int source = (y * width + x) * BytesPerPixel;
                    line[1 + x * 3] = pixels[source + 2];
                    line[2 + x * 3] = pixels[source + 1];
                    line[3 + x * 3] = pixels[source];
                }
                zlib.Write(line);
            }
        }

        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        // 8 bits per color, RGB.
        header[8] = 8;
        header[9] = 2;

        using var png = new MemoryStream();
        png.Write(PngSignature);
        WriteChunk(png, "IHDR", header);
        WriteChunk(png, "IDAT", compressed.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void WriteChunk(Stream png, string type, byte[] data)
    {
        byte[] number = new byte[4];
        byte[] content = [.. Encoding.ASCII.GetBytes(type), .. data];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);
        png.Write(content);
        BinaryPrimitives.WriteUInt32BigEndian(number, ComputeCrc(content));
        png.Write(number);
    }

    private static uint ComputeCrc(byte[] data)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
                crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ 0xEDB88320;
        }
        return ~crc;
    }

    #endregion

    #region Nested

    [StructLayout(LayoutKind.Sequential)]
    private struct Rectangle
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, ImageSize, HorizontalResolution, VerticalResolution, UsedColors, ImportantColors;
    }

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Rectangle area);

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr window, IntPtr context, uint flags);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr context);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(
        IntPtr context,
        ref BitmapInfo info,
        uint usage,
        out IntPtr bits,
        IntPtr section,
        uint offset);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr context, IntPtr value);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr value);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr context);

    #endregion
}
