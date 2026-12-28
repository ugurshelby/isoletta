using Windows.Devices.Enumeration;

namespace Isoletta;

// The Bluetooth devices that are connected now, for the home page. Works without Ada.
internal sealed class BluetoothNames(Action changed)
{
    internal const string Connected = "(System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\" OR System.Devices.Aep.ProtocolId:=\"{bb7bb05e-5972-42b5-94fc-76eaa7084d49}\")" +
        " AND System.Devices.Aep.IsConnected:=System.StructuredQueryType.Boolean#True";
    const string Container = "System.Devices.Aep.ContainerId";
    readonly object gate = new();
    readonly Dictionary<string, (string Device, string Name)> links = [];
    DeviceWatcher? watcher;

    // One device can connect over two kinds of Bluetooth and counts once.
    internal string? Text
    {
        get
        {
            lock (gate)
            {
                var names = links.Values.GroupBy(l => l.Device).Select(g => g.Select(l => l.Name).FirstOrDefault(n => n != "") ?? "").ToArray();
                return names.Length == 0 ? null : names.Length > 1 ? Tr($"{names.Length} cihaz bağlı", $"{names.Length} connected") :
                    names[0] == "" ? Tr("Bağlı", "Connected") : names[0];
            }
        }
    }

    internal void Add(string id, string device, string? name)
    {
        lock (gate) links[id] = (device, name?.Trim() ?? "");
        changed();
    }
    internal void Remove(string id)
    {
        lock (gate) if (!links.Remove(id)) return;
        changed();
    }

    void Added(DeviceWatcher from, DeviceInformation item)
    {
        if (from == watcher) Add(item.Id, item.Properties.GetValueOrDefault(Container) is Guid id && id != Guid.Empty ? id.ToString() : item.Id, item.Name);
    }
    void Removed(DeviceWatcher from, DeviceInformationUpdate item) { if (from == watcher) Remove(item.Id); }
    // Without this handler Windows does not report changes after the first list.
    static void Updated(DeviceWatcher from, DeviceInformationUpdate item) { }

    internal void Start()
    {
        Stop();
        try
        {
            var next = DeviceInformation.CreateWatcher(Connected, [Container], DeviceInformationKind.AssociationEndpoint);
            next.Added += Added;
            next.Removed += Removed;
            next.Updated += Updated;
            watcher = next;
            next.Start();
        }
        catch (Exception) { }
    }

    internal void Stop()
    {
        var last = watcher;
        watcher = null;
        lock (gate) links.Clear();
        if (last == null) return;
        last.Added -= Added;
        last.Removed -= Removed;
        last.Updated -= Updated;
        try { if (last.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) last.Stop(); } catch (Exception) { }
    }
}
