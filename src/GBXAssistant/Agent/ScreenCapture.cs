using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GBXAssistant.Native;

namespace GBXAssistant.Agent
{
    /// <summary>A captured image ready for the API.</summary>
    public sealed class CapturedImage
    {
        public string Base64 { get; init; } = "";
        public string MediaType { get; init; } = "image/jpeg";
        public int Width { get; init; }
        public int Height { get; init; }
    }

    /// <summary>One display, in physical pixels of the virtual desktop.</summary>
    public sealed class MonitorInfo
    {
        public IntPtr Handle { get; init; }
        public int Index { get; set; } // 1-based; the primary monitor is 1
        public int X { get; init; }
        public int Y { get; init; }
        public int Width { get; init; }
        public int Height { get; init; }
        public bool Primary { get; init; }
    }

    /// <summary>
    /// Captures one monitor at a time (the active one) and maps screenshot coordinates
    /// back to physical desktop pixels. GBX Assistant windows are excluded from capture.
    /// </summary>
    public sealed class ScreenCapture
    {
        private readonly int _maxW, _maxH;
        private List<MonitorInfo> _monitors = new();
        private int _active;

        public IReadOnlyList<MonitorInfo> Monitors => _monitors;
        public MonitorInfo Active => _monitors[_active];
        /// <summary>Screenshot pixels per physical pixel on the active monitor (1 or less).</summary>
        public double Scale { get; private set; } = 1;
        public int ShotWidth => (int)Math.Round(Active.Width * Scale);
        public int ShotHeight => (int)Math.Round(Active.Height * Scale);

        public ScreenCapture(int maxWidth, int maxHeight)
        {
            _maxW = Math.Clamp(maxWidth, 640, 2560);
            _maxH = Math.Clamp(maxHeight, 400, 1600);
            RefreshMonitors();
            Win32.GetCursorPos(out var p);
            SelectAt(p.X, p.Y);
        }

        // ------------------------------------------------------------------ monitors

        public void RefreshMonitors()
        {
            var list = new List<MonitorInfo>();
            Win32.MonitorEnumProc proc = (IntPtr h, IntPtr dc, ref Win32.RECT r, IntPtr data) =>
            {
                var info = new Win32.MONITORINFOEX { cbSize = Marshal.SizeOf<Win32.MONITORINFOEX>(), szDevice = "" };
                if (Win32.GetMonitorInfo(h, ref info))
                {
                    list.Add(new MonitorInfo
                    {
                        Handle = h,
                        X = info.rcMonitor.Left,
                        Y = info.rcMonitor.Top,
                        Width = info.rcMonitor.Right - info.rcMonitor.Left,
                        Height = info.rcMonitor.Bottom - info.rcMonitor.Top,
                        Primary = (info.dwFlags & Win32.MONITORINFOF_PRIMARY) != 0
                    });
                }
                return true;
            };
            Win32.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, proc, IntPtr.Zero);
            GC.KeepAlive(proc);

            if (list.Count == 0)
            {
                list.Add(new MonitorInfo
                {
                    X = 0, Y = 0, Primary = true,
                    Width = Win32.GetSystemMetrics(Win32.SM_CXSCREEN),
                    Height = Win32.GetSystemMetrics(Win32.SM_CYSCREEN)
                });
            }

            // Primary first, then left to right, top to bottom.
            list.Sort((a, b) =>
            {
                if (a.Primary != b.Primary) return a.Primary ? -1 : 1;
                return a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y);
            });
            for (int i = 0; i < list.Count; i++) list[i].Index = i + 1;

