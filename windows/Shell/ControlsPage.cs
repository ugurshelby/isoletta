using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using static Isoletta.Kit;
using Mode = Isoletta.Projection.Mode;

namespace Isoletta;

// The return path must survive window moves, page changes and a busy UI thread.
internal sealed class ProjectionTrial(Mode previous)
{
    readonly TaskCompletionSource<bool> choice = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public void Decide(bool keep) => choice.TrySetResult(keep);

    public async Task<bool> Confirm(Func<Mode,Task<bool>> restore,Func<TimeSpan,Task> delay)
    {
        var timeout = delay(TimeSpan.FromSeconds(15));
        var first = await Task.WhenAny(timeout,choice.Task).ConfigureAwait(false);
        if (first == choice.Task && await choice.Task.ConfigureAwait(false)) return true;
        return await restore(previous).ConfigureAwait(false);
    }
}

internal sealed partial class Sidebar
{
    bool privateMode, changingHotspot, projectionBusy, closeAfterProjection;
    ProjectionTrial? trial;

    [DllImport("user32.dll")]
    static extern bool SetWindowDisplayAffinity(IntPtr window,uint affinity);

    // Windows 10 and Server 2022 refuse this for see-through windows like these two.
    static bool PrivacySupported => OperatingSystem.IsWindowsVersionAtLeast(10,0,22000);
    static bool hidingFromCapture;

    // Menus and tips are windows of their own and would stay in the picture.
    internal static void CoverPopup(System.Windows.Media.Visual popup)
    {
        if (hidingFromCapture && PresentationSource.FromVisual(popup) is HwndSource source) SetWindowDisplayAffinity(source.Handle,0x11);
    }


    bool SetPrivacy(bool hide)
    {
        uint flag = hide ? 0x11u : 0;
        bool applied = SetWindowDisplayAffinity(windowHandle,flag);
        if (island != null)
        {
            var handle = new WindowInteropHelper(island).Handle;
            if (handle != 0) applied &= SetWindowDisplayAffinity(handle,flag);
        }
        // A tip or menu that is open right now follows too.
        foreach (PresentationSource source in PresentationSource.CurrentSources)
            if (source is HwndSource { IsDisposed:false } popup && popup.RootVisual is not Window)
                SetWindowDisplayAffinity(popup.Handle,flag);
        return applied;
    }

    bool ChangePrivacy(bool hide,bool startup=false)
    {
        if (preview || !PrivacySupported) return false;
        if (SetPrivacy(hide))
        {
            privateMode=hidingFromCapture=hide;
            if (!startup) SavePreferences();
            return true;
        }
        if (startup) { privateMode=hidingFromCapture=false; SavePreferences(); }
        SetPrivacy(privateMode);
        Message(Tr("Paylaşım ayarı değiştirilemedi","Could not change sharing setting"));
        return false;
    }

    void ApplyPrivacy()
    {
        if (privateMode) ChangePrivacy(true,startup:true);
    }

