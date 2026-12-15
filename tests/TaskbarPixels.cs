using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;

// Integration-only check. A valid HWND and a successful mouse hit do not prove that
// DWM composited our content above the taskbar. Read only the strip's own bounds.
internal static class TaskbarPixels
{
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr handle, out Rect rect);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle, out int processId);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dest, int x, int y, int width, int height,
        IntPtr source, int sourceX, int sourceY, uint operation);

    internal static bool CheckRunning()
    {
        var bar = FindWindow("Shell_TrayWnd", null);
        var strip = bar == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(bar, IntPtr.Zero, null, "Stats Taskbar");
        if (strip == IntPtr.Zero) throw new InvalidOperationException("Stats taskbar strip is not attached.");
        int pid;
        GetWindowThreadProcessId(strip, out pid);
        using (var owner = Process.GetProcessById(pid))
        {
            if (owner.ProcessName != "Stats") throw new InvalidOperationException("Unrecognized strip owner.");
            Console.WriteLine("Checking running Stats PID {0}", pid);
        }
        return Visible(strip, false);
    }

    internal static bool Visible(IntPtr strip, bool paused)
    {
        Rect rect;
        if (strip == IntPtr.Zero || !GetWindowRect(strip, out rect)) return false;
        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        if (width < 32 || height < 18 || width > 4200 || height > 200) return false;
        using (var surface = new Bitmap(width, height))
        {
            using (var graphics = Graphics.FromImage(surface))
            {
                var display = GetDC(IntPtr.Zero);
                var dc = graphics.GetHdc();
                try
                {
                    if (display == IntPtr.Zero || !BitBlt(dc, 0, 0, width, height, display, rect.Left, rect.Top, 0x40CC0020)) return false;
                }
                finally { graphics.ReleaseHdc(dc); ReleaseDC(IntPtr.Zero, display); }
            }
            int contrast = 0, amber = 0, mint = 0, purple = 0;
            var backdrop = surface.GetPixel(1, 1);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var c = surface.GetPixel(x, y);
                // Contrast against our own transparent inset works with either theme and
                // monochrome icons. Don't assume the taskbar underneath is a solid color.
                if (Math.Abs(c.R - backdrop.R) + Math.Abs(c.G - backdrop.G) + Math.Abs(c.B - backdrop.B) < 175) continue;
                contrast++;
                if (c.G > c.R + 28 && c.B > c.R + 22) mint++;
                if (c.B > c.G + 23 && c.B > c.R + 12 && c.R > c.G) purple++;
                if (c.R > c.B + 32 && c.G > c.B + 14) amber++;
            }
            Console.WriteLine("Screen ({0},{1}) {2}x{3} ink={4} mint={5} purple={6} amber={7}",
                rect.Left, rect.Top, width, height, contrast, mint, purple, amber);
            bool match = contrast > 16 && contrast < width * height * .6 && (!paused || (amber > 5 && mint < 3 && purple < 3));
            if (match && !paused && Environment.GetEnvironmentVariable("STATS_CAPTURE_STRIP") == "1")
            {
                System.IO.Directory.CreateDirectory("obj/previews");
                surface.Save("obj/previews/TaskbarDisplay.png", System.Drawing.Imaging.ImageFormat.Png);
            }
            return match;
        }
    }
}
