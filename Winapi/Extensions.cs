using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Hautoo.Winapi
{
    public static partial class Extensions
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        private const uint SWP_SHOWWINDOW = 0x0040;
        private const int Srccopy = 0x00CC0020;
        private const uint MK_LBUTTON = 0x0001;
        private const uint WM_MOUSEMOVE = 0x0200;
        private const uint WM_LBUTTONDOWN = 0x0201;
        private const uint WM_LBUTTONUP = 0x0202;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindowDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int cx, int cy);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr h);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BitBlt(IntPtr hdc, int x, int y, int cx, int cy, IntPtr hdcSrc, int x1, int y1, int rop);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteObject(IntPtr ho);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("psapi.dll")]
        public static extern int EmptyWorkingSet(IntPtr hwProc);

        public static void CompactProcessMemory()
        {
            try
            {
                GC.Collect(1, GCCollectionMode.Optimized, false, false);
            }
            catch
            {
            }
        }

        public static bool Resize(this IntPtr windowHandle, Size size)
        {
            if (GetWindowRect(windowHandle, out RECT windowRect))
            {
                int width = windowRect.right - windowRect.left;
                int height = windowRect.bottom - windowRect.top;

                if (size.Width != width || size.Height != height)
                {
                    return SetWindowPos(
                      windowHandle,
                      IntPtr.Zero,
                      windowRect.left, windowRect.top,
                      size.Width, size.Height, SWP_SHOWWINDOW);
                }
                return true;
            }
            return false;
        }

        public static IntPtr CreateLParam(int LoWord, int HiWord) => (IntPtr)((HiWord << 16) | (LoWord & 0xffff));
        public static IntPtr ToLParam(this Point point) => CreateLParam(point.X, point.Y);

        public static Bitmap? Capture(this IntPtr intPtr, CaptureType type = CaptureType.PrintWindow)
        {
            if (GetWindowRect(intPtr, out RECT windowRect))
            {
                int width = windowRect.right - windowRect.left;
                int height = windowRect.bottom - windowRect.top;
                if (width <= 0 || height <= 0)
                {
                    return null;
                }
                switch (type)
                {
                    case CaptureType.PrintWindow:
                        {
                            Bitmap bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                            using Graphics fgx = Graphics.FromImage(bitmap);
                            IntPtr hdc = fgx.GetHdc();
                            bool flag = PrintWindow(intPtr, hdc, 2) || PrintWindow(intPtr, hdc, 0);
                            fgx.ReleaseHdc(hdc);
                            if (flag) return bitmap;
                            else
                            {
                                bitmap.Dispose();
                                return null;
                            }
                        }

                    case CaptureType.BitBlt:
                        {
                            IntPtr hdcSrc = GetWindowDC(intPtr);
                            if (hdcSrc == IntPtr.Zero)
                                return null;

                            try
                            {
                                IntPtr hdcDest = CreateCompatibleDC(hdcSrc);
                                if (hdcDest == IntPtr.Zero)
                                    return null;

                                try
                                {
                                    IntPtr hBitmap = CreateCompatibleBitmap(hdcSrc, width, height);
                                    if (hBitmap == IntPtr.Zero)
                                        return null;

                                    try
                                    {
                                        IntPtr hOld = SelectObject(hdcDest, hBitmap);
                                        bool result = BitBlt(hdcDest, 0, 0, width, height, hdcSrc, 0, 0, Srccopy);
                                        SelectObject(hdcDest, hOld);

                                        if (result)
                                        {
                                            using var temp = Image.FromHbitmap(hBitmap);
                                            return new Bitmap(temp);
                                        }
                                        return null;
                                    }
                                    finally
                                    {
                                        DeleteObject(hBitmap);
                                    }
                                }
                                finally
                                {
                                    DeleteDC(hdcDest);
                                }
                            }
                            finally
                            {
                                ReleaseDC(intPtr, hdcSrc);
                            }
                        }
                }
            }
            return null;
        }

        public static async Task ControlLClickAsync(this IntPtr windowHandle, Point point, int delay = 50, CancellationToken cancellationToken = default)
        {
            SendMessage(windowHandle, WM_LBUTTONDOWN, (IntPtr)MK_LBUTTON, point.ToLParam());
            await Task.Delay(delay, cancellationToken);
            SendMessage(windowHandle, WM_LBUTTONUP, (IntPtr)MK_LBUTTON, point.ToLParam());
        }

        public static async Task ControlLSwipeAsync(this IntPtr windowHandle,
            Point from, Point to, int duration = 500, int step = 10, CancellationToken cancellationToken = default)
        {
            int times = duration / step;
            if (times <= 0) times = 1;

            int x_step = (to.X - from.X) / times;
            int y_step = (to.Y - from.Y) / times;

            int x = from.X;
            int y = from.Y;
            try
            {
                SendMessage(windowHandle, WM_LBUTTONDOWN, (IntPtr)MK_LBUTTON, CreateLParam(x, y));
                for (int i = 1; i < times; i++)
                {
                    await Task.Delay(step, cancellationToken);
                    x = from.X + i * x_step;
                    y = from.Y + i * y_step;
                    SendMessage(windowHandle, WM_MOUSEMOVE, (IntPtr)MK_LBUTTON, CreateLParam(x, y));
                }
                await Task.Delay(step, cancellationToken);
            }
            finally
            {
                SendMessage(windowHandle, WM_MOUSEMOVE, (IntPtr)MK_LBUTTON, CreateLParam(to.X, to.Y));
                SendMessage(windowHandle, WM_LBUTTONUP, (IntPtr)MK_LBUTTON, CreateLParam(to.X, to.Y));
            }
        }
    }
}
