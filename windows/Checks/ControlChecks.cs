using NAudio.CoreAudioApi;

namespace Isoletta;

internal static class ControlChecks
{
    public static void Run(Action<bool,string> require)
    {
        require(ExternalLight.Scale(17,38,101) == 25 && ExternalLight.Raw(17,75,101) == 80,
            "Brightness uses the monitor range");
        require(ExternalLight.Scale(7,8,10) == 33 && ExternalLight.Scale(9,9,9) == -1 &&
            ExternalLight.Scale(8,7,6) == -1, "Brightness rounds and rejects invalid ranges");

        var writes = new ExternalLight.Writes();
        var queue = new Queue<Action>();
        var calls = new List<(string,int)>();
        int Fake(string id,int level) { calls.Add((id,level)); return level; }
        var first = writes.Add("A",20,queue.Enqueue,Fake);
        writes.Add("B",30,queue.Enqueue,Fake);
        var last = writes.Add("A",70,queue.Enqueue,Fake);
        while (queue.TryDequeue(out var action)) action();
        require(first == last && last.IsCompletedSuccessfully && last.Result == 70 &&
            calls.SequenceEqual([("A",70),("B",30)]), "Only the latest pending level per monitor is written");

        var failures = new ExternalLight.Failures();
        failures.Record("A",false,TimeSpan.Zero);
        failures.Record("B",true,TimeSpan.FromMilliseconds(2001));
        failures.Record("C",true,TimeSpan.FromSeconds(2));
        require(failures.Skip("A") && failures.Skip("B") && !failures.Skip("C"), "Remember failed and slow monitors");
        failures.Clear();
        require(!failures.Skip("A") && !failures.Skip("B"), "Reset allows another attempt");

        foreach (var (id,mode) in new[] { (1u,Projection.Mode.PcOnly),(2u,Projection.Mode.Duplicate),
            (4u,Projection.Mode.Extend),(8u,Projection.Mode.SecondOnly),(0u,Projection.Mode.Unknown) })
            require(Projection.FromTopology(id) == mode && Projection.Topology(mode) == id,"Projection " + mode);
        require(Projection.FromTopology(3) == Projection.Mode.Unknown && Projection.Topology((Projection.Mode)99) == 0,
            "Reject unknown projection modes");

        // Only asks Windows whether the layout could be applied; nothing changes.
        if (Projection.Save().GetAwaiter().GetResult() is { } layout)
            require(Projection.Valid(layout),"The saved screen layout can be applied again");

        var roles = new Dictionary<Role,string?> { [Role.Console]="old", [Role.Multimedia]="old", [Role.Communications]="calls" };
        bool refuse = true;
        bool SetRole(string id,Role role) { if (refuse && id=="new" && role==Role.Communications) return false; roles[role]=id; return true; }
        Role[] all = [Role.Console,Role.Multimedia,Role.Communications];
        require(!Hardware.ChangeRoles(all,"new",r=>roles[r],SetRole) && roles[Role.Console]=="old" &&
            roles[Role.Multimedia]=="old" && roles[Role.Communications]=="calls","A refused device change is taken back");
        refuse = false;
        require(Hardware.ChangeRoles(all,"new",r=>roles[r],SetRole) && roles.Values.All(v=>v=="new"),"A device change covers every role");

        var clock = new TaskCompletionSource();
        var restored = new List<Projection.Mode>();
        Task Delay(TimeSpan interval)
        {
            require(interval==TimeSpan.FromSeconds(15),"Projection grace period");
            return clock.Task;
        }
        Task<bool> Restore(Projection.Mode mode) { restored.Add(mode); return Task.FromResult(true); }
        var trial = new ProjectionTrial(Projection.Mode.Extend);
        var waiting = trial.Confirm(Restore,Delay);
        require(!waiting.IsCompleted && restored.Count==0,"Wait for the projection decision");
        clock.SetResult();
        require(waiting.GetAwaiter().GetResult() && restored.SequenceEqual([Projection.Mode.Extend]),"Auto-return to previous picture");
        foreach(bool keep in new[]{true,false})
        {
            clock = new();
            trial = new(Projection.Mode.Duplicate);
            waiting = trial.Confirm(Restore,Delay);
            trial.Decide(keep);
            require(waiting.GetAwaiter().GetResult(),"Projection decision");
            clock.SetResult();
            require(keep ? restored.Count==1 : restored.SequenceEqual([Projection.Mode.Extend,Projection.Mode.Duplicate]),
                "Keep or go back only once");
        }

        List<ExternalLight.MonitorInfo> displays=[new(1,"a","First",45),new(2,"b","Second",70)];
        require(Sidebar.BarMonitor(0,2,displays)==null && Sidebar.BarMonitor(55,2,displays)==null &&
            Sidebar.BarMonitor(-1,2,displays)==displays[1] && Sidebar.BarMonitor(-1,3,displays)==null,
            "Built-in brightness first, then only the panel's monitor");
    }
}
