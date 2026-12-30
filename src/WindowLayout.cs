using System.Runtime.InteropServices;

namespace Daybreak.Voice;

internal readonly record struct Area(int X,int Y,int Width,int Height);
internal static partial class WindowsTargets
{
    internal static Area Arrange(Area work,bool right)
    {
        int split=work.Width/2;
        return new(work.X+(right?split:0),work.Y,right?work.Width-split:split,work.Height);
    }

    internal static Reply Move(SharedWindow target,string action)
    {
        if(!Same(target))return Reply.Fail("The selected window changed.");
        nint hwnd=target.Handle;
        if(action=="focus")
        {
            if(IsIconic(hwnd))ShowWindowAsync(hwnd,9);
            return SetForegroundWindow(hwnd) ? Reply.Done("Requested focus for "+target.App+".") :
                Reply.Fail("Windows did not grant focus. Select the app on the PC.");
        }
        int state=action switch {"maximise"=>3,"minimise"=>6,"restore"=>9,_=>0};
        if(state!=0)return ShowWindowAsync(hwnd,state) ? Reply.Done("Requested "+action+" for "+target.App+".") :
            Reply.Fail("Windows did not accept the window change.");
        if(action is not ("left" or "right" or "next"))return Reply.Fail("Unknown window action.");
        var current=MonitorFromWindow(hwnd,2);
        var displays=new List<(nint Id,Monitor Info)>();
        EnumDisplayMonitors(0,0,(handle,_,_,_)=>
        {
            var monitor=new Monitor{Size=Marshal.SizeOf<Monitor>()};
            if(GetMonitorInfoW(handle,ref monitor))displays.Add((handle,monitor));
            return true;
        },0);
        displays.Sort((a,b)=>a.Info.Screen.X==b.Info.Screen.X ?
            a.Info.Screen.Y.CompareTo(b.Info.Screen.Y):a.Info.Screen.X.CompareTo(b.Info.Screen.X));
        int pos=displays.FindIndex(d=>d.Id==current);
        if(pos<0)return Reply.Fail("Display unavailable.");
        if(action=="next" && displays.Count==1)return Reply.Fail("Only one display is available.");
        var destination=displays[action=="next"?(pos+1)%displays.Count:pos].Info;
        var work=destination.Work.AsArea;
        var placement=new Placement{Size=Marshal.SizeOf<Placement>()};
        if(!GetWindowPlacement(hwnd,ref placement))return Reply.Fail("Windows could not read the layout.");
        var previous=placement.Bounds.AsArea;
        Area box=Arrange(work,action=="right");
        if(action=="next")
        {
            int width=Math.Min(previous.Width,work.Width),height=Math.Min(previous.Height,work.Height);
            box=new(work.X+(work.Width-width)/2,work.Y+(work.Height-height)/2,width,height);
        }
        if(box.Width<100 || box.Height<80 || !Same(target))return Reply.Fail("No usable area. Refresh windows.");
        // Top-level WINDOWPLACEMENT positions are relative to the work area.
        int x=box.X+destination.Screen.X-work.X,y=box.Y+destination.Screen.Y-work.Y;
        placement.Bounds=new Rect{x=x,y=y,right=x+box.Width,bottom=y+box.Height};
        placement.Show=1;
        placement.Flags=4;
        return SetWindowPlacement(hwnd,ref placement)?Reply.Done("Requested layout for "+target.App+"."):
            Reply.Fail("The application did not accept the layout.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int x,y,right,bottom;
        public readonly int X=>x;
        public readonly int Y=>y;
        public readonly Area AsArea=>new(x,y,right-x,bottom-y);
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Monitor {public int Size;public Rect Screen,Work;public int Flags;}
    [StructLayout(LayoutKind.Sequential)]
    private struct Placement {public int Size,Flags,Show,MinX,MinY,MaxX,MaxY;public Rect Bounds;}
    private delegate bool EachDisplay(nint display,nint dc,nint bounds,nint state);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint hwnd,int command);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc,nint area,EachDisplay callback,nint state);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfoW(nint display,ref Monitor monitor);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd,uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowPlacement(nint hwnd,ref Placement value);
    [DllImport("user32.dll")] private static extern bool SetWindowPlacement(nint hwnd,ref Placement value);
}
