using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using static Isoletta.Kit;

namespace Isoletta;

internal sealed partial class Sidebar
{
    static readonly TimeSpan UsageFresh=TimeSpan.FromMinutes(5),UsageWatch=TimeSpan.FromMinutes(15);
    const int UsageLow=15;
    readonly Dictionary<string,UsageReport> usage=[];
    readonly Dictionary<string,DateTimeOffset> usageRead=[];
    readonly HashSet<string> usagePending=[];
    readonly HashSet<string> usageWarned=[];
    readonly CancellationTokenSource usageStop=new();
    readonly DispatcherTimer usageTimer=new(DispatcherPriority.Background){Interval=UsageWatch};
    string[] aiTools=[];
    DateTimeOffset usageAt=DateTimeOffset.MinValue;
    bool usageBusy,usageAlerts;
    string? usageTool;
    Canvas? usageBoard,toolRow;

    // The button appears only for people who have at least one of the tools.
    async void FindAiTools()
    {
        var found=await Task.Run(()=>AiUsage.Tools.Where(t=>AiUsage.Locate(t)!=null)
            .Select(t=>(Tool:t,Saved:UsageCache.Load(Folder,t,DateTimeOffset.Now))).ToArray());
        if(usageStop.IsCancellationRequested)return;
        foreach(var item in found)
            if(item.Saved is { } saved)
            {
                usage[item.Tool]=saved.Report;
                usageRead[item.Tool]=saved.At;
            }
        aiTools=[..found.Select(item=>item.Tool)];
        if(aiTools.Length>0 && page==Page.Home)DrawTools();
        if(aiTools.Length>0 && page==Page.Settings && !ModalBusy)
        {
            var before=(System.Windows.Input.Keyboard.FocusedElement as FrameworkElement)?.Uid;
            ShowPage(Page.Settings,false);
            if(!string.IsNullOrEmpty(before))FocusByUid(before);
        }
        island?.BuildMenu();
        usageTimer.Tick+=(_,_)=>_=RefreshUsage();
        WatchUsage();
    }

    void WatchUsage()
    {
        if(preview)return;
        if(usageAlerts && aiTools.Length>0)
        {
            if(usageTimer.IsEnabled)return;
            usageTimer.Start();
            _=RefreshUsage();
        }
        else usageTimer.Stop();
    }

    void StopUsage(){usageTimer.Stop();usageStop.Cancel();LeaveUsage();}

    // A board that was never laid out gets no Unloaded event, so its timer is stopped here.
    void LeaveUsage(){(usageBoard?.Tag as DispatcherTimer)?.Stop();usageBoard=null;}

    async Task RefreshUsage(bool force=false)
    {
        if(preview || usageBusy || usageStop.IsCancellationRequested || !force && DateTimeOffset.Now-usageAt<UsageFresh)return;
        usageBusy=true;
        usagePending.UnionWith(aiTools);
        DrawUsage();
        try
        {
            await Task.WhenAll(aiTools.Select(async tool=>{
                var report=await AiUsage.Read(tool,usageStop.Token);
                if(usageStop.IsCancellationRequested)return;
                usagePending.Remove(tool);
                var at=DateTimeOffset.Now;
                bool save=report.State==UsageState.Ready;
                if(save)usageRead[tool]=at;
                else if(report.State==UsageState.Failed && usage.TryGetValue(tool,out var old) && old.State==UsageState.Ready)
                    report=old with{Note=report.Note};
                usage[tool]=report;
                WarnUsage(report);
                if(usageTool==null || usageTool==tool)DrawUsage();
                if(save)await Task.Run(()=>UsageCache.Save(Folder,report,at));
                else if(report.State==UsageState.SignedOut)await Task.Run(()=>UsageCache.Forget(Folder,tool));
            }));
            usageAt=DateTimeOffset.Now;
        }
        catch(OperationCanceledException){ }
        finally{usageBusy=false;usagePending.Clear();}
    }

    void WarnUsage(UsageReport report)
    {
        if(!usageAlerts || report.State!=UsageState.Ready || report.Note!="")return;
        foreach(var window in report.Main!.Windows)
        {
            var key=report.Tool+window.Weekly;
            if(window.Remaining(DateTimeOffset.Now)>UsageLow){usageWarned.Remove(key);continue;}
            if(!usageWarned.Add(key))continue;
            var text=UsageSpan(window)+" · "+Tr($"{Percent(window.Left)} kaldı",$"{Percent(window.Left)} left");
            if(island!=null)island.Notify(new("usage",report.Tool,text,"gauge",Coral,Page.Usage,Priority:2),5000);
            else Message(report.Tool+" · "+text);
        }
    }

