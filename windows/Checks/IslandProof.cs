using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Isoletta;
internal sealed partial class Sidebar
{
    sealed partial class IslandWindow
    {
        public async Task Verify(List<string> log)
        {
            void Expect(string expected)
            {
                if (layout!=expected)throw new InvalidOperationException($"Island expected {expected}, found {layout}");
                var picture=Snapshot();
                byte[] sample=new byte[4];
                picture.CopyPixels(new Int32Rect(MaxW,12,1,1),sample,4,0);
                if (sample[3]==0)throw new InvalidOperationException("Empty capsule");
                picture.CopyPixels(new Int32Rect(1,1,1,1),sample,4,0);
                if (sample[3]!=0)throw new InvalidOperationException("Opaque corner");
                foreach(FrameworkElement item in body!.Children)
                    if(Canvas.GetLeft(item)<0 || Canvas.GetLeft(item)+item.ActualWidth>body.Width+1 ||
                       Canvas.GetTop(item)<0 || Canvas.GetTop(item)+item.ActualHeight>body.Height+1)
                        throw new InvalidOperationException("Island overflow "+expected);
            }
            D.Sound=30;D.Brightness=75;
            Observe();Expect("rest");
            var screen=new Int32Rect(-1920,0,1920,1080);
            var area=new Bounds{X=-1920,Y=0,R=0,B=1080};
            Require(Covers(area,0,screen) && !Covers(area,0x00C40000,screen) && !Covers(area,0,new(0,0,1920,1080)),"Fullscreen on chosen display");
            NetworkChanged("Ethernet",false);pulses=2;NetworkChanged("",false);
            Require(notice?.Target==Page.Home,"Wired disconnect");
            NetworkChanged("Wi-Fi",true);NetworkChanged("",false);
            Require(notice?.Target==Page.WifiList,"Wireless disconnect");
            due=0;Expire();
            D.Sound=40;Observe();Expect("level");
            var liveLevel=body;
            D.Sound=52;Observe();
            if(liveLevel!=body || !body!.Children.OfType<TextBlock>().Any(v=>v.Text=="%52"))throw new Exception("Level persistence");
            Notify(new("wifi","Wi-Fi","Ağ",Wifi,Azure,Page.WifiList));
            Expect("level");
            D.Brightness=48;Observe();
            if(notice?.Kind!="light")throw new InvalidOperationException("Level coalescing");
            due=0;Expire();Expect("rest");
            D.HasMedia=D.Playing=true;D.Title="Deneme";
            Observe();Expect("message");due=0;Expire();Expect("song");
            host.ToggleFocus();Observe();Expect("countdown+song");
            Expand("focus");Expect("focus");
            var focusLive=body;
            var navigation=tabBar??throw new Exception("Missing navigation");
            host.deadline-=TimeSpan.FromSeconds(3);Draw();
            if(focusLive!=body)throw new Exception("Timer rebuilt");
            Observe();host.PauseFocus();Observe();
            if (host.paused==null || !host.Focusing) throw new InvalidOperationException("Focus pause");
            var pausedAt=DateTimeOffset.Now.AddMilliseconds(1);
            Require(Keep(new("notice","Test","Pause","bell",Kit.White,Page.Home),pausedAt) && silentCount==0,"Paused focus allows notifications");
            ResetNotices();
            host.PauseFocus();
            if (host.paused!=null || !host.Focusing) throw new InvalidOperationException("Focus resume");
            Expand("media");Expect("media");
            D.Sources.Add(("a","A"));D.Sources.Add(("b","B"));Draw();
            var sources=AllButtons(body!).Single(b=>Equals(b.ToolTip,Tr("Medya kaynakları","Media sources")));
            sources.ContextMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
            Require(sources.ContextMenu.Items.OfType<MenuItem>().Any(i=>Equals(i.Header,"B")),"Island player source menu");
            D.Sources.Clear();Draw();
            D.Duration=48;D.Seekable=true;Draw();
            var mediaLive=body;D.Position+=1;Draw();
            if(mediaLive!=body)throw new Exception("Player rebuilt");
            var priorHeader=header;
            D.Title="Sonraki";D.Duration=60;D.Position=0;Draw();Expect("media");
            if(header==priorHeader || tabBar!=navigation ||
               !header!.Children.OfType<TextBlock>().Any(x=>x.Text==D.Title))throw new Exception("Track header");
            var stamp=DateTimeOffset.Now;
            if(!DeviceState.KeepSeek(true,true,4,false,stamp,stamp) ||
               !DeviceState.KeepSeek(true,true,3,true,stamp,stamp) ||
               DeviceState.KeepSeek(false,true,.2,false,stamp,stamp) ||
               DeviceState.KeepSeek(true,true,1,true,stamp.AddSeconds(1),stamp))
                throw new Exception("Deferred player position");
            int requested=0;
            var gap=new DeviceState{HasMedia=true,Title="Deneme",MediaChanged=()=>requested++};
            if(!gap.WaitingForPlayer() || requested!=1 || !gap.HasMedia || gap.Title!="Deneme")
                throw new Exception("Transient player disconnect");
            log.Add("Media · track swap, session gap, navigation, stale timestamp and seek acknowledgement OK");
            D.Duration=0;D.Seekable=false;D.Title="Deneme";Draw();
            Expand("quick");Expect("quick");
            if(tabBar!=navigation || tabMarker.X!=16 || lightHit?.IsHitTestVisible!=true)
                throw new Exception("Quick navigation or level input");
            var quick=body;D.Sound=62;Observe();
            if(body!=quick || pending!=null)throw new Exception("Quick controls rebuilt or stale level queued");
            log.Add("Motion · retained timer, player, quick controls and level widgets OK");
            Notify(new("battery","Pil","%10","low",Coral,Page.Power,Priority:4));
            Minimize();Expect("message");due=0;Expire();Expect("countdown+song");
            host.ToggleFocus();Observe();Expect("song");
            D.Playing=D.HasMedia=false;Observe();Expect("message");
            due=0;Expire();Expect("rest");
            host.ToggleFocus();Observe();
            for(int i=0;i<10;i++)ReceiveAlert(new("notice","Test",i.ToString(),"bell",Kit.White,Page.Home));
            if (silentCount!=10 || history.Count!=8 || history[0].Text!="9")throw new Exception("Focus notice buffer");
            Expect("countdown");host.ToggleFocus();Observe();Expect("message");
            Expand("alerts");Expect("alerts");ResetNotices();
            if (history.Count!=0)throw new Exception("History clear");
            var removed=new List<uint>();
            void Remove(uint id) { removed.Add(id); if(id==7)throw new InvalidOperationException("Already gone"); }
            for(uint id=1;id<=10;id++)Remember(new("notice","Test","Same","bell",Kit.White,Page.Home,NotificationId:id));
            Forget(history[0],Remove);
            Require(removed.Count==0,"Windows clearing is off by default");
            host.clearWindows=true;
            Forget(history[1],Remove);
            Require(removed.SequenceEqual([8u]),"Dismiss one exact Windows id");
            Forget(null,Remove);
            Require(removed.SequenceEqual([8u,9u,7u,6u,5u,4u,3u]),"Clear only listed ids, including after a missing entry");
            host.clearWindows=false;
            // Private text that was cleared must not return from the queue.
            Expand("alerts");ReceiveAlert(new("notice","Test","gizli","bell",Kit.White,Page.Home,Priority:2));
            if (pending==null)throw new Exception("Alert not queued");
            Forget(history[0]);
            if (pending!=null || history.Count!=0)throw new Exception("Dismissed alert queued");
            ReceiveAlert(new("notice","Test","gizli","bell",Kit.White,Page.Home,Priority:2));Forget(null);
            if (pending!=null || history.Count!=0)throw new Exception("Cleared alert queued");
            pending=new("timer","Test","","done",Kit.White,Page.Focus,Priority:4);Forget(null);
            if (pending!=null)throw new Exception("Cleared timer queued");
            ReceiveAlert(new("notice","Test","gizli","bell",Kit.White,Page.Home,Priority:2));pending=new("summary","Test","","bell",Kit.White,Page.Home);Forget(history[0]);
            if (pending!=null)throw new Exception("Summary of a dismissed alert queued");
            Minimize();due=0;Expire();Expect("rest");
            // Read after focus and fullscreen, but it arrived during focus.
            var before=DateTimeOffset.Now;
            host.ToggleFocus();Observe();var inside=DateTimeOffset.Now;host.ToggleFocus();hidden=true;Observe();
            ReceiveAlert(new("notice","Test","1","bell",Kit.White,Page.Home),inside);
            if (silentCount!=1)throw new Exception("Late focus alert shown");
            if (!Keep(new("notice","Test","2","bell",Kit.White,Page.Home),before.AddMinutes(-1)))throw new Exception("Earlier alert hidden");
            Notify(new("usage","Claude","%10","gauge",Coral,Page.Usage,Priority:2),5000);
            if (pending?.Kind!="usage" || history[0].Kind!="usage" || silentCount!=1)throw new Exception("Limit warning lost in fullscreen");
            hidden=false;Expire();Expect("message");due=0;Expire();Observe();Expect("message");due=0;Expire();
            if (silentCount!=0)throw new Exception("Quiet summary");
            host.island=this;
            host.ShowPage(Page.Focus,false);
            host.ToggleFocus();
            for(int i=0;i<3;i++)ReceiveAlert(new("notice","Test","Held","bell",Kit.White,Page.Home));
            host.deadline=FocusNow-TimeSpan.FromSeconds(1);
            host.Tick();
            Require(notice?.Kind=="timer" && !host.Focusing,"Elapsed focus completion");
            due=0;Expire();
            Require(notice?.Kind=="summary" && notice.Text.Contains('3'),"Focus summary after completion");
            due=0;Expire();
            host.ShowPage(Page.Rail,false);
            host.island=null;
            Require(!host.IslandActive && host.BrightnessInterval==10_000,"No stale island after close");
            host.fullscreenHidden=true;
            host.microphoneAt=1000;
            Require(!host.MicrophoneDue(10999,false,true) && host.MicrophoneDue(11000,false,true) && !host.MicrophoneDue(11000,false,false),"Fullscreen holding interval");
            D.MicrophoneMuted=false;
            host.microphoneWarningPending=true;
            host.island=this;
            host.Tick();
            Require(!host.ShowActivated && !host.microphoneWarningPending && notice?.Text==Tr("Bazı mikrofonlar hâlâ açık","Some microphones are still on"),"Passive return and microphone warning");
            due=0;Expire();host.island=null;
            // The muted microphone stays visible while alerts wait.
            D.MicrophoneMuted=true;Observe();due=0;Expire();Expect("rest");
            if (history.Count==0 || !body!.Children.OfType<System.Windows.Controls.Button>().Any(b=>Equals(b.ToolTip,Tr("Mikrofonu aç","Unmute microphone"))))throw new Exception("Muted microphone hidden by alerts");
            void CheckMic(string mode)
            {
                Draw();Expect(mode);
                var mic=AllButtons(body!).Single(b=>Equals(b.ToolTip,Tr("Mikrofonu aç","Unmute microphone")));
                Require(mic.Content is System.Windows.Shapes.Path glyph && glyph.Data==Kit.Glyph("micoff") && glyph.Fill==Kit.Ink(Coral),"Compact microphone");
            }
            D.HasMedia=true;CheckMic("song");
            host.ToggleFocus();CheckMic("countdown");
            D.Playing=true;CheckMic("countdown+song");
            D.HasMedia=D.Playing=false;host.ToggleFocus();
            D.MicrophoneMuted=lastMicrophone=null;ResetNotices();Observe();Expect("rest");
            Require(IsHeadphones(4,1,[]) && IsHeadphones(4,6,["Audio.Headphone"]) && IsHeadphones(null,null,["Communication.Headset.Bluetooth"]) &&
                !IsHeadphones(4,5,["Audio.Speaker"]) && !IsHeadphones(5,1,["Input.Keyboard"]) && !IsHeadphones(null,null,[]),"Headphone types");
            long started=startup;startup=Environment.TickCount64-7000;
            BluetoothArrived("le","","{a}",false);Expect("message");
            BluetoothArrived("classic","Kulaklığım","{a}",true);Expect("device");
            Require(notice is {Title:"Kulaklığım",Target:Page.BluetoothList} && body!.Children.OfType<HeadphoneArt>().Single() is {Opacity:1,Spread:0},"Headphone card");
            var device=body;AddCharge(notice!,80);
            Require(body==device && body!.Children.OfType<TextBlock>().Any(t=>t.Text==Tr("Kulaklık bağlandı · Pil %80","Headphones connected · Battery 80%")),"Battery joins the same card");
            host.outputMoved=Environment.TickCount64;D.Sound-=7;Observe();Require(notice!.Icon==Headset && pending==null,"Level of the new output");
            host.outputMoved=-60_000;D.Sound+=7;Observe();Require(notice!.Kind=="sound","Volume during the headphone card");
            due=0;Expire();BluetoothLeft("le");Require(notice==null,"Still connected");
            BluetoothLeft("classic");Expect("device");
            Require(linked.Count==0 && body!.Children.OfType<HeadphoneArt>().Single().Opacity<.5,"Headphones left");
            due=0;Expire();BluetoothArrived("mouse","Mouse","{b}",false);Expect("message");BluetoothLeft("mouse");due=0;Expire();
            startup=started;BluetoothArrived("early","Kulaklığım","{c}",true);Require(notice==null || Environment.TickCount64-startup>6000,"Connected before the start");
            linked.Clear();due=0;Expire();pending=null;
            bool calm=Fx.Reduce;
            try
            {
                var art=new HeadphoneArt();
                Fx.Reduce=true;art.Arrive();Require(!art.HasAnimatedProperties,"Headphones with reduced motion");
                Fx.Reduce=false;art.Arrive();Require(art.HasAnimatedProperties==Fx.Enabled && HeadphoneArt.Settled<=800,"Headphone movement");
            }
            finally { Fx.Reduce=calm; }
            log.Add("Island · headphone card, battery, second connection and reduced motion OK");
            log.Add("Island · cleared alerts, late focus alerts, limit warnings and muted microphone OK");
            log.Add("Island · quiet focus, bounded notification history and clearing OK");
            Expand("shelf");Expect("shelf");
            host.island=this;
            var card=body;
            host.Message(Tr("Kopyalandı","Copied"));
            Require(feedback?.Text==Tr("Kopyalandı","Copied") && root.Children.Contains(feedback) && card==body && pending==null,"Immediate expanded feedback");
            ClearFeedback();host.island=null;
            string folder=System.IO.Directory.CreateTempSubdirectory("Isoletta-check").FullName;
            try
            {
                var files=Enumerable.Range(0,Shelf.Limit+2).Select(i=>System.IO.Path.Combine(folder,$"{i} uzun bir dosya adı.txt")).ToArray();
                foreach(var file in files)File.WriteAllText(file,"");
                var kept=host.shelf;
                if(await kept.Add(["relative.txt",System.IO.Path.Combine(folder,"missing.txt"),..files])!=2 || kept.Count!=Shelf.Limit || !kept.Items.SequenceEqual(files.Take(Shelf.Limit).Reverse()))throw new Exception("Shelf limit");
                if(await kept.Add([files[0].ToUpperInvariant()])!=0 || kept.Count!=Shelf.Limit || !kept.Items[0].Equals(files[0],StringComparison.OrdinalIgnoreCase))throw new Exception("Shelf duplicate");
                Draw();Expect("shelf");
                Minimize();due=0;Expire();Expect("rest");
                File.Delete(files[3]);kept.Prune();
                if(kept.Count!=Shelf.Limit-1 || !File.Exists(files[4]))throw new Exception("Shelf prune");
                kept.Clear();
                var probe=Shelf.Probe;
                try
                {
                    int probes=0;
                    bool onUi=false;
                    Shelf.Probe=_=>{onUi|=Dispatcher.CheckAccess();Interlocked.Increment(ref probes);Thread.Sleep(5);return true;};
                    int left=await kept.Add(Enumerable.Range(0,2000).Select(i=>System.IO.Path.Combine(folder,i.ToString())).ToArray());
                    Require(!onUi && probes==Shelf.Limit && left==2000-Shelf.Limit,"Bounded shelf probes off dispatcher");
                }
                finally { Shelf.Probe=probe;kept.Clear(); }
                // The same events that Explorer raises, without moving the real pointer.
                DragDropEffects Drag(RoutedEvent kind,IDataObject data)
                {
                    var e=(DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs),System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance,null,
                        [data,DragDropKeyStates.LeftMouseButton,DragDropEffects.Copy|DragDropEffects.Move,root,new Point(40,10)],null)!;
                    e.RoutedEvent=kind;root.RaiseEvent(e);return e.Effects;
                }
                var dragged=new DataObject(DataFormats.FileDrop,new[]{files[4],files[5]});
                if(Drag(DragDrop.DragEnterEvent,new DataObject("text"))!=DragDropEffects.None || expanded)throw new Exception("Shelf takes only files");
                if(Drag(DragDrop.DragEnterEvent,dragged)!=DragDropEffects.Copy)throw new Exception("Shelf drag");
                Expect("shelf");
                var effect=Drag(DragDrop.DropEvent,dragged);
                await drop;
                if(effect!=DragDropEffects.Copy || kept.Count!=2 || !File.Exists(files[4]))throw new Exception("Shelf drop");
                Minimize();due=0;Expire();kept.Clear();Draw();Expect("rest");
            }
            finally { System.IO.Directory.Delete(folder,true); }
            D.MicrophoneMuted=false;Observe();Expect("rest");
            D.MicrophoneMuted=true;Observe();Expect("message");due=0;Expire();Expect("rest");
            D.MicrophoneMuted=null;Observe();Expect("rest");
            host.island=this;host.KeepAwake(true);Expect("message");due=0;Expire();Expect("rest");
            var battery=D.Battery;D.Battery=(20,false,false);host.CheckAwake();
            host.island=null;
            if(host.awake)throw new Exception("Keep awake on low battery");
            D.Battery=battery;due=0;Expire();ResetNotices();
            log.Add("Island · shelf limit, duplicates and missing files, microphone and keep awake OK");
            log.Add("Island · compact, media, focus, pause, controls, event priority, deferred alerts and return OK");
        }

