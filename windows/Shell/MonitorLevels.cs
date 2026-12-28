using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using static Isoletta.Kit;
using MonitorInfo = Isoletta.ExternalLight.MonitorInfo;

namespace Isoletta;

internal sealed partial class Sidebar
{
    List<MonitorInfo> monitors = [];
    readonly Dictionary<string,Action<int>> monitorRows = [];
    readonly Dictionary<string,Task<int>> pendingLevels = [];
    Task? readingBuiltIn, readingMonitors;
    long? monitorReadAt;
    int displayVersion;

    internal static MonitorInfo? BarMonitor(int builtIn,IntPtr screen,List<MonitorInfo> available) =>
        builtIn >= 0 ? null : available.Find(m => m.Handle == screen && m.Level >= 0);

    MonitorInfo? PanelMonitor => monitors.Count == 0 ? null :
        BarMonitor(device.Brightness,Screens.Current?.Handle ?? 0,monitors);
    int BarBrightness => PanelMonitor?.Level ?? device.Brightness;

    void ResetMonitors()
    {
        ExternalLight.Reset();
        displayVersion++;
        readingMonitors = readingBuiltIn = null;
        monitorReadAt = null;
        monitors.Clear();
        pendingLevels.Clear();
        if (!writingLight) device.Brightness = -1;
        if (page == Page.Controls && !projectionBusy) ShowPage(page,false);
        else if (page is Page.Home or Page.Light || island is { QuickOpen:true }) _ = OpenBrightness();
        UpdateLabels();
    }

    async Task ReadBuiltIn()
    {
        if (readingBuiltIn != null) { await readingBuiltIn; return; }
        lastBrightnessPoll = Environment.TickCount64;
        int version = displayVersion, lv = lightVersion;
        async Task Read()
        {
            int read = await Task.Run(() => Hardware.Brightness());
            if (version != displayVersion || closing) return;
            if (lv == lightVersion && !LightMoving && (read >= 0 || device.Brightness < 0)) device.Brightness = read;
            UpdateLabels();
        }
        readingBuiltIn = Read();
        await readingBuiltIn;
        if (version == displayVersion) readingBuiltIn = null;
    }

    // Only entry to a brightness surface (or a display reset) starts a DDC/CI read.
    async Task OpenBrightness(bool all = false)
    {
        if (preview || closing) return;
        int version = displayVersion;
        if (lastBrightnessPoll == 0 || readingBuiltIn != null) await ReadBuiltIn();
        if (closing || version != displayVersion || !all && device.Brightness >= 0) return;
        if (readingMonitors != null) { await readingMonitors; return; }
        if (monitorReadAt is long at && Environment.TickCount64 - at < 60_000) return;
        async Task Read()
        {
            var found = await ExternalLight.List();
            if (version != displayVersion || closing) return;
            monitorReadAt = Environment.TickCount64;
            for (int i=0; i<found.Count; i++)
            {
                if (pendingLevels.ContainsKey(found[i].Id) && monitors.Find(m=>m.Id==found[i].Id) is { } moving)
                    found[i] = moving;
                if (monitorRows.TryGetValue(found[i].Id,out var update)) update(found[i].Level);
            }
            monitors = found;
            UpdateLabels();
        }
        readingMonitors = Read();
        await readingMonitors;
        if (version == displayVersion) readingMonitors = null;
    }

    void DisplayMonitor(string id,int level)
    {
        int index = monitors.FindIndex(m=>m.Id==id);
        if (index < 0) return;
        monitors[index] = monitors[index] with { Level=level };
        if (monitorRows.TryGetValue(id,out var update)) update(level);
        UpdateLabels();
    }

    async void SetMonitor(string id,int level)
    {
        if (preview || !monitors.Exists(m=>m.Id==id && m.Level>=0)) return;
        DisplayMonitor(id,level);
        var write = ExternalLight.Set(id,level);
        if (pendingLevels.GetValueOrDefault(id) == write) return;
        pendingLevels[id] = write;
        int applied = await write;
        if (pendingLevels.GetValueOrDefault(id) != write || closing) return;
        pendingLevels.Remove(id);
        DisplayMonitor(id,applied);
        if (applied < 0) Message(Tr("Parlaklık ayarlanamadı","Could not set brightness"));
    }

    Canvas MonitorRow(MonitorInfo monitor)
    {
        var row = Surface(300,55);
        var name = row.At(Label(monitor.Name,14,White,true),2,0);
        name.Width=238;
        name.ToolTip=monitor.Name;
        var value = row.At(Label(Percent(monitor.Level),13,Amber,true),245,1);
        value.Width=53;
        value.TextAlignment=TextAlignment.Right;
        var slider = row.At(new Slider { Width=298,Height=28,Minimum=0,Maximum=100,Value=monitor.Level,
            SmallChange=1,LargeChange=10,Foreground=Ink(Amber),Style=(Style)FindResource("MixLevel"),
            IsMoveToPointEnabled=true,TickFrequency=1,IsSnapToTickEnabled=true },1,20);
        Describe(slider,Tr($"{monitor.Name} parlaklığı",$"{monitor.Name} brightness"));
        var wheel = new WheelSteps();
        slider.PreviewMouseWheel += (_,e)=>{
            slider.Value+=wheel.Read(e.Delta,Environment.TickCount64,Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
            e.Handled=true;
        };
        bool syncing=false;
        monitorRows[monitor.Id]=n=>{
            syncing=true;
            value.Text=n<0?"—":Percent(n);
            slider.IsEnabled=n>=0;
            slider.Value=Math.Max(0,n);
            syncing=false;
        };
        slider.ValueChanged+=(_,_)=>{if(!syncing)SetMonitor(monitor.Id,(int)Math.Round(slider.Value));};
        return row;
    }

    sealed partial class IslandWindow
    {
        internal bool QuickOpen => expanded && view=="quick";
    }
}
