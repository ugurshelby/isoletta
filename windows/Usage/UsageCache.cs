using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Isoletta;

// One file per tool so a fast answer survives even if another tool times out.
// Only these fields cross the disk boundary. Never serialize a UsageReport.
internal static class UsageCache
{
    sealed record Window(int Left,DateTimeOffset? Reset);
    sealed record Group(string Name,Window[] Session,Window[] Weekly);
    sealed record Reading(string Tool,DateTimeOffset ReadAt,Group[] Groups);
    static readonly JsonSerializerOptions format=new(){
        RespectRequiredConstructorParameters=true,RespectNullableAnnotations=true,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };

    internal static string FileName(string folder,string tool)=>Path.Combine(folder,$"limits-v1-{tool}.json");

    internal static void Save(string folder,UsageReport report,DateTimeOffset readAt)
    {
        if(report.State!=UsageState.Ready || !AiUsage.Tools.Contains(report.Tool))return;
        var file=FileName(folder,report.Tool);
        try
        {
            Window[] Windows(UsageGroup group,bool weekly)=>[..group.Windows.Where(w=>w.Weekly==weekly)
                .Select(w=>new Window(w.Left,w.Reset))];
            var reading=new Reading(report.Tool,readAt,[..report.Groups.Select(g=>new Group(g.Title,Windows(g,false),Windows(g,true)))]);
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(file+".tmp",JsonSerializer.SerializeToUtf8Bytes(reading,format));
            File.Move(file+".tmp",file,true);
        }
        catch(Exception){ }
    }

    // After a sign-out the old numbers must not come back with the next start.
    internal static void Forget(string folder,string tool)
    {
        try { File.Delete(FileName(folder,tool)); }
        catch(Exception){ }
    }

    internal static (UsageReport Report,DateTimeOffset At)? Load(string folder,string tool,DateTimeOffset now)
    {
        try
        {
            var file=FileName(folder,tool);
            if(!File.Exists(file) || new FileInfo(file).Length>65536)return null;
            var reading=JsonSerializer.Deserialize<Reading>(File.ReadAllBytes(file),format);
            if(reading==null || reading.Tool!=tool || reading.ReadAt==default || reading.ReadAt>now ||
                reading.Groups.Length==0)return null;
            var groups=new List<UsageGroup>();
            foreach(var group in reading.Groups)
            {
                if(string.IsNullOrWhiteSpace(group.Name) || group.Name.Length>128 || group.Name.Any(char.IsControl))return null;
                var windows=group.Session.Select(w=>new UsageWindow(false,w.Left,w.Reset))
                    .Concat(group.Weekly.Select(w=>new UsageWindow(true,w.Left,w.Reset))).ToArray();
                if(windows.Length==0 || windows.Any(w=>w.Left is <0 or >100))return null;
                groups.Add(new(group.Name,"",windows));
            }
            return (new UsageReport(tool,UsageState.Ready,[..groups],[]),reading.ReadAt);
        }
        catch(Exception){return null;}
    }
}
