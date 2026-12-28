using System.Runtime.InteropServices;
using System.Windows;

namespace Isoletta;

// The screen that holds the panel and Ada. Positions are physical pixels, because every screen can have its own scale.
internal static class Screens
{
    internal sealed record Screen(IntPtr Handle, string Id, bool Primary, Int32Rect Bounds, Int32Rect Work, double Scale);

    // Empty follows the primary screen. Any other value names a screen; the primary one stands in while it is unplugged.
    internal static string Choice = "";
    static Screen? current;
    internal static Screen? Current => current ?? Update();
    internal static Screen? Update() => current = Pick(All(), Choice);

    internal static Screen? Pick(IReadOnlyList<Screen> screens, string choice) =>
        screens.FirstOrDefault(s => choice != "" && s.Id == choice) ?? screens.FirstOrDefault(s => s.Primary) ?? screens.FirstOrDefault();

    internal static List<Screen> All()
    {
        var found = new List<Screen>();
        EnumDisplayMonitors(0, 0, (IntPtr handle, IntPtr _, IntPtr _, IntPtr _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(handle, ref info)) return true;
            double scale = GetDpiForMonitor(handle, 0, out uint dpi, out _) == 0 && dpi > 0 ? dpi / 96d : 1;
            found.Add(new(handle, Identity(info.Device), (info.Flags & 1) != 0, info.Monitor.Rect, info.Work.Rect, scale));
            return true;
        }, 0);
        return found.OrderByDescending(s => s.Primary).ThenBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToList();
    }

    internal static Int32Rect Panel(Screen s, bool right, double width, double height)
    {
        double scale = s.Scale * Math.Min(1, Math.Min(s.Work.Height / s.Scale / height, s.Work.Width / s.Scale / width));
        int w = (int)Math.Round(width * scale), h = (int)Math.Round(height * scale);
        return new(right ? s.Work.X + s.Work.Width - w : s.Work.X, s.Work.Y + (s.Work.Height - h) / 2, w, h);
    }

    internal static Int32Rect Top(Screen s, double width, double height, bool edge = false)
    {
        double gap = edge ? s.Work.Y - s.Bounds.Y : Math.Max(7 * s.Scale, s.Work.Y - s.Bounds.Y + 5 * s.Scale);
        int top = Math.Min(s.Work.Y + s.Work.Height - 1, s.Bounds.Y + (int)Math.Round(gap));
        double scale = Math.Min(s.Scale, Math.Min(s.Bounds.Width / width, (s.Work.Y + s.Work.Height - top) / height));
        int w = (int)Math.Round(width * scale), h = (int)Math.Round(height * scale);
        return new(s.Bounds.X + (s.Bounds.Width - w) / 2, top, w, h);
    }

    // The first move can cross to a screen with another scale, where WPF resizes the window. The second one settles it.
    internal static void Place(IntPtr window, Int32Rect r)
    {
        const uint keepOrderAndFocus = 0x0004 | 0x0010;
        for (int i = 0; i < 2; i++) SetWindowPos(window, 0, r.X, r.Y, r.Width, r.Height, keepOrderAndFocus);
    }

    // \\.\DISPLAY2 can name another screen after a restart. The device path stays with the screen and its socket.
    static string Identity(string device)
    {
        var monitor = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
        string id = EnumDisplayDevices(device, 0, ref monitor, 1) && monitor.Id != "" ? monitor.Id : device;
        return string.Concat(id.Where(c => !char.IsWhiteSpace(c)));
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Edges { public int X, Y, R, B; public readonly Int32Rect Rect => new(X, Y, R - X, B - Y); }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo
    {
        public int Size; public Edges Monitor, Work; public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    delegate bool EachMonitor(IntPtr monitor, IntPtr dc, IntPtr area, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EachMonitor each, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice found, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
}