    static string UsageSpan(UsageWindow w)=>w.Weekly?Tr("Haftalık","Weekly"):Tr("5 saatlik","5-hour");
    static string UsageColor(int left)=>left<=UsageLow?Coral:left<=35?Amber:Mint;

    DateTimeOffset UsageNow=>preview?new(2026,12,22,14,38,0,DateTimeOffset.Now.Offset):DateTimeOffset.Now;

    string UsageReset(UsageWindow w,DateTimeOffset now,bool full=false)
    {
        if(w.Reset is not { } reset)return full?Tr("Saat bilinmiyor","Time unknown"):"—";
        if(reset<=now)return Tr("Yenilendi","Reset");
        var local=preview?reset.DateTime:reset.LocalDateTime;
        var time=local.ToString(local.Date==now.Date?"HH:mm":full?"d MMM HH:mm":"ddd HH:mm",Locale.Culture);
        return full?Tr("Yenilenme ","Resets ")+time:time;
    }

    string UsageStatus(string tool,DateTimeOffset now)
    {
        if(!usage.TryGetValue(tool,out var report))return Tr("İlk okuma…","First reading…");
        if(report.State!=UsageState.Ready)return usagePending.Contains(tool)?Tr("Deneniyor…","Retrying…"):
            report.State switch{
                UsageState.Missing=>Tr("Bulunamadı","Not found"),
                UsageState.SignedOut=>Tr("Oturum kapalı","Signed out"),
                _=>Tr("Okunamadı","Read failed")
            };
        var at=usageRead[tool];
        var date=preview?at.DateTime:at.LocalDateTime;
        var stamp=date.ToString(date.Date==now.Date?"HH:mm":date.Year==now.Year?"d MMM HH:mm":"d MMM yyyy",Locale.Culture);
        var state=usagePending.Contains(tool)?Tr("Güncelleniyor","Updating"):
            report.Note!=""?Tr("Okunamadı","Read failed"):
            now-at>=UsageFresh?Tr("Son kayıt","Last read"):Tr("Güncel","Updated");
        return state+" · "+stamp;
    }

    void UsagePage()
    {
        // The first back step leaves the detail, the second leaves the page.
        if(usageTool!=null)Heading(usageTool,()=>{usageTool=null;ShowPage(Page.Usage,false);});
        else Heading(Tr("AI limitleri","AI limits"));
        panel.At(Round(Tr("Yenile","Refresh"),"\uE72C",()=>_=RefreshUsage(true),40,Tile,White,16),248,78);
        usageBoard=panel.At(Surface(316,374),24,134);
        if(!preview)
        {
            var timer=new DispatcherTimer(DispatcherPriority.Background);
            timer.Tick+=(_,_)=>{timer.Stop();if(usageBoard?.Tag==timer)DrawUsage();};
            usageBoard.Tag=timer;
            usageBoard.Unloaded+=(_,_)=>timer.Stop();
        }
        _=RefreshUsage();
        if(usageBoard.Children.Count==0)DrawUsage();
    }

    // Redraw only at a known boundary. No polling or CLI calls from this timer.
    void ScheduleUsage(DispatcherTimer timer,DateTimeOffset now)
    {
        timer.Stop();
        var boundaries=usage.Values.SelectMany(r=>r.Groups).SelectMany(g=>g.Windows).Select(w=>w.Reset)
            .Concat(usageRead.Values.Select(t=>(DateTimeOffset?)(t+UsageFresh)));
        if(boundaries.Where(t=>t>now).Min() is not { } next)return;
        timer.Interval=TimeSpan.FromMilliseconds(Math.Clamp((next-now).TotalMilliseconds+50,1,int.MaxValue-1));
        timer.Start();
    }

