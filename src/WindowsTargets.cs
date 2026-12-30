using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace Daybreak.Voice;

internal static partial class WindowsTargets
{
    private static readonly HashSet<string> Exclude=new(StringComparer.OrdinalIgnoreCase)
    {
        "consent","LogonUI","CredentialUIBroker","LockApp","WindowsTerminal","OpenConsole","conhost",
        "cmd","powershell","pwsh","regedit","Taskmgr","mmc","WindowsSecurity","SecurityHealthSystray",
        "WindowsPowerShell","powershell_ise","wt","wsl","CredentialManager","mstsc","msrdc","WindowsApp",
        "Daybreak.VoiceAssist","Daybreak.Mcp","ChatGPT","Codex","KeePass","KeePassXC","1Password","Bitwarden"
    };

    internal static SharedWindow[] Windows()
    {
        List<SharedWindow> list=[];
        EnumWindows((h,_)=>{
            if(Describe(h) is {} item)list.Add(item);
            return list.Count<80;
        },0);
        return list.OrderBy(w=>w.App).ThenBy(w=>w.Caption).ToArray();
    }

    internal static SharedWindow? Describe(nint hwnd)
    {
        try
        {
            if(hwnd==0 || !IsWindowVisible(hwnd) || GetWindowThreadProcessId(hwnd,out var id)==0 ||
                id==Environment.ProcessId || id==0 || GetWindow(hwnd,4)!=0 ||
                DwmGetWindowAttribute(hwnd,14,out int cloaked,sizeof(int))!=0 || cloaked!=0)return null;
            using var p=Process.GetProcessById(id);
            using var me=Process.GetCurrentProcess();
            if (p.SessionId!=me.SessionId || Exclude.Contains(p.ProcessName))return null;
            var text=new StringBuilder(512);
            if(GetWindowTextW(hwnd,text,text.Capacity)<1)return null;
            string title=text.ToString().Trim();
            if(title=="Program Manager" || !Commands.Plain(title,240) || !Commands.Plain(p.ProcessName,100))return null;
            return new(hwnd,id,p.StartTime.ToFileTimeUtc(),p.ProcessName,title);
        }
        catch(Exception e) when(e is not OutOfMemoryException){return null;}
    }

    internal static bool Same(SharedWindow window) =>
        new WindowsDesktop().Unlocked && Describe(window.Handle)==window;

    internal static Target[] Scan(SharedWindow window)
    {
        if (!Same(window) || IsIconic(window.Handle))return [];
        try
        {
            var controls=Enumerate(window).Select(t=>t.Target).Take(24).ToArray();
            return Same(window)?controls:[];
        }
        catch(Exception e) when(e is not OutOfMemoryException){return [];}
    }

    private static IEnumerable<(Target Target,AutomationElement Element)> Enumerate(SharedWindow w)
    {
        var root=AutomationElement.FromHandle(w.Handle);
        var timer=Stopwatch.StartNew();
        var walker=TreeWalker.ControlViewWalker;
        int visited=0;
        var stack=new Stack<(AutomationElement Node,int Depth)>();
        var first=walker.GetFirstChild(root);
        if(first!=null)stack.Push((first,1));
        while(stack.Count>0 && visited++<600 && timer.ElapsedMilliseconds<2200)
        {
            var (node,depth)=stack.Pop();
            var next=walker.GetNextSibling(node);
            if(next!=null)stack.Push((next,depth));
            var info=node.Current;
            if (info.IsPassword || !info.IsEnabled || info.IsOffscreen || info.ProcessId!=w.Process)continue;
            var box=info.BoundingRectangle;
            bool edit=info.ControlType==ControlType.Edit;
            if (!box.IsEmpty && box.Width>0 && box.Height>0 &&
               (edit || info.ControlType==ControlType.Button || info.ControlType==ControlType.Hyperlink))
            {
                var label=info.Name?.Trim()??"";
                if (label.Length==0 && edit)label="Text field";
                if (Commands.Plain(label,96) &&
                    node.TryGetCurrentPattern(edit?ValuePattern.Pattern:InvokePattern.Pattern,out var pattern) &&
                    (!edit || !((ValuePattern)pattern).Current.IsReadOnly))
                {
                    var runtime=node.GetRuntimeId();
                    if(runtime!=null && runtime.Length>0)
                        yield return (new Target(string.Join(".",runtime),label,edit),node);
                }
            }
            if (!edit && depth<18 && walker.GetFirstChild(node) is {} child)stack.Push((child,depth+1));
        }
    }

    internal static Reply Apply(Proposal proposal,CancellationToken stop)
    {
        const string changed="The shared control changed or permission expired. Refresh controls and try again.";
        try
        {
            var w=proposal.Window;
            if (!Same(w) || IsIconic(w.Handle) || stop.IsCancellationRequested)return Reply.Fail(changed);
            var found=Enumerate(w).Take(24).FirstOrDefault(t=>t.Target==proposal.Target);
            if(found.Element==null || found.Element.Current.IsPassword)return Reply.Fail(changed);
            var item=found.Element;
            bool Ready()=>!stop.IsCancellationRequested && Environment.TickCount64<proposal.Until &&
                Same(w) && !IsIconic(w.Handle) && !item.Current.IsOffscreen && item.Current.IsEnabled &&
                !item.Current.IsPassword && item.Current.ProcessId==w.Process &&
                string.Join(".",item.GetRuntimeId())==proposal.Target.Id &&
                ((proposal.Target.Entry && string.IsNullOrWhiteSpace(item.Current.Name)) ? "Text field" :
                    item.Current.Name?.Trim())==proposal.Target.Label &&
                !stop.IsCancellationRequested;
            if(proposal.Target.Entry)
            {
                if (!item.TryGetCurrentPattern(ValuePattern.Pattern,out var v) || v is not ValuePattern field ||
                    field.Current.IsReadOnly || !Commands.Plain(proposal.Text) || !Ready())return Reply.Fail(changed);
                if(!string.IsNullOrEmpty(field.Current.Value))return Reply.Fail("This field already contains text. Clear it yourself first.");
                if(!Ready())return Reply.Fail(changed);
                field.SetValue(proposal.Text);
                return Reply.Done("Set the empty field. No Enter or submit was sent.");
            }
            if (!item.TryGetCurrentPattern(InvokePattern.Pattern,out var i) || i is not InvokePattern button || !Ready())
                return Reply.Fail(changed);
            button.Invoke();
            return Reply.Done("Invoked the reviewed control. Check the result in the app.");
        }
        catch(Exception e) when(e is not OutOfMemoryException){return Reply.Fail("Windows could not confirm that action. Check the app before retrying.");}
    }

    private delegate bool Each(nint hwnd,nint state);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Each visit,nint state);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd,out int pid);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd,int command);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] private static extern int GetWindowTextW(nint hwnd,StringBuilder title,int length);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd,int key,out int value,int size);
}