        RenderTargetBitmap Snapshot()
        {
            root.Measure(new Size(MaxW,MaxH));
            root.Arrange(new Rect(0,0,MaxW,MaxH));
            root.UpdateLayout();
            var picture=new RenderTargetBitmap(MaxW*2,MaxH*2,192,192,PixelFormats.Pbgra32);
            picture.Render(root);
            return picture;
        }

        public void ExportShots(string folder)
        {
            void Shot(string name)=>Save(System.IO.Path.Combine(folder,name+".png"),Snapshot());
            D.Duration=245;D.Position=93;D.WifiOn=true;
            Expand("media");Shot("ada-media");
            host.deadline=FocusNow+TimeSpan.FromSeconds(792);
            Expand("focus");Shot("ada-focus");
            Minimize();
            Notify(new("sound",Tr("Ses","Volume"),"","\uE767",Mint,Page.Volume,62));Shot("ada-level");
            Notify(new("notice",Tr("Takvim","Calendar"),Tr("Tasarım toplantısı · 14.45","Design review · 14:45"),"calendar",Kit.White,Page.Home));Shot("ada-alert");
            host.deadline=null;
            Expand("quick");Shot("ada-quick");
            Expand("shelf");Shot("ada-shelf-empty");
            string at=@"C:\Isoletta\";
            host.shelf.Sample(at+Tr("Sunum.pptx","Slides.pptx"),at+Tr("Bütçe.xlsx","Budget.xlsx"),at+Tr("Kapak.png","Cover.png"),at+Tr("Sözleşme.pdf","Contract.pdf"),at+Tr("Kayıt.mp3","Recording.mp3"),at+Tr("Notlar.txt","Notes.txt"),at+Tr("Arşiv.zip","Archive.zip"));
            Draw();Shot("ada-shelf");
            host.shelf.Clear();
        }