    void DrawUsage()
    {
        if(page!=Page.Usage || usageBoard==null)return;
        var now=UsageNow;
        if(usageBoard.Tag is DispatcherTimer timer)ScheduleUsage(timer,now);
        var focused=(System.Windows.Input.Keyboard.FocusedElement as FrameworkElement)?.Uid;
        var offset=usageBoard.Children.OfType<ScrollViewer>().FirstOrDefault()?.VerticalOffset??0;
        usageBoard.Children.Clear();
        if(usageTool!=null)
        {
            var scroll=UsageDetail(usageTool,now);
            scroll.ScrollToVerticalOffset(offset);
            if(focused==scroll.Uid)scroll.Focus();
            return;
        }
        if(aiTools.Length==0)
        {
            var empty=usageBoard.At(Label(Tr("Claude Code, Codex veya Antigravity CLI bulunamadı.","Claude Code, Codex or Antigravity CLI was not found."),14,Muted),2,4);
            empty.Width=300;empty.TextWrapping=TextWrapping.Wrap;
            return;
        }
        int y=0,best=0;
        string? pick=null;
        foreach(var tool in aiTools)
        {
            var card=usageBoard.At(UsageCard(tool,now),0,y);
            card.Uid="usage-"+tool;
            if(card.Uid==focused)card.Focus();
            y+=114;
            if(usage.TryGetValue(tool,out var report) && report.State==UsageState.Ready && report.Note=="" &&
                now-usageRead[tool]<UsageFresh && !usagePending.Contains(tool))
            {
                int left=report.Main!.Windows.Min(w=>w.Remaining(now));
                if(left>best){best=left;pick=tool;}
            }
        }
        usageBoard.At(Icon("gauge",14,Muted),2,y+10);
        usageBoard.At(Label(Tr("Kalan","Left"),12.5,Muted),21,y+7);
        usageBoard.At(Icon("clock",13,Muted),65,y+10);
        usageBoard.At(Label(Tr("Yenilenme","Reset"),12.5,Muted),84,y+7);
        if(pick!=null && aiTools.Length>1)
        {
            var choice=usageBoard.At(Label(Tr("En çok kalan · ","Most left · ")+pick,13,UsageColor(best),true),151,y+6);
            choice.Width=159;choice.TextAlignment=TextAlignment.Right;
        }
    }

    Button UsageCard(string tool,DateTimeOffset now)
    {
        usage.TryGetValue(tool,out var report);
        bool ready=report?.State==UsageState.Ready;
        var card=Surface(284,88);
        var status=UsageStatus(tool,now);
        var spoken=tool+" · "+status;
        card.At(Label(tool,16,White,true),0,0);
        var stamp=card.At(Label(status,12,report?.Note is {Length:>0}?Amber:Muted),94,3);
        stamp.Width=174;stamp.TextAlignment=TextAlignment.Right;
        if(report!=null)card.At(Icon(ready?"\uE76C":"\uE72C",11,Muted),275,6);
        if(ready)
        {
            int x=0;
            foreach(var w in report!.Main!.Windows.Take(2))
            {
                int left=w.Remaining(now);
                var color=UsageColor(left);
                var ring=card.At(Surface(48,48),x,33);
                ring.At(new System.Windows.Shapes.Ellipse{Width=48,Height=48,Stroke=Ink("#424249"),StrokeThickness=4},0,0);
                if(left>0)
                {
                    var arc=new System.Windows.Shapes.Ellipse{Width=48,Height=48,Stroke=Ink(color),StrokeThickness=4,
                        RenderTransform=new RotateTransform(-90,24,24)};
                    // WPF measures dashes in stroke widths along the centre of the stroke.
                    double circumference=Math.PI*(arc.Width-arc.StrokeThickness)/arc.StrokeThickness;
                    if(left<100)arc.StrokeDashArray=new DoubleCollection{circumference*left/100,circumference};
                    ring.At(arc,0,0);
                }
                var number=ring.At(Label(Percent(left),left==100?13:15,White,true),0,left==100?15:13);
                number.Width=48;number.TextAlignment=TextAlignment.Center;
                card.At(Label(UsageSpan(w),13.5,left==0?Coral:White,true),x+56,36);
                card.At(Icon("clock",11,Muted),x+56,61);
                card.At(Label(UsageReset(w,now),12,Muted),x+71,57);
                spoken+=" · "+UsageSpan(w)+" "+Tr($"{Percent(left)} kaldı",$"{Percent(left)} left")+" · "+UsageReset(w,now,true);
                x+=148;
            }
        }
        else
        {
            var text=report==null?Tr("Limitler alınıyor…","Checking limits…"):
                report.State==UsageState.SignedOut?Tr($"{tool} oturumunu açıp tekrar dene.",$"Sign in to {tool} and retry."):
                report.Note!=""?report.Note:Tr("Tekrar dene","Try again");
            var line=card.At(Label(text,13.5,Muted),0,37);
            line.Width=284;line.TextWrapping=TextWrapping.Wrap;
            spoken+=" · "+text+(report==null || report.State==UsageState.Missing?"":" · "+Tr("Tekrar dene","Retry"));
        }
        return ActionButton(spoken,card,312,106,()=>{
            if(!ready){_=RefreshUsage(true);return;}
            usageTool=tool;
            ShowPage(Page.Usage,false);
        },Tile);
    }

