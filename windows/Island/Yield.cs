using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using static Isoletta.Kit;

namespace Isoletta;

internal sealed partial class Sidebar
{
    bool yieldToWindows=true;

    // Browser tabs, title bars and toolbars live where Ada stands. While a window is there, resting Ada shrinks to a thin
    // line at the very top and lets clicks through. A pause at the edge, a dragged file, a message or the shortcut brings it back.
    sealed partial class IslandWindow
    {
        const int LineW=56,LineH=4,Pause=450;
        bool covering,revealed,lined;
        long? held;

        bool Tucked => host.yieldToWindows && covering && !revealed;

        void Look()
        {
            bool now=!host.preview && host.yieldToWindows && WindowBelow();
            if(now==covering)return;
            covering=now;
            if(!covering){revealed=false;held=null;}
        }

        void Line()
        {
            var c=Frame(LineW,LineH,"line");
            c.At(Pill(LineW,LineH,D.MicrophoneMuted==true?Coral:host.Focusing?Mint:history.Count>0 || host.shelf.Count>0?Azure:"#8A8A92",LineH/2d),0,0);
        }

        // Called after every drawing: the line sits on the edge, everything else keeps its usual gap.
        void Settle(bool line)
        {
            if(host.preview)return;
            var handle=new WindowInteropHelper(this).Handle;
            if(handle==0)return;
            int style=GetWindowLong(handle,-20),wanted=line && host.hoverEnabled?style|0x20:style & ~0x20;
            if(style!=wanted)SetWindowLong(handle,-20,wanted);
            if(line==lined)return;
            lined=line;
            Reposition();
        }

        // Returns true while the line handles the pointer.
        bool ApproachLine(Point p,bool free,long now)
        {
            if(!lined)
            {
                if(revealed && !expanded && free && !capsule.Rect.Contains(p)){revealed=false;Draw();}
                return false;
            }
            bool near=Math.Abs(p.X-MaxW/2d)<=LineW/2d+16 && p.Y>=-6 && p.Y<=LineH;
            if(!near || free)held=null;
            else if(now-(held??=now)>=Pause)
            {
                // Something is being dragged to Ada, so it opens to take it.
                held=null;revealed=true;Draw();
                return true;
            }
            // A click at the edge belongs to the window below. Ada stays away until the pointer leaves.
            if(compactDwell.Ready(near,free,now,Pause))Expand("");
            return true;
        }

        bool WindowBelow()
        {
            if(Screens.Current is not { } screen)return false;
            return FirstWindow(Screens.Top(screen,120,38))!=0;
        }

        static IntPtr FirstWindow(Int32Rect spot,IntPtr monitor=default,Func<IntPtr,Bounds,bool>? skip=null)
        {
            for(var h=GetTopWindow(0);h!=0;h=GetNextWindow(h,2))
            {
                if(!IsWindowVisible(h) || IsIconic(h))continue;
                // Overlays that cannot be clicked, tool windows and hidden store apps do not count.
                if((GetWindowLong(h,-20) & (0x20|0x80|0x08000000))!=0)continue;
                // The plain rectangle of a maximized window reaches 8 pixels into the next screen.
                if(DwmGetFrame(h,9,out var r,16)!=0 && !GetWindowRect(h,out r))continue;
                if(r.X>=spot.X+spot.Width || r.R<=spot.X || r.Y>=spot.Y+spot.Height || r.B<=spot.Y)continue;
                if(monitor!=0 && MonitorFromWindow(h,2)!=monitor)continue;
                if(DwmGetWindowAttribute(h,14,out int cloaked,4)==0 && cloaked!=0)continue;
                GetWindowThreadProcessId(h,out uint pid);
                if(pid==Environment.ProcessId)continue;
                var name=new System.Text.StringBuilder(64);
                GetClassName(h,name,64);
                string kind=name.ToString();
                if(kind is "Progman" or "WorkerW")return 0;
                if(kind is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow")continue;
                if(skip?.Invoke(h,r)==true)continue;
                return h;
            }
            return 0;
        }

        [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr parent);
        [DllImport("user32.dll",EntryPoint="GetWindow")] static extern IntPtr GetNextWindow(IntPtr hwnd,uint direction);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd,int index,int value);
        [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int DwmGetFrame(IntPtr hwnd,int attribute,out Bounds value,int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);
    }
}
