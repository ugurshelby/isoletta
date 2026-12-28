using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Isoletta;

internal static class ExternalLight
{
    public record MonitorInfo(IntPtr Handle,string Id,string Name,int Level);

    internal static int Scale(uint min,uint value,uint max) => max <= min ? -1 :
        (int)Math.Round((Math.Clamp(value,min,max) - min) * 100d / (max - min));

    internal static uint Raw(uint min,int percent,uint max) =>
        min + (uint)Math.Round((max - min) * (double)Math.Clamp(percent,0,100) / 100);

    internal sealed class Failures
    {
        readonly HashSet<string> failed = [];
        internal void Clear() => failed.Clear();
        internal bool Skip(string id) => failed.Contains(id);
        internal bool Record(string id,bool ok,TimeSpan elapsed)
        {
            if (!ok || elapsed.TotalSeconds > 2) failed.Add(id);
            return !Skip(id);
        }
    }

    internal sealed class Writes
    {
        readonly Dictionary<string,(int Level,TaskCompletionSource<int> Result)> pending = [];

        internal Task<int> Add(string id,int level,Action<Action> enqueue,Func<string,int,int> write)
        {
            if (!pending.TryGetValue(id,out var item))
            {
                item.Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
                pending[id] = (level,item.Result);
                enqueue(() =>
                {
                    int newest;
                    lock (queue)
                    {
                        if (!pending.Remove(id,out var request)) return;
                        newest = request.Level;
                    }
                    try { item.Result.SetResult(write(id,newest)); }
                    catch (Exception) { item.Result.TrySetResult(-1); }
                });
            }
            else pending[id] = (level,item.Result);
            return item.Result.Task;
        }
    }

    // Only the worker touches failure history. Reset queues its clear before any new requests.
    static readonly Queue<Action> queue = new();
    static Writes writes = new();
    static readonly Failures failures = new();
    static int generation;
    static long lastWrite;

    static void Work()
    {
        while (true)
        {
            Action next;
            lock (queue)
            {
                while (queue.Count == 0) Monitor.Wait(queue);
                next = queue.Dequeue();
            }
            next();
        }
    }

    static Thread? worker;
    static void Enqueue(Action action)
    {
        if (worker == null)
        {
            var thread = new Thread(Work) { IsBackground = true, Name = "DDC/CI" };
            thread.Start();
            worker = thread;
        }
        queue.Enqueue(action);
        Monitor.Pulse(queue);
    }

    public static void Reset()
    {
        lock (queue)
        {
            generation++;
            writes = new();
            if (worker != null) Enqueue(failures.Clear);
        }
    }

    public static Task<List<MonitorInfo>> List()
    {
        var result = new TaskCompletionSource<List<MonitorInfo>>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (queue)
        {
            int version = generation;
            try
            {
                Enqueue(() =>
                {
                    var found = new List<MonitorInfo>();
                    try
                    {
                        var names = Projection.Names();
                        foreach (var screen in Screens.All())
                        {
                            if (version != Volatile.Read(ref generation)) break;
                            Visit(screen,version,null,0,found,names);
                        }
                    }
                    catch (Exception) { }
                    result.SetResult(version == Volatile.Read(ref generation) ? found : []);
                });
            }
            catch (Exception) { result.SetResult([]); }
        }
        return result.Task;
    }

    public static Task<int> Set(string id,int percent)
    {
        if (string.IsNullOrEmpty(id)) return Task.FromResult(-1);
        lock (queue)
        {
            int version = generation;
            try
            {
                return writes.Add(id,Math.Clamp(percent,0,100),action => Enqueue(() =>
                {
                    if (lastWrite != 0)
                    {
                        double remaining = 60 - Stopwatch.GetElapsedTime(lastWrite).TotalMilliseconds;
                        if (remaining > 0) Thread.Sleep((int)Math.Ceiling(remaining));
                    }
                    action();
                }),(key,level) =>
                {
                    if (version != Volatile.Read(ref generation)) return -1;
                    foreach (var screen in Screens.All())
                        if (key == screen.Id || key.StartsWith(screen.Id + "#",StringComparison.Ordinal))
                            return Visit(screen,version,key,level,null,null);
                    return -1;
                });
            }
            catch (Exception) { return Task.FromResult(-1); }
        }
    }