    ScrollViewer UsageDetail(string tool,DateTimeOffset now)
    {
        var report=usage[tool];
        var list=new StackPanel{Width=296};
        var scroll=new ScrollViewer{Content=list,Width=316,Height=338,Focusable=true,Uid="usage-details",
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        scroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)]=FindResource("NearbyScroll");
        System.Windows.Automation.AutomationProperties.SetName(scroll,tool+" · "+Tr("Kalan limitler","Remaining limits"));
        usageBoard!.At(scroll,0,0);
        var stamp=UsageStatus(tool,now);
        if(report.State==UsageState.Ready)stamp=Tr("Kalan limitler · ","Remaining limits · ")+stamp;
        usageBoard!.At(Label(stamp,13,report.Note!=""?Amber:Muted),2,348);
        void Text(string text,double size,string color,bool bold=false)
        {
            var label=Label(text,size,color,bold);
            label.TextWrapping=TextWrapping.Wrap;
            label.Margin=new Thickness(0,0,0,7);
            list.Children.Add(label);
        }
        if(report.State==UsageState.Missing)Text(Tr("Araç bulunamadı","Tool not found"),13,Amber);
        else if(report.Note!="")Text(report.Note,13,Amber);
        foreach(var group in report.Groups)
        {
            var content=new StackPanel();
            list.Children.Add(new Border{Background=Ink(Tile),CornerRadius=new CornerRadius(12),Child=content,
                Padding=new Thickness(14,10,14,8),Margin=new Thickness(0,0,0,10)});
            var title=group.Title==tool?Tr("Kalan limitler","Remaining limits"):group.Title;
            var heading=Label(title,16,White,true);
            heading.TextWrapping=TextWrapping.Wrap;
            content.Children.Add(heading);
            if(group.Detail!="")
            {
                var models=Label(group.Detail,12.5,Muted);
                models.TextWrapping=TextWrapping.Wrap;
                content.Children.Add(models);
            }
            foreach(var w in group.Windows)
            {
                var row=Surface(268,49);
                int left=w.Remaining(now);
                var color=UsageColor(left);
                row.At(Label(UsageSpan(w),13.5,White,true),0,10);
                row.At(Label(UsageReset(w,now,true),12,Muted),65,11);
                var value=row.At(Label(left==0?Tr("Bitti","Used up"):Percent(left),left==0?13:16,color,true),210,8);
                value.Width=58;value.TextAlignment=TextAlignment.Right;
                row.At(Pill(268,6,"#424249",3),0,35);
                if(left>0)row.At(Pill(Math.Max(4,268*left/100d),6,color,3),0,35);
                content.Children.Add(row);
            }
        }
        if(report.Details.Length>0)
        {
            Text(tool==AiUsage.Claude?Tr("Bu bilgisayardaki kullanım, yaklaşık","Usage on this computer, approximate"):Tr("Ayrıntı","Details"),14,White,true);
            foreach(var line in report.Details)Text(line,12.5,line.StartsWith("Last ")?White:Muted);
        }
        return scroll;
    }

    void SampleUsage()
    {
        DateTimeOffset At(int day,int hour,int minute)=>new(2026,12,day,hour,minute,0,DateTimeOffset.Now.Offset);
        aiTools=AiUsage.Tools;
        usage[AiUsage.Claude]=new(AiUsage.Claude,UsageState.Ready,[new("Claude","",[new(false,73,At(22,15,30)),new(true,70,At(25,18,0))])],[]);
        usage[AiUsage.Codex]=new(AiUsage.Codex,UsageState.Ready,[new("Codex","",[new(false,28,At(22,16,45)),new(true,54,At(28,8,30))])],[]);
        usage[AiUsage.Antigravity]=new(AiUsage.Antigravity,UsageState.Ready,[
            new("Gemini Models","Gemini Neon, Gemini Hydrogen",[new(false,12,At(22,16,29)),new(true,64,At(27,10,6))]),
            new("Claude and GPT models","",[new(false,100,null),new(true,100,null)])],[]);
        usageAt=At(22,14,36);
        foreach(var tool in aiTools)usageRead[tool]=usageAt;
    }
}
