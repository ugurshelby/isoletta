using System.IO;

namespace Isoletta;

internal static class UsageChecks
{
    static void Require(bool ok,string name){if(!ok)throw new InvalidOperationException("Usage · "+name);}

    public static void Run(List<string> log)
    {
        var ist=TimeSpan.FromHours(3);
        var now=new DateTimeOffset(2026,12,24,14,0,0,ist);
        DateTimeOffset? Reset(string text)=>AiUsage.ClaudeReset(text,now);
        Require(Reset("Jan 1, 2027, 6pm (Europe/Istanbul)")==new DateTimeOffset(2027,1,1,18,0,0,TimeSpan.FromHours(3)) && Reset("Feb 29, 2027, 6pm")==null,"reset with a year");
        Require(Reset("Dec 24, 3:30pm (Europe/Istanbul)")==new DateTimeOffset(2026,12,24,15,30,0,ist),"dated reset");
        Require(Reset("Dec 25, 6pm (Europe/Istanbul)")==new DateTimeOffset(2026,12,25,18,0,0,ist),"no minutes");
        Require(Reset("Jan 2, 12am (Europe/Istanbul)")==new DateTimeOffset(2027,1,2,0,0,0,ist),"new year");
        Require(Reset("1pm (Europe/Istanbul)")==new DateTimeOffset(2026,12,25,13,0,0,ist),"time only");
        Require(Reset("soon")==null && Reset("Feb 31, 6pm (Europe/Istanbul)")==null && Reset("6pm (No/Where)")==null,"unknown text");

        var claude=AiUsage.ParseClaude("""{"num_turns":0,"result":"You are using your subscription\n\nCurrent session: 22% used · resets Dec 24, 3:30pm (Europe/Istanbul)\nCurrent week (all models): 30% used · resets Dec 25, 6pm (Europe/Istanbul)\n\nLast 24h · 119 requests · 6 sessions\n  Top skills: /demo 54%"}""",now);
        Require(claude.State==UsageState.Ready && claude.Main!.Windows is [{Weekly:false,Left:78},{Weekly:true,Left:70}],"Claude limits");
        Require(claude.Details.Length==2,"Claude details");
        Require(Throws(()=>AiUsage.ParseClaude("""{"num_turns":0,"result":"Please log in"}""",now)),"signed out");

        // The impossible model is what keeps an unknown version from spending quota.
        int model=Array.IndexOf(AiUsage.ClaudeCall,"--model");
        int spare=Array.IndexOf(AiUsage.ClaudeCall,"--fallback-model");
        Require(model>0 && AiUsage.ClaudeCall[model+1]=="isoletta-reads-limits-only" && spare>0 && AiUsage.ClaudeCall[spare+1]=="isoletta-no-fallback","Claude call cannot reach a model");
        var refused=AiUsage.ParseClaude("""{"num_turns":1,"is_error":true,"result":"There's an issue with the selected model"}""",now);
        Require(refused.State==UsageState.Failed && AiUsage.TakeClaudeBlock(),"unsupported Claude version");

        var codex=AiUsage.ParseCodex("""{"rateLimits":{"primary":{"usedPercent":100,"windowDurationMins":300,"resetsAt":1798116720},"secondary":{"usedPercent":77,"windowDurationMins":10080,"resetsAt":1798435800}}}""");
        Require(codex.Main!.Windows is [{Weekly:false,Left:0,Reset:not null},{Weekly:true,Left:23}],"Codex limits");
        Require(AiUsage.ParseCodex("""{"rateLimits":{"primary":null,"secondary":{"usedPercent":5}}}""").Main!.Windows is [{Weekly:true,Left:95,Reset:null}],"Codex partial");
        Require(Throws(()=>AiUsage.ParseCodex("{}")),"Codex empty");

        var agy=AiUsage.ParseAntigravity("""{"command":{"data":{"groups":[{"name":"Gemini Models","description":"Models within this group: A, B","buckets":[{"window":"weekly","remaining_fraction":0.6486,"reset_time":"2026-12-29T07:06:09Z"},{"window":"5h","remaining_fraction":0.6906,"reset_time":"2026-12-24T13:29:34Z"}]},{"name":"Claude and GPT models","buckets":[{"window":"5h","remaining_fraction":1}]}]}}}""");
        Require(agy.Groups.Length==2 && agy.Main!.Detail=="A, B" && agy.Main.Windows is [{Weekly:false,Left:69},{Weekly:true,Left:65}] &&
            agy.Groups[1].Windows[0].Reset==null,"Antigravity limits");
        Cache(agy,now);
        log.Add("AI limits parsed for "+string.Join(", ",AiUsage.Tools));
    }

    static void Cache(UsageReport report,DateTimeOffset now)
    {
        var folder=Directory.CreateTempSubdirectory("Isoletta-limits-").FullName;
        var path=UsageCache.FileName(folder,report.Tool);
        try
        {
            var sample=report with{Details=["private-account","private-plan","private-session"],Note="private-output",
                Groups=[report.Main! with{Detail="private-description"},report.Groups[1]]};
            UsageCache.Save(folder,sample,now);
            var json=File.ReadAllText(path);
            Require(!json.Contains("private-") && !json.Contains("Detail") && !json.Contains("Note"),"private fields omitted");
            var saved=UsageCache.Load(folder,report.Tool,now);
            Require(saved is { } item && item.At==now && item.Report.Tool==report.Tool &&
                item.Report.Groups.Length==2 && item.Report.Main!.Title==report.Main!.Title &&
                item.Report.Main.Windows.SequenceEqual(report.Main.Windows) &&
                item.Report.Groups[1].Windows.SequenceEqual(report.Groups[1].Windows) &&
                item.Report.Details.Length==0 && item.Report.Main.Detail=="","reading round trip");
            var windows=saved!.Value.Report.Main!.Windows;
            var reset=windows[0].Reset!.Value;
            Require(windows[0].Remaining(reset.AddSeconds(-1))==69 && windows[0].Remaining(reset)==100 &&
                windows[0].Remaining(reset.AddMinutes(1))==100 && windows[1].Remaining(reset)==65,"only elapsed window resets");
            File.WriteAllText(path,json.Replace("\"Left\":69","\"Left\":101"));
            Require(UsageCache.Load(folder,report.Tool,now)==null,"invalid percentage");
            File.WriteAllText(path,"{\"Tool\":\"Antigravity\"}");
            Require(UsageCache.Load(folder,report.Tool,now)==null,"obsolete reading");
            File.WriteAllText(path,"{");
            Require(UsageCache.Load(folder,report.Tool,now)==null,"damaged reading");
            UsageCache.Save(folder,sample,now);
            UsageCache.Forget(folder,report.Tool);
            Require(!File.Exists(path),"signed-out reading is removed");
        }
        finally{File.Delete(path);File.Delete(path+".tmp");Directory.Delete(folder);}
    }

    static bool Throws(Action action)
    {
        try { action(); return false; }
        catch(Exception) { return true; }
    }
}
