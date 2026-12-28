using Windows.Devices.Enumeration;
using static Isoletta.Kit;

namespace Isoletta;

internal sealed partial class Sidebar
{
    sealed partial class IslandWindow
    {
        const string Headset="headset";
        const string Container="System.Devices.Aep.ContainerId",Category="System.Devices.Aep.Category",
            Major="System.Devices.Aep.Bluetooth.Cod.Major",Minor="System.Devices.Aep.Bluetooth.Cod.Minor",
            Charge="{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
        static readonly string[] LinkDetails=[Container,Category,Major,Minor];

        // One device can connect over two kinds of Bluetooth. Both belong to one container and make one card.
        sealed class Linked { public string Name="";public bool Headphones;public readonly HashSet<string> Ids=[]; }
        readonly Dictionary<string,Linked> linked=[];
        bool NewsAllowed=>Environment.TickCount64-startup>6000;

        // Only what the device reports about itself. A name proves nothing.
        internal static bool IsHeadphones(int? major,int? minor,IEnumerable<string> categories)=>
            major==4 && minor is 1 or 6 ||
            categories.Any(c=>c.Contains("Headphone",StringComparison.OrdinalIgnoreCase) || c.Contains("Headset",StringComparison.OrdinalIgnoreCase));

        static bool IsHeadphones(DeviceInformation device)
        {
            object? Read(string key)=>device.Properties.TryGetValue(key,out var value)?value:null;
            static int? Number(object? value)=>value is byte or ushort or short or uint or int?Convert.ToInt32(value):null;
            return IsHeadphones(Number(Read(Major)),Number(Read(Minor)),Read(Category) switch{string[] many=>many,string one=>[one],_=>[]});
        }

        void BluetoothArrived(DeviceInformation device)
        {
            string container=device.Properties.TryGetValue(Container,out var value) && value is Guid id && id!=Guid.Empty?id.ToString("B"):"";
            BluetoothArrived(device.Id,device.Name,container,IsHeadphones(device));
        }

        void BluetoothArrived(string id,string name,string container,bool headphones)
        {
            string key=container==""?id:container;
            bool fresh=linked.TryAdd(key,new());
            var link=linked[key];
            link.Ids.Add(id);
            // The part that reports the type can arrive second.
            bool learned=headphones && !link.Headphones;
            if(!string.IsNullOrWhiteSpace(name))link.Name=name;
            else if(link.Name=="")link.Name="Bluetooth";
            link.Headphones|=headphones;
            if(!fresh && !learned || !NewsAllowed)return;
            if(!link.Headphones){Notify(new("bt",link.Name,Tr("Cihaz bağlandı","Device connected"),"btlink",Mint,Page.BluetoothList));return;}
            var card=new Notice("bt",link.Name,Tr("Kulaklık bağlandı","Headphones connected"),Headset,White,Page.BluetoothList,Priority:3);
            Notify(card,3000);
            if(container!="" && !host.preview)_=ShowCharge(card,container);
        }

        void BluetoothLeft(string id)
        {
            var (key,link)=linked.FirstOrDefault(l=>l.Value.Ids.Contains(id));
            if(link==null || !link.Ids.Remove(id) || link.Ids.Count>0)return;
            linked.Remove(key);
            if(!NewsAllowed)return;
            Notify(link.Headphones?new("bt",link.Name,Tr("Bağlantı kesildi","Disconnected"),Headset,Muted,Page.BluetoothList,Priority:3):
                new("bt",link.Name,Tr("Bağlantı kesildi","Disconnected"),Bt,Muted,Page.BluetoothList),3000);
        }

        // Not every device reports its battery, and Windows learns it a moment after the connection.
        async Task ShowCharge(Notice card,string container)
        {
            for(int attempt=0;attempt<9 && !disposed;attempt++)
            {
                try
                {
                    var parts=await DeviceInformation.FindAllAsync($"System.Devices.ContainerId:=\"{container}\"",[Charge],DeviceInformationKind.Device);
                    foreach(var part in parts)
                        if(part.Properties.TryGetValue(Charge,out var value) && value is byte level and <=100){AddCharge(card,level);return;}
                }
                catch(Exception){return;}
                await Task.Delay(300);
                if(!ReferenceEquals(notice,card) && !ReferenceEquals(pending,card))return;
            }
        }

        // The text changes in place: the drawing does not move a second time.
        void AddCharge(Notice card,int level)
        {
            var full=card with{Text=card.Text+Tr($" · Pil {Percent(level)}",$" · Battery {Percent(level)}")};
            if(ReferenceEquals(pending,card))pending=full;
            if(!ReferenceEquals(notice,card))return;
            notice=full;
            Draw();
        }

        void HeadphoneCard(Notice evt)
        {
            var card=Frame(334,84,"device");
            bool here=evt.Accent!=Muted;
            var art=card.At(new HeadphoneArt{Opacity=here?1:.38},16,10);
            Text(card,evt.Title,94,20,190,16,evt.Accent);
            var detail=Text(card,evt.Text,94,46,190,13,"#D0D0D5",false);
            refresh=()=>{if(notice!=null)detail.Text=notice.Text;};
            card.At(Round(Tr("Bildirimi kapat","Dismiss notification"),"close",Minimize,29,Tile,Muted,11),292,27);
            if(here && !host.preview)art.Arrive();
        }
    }
}
