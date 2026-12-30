using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace Daybreak.Voice;

// Only one bounded gesture is submitted. There is no persistent key-down,
// clipboard, shell command or absolute desktop coordinate in the protocol.
internal static class WindowInput
{
    private const string Stale="The window, picture or focus changed. No input sent. Request a new snapshot.";
    private const string Busy="The target is obscured, a key is held or the app is unavailable. No input sent.";
    private static readonly int[] Held=[1,2,4,5,6,16,17,18,91,92];

    [StructLayout(LayoutKind.Sequential)]
    private struct Point {public int X,Y;}
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect {public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)]
    private struct Gui
    {
        public int Size,Flags;
        public nint Active,Focus,Capture,Menu,Move,Caret;
        public Rect CaretBox;
    }

    internal static ClientArea? Geometry(SharedWindow w)
    {
        var g=new Gui{Size=Marshal.SizeOf<Gui>()};
        var p=new Point();
        if(!GetGUIThreadInfo(0,ref g) || g.Active!=w.Handle || g.Capture!=0 || g.Menu!=0 || g.Move!=0 ||
            !IsWindowEnabled(w.Handle) || !GetClientRect(w.Handle,out var rect) || !ClientToScreen(w.Handle,ref p))return null;
        var dpi=GetDpiForWindow(w.Handle);
        return dpi==0?null:new(p.X,p.Y,rect.Right,rect.Bottom,dpi,g.Focus);
    }

    internal static (string? Id,AutomationElement? Item) Focused(SharedWindow w)
    {
        try
        {
            var item=AutomationElement.FocusedElement;
            if(item==null || item.Current.ProcessId!=w.Process || !item.Current.IsEnabled || item.Current.IsOffscreen ||
                item.Current.IsPassword || !item.Current.HasKeyboardFocus)return (null,null);
            var id=item.GetRuntimeId();
            return id is {Length:>0} ? (string.Join(".",id),item) : (null,null);
        }
        catch(Exception ex) when(ex is not OutOfMemoryException){return (null,null);}
    }

    internal static Reply Dispatch(SharedWindow window,Surface image,Gesture gesture,long deadline)
    {
        // Re-render locally and compare the original, full-resolution pixels.
        // The second image never leaves this process.
        if(Environment.TickCount64>=deadline || WindowImage.Capture(window,deadline,true).Surface!=image)
            return Reply.Fail(Stale);
        nint old=SetThreadDpiAwarenessContext(-4);
        if(old==0)return Reply.Fail(Busy);
        try
        {
            bool Ready()=>Environment.TickCount64<deadline && WindowsTargets.Same(window) &&
                Geometry(window)==image.Area && Held.All(k=>GetAsyncKeyState(k)>=0);
            if(!Ready())return Reply.Fail(Busy);
            List<Event> batch=[];
            if(gesture.From is {} start)
            {
                if(!Pointer(window,image,gesture,start,batch))return Reply.Fail(Busy);
            }
            else
            {
                var focus=Focused(window);
                if(image.FocusId==null || image.FocusId!=focus.Id || focus.Item==null ||
                    image.Area.Focus==0 || !Owns(window,image.Area.Focus))return Reply.Fail(Stale);
                if(gesture.Action=="write")
                {
                    if(focus.Item.Current.ControlType!=ControlType.Edit ||
                        !focus.Item.TryGetCurrentPattern(ValuePattern.Pattern,out var pattern) ||
                        pattern is not ValuePattern field || field.Current.IsReadOnly || !string.IsNullOrEmpty(field.Current.Value) ||
                        focus.Item.Current.IsPassword || Focused(window).Id!=image.FocusId || !Ready())
                        return Reply.Fail("Select a focused, empty, accessible non-password field first.");
                    field.SetValue(gesture.Text!);
                    return Reply.Done("Filled the focused field without pressing Enter.");
                }
                if(!Keys(gesture.Action,batch))return Reply.Fail("Unsupported key.");
                if(Focused(window).Id!=image.FocusId)return Reply.Fail(Stale);
            }
            if(!Ready() || batch.Count==0)return Reply.Fail(Busy);
            var events=batch.ToArray();
            uint sent=SendInput((uint)events.Length,events,Marshal.SizeOf<Event>());
            if(sent==events.Length)return Reply.Done("Windows accepted one input request. Check the app before continuing.");
            // Only release buttons or modifiers that this partial batch pressed.
            if(sent>0)
            {
                var releases=events.Take((int)sent).Reverse().Where(e=>e.Down)
                    .Select(e=>e.Release()).ToArray();
                if(releases.Length>0)SendInput((uint)releases.Length,releases,Marshal.SizeOf<Event>());
            }
            return Reply.Fail("Windows did not accept the full request. Check the PC before retrying.");
        }
        finally {SetThreadDpiAwarenessContext(old);}
    }

    private static bool Owns(SharedWindow w,nint h)=>h!=0 && GetAncestor(h,2)==w.Handle &&
        GetWindowThreadProcessId(h,out int pid)!=0 && pid==w.Process && IsWindowEnabled(h);

    internal static int Normalise(int value,int origin,int span)
    {
        long relative=(long)value-origin;
        if(span is <=0 or >65536 || relative<0 || relative>=span)return -1;
        return (int)((relative*65536+32768)/span);
    }

    private static bool Pointer(SharedWindow w,Surface image,Gesture action,Pixel start,List<Event> events)
    {
        int left=GetSystemMetrics(76),top=GetSystemMetrics(77),width=GetSystemMetrics(78),height=GetSystemMetrics(79);
        bool At(Pixel pt,bool emit=true)
        {
            int x=Normalise(pt.X,left,width),y=Normalise(pt.Y,top,height);
            if(x<0 || y<0 || !Owns(w,WindowFromPoint(new Point{X=pt.X,Y=pt.Y})))return false;
            // Absolute move in the complete virtual desktop, including negative origins.
            if(emit)events.Add(new Event{X=x,Y=y,MouseFlags=0xc001|0x2000});
            return true;
        }
        Pixel from=image.Map(start);
        if(!At(from))return false;
        void Mouse(uint flags,int delta=0)=>events.Add(new Event{MouseFlags=flags,Delta=delta});
        switch(action.Action)
        {
            case "move":break;
            case "click":Mouse(2);Mouse(4);break;
            case "double_click":Mouse(2);Mouse(4);Mouse(2);Mouse(4);break;
            case "right_click":Mouse(8);Mouse(16);break;
            case "scroll_up":Mouse(0x800,120);break;
            case "scroll_down":Mouse(0x800,-120);break;
            case "drag" when action.To is {} end:
                Pixel to=image.Map(end);
                int steps=Math.Max(Math.Abs(to.X-from.X),Math.Abs(to.Y-from.Y));
                if(steps<1)return false;
                Mouse(2);
                for(int i=1;i<=steps;i++)
                {
                    var p=new Pixel(from.X+(to.X-from.X)*i/steps,from.Y+(to.Y-from.Y)*i/steps);
                    if(!At(p,i==steps || i%Math.Max(1,steps/32)==0))return false;
                }
                Mouse(4);
                break;
            default:return false;
        }
        return true;
    }

    private static bool Keys(string action,List<Event> events)
    {
        int key=action switch{
            "Tab" or "Shift+Tab"=>9,"Enter"=>13,"Escape"=>27,"Space"=>32,"Backspace"=>8,
            "Left"=>37,"Right"=>39,"Up"=>38,"Down"=>40,"Home"=>36,"End"=>35,"PageUp"=>33,"PageDown"=>34,
            "Ctrl+F"=>70,"Ctrl+A"=>65,"Ctrl+Plus"=>107,"Ctrl+Minus"=>109,"Ctrl+0"=>48,_=>0};
        if(key==0)return false;
        int modifier=action.StartsWith("Ctrl+",StringComparison.Ordinal)?17:action=="Shift+Tab"?16:0;
        void Key(int vk,bool up=false)=>events.Add(new Event{Kind=1,VirtualKey=(ushort)vk,
            KeyFlags=(up?2u:0u)|(vk is >=33 and <=40?1u:0u)});
        if(modifier!=0)Key(modifier);
        Key(key);Key(key,true);
        if(modifier!=0)Key(modifier,true);
        return true;
    }

    // INPUT union layout for the Windows x64 build.
    [StructLayout(LayoutKind.Explicit,Size=40)]
    private struct Event
    {
        [FieldOffset(0)] public uint Kind;
        [FieldOffset(8)] public int X;
        [FieldOffset(12)] public int Y;
        [FieldOffset(16)] public int Delta;
        [FieldOffset(20)] public uint MouseFlags;
        [FieldOffset(8)] public ushort VirtualKey;
        [FieldOffset(12)] public uint KeyFlags;
        public readonly bool Down=>Kind==1?(KeyFlags&2)==0:MouseFlags is 2 or 8;
        public Event Release(){if(Kind==1)KeyFlags|=2;else MouseFlags*=2;return this;}
    }
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint id,ref Gui info);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd,out Rect bounds);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint hwnd,ref Point p);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point p);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint h,uint flag);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint h,out int pid);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(nint h);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count,Event[] inputs,int size);
}
