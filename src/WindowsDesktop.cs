// AppsFolder enumeration and PIDL activation adapted from Harten Daybreak (MIT).
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Daybreak.Voice;

internal sealed class WindowsDesktop : IDesktop
{
    public AppChoice[] Catalogue()=>Apps().GetAwaiter().GetResult();
    public SharedWindow[] Windows()=>WindowsTargets.Windows();
    public bool Same(SharedWindow w)=>WindowsTargets.Same(w);
    public SharedWindow? Foreground()=>WindowsTargets.Describe(GetForegroundWindow());
    public Reply Capture(SharedWindow target,long deadline,bool bindInput)=>WindowImage.Capture(target,deadline,bindInput);
    public Reply Input(SharedWindow target,Surface image,Gesture action,long deadline)=>WindowInput.Dispatch(target,image,action,deadline);
    public Reply Move(SharedWindow w,string action)=>WindowsTargets.Move(w,action);
    public Target[] Scan(SharedWindow w)=>WindowsTargets.Scan(w);
    public Reply Apply(Proposal action)=>WindowsTargets.Apply(action,CancellationToken.None);

    public bool Unlocked
    {
        get
        {
            var handle=OpenInputDesktop(0,false,1);
            if (handle==0) return false;
            try
            {
                var name=new StringBuilder(64);
                return GetUserObjectInformationW(handle,2,name,128,out _) &&
                    name.ToString().Equals("Default",StringComparison.OrdinalIgnoreCase);
            }
            finally { CloseDesktop(handle); }
        }
    }

    internal static Task<AppChoice[]> Apps()
    {
        var result = new TaskCompletionSource<AppChoice[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var found=new List<AppChoice>();
            try { ReadApps(found); }
            catch (Exception e) when (e is not OutOfMemoryException) { }
            // Identical display names cannot safely resolve a spoken choice.
            result.TrySetResult(found.GroupBy(a=>a.Name.Trim(),StringComparer.OrdinalIgnoreCase)
                .Where(g=>g.Count()==1).Select(g=>g.First()).OrderBy(a=>a.Name).ToArray());
        }) { IsBackground=true, Name="Voice Assist app discovery" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }

    public bool Start(AppChoice app)
    {
        var handle=GCHandle.Alloc(app.ShellId,GCHandleType.Pinned);
        try
        {
            var info=new ExecuteInfo
            {
                Size=(uint)Marshal.SizeOf<ExecuteInfo>(), Mask=0x0C | 0x400,
                IdList=handle.AddrOfPinnedObject(), Show=1
            };
            return ShellExecuteExW(ref info);
        }
        catch (Exception e) when (Unavailable(e)) { return false; }
        finally { handle.Free(); }
    }

    public bool Web(Uri address)
    {
        if (address.Scheme!="https" || address.Host!="www.google.com" || !address.IsDefaultPort ||
            (address.AbsolutePath!="/" && address.AbsolutePath!="/search")) return false;
        try
        {
            using var launched=Process.Start(new ProcessStartInfo(address.AbsoluteUri){ UseShellExecute=true });
            return true;
        }
        catch (Exception e) when (Unavailable(e)) { return false; }
    }

    public SharedWindow? Browser()
    {
        var window=WindowsTargets.Describe(GetForegroundWindow());
        return window?.App.ToLowerInvariant() is "chrome" or "msedge" or "firefox" or "brave" ? window : null;
    }

    public Reply Navigate(SharedWindow browser,string action)
    {
        var hwnd=GetForegroundWindow();
        const string refused="Bring Chrome, Edge, Firefox or Brave to the foreground and try again.";
        if (hwnd==0 || hwnd!=browser.Handle || !Same(browser) || GetWindowThreadProcessId(hwnd,out int pid)==0) return Reply.Fail(refused);
        try
        {
            using var process=Process.GetProcessById(pid);
            if (process.ProcessName.ToLowerInvariant() is not ("chrome" or "msedge" or "firefox" or "brave"))
                return Reply.Fail(refused);
            if (!Unlocked || GetForegroundWindow()!=hwnd) return Reply.Fail(refused);
            if (action is "back" or "forward")
                return PostMessageW(hwnd,0x0319,hwnd,(action=="back"?1:2)<<16) ?
                    Reply.Done("Sent the browser navigation request.") : Reply.Fail("Browser navigation was unavailable.");
            if (action is not ("up" or "down")) return Reply.Fail("Unsupported browser action.");
            foreach(int modifier in new[]{16,17,18,91,92})
                if (GetAsyncKeyState(modifier)<0) return Reply.Fail("Release modifier keys and try again.");
            // Only a fixed Page Up or Page Down pair, never user-supplied input.
            ushort key=action=="up"?(ushort)0x21:(ushort)0x22;
            var pair=new[]{new KeyInput{Type=1,Key=key,Flags=1},new KeyInput{Type=1,Key=key,Flags=3}};
            return GetForegroundWindow()==hwnd && SendInput(2,pair,Marshal.SizeOf<KeyInput>())==2 ?
                Reply.Done("Sent a page scroll to the foreground browser.") : Reply.Fail("Scroll was unavailable.");
        }
        catch (Exception e) when (Unavailable(e)) { return Reply.Fail(refused); }
    }