            _monitors = list;
            _active = Math.Clamp(_active, 0, _monitors.Count - 1);
            UpdateScale();
        }

        /// <summary>Selects a monitor by its 1-based number. Returns false if it does not exist.</summary>
        public bool Select(int index)
        {
            if (index < 1 || index > _monitors.Count) return false;
            _active = index - 1;
            UpdateScale();
            return true;
        }

        /// <summary>Selects the monitor that contains a physical desktop point.</summary>
        public void SelectAt(int px, int py)
        {
            var h = Win32.MonitorFromPoint(new Win32.POINT { X = px, Y = py }, Win32.MONITOR_DEFAULTTONEAREST);
            int i = _monitors.FindIndex(m => m.Handle == h);
            if (i < 0) i = _monitors.FindIndex(m => px >= m.X && px < m.X + m.Width && py >= m.Y && py < m.Y + m.Height);
            _active = Math.Max(0, i);
            UpdateScale();
        }

        /// <summary>
        /// Moves the view to the monitor of the foreground window (ignoring GBX Assistant's own windows).
        /// Returns true when the active monitor changed.
        /// </summary>
        public bool FollowForeground()
        {
            IntPtr hwnd = Win32.GetForegroundWindow();
            if (hwnd == IntPtr.Zero || _monitors.Count < 2) return false;
            Win32.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == (uint)Environment.ProcessId) return false;

            IntPtr mon = Win32.MonitorFromWindow(hwnd, Win32.MONITOR_DEFAULTTONEAREST);
            int i = _monitors.FindIndex(m => m.Handle == mon);
            if (i < 0 || i == _active) return false;
            _active = i;
            UpdateScale();
            return true;
        }

        public string DescribeActive() =>
            $"Monitor {Active.Index} of {_monitors.Count}" + (Active.Primary ? " (primary)" : "") +
            $", screenshot {ShotWidth}x{ShotHeight} px.";

        public string DescribeAll()
        {
            var sb = new StringBuilder();
            foreach (var m in _monitors)
            {
                sb.Append($"- Monitor {m.Index}: {m.Width}x{m.Height}");
                if (m.Primary) sb.Append(", primary");
                sb.Append(m.X < 0 ? ", left of the primary" : m.X > 0 ? ", right of the primary" : "");
                sb.AppendLine();
            }
            return sb.ToString().TrimEnd();
        }

        private void UpdateScale()
        {
            var m = Active;
            Scale = Math.Min(1.0, Math.Min((double)_maxW / m.Width, (double)_maxH / m.Height));
        }

        // ------------------------------------------------------------------ coordinates

        /// <summary>Screenshot coordinate (active monitor) to physical desktop pixel.</summary>
        public (int X, int Y) ToScreen(double x, double y)
        {
            var m = Active;
            int px = m.X + (int)Math.Round(x / Scale);
            int py = m.Y + (int)Math.Round(y / Scale);
            return (Math.Clamp(px, m.X, m.X + m.Width - 1), Math.Clamp(py, m.Y, m.Y + m.Height - 1));
        }

        /// <summary>Physical desktop pixel to screenshot coordinate on the active monitor.</summary>
        public (int X, int Y) ToShot(int px, int py) =>
            ((int)Math.Round((px - Active.X) * Scale), (int)Math.Round((py - Active.Y) * Scale));

        // ------------------------------------------------------------------ capture

        public CapturedImage CaptureScreen()
        {
            var m = Active;
            var src = Grab(m.X, m.Y, m.Width, m.Height);
            return Encode(src, Scale);
        }

        /// <summary>Zoom: region in screenshot coordinates, returned at native resolution (capped to limits).</summary>
        public CapturedImage CaptureRegion(double x0, double y0, double x1, double y1)
        {
            var (ax, ay) = ToScreen(Math.Min(x0, x1), Math.Min(y0, y1));
            var (bx, by) = ToScreen(Math.Max(x0, x1), Math.Max(y0, y1));
            int w = Math.Max(8, bx - ax), h = Math.Max(8, by - ay);
            var src = Grab(ax, ay, w, h);
            double s = Math.Min(1.0, Math.Min((double)_maxW / w, (double)_maxH / h));
            return Encode(src, s);
        }

        private static BitmapSource Grab(int x, int y, int w, int h)
        {
            IntPtr screenDc = Win32.GetDC(IntPtr.Zero);
            IntPtr memDc = Win32.CreateCompatibleDC(screenDc);
            IntPtr bmp = Win32.CreateCompatibleBitmap(screenDc, w, h);
            IntPtr old = Win32.SelectObject(memDc, bmp);
            try
            {
                Win32.BitBlt(memDc, 0, 0, w, h, screenDc, x, y, Win32.SRCCOPY | Win32.CAPTUREBLT);
                Win32.SelectObject(memDc, old);
                var source = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally
            {
                Win32.DeleteObject(bmp);
                Win32.DeleteDC(memDc);
                Win32.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private static CapturedImage Encode(BitmapSource src, double scale)
        {
            BitmapSource img = src;
            if (scale < 0.999)
            {
                var t = new TransformedBitmap(src, new ScaleTransform(scale, scale));
                t.Freeze();
                img = t;
            }

            var encoder = new JpegBitmapEncoder { QualityLevel = 88 };
            encoder.Frames.Add(BitmapFrame.Create(img));
            using var ms = new MemoryStream();
            encoder.Save(ms);

            return new CapturedImage
            {
                Base64 = Convert.ToBase64String(ms.ToArray()),
                MediaType = "image/jpeg",
                Width = img.PixelWidth,
                Height = img.PixelHeight
            };
        }
    }
}
