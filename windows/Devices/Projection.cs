using System.Runtime.InteropServices;

namespace Isoletta;

internal static class Projection
{
    public enum Mode { Unknown, PcOnly, Duplicate, Extend, SecondOnly }

    internal static Mode FromTopology(uint id) => id switch
    {
        1 => Mode.PcOnly, 2 => Mode.Duplicate, 4 => Mode.Extend, 8 => Mode.SecondOnly, _ => Mode.Unknown
    };

    internal static uint Topology(Mode mode) => mode switch
    {
        Mode.PcOnly => 1, Mode.Duplicate => 2, Mode.Extend => 4, Mode.SecondOnly => 8, _ => 0
    };

    const uint AllPaths = 1, ActivePaths = 2, DatabaseCurrent = 4,
        Supplied = 0x20, Validate = 0x40, Apply = 0x80, SaveLayout = 0x200, AllowChanges = 0x400;

    public static Task<Mode> Current() => Task.Run(() =>
    {
        try { return FromTopology(Query(DatabaseCurrent).Topology); }
        catch (Exception) { return Mode.Unknown; }
    });

    public static Task<bool> CanChange() => Task.Run(() =>
    {
        try
        {
            // Inactive targets can still be connected. Several paths can lead to one target.
            return Query(AllPaths).Paths.Where(p => p.Available != 0)
                .Select(p => (p.TargetAdapter,p.TargetId)).Distinct().Skip(1).Any();
        }
        catch (Exception) { return false; }
    });

    public static Task<bool> Set(Mode mode) => Task.Run(() =>
    {
        uint flag = Topology(mode);
        try { return flag != 0 && SetDisplayConfig(0,0,0,0,Apply | flag) == 0; }
        catch (Exception) { return false; }
    });

    // Positions, resolutions and the main screen, exactly as they are now.
    internal sealed record Layout(byte[] Paths,uint PathCount,byte[] Modes,uint ModeCount);

    public static Task<Layout?> Save() => Task.Run(() =>
    {
        try
        {
            for (int i = 0; i < 3; i++)
            {
                if (GetDisplayConfigBufferSizes(ActivePaths,out uint count,out uint modes) != 0) break;
                var layout = new Layout(new byte[count * 72],count,new byte[modes * 64],modes);
                int error = ReadLayout(ActivePaths,ref count,layout.Paths,ref modes,layout.Modes,0);
                if (error == 122) continue;
                return error == 0 && count > 0 ? layout with { PathCount = count, ModeCount = modes } : null;
            }
        }
        catch (Exception) { }
        return null;
    });

    // Windows only remembers one saved layout per mode, so asking for the mode alone could lose a custom one.
    public static async Task<bool> Restore(Layout? layout,Mode mode) =>
        layout != null && await Task.Run(() => Use(layout,Apply | SaveLayout)) || await Set(mode);

    internal static bool Valid(Layout layout) => Use(layout,Validate);

    static bool Use(Layout layout,uint action)
    {
        try { return WriteLayout(layout.PathCount,layout.Paths,layout.ModeCount,layout.Modes,Supplied | AllowChanges | action) == 0; }
        catch (Exception) { return false; }
    }

    internal static Dictionary<string,List<string>> Names()
    {
        var names = new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var path in Query(ActivePaths).Paths)
            {
                var source = new SourceName { Type = 1, Size = Marshal.SizeOf<SourceName>(),
                    Adapter = path.SourceAdapter, Id = path.SourceId };
                if (DisplayConfigGetDeviceInfo(ref source) != 0) continue;
                var target = new TargetName { Type = 2, Size = Marshal.SizeOf<TargetName>(),
                    Adapter = path.TargetAdapter, Id = path.TargetId };
                if (!names.TryGetValue(source.Device,out var list)) names[source.Device] = list = [];
                list.Add(DisplayConfigGetDeviceInfo(ref target) == 0 ? target.Name.Trim() : "");
            }
        }
        catch (Exception) { }
        return names;
    }

    static (PathInfo[] Paths,uint Topology) Query(uint flags)
    {
        for (int i = 0; i < 3; i++)
        {
            if (GetDisplayConfigBufferSizes(flags,out uint count,out uint modes) != 0) break;
            var paths = new PathInfo[count];
            IntPtr topology = flags == DatabaseCurrent ? Marshal.AllocHGlobal(sizeof(uint)) : 0;
            try
            {
                int error = QueryDisplayConfig(flags,ref count,paths,ref modes,new ModeInfo[modes],topology);
                if (error == 122) continue;
                if (error != 0) break;
                Array.Resize(ref paths,(int)count);
                return (paths,topology == 0 ? 0 : (uint)Marshal.ReadInt32(topology));
            }
            finally { Marshal.FreeHGlobal(topology); }
        }
        return ([],0);
    }

    [StructLayout(LayoutKind.Explicit, Size = 72)]
    struct PathInfo
    {
        [FieldOffset(0)] public long SourceAdapter;
        [FieldOffset(8)] public uint SourceId;
        [FieldOffset(20)] public long TargetAdapter;
        [FieldOffset(28)] public uint TargetId;
        [FieldOffset(60)] public int Available;
    }
    [StructLayout(LayoutKind.Sequential, Size = 64)]
    struct ModeInfo { }

    [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
    struct SourceName
    {
        public int Type, Size;
        public long Adapter;
        public uint Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
    struct TargetName
    {
        public int Type, Size;
        public long Adapter;
        public uint Id, Flags, Output;
        public ushort Manufacturer, Product;
        public uint Connector;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Path;
    }

    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags,out uint paths,out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags,ref uint count,[Out] PathInfo[] paths,
        ref uint modes,[Out] ModeInfo[] data,IntPtr topology);
    [DllImport("user32.dll",EntryPoint = "QueryDisplayConfig")] static extern int ReadLayout(uint flags,ref uint count,
        [Out] byte[] paths,ref uint modes,[Out] byte[] data,IntPtr topology);
    [DllImport("user32.dll",EntryPoint = "SetDisplayConfig")] static extern int WriteLayout(uint count,byte[] paths,
        uint modes,byte[] data,uint flags);
    [DllImport("user32.dll")] static extern int SetDisplayConfig(uint count,IntPtr paths,uint modes,IntPtr data,uint flags);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SourceName name);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref TargetName name);
}