        public void Export()
        {
            D.Duration=245;D.Position=93;D.WifiOn=true;
            var visual=new DrawingVisual();
            using (var g=visual.RenderOpen())
            {
                g.DrawImage(Wallpaper(1736,1180,0),new Rect(0,0,868,590));
                void Place(int x,int y)
                {
                    g.DrawImage(Snapshot(),new Rect(x,y,MaxW,MaxH));
                }
                Minimize();Place(22,48);
                host.deadline=FocusNow+TimeSpan.FromSeconds(792);
                Draw();Place(446,48);
                Expand("media");Place(22,128);
                Expand("focus");Place(446,146);
                Minimize();
                Notify(new("sound",Tr("Ses","Volume"),"","\uE767",Mint,Page.Volume,62));Place(22,384);
                Notify(new("light",Tr("Parlaklık","Brightness"),"",Sun,Amber,Page.Light,78));Place(446,384);
                Notify(new("bt",Tr("Kulaklık","Headphones"),Tr("Kulaklık bağlandı · Pil %80","Headphones connected · Battery 80%"),Headset,Kit.White,Page.BluetoothList,Priority:3));Place(22,480);
                Notify(new("notice",Tr("Takvim","Calendar"),Tr("Tasarım toplantısı · 14.45","Design review · 14:45"),"calendar",Kit.White,Page.Home));Place(446,480);
                host.deadline=null;
            }
            var photo=new RenderTargetBitmap(1736,1180,192,192,PixelFormats.Pbgra32);
            photo.Render(visual);
            using var output=File.Create("Isoletta-Ada.png");
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(photo));
            png.Save(output);
        }
    }
}
