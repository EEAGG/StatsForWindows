using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace Stats.UI
{
    // WPF and UpdateLayeredWindow both use premultiplied BGRA. Copy directly into a top-down DIB.
    internal sealed class TaskbarSurface : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] struct BitmapHeader
        {
            public int Length, Width, Height;
            public short Planes, Bits;
            public int Compression, Bytes, X, Y, Colors, Important;
        }
        [StructLayout(LayoutKind.Sequential)] struct Blend { public byte Op, Flags, Opacity, Format; }
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr source);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapHeader info, uint usage, out IntPtr bits, IntPtr mapping, uint offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr bitmap);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr bitmap);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr handle, IntPtr display, IntPtr dest, ref Size size, IntPtr source,
            ref Point origin, uint colorKey, ref Blend blend, uint flags);
        IntPtr dc, bitmap, pixels, previous;
        Size size;

        internal bool Present(IntPtr handle, BitmapSource frame)
        {
            var target = new Size(frame.PixelWidth, frame.PixelHeight);
            if (size != target)
            {
                Dispose();
                var info = new BitmapHeader { Length = Marshal.SizeOf(typeof(BitmapHeader)), Width = target.Width,
                    Height = -target.Height, Planes = 1, Bits = 32 };
                dc = CreateCompatibleDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) return false;
                bitmap = CreateDIBSection(dc, ref info, 0, out pixels, IntPtr.Zero, 0);
                if (bitmap == IntPtr.Zero) { Dispose(); return false; }
                previous = SelectObject(dc, bitmap);
                if (previous == IntPtr.Zero) { Dispose(); return false; }
                size = target;
            }
            int stride = size.Width * 4;
            frame.CopyPixels(System.Windows.Int32Rect.Empty, pixels, stride * size.Height, stride);
            var origin = Point.Empty;
            var blend = new Blend { Opacity = 255, Format = 1 }; // AC_SRC_ALPHA
            return UpdateLayeredWindow(handle, IntPtr.Zero, IntPtr.Zero, ref size, dc, ref origin, 0, ref blend, 2);
        }
        public void Dispose()
        {
            if (previous != IntPtr.Zero) SelectObject(dc, previous);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (dc != IntPtr.Zero) DeleteDC(dc);
            previous = bitmap = dc = pixels = IntPtr.Zero;
            size = Size.Empty;
        }
    }
}