    async void ControlsPage()
    {
        Heading(Tr("Denetimler","Controls"));
        var list=ListArea(132,362);
        var owner=panel;
        void Add(FrameworkElement element,int gap=8)
        {
            element.HorizontalAlignment=HorizontalAlignment.Left;
            element.Margin=new Thickness(0,0,0,gap);
            list.Children.Add(element);
        }
        void Section(string title)=>Add(Label(title,14,Muted,true),6);
        if (trial is { } pending)
        {
            Add(Label(Tr("Görüntü kalsın mı?","Keep this picture?"),18,White,true));
            var hint=Label(Tr("15 saniye içinde onaylamazsan önceki görüntü geri gelir.",
                "The previous picture returns in 15 seconds unless you keep this one."),14,Muted);
            hint.Width=300;
            hint.TextWrapping=TextWrapping.Wrap;
            Add(hint);
            string keep=Tr("Koru","Keep"), back=Tr("Geri dön","Go back");
            var pair=Surface(300,44);
            pair.At(ActionButton(keep,Label(keep,15,"#111114",true),145,44,()=>pending.Decide(true),White),0,0);
            pair.At(ActionButton(back,Label(back,15,White,true),145,44,()=>pending.Decide(false),Tile),155,0);
            Add(pair);
            return;
        }

        Add(Label(Tr("Denetimler yükleniyor…","Loading controls…"),14,Muted));
        var brightness=OpenBrightness(true);
        var projection=preview ? Task.FromResult(true) : Projection.CanChange();
        var mode=preview ? Task.FromResult(Mode.Extend) : Projection.Current();
        var hotspot=preview ? Task.FromResult((State:Hotspot.Status.On,Name:Tr("Stüdyo","Studio"),Clients:2)) : Hotspot.State();
        await Task.WhenAll(projection,mode,hotspot);
        if (owner!=panel || closing) return;
        list.Children.Clear();
        if (await projection)
        {
            Section(Tr("Yansıtma","Projection"));
            var current=await mode;
            var grid=Surface(300,84);
            var choices=new[] {
                (Mode.PcOnly,Tr("Yalnız bu ekran","This screen only")),
                (Mode.Duplicate,Tr("Yinele","Duplicate")),
                (Mode.Extend,Tr("Genişlet","Extend")),
                (Mode.SecondOnly,Tr("Yalnız ikinci","Second only"))
            };
            for (int i=0;i<choices.Length;i++)
            {
                var (target,title)=choices[i];
                bool selected=current==target;
                grid.At(ActionButton(selected?title+Tr(" · Seçili"," · Selected"):title,
                    Label(title,14,selected?"#111114":White,true),146,38,
                    ()=>ChangeProjection(target,grid),selected?White:Tile),i%2*154,i/2*46);
            }
            grid.IsEnabled=!projectionBusy;
            Add(grid,12);
        }

        var state=await hotspot;
        if (state.State!=Hotspot.Status.Unavailable)
        {
            string title=Tr("Mobil etkin nokta","Mobile hotspot");
            var button=ActionButton(title,Surface(300,40),300,48,()=>{},Tile);
            void DrawHotspot()
            {
                bool on=state.State==Hotspot.Status.On;
                bool busy=changingHotspot || state.State==Hotspot.Status.Changing;
                string clients=Tr($"{state.Clients} cihaz",state.Clients==1?"1 device":$"{state.Clients} devices");
                string? detail=busy?Tr("Değiştiriliyor…","Changing…"):on?clients+" · "+state.Name:null;
                button.Content=SwitchFace("hotspot",title,on,300,detail);
                Describe(button,title+" · "+(detail??Tr("Kapalı","Off")));
                button.IsEnabled=!busy;
            }
            async Task RefreshHotspot()
            {
                do
                {
                    if(state.State==Hotspot.Status.Changing || changingHotspot) await Task.Delay(800);
                    if(owner!=panel || closing)return;
                    state=await Hotspot.State();
                    if(owner!=panel || closing)return;
                    if(state.State==Hotspot.Status.Unavailable){list.Children.Remove(button);return;}
                    DrawHotspot();
                } while (state.State==Hotspot.Status.Changing || changingHotspot);
            }
            button.Click+=async (_,_)=>{
                if(preview || changingHotspot)return;
                changingHotspot=true;
                DrawHotspot();
                // It may have changed in Windows since this page opened. Then the switch only catches up.
                if((await Hotspot.State()).State!=state.State)
                {
                    changingHotspot=false;
                    await RefreshHotspot();
                    return;
                }
                var result=await Hotspot.Set(state.State!=Hotspot.Status.On);
                changingHotspot=false;
                if(!result.Success)Message(result.Reason switch {
                    Hotspot.Reason.NoConnection=>Tr("İnternet bağlantısı yok","No internet connection"),
                    Hotspot.Reason.WifiOff=>Tr("Önce Wi-Fi’yi aç","Turn on Wi-Fi first"),
                    Hotspot.Reason.BlockedByPolicy=>Tr("İnternet paylaşımına izin yok","Internet sharing is blocked"),
                    _=>Tr("Etkin nokta değiştirilemedi","Could not change hotspot")
                });
                await RefreshHotspot();
            };
            DrawHotspot();
            Add(button);
            if(!preview && !button.IsEnabled)_=RefreshHotspot();
        }
        if (PrivacySupported)
        {
            string title=Tr("Ekran paylaşımında gizle","Hide from screen sharing");
            Button button=null!;
            void DrawPrivacy()
            {
                button.Content=SwitchFace("private",title,privateMode,300);
                Describe(button,title+" · "+(privateMode?Tr("Açık","On"):Tr("Kapalı","Off")));
            }
            button=ActionButton(title,Surface(300,40),300,46,()=>{
                if(!ChangePrivacy(!privateMode))return;
                changingOption="private";
                DrawPrivacy();
                changingOption=null;
            },Tile);
            DrawPrivacy();
            Add(button,12);
        }

        var searching=Label(Tr("Monitörler aranıyor…","Finding monitors…"),13,Muted);
        if(!brightness.IsCompleted)Add(searching,0);
        await brightness;
        if (owner!=panel || closing)return;
        list.Children.Remove(searching);
        List<ExternalLight.MonitorInfo> available=preview ? [new(1,"sample",Tr("Stüdyo 27","Studio 27"),68)] :
            monitors.Where(m=>m.Level>=0).ToList();
        if (available.Count>0)
        {
            Section(Tr("Monitör parlaklığı","Monitor brightness"));
            foreach (var monitor in available)Add(MonitorRow(monitor),0);
        }
        else if (device.Brightness<0)
        {
            var note=Label(Tr("Bağlı monitör uygulamadan ayarlanamıyor",
                "The connected monitor cannot be adjusted from apps"),12,Muted);
            note.Width=300;
            note.TextWrapping=TextWrapping.Wrap;
            Add(note);
        }
    }

    async void ChangeProjection(Mode target,Canvas grid)
    {
        if (preview || projectionBusy) return;
        projectionBusy=true;
        grid.IsEnabled=false;
        modalDepth++;
        bool failed=false;
        try
        {
            var previous=await Projection.Current();
            var layout=await Projection.Save();
            if (closeAfterProjection || !grid.IsLoaded || previous==target) return;
            if (previous==Mode.Unknown || !await Projection.Set(target)) { failed=true; return; }
            trial=new ProjectionTrial(previous);
            var result=trial.Confirm(mode=>Projection.Restore(layout,mode),Task.Delay);
            if(closeAfterProjection)trial.Decide(false);
            else
            {
                PositionPanel();
                if(!IsVisible)Show();
                ShowPage(Page.Controls,false);
            }
            failed=!await result;
        }
        finally
        {
            modalDepth--;
            projectionBusy=false;
            trial=null;
            if(closeAfterProjection) { closeAfterProjection=false; Close(); }
            else
            {
                if(page==Page.Controls)ShowPage(page,false);
                if(failed)Message(Tr("Yansıtma değiştirilemedi","Could not change projection"));
            }
        }
    }
}