    static int Visit(Screens.Screen screen,int version,string? requested,int percent,
        List<MonitorInfo>? found,Dictionary<string,List<string>>? names)
    {
        string group = "display:" + screen.Id;
        if (failures.Skip(group) || requested != null && failures.Skip(requested)) return -1;
        var timer = Stopwatch.StartNew();
        // A slow change still worked, and the next one may be what makes a dark screen readable again.
        TimeSpan Taken(Stopwatch watch) => requested == null ? watch.Elapsed : TimeSpan.Zero;
        Physical[] monitors = [];
        bool opened = false;
        try
        {
            if (!failures.Record(group,GetNumberOfPhysicalMonitorsFromHMONITOR(screen.Handle,out uint count)
                && count > 0,Taken(timer))) return -1;
            if (count == 1 && failures.Skip(screen.Id)) return -1;
            if (version != Volatile.Read(ref generation)) return -1;
            monitors = new Physical[count];
            opened = GetPhysicalMonitorsFromHMONITOR(screen.Handle,count,monitors);
            if (!failures.Record(group,opened,Taken(timer))) return -1;
            for (int i = 0; i < monitors.Length; i++)
            {
                if (version != Volatile.Read(ref generation)) break;
                string id = i == 0 ? screen.Id : screen.Id + "#" + i;
                if ((requested != null && id != requested) || failures.Skip(id)) continue;
                var physical = monitors[i];
                var watch = Stopwatch.StartNew();
                try
                {
                    bool ok = GetMonitorBrightness(physical.Handle,out uint min,out uint current,out uint max);
                    if (!failures.Record(id,ok && max > min,Taken(watch))) continue;
                    if (requested != null)
                    {
                        if (version != Volatile.Read(ref generation)) return -1;
                        uint value = Raw(min,percent,max);
                        watch.Restart();
                        bool written = SetMonitorBrightness(physical.Handle,value);
                        lastWrite = Stopwatch.GetTimestamp();
                        return failures.Record(id,written,Taken(watch))
                            ? Scale(min,value,max) : -1;
                    }
                    string? name = names?.GetValueOrDefault(Device(screen.Handle))?.ElementAtOrDefault(i);
                    if (string.IsNullOrWhiteSpace(name)) name = physical.Description.Trim();
                    found!.Add(new(screen.Handle,id,string.IsNullOrWhiteSpace(name) ? id : name,Scale(min,current,max)));
                }
                catch (Exception) { failures.Record(id,false,watch.Elapsed); }
            }
        }
        catch (Exception) { failures.Record(group,false,timer.Elapsed); }
        finally
        {
            if (opened)
            {
                timer.Restart();
                failures.Record(group,DestroyPhysicalMonitors((uint)monitors.Length,monitors),Taken(timer));
            }
        }
        return -1;
    }

    static string Device(IntPtr handle)
    {
        var info = new Display { Size = Marshal.SizeOf<Display>() };
        return GetMonitorInfo(handle,ref info) ? info.Device : "";
    }

    [StructLayout(LayoutKind.Sequential,CharSet = CharSet.Unicode,Size = 104)]
    struct Display
    {
        public int Size;
        public int Left, Top, Right, Bottom, WorkLeft, WorkTop, WorkRight, WorkBottom, Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst = 32)] public string Device;
    }

    [StructLayout(LayoutKind.Sequential,CharSet = CharSet.Unicode,Pack = 1)]
    struct Physical
    {
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst = 128)] public string Description;
    }

    [DllImport("user32.dll",CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr handle,ref Display info);
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr handle,out uint count);
    [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr handle,uint count,[Out] Physical[] monitors);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint count,Physical[] monitors);
    [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(IntPtr handle,out uint min,out uint current,out uint max);
    [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(IntPtr handle,uint level);
}