    // INPUT with its KEYBDINPUT union on Windows x64.
    [StructLayout(LayoutKind.Explicit,Size=40)]
    private struct KeyInput
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(12)] public uint Flags;
    }
    [DllImport("user32.dll")] private static extern int SendInput(int n,KeyInput[] data,int size);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint hwnd,uint msg,nint w,nint l);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd,out int pid);
    [DllImport("user32.dll")] private static extern nint OpenInputDesktop(uint flags,bool inherit,uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(nint handle);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern bool GetUserObjectInformationW(nint handle,int index,StringBuilder info,int size,out int needed);

    private static void ReadApps(List<AppChoice> entries)
    {
        // FOLDERID_AppsFolder (shell:AppsFolder) includes packaged and desktop apps.
        Guid folder = new("1E87508D-89C2-42F0-8A7E-645A0F50CA58");
        Guid enumerate = new("94F60519-2850-4924-AA5A-D15E84868039"); // BHID_EnumItems
        if (CoInitializeEx(0, 2) < 0) return;
        try
        {
            if (SHGetKnownFolderItem(in folder, 0, 0, typeof(IShellItem).GUID, out var root) < 0) return;
            try
            {
                if (root.BindToHandler(0, in enumerate, typeof(IEnumShellItems).GUID, out var items) < 0) return;
                try
                {
                    while (items.Next(1, out var item, out _) == 0)
                    {
                        try { AddItem(item, entries); }
                        catch (Exception ex) when (Unavailable(ex)) { /* Skip an unavailable item. */ }
                        finally { Marshal.ReleaseComObject(item); }
                    }
                }
                finally { Marshal.ReleaseComObject(items); }
            }
            finally { Marshal.ReleaseComObject(root); }
        }
        finally { CoUninitialize(); }
    }

    private static void AddItem(IShellItem item, List<AppChoice> entries)
    {
        const uint hidden = 0x80000;
        if (item.GetAttributes(hidden, out var attributes) >= 0 && (attributes & hidden) != 0) return;
        if (item.GetDisplayName(0, out string name) < 0 || !Commands.Plain(name,100)) return;
        if (SHGetIDListFromObject(item, out nint list) < 0 || list == 0) return;
        try
        {
            // A copy of the absolute shell identifier survives the worker apartment.
            // No shortcut resolution, icons, executable paths or arguments are needed.
            uint size = ILGetSize(list);
            if (size is < 3 or > 65536) return;
            byte[] bytes = new byte[size];
            Marshal.Copy(list, bytes, 0, bytes.Length);
            entries.Add(new AppChoice(name, bytes));
        }
        finally { Marshal.FreeCoTaskMem(list); }
    }

    private static bool Unavailable(Exception error) => error is COMException or InvalidComObjectException or
        InvalidCastException or Win32Exception or
        InvalidOperationException or IOException or ArgumentException or UnauthorizedAccessException or
        NotSupportedException or EntryPointNotFoundException or DllNotFoundException or MarshalDirectiveException;

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(nint context, in Guid handler, in Guid iid, out IEnumShellItems items);
        [PreserveSig] int GetParent(out IShellItem item);
        [PreserveSig] int GetDisplayName(uint type, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int GetAttributes(uint mask, out uint attributes);
    }

    [ComImport, Guid("70629033-E363-4A28-A567-0DB78006E6D7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumShellItems
    {
        [PreserveSig] int Next(uint count, out IShellItem item, out uint fetched);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExecuteInfo
    {
        public uint Size, Mask;
        public nint Owner, Verb, File, Arguments, Directory;
        public int Show;
        public nint Instance, IdList, Class, ClassKey;
        public uint HotKey;
        public nint Icon, Process;
    }

    [DllImport("ole32.dll")] private static extern int CoInitializeEx(nint reserved, uint flags);
    [DllImport("ole32.dll")] private static extern void CoUninitialize();
    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderItem(in Guid folder, uint flags, nint token,
        in Guid iid, out IShellItem item);
    [DllImport("shell32.dll")] private static extern int SHGetIDListFromObject([MarshalAs(UnmanagedType.IUnknown)] object item, out nint list);
    [DllImport("shell32.dll")] private static extern uint ILGetSize(nint list);
    [DllImport("shell32.dll")] private static extern bool ShellExecuteExW(ref ExecuteInfo info);
}
